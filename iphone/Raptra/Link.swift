import Foundation
import CryptoKit
import Security

typealias Message = [String: Any]
private func bytes(_ s: String) -> Data { Data(s.utf8) }
private func hex(_ d: Data) -> String { d.map { String(format: "%02x", $0) }.joined() }
private func keyBytes(_ value: String) -> Data? {
    var s = value.replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/")
    guard (43...44).contains(s.count) else { return nil }
    if s.count == 43 { s += "=" }
    guard let d = Data(base64Encoded: s), d.count == 32 else { return nil }
    return d
}

struct Computer: Codable {
    let name: String
    let secret: Data
    let brokers: [URL]

    static func parse(_ input: String) -> Computer? {
        let s = input.trimmingCharacters(in: .whitespacesAndNewlines)
        guard s.utf8.count < 8192, let cut = s.range(of: "#s=") ?? s.range(of: "pair?s=") else { return nil }
        var parts = URLComponents()
        let query = "s=" + String(s[cut.upperBound...])
        guard let items = URLComponents(string: "raptra://pair?" + query)?.queryItems else { return nil }
        func value(_ key: String) -> String { items.first { $0.name == key }?.value ?? "" }
        guard let secret = keyBytes(value("s")) else { return nil }
        let name = value("n").trimmingCharacters(in: .whitespacesAndNewlines)
        let list = value("r").trimmingCharacters(in: .whitespacesAndNewlines)
        var brokers = [URL]()
        for address in (list.isEmpty ? "broker.emqx.io,broker.hivemq.com" : list).split(whereSeparator: { $0 == "," || $0.isWhitespace }).prefix(4) {
            let raw = String(address)
            guard let relay = URLComponents(string: raw.contains("://") ? raw : "ssl://" + raw),
                  let host = relay.host?.lowercased(), !host.isEmpty, relay.user == nil, relay.password == nil else { return nil }
            parts = URLComponents()
            parts.scheme = "wss"
            parts.host = host
            parts.port = host == "broker.hivemq.com" ? 8884 : 8084
            parts.path = "/mqtt"
            if relay.scheme == "wss" {
                parts.port = relay.port
                if !relay.path.isEmpty { parts.path = relay.path }
            } else if relay.scheme == "tcp" || relay.scheme == "ws" {
                #if targetEnvironment(simulator)
                guard host == "127.0.0.1" else { return nil }
                parts.scheme = "ws"
                parts.port = relay.port
                #else
                return nil
                #endif
            } else if !["ssl", "tls", "mqtts"].contains(relay.scheme ?? "") { return nil }
            guard let url = parts.url else { return nil }
            if !brokers.contains(url) { brokers.append(url) }
        }
        guard !brokers.isEmpty else { return nil }
        return Computer(name: name.isEmpty ? "My Mac" : String(name.prefix(40)), secret: secret, brokers: brokers)
    }

    func paired(_ m: Message) -> Computer? {
        guard let s = m["secret"] as? String, let key = keyBytes(s) else { return nil }
        return Computer(name: String(((m["pc"] as? String) ?? name).prefix(40)), secret: key, brokers: brokers)
    }

    private static var query: [String: Any] {
        var account = "paired-mac"
        #if targetEnvironment(simulator) && DEBUG
        if ProcessInfo.processInfo.environment["RAPTRA_UI_TEST"] == "1" {
            account = "ui-test-mac"
        }
        #endif
        return [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: Bundle.main.bundleIdentifier ?? "Raptra", kSecAttrAccount as String: account]
    }
    static func load() -> Computer? {
        var q = query
        q[kSecReturnData as String] = true
        var data: CFTypeRef?
        guard SecItemCopyMatching(q as CFDictionary, &data) == errSecSuccess, let d = data as? Data else { return nil }
        return try? JSONDecoder().decode(Self.self, from: d)
    }
    func save() -> Bool {
        guard let d = try? JSONEncoder().encode(self) else { return false }
        var q = Self.query
        q[kSecValueData as String] = d
        q[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        let result = SecItemAdd(q as CFDictionary, nil)
        if result == errSecDuplicateItem {
            return SecItemUpdate(Self.query as CFDictionary, [kSecValueData as String: d] as CFDictionary) == errSecSuccess
        }
        return result == errSecSuccess
    }
    static func forget() -> Bool {
        let status = SecItemDelete(query as CFDictionary)
        return status == errSecSuccess || status == errSecItemNotFound
    }
}

// Wire format shared with PhoneCrypto.cs. Each handshake uses a fresh P-256 key.
private struct Greeting {
    let key = P256.KeyAgreement.PrivateKey()
    let secret: Data
    var mine: Data { key.publicKey.x963Representation }
    func transport(_ purpose: String) -> SymmetricKey {
        HKDF<SHA256>.deriveKey(inputKeyMaterial: SymmetricKey(data: secret), salt: Data(), info: bytes("freefall " + purpose), outputByteCount: 32)
    }
    func hello() throws -> Data {
        let head = Data([1]) + mine
        let about = try JSONSerialization.data(withJSONObject: ["name": "Raptra iPhone", "v": 1] as Message)
        let box = try AES.GCM.seal(about, using: transport("hello"), authenticating: head)
        return head + box.nonce.withUnsafeBytes { Data($0) } + box.ciphertext + box.tag
    }
    func welcome(_ p: Data) throws -> Conversation? {
        guard p.count >= 102, p.first == 2 else { return nil }
        let other = p.subdata(in: 9..<74)
        let box = try AES.GCM.SealedBox(combined: Data(p.dropFirst(74)))
        _ = try AES.GCM.open(box, using: transport("welcome"), authenticating: Data(p.prefix(74)) + mine)
        let id = Data(SHA256.hash(data: mine + other).prefix(8))
        guard id == p.subdata(in: 1..<9) else { return nil }
        let peer = try P256.KeyAgreement.PublicKey(x963Representation: other)
        let shared = try key.sharedSecretFromKeyAgreement(with: peer)
        let material = shared.hkdfDerivedSymmetricKey(using: SHA256.self, salt: secret,
            sharedInfo: bytes("freefall session") + mine + other, outputByteCount: 64).withUnsafeBytes { Data($0) }
        return Conversation(id: id, send: SymmetricKey(data: material.prefix(32)), receive: SymmetricKey(data: material.suffix(32)))
    }
}

private final class Conversation {
    let id: Data
    let send, receive: SymmetricKey
    private var counter: UInt64 = 0, highest: UInt64 = 0
    private var seen = Set<UInt64>()
    init(id: Data, send: SymmetricKey, receive: SymmetricKey) {
        self.id = id; self.send = send; self.receive = receive
    }
    var digits: String {
        let hash = SHA256.hash(data: bytes("freefall digits") + id)
        let value = hash.prefix(4).reduce(UInt32(0)) { ($0 << 8) | UInt32($1) }
        return String(format: "%04u", value % 10000)
    }
    func pack(_ message: Message) throws -> Data {
        counter += 1
        let count = Swift.withUnsafeBytes(of: counter.bigEndian) { Data($0) }
        let head = Data([3]) + id + count
        let nonce = try AES.GCM.Nonce(data: Data(repeating: 0, count: 4) + count)
        let plain = try Data([0]) + JSONSerialization.data(withJSONObject: message)
        let box = try AES.GCM.seal(plain, using: send, nonce: nonce, authenticating: head)
        return head + box.ciphertext + box.tag
    }
    func unpack(_ p: Data) throws -> Data? {
        guard p.count >= 34, p.first == 3, p.subdata(in: 1..<9) == id else { return nil }
        let count = p.subdata(in: 9..<17)
        let n = count.reduce(UInt64(0)) { ($0 << 8) | UInt64($1) }
        guard n > 0, !seen.contains(n), highest < 64 || n > highest - 64 else { return nil }
        let nonce = try AES.GCM.Nonce(data: Data(repeating: 0, count: 4) + count)
        let box = try AES.GCM.SealedBox(nonce: nonce, ciphertext: p.dropFirst(17).dropLast(16), tag: p.suffix(16))
        let plain = try AES.GCM.open(box, using: receive, authenticating: p.prefix(17))
        highest = max(highest, n)
        seen.insert(n)
        if seen.count > 128 { seen = seen.filter { highest - $0 < 64 } }
        return plain
    }
}

// MQTT 3.1.1 over a native URLSession socket. No local server or web content.
private func word(_ value: String) -> Data {
    let data = bytes(value)
    return Data([UInt8(data.count >> 8), UInt8(data.count & 255)]) + data
}
private func packet(_ type: UInt8, _ data: Data) -> Data {
    var head = Data([type]), n = data.count
    repeat {
        let digit = UInt8(n % 128)
        n /= 128
        head.append(n > 0 ? digit | 128 : digit)
    } while n > 0
    return head + data
}

@MainActor
private final class Broker {
    let url: URL
    let topic: String
    weak var owner: Link?
    private var socket: URLSessionWebSocketTask?
    private var buffer = Data()
    private(set) var ready = false
    private var started = 0.0, last = 0.0, retry = 0.0, pulse = 0.0
    init(_ url: URL, topic: String, owner: Link) {
        self.url = url; self.topic = topic; self.owner = owner
    }
    func tick(_ now: Double) {
        if socket == nil {
            guard now >= retry else { return }
            started = now
            let ws = URLSession.shared.webSocketTask(with: url, protocols: ["mqtt"])
            ws.maximumMessageSize = 1024 * 1024
            socket = ws
            ws.resume()
            let name = "f" + String(UUID().uuidString.replacingOccurrences(of: "-", with: "").prefix(20))
            send(packet(0x10, word("MQTT") + Data([4, 2, 0, 40]) + word(name)))
            listen(ws)
        } else if ready {
            if now - last > 42 { close() }
            else if now - pulse >= 15 { pulse = now; send(Data([0xc0, 0])) }
        } else if now - started > 15 { close() }
    }
    func close() {
        ready = false
        socket?.cancel(with: .goingAway, reason: nil)
        socket = nil
        buffer = Data()
        retry = ProcessInfo.processInfo.systemUptime + 3
    }
    func send(_ d: Data) {
        guard let ws = socket else { return }
        ws.send(.data(d)) { [weak self, weak ws] error in
            if error != nil { Task { @MainActor in
                guard let self, let ws, self.socket === ws else { return }
                self.close()
            } }
        }
    }
    private func listen(_ ws: URLSessionWebSocketTask) {
        ws.receive { [weak self, weak ws] result in
            Task { @MainActor in
                guard let self, let ws, self.socket === ws else { return }
                guard case .success(.data(let d)) = result else { self.close(); return }
                self.buffer.append(d)
                self.readPackets()
                if self.socket === ws { self.listen(ws) }
            }
        }
    }
    private func readPackets() {
        while buffer.count >= 2 {
            var pos = 1, count = 0
            while true {
                guard pos < 5 else { close(); return }
                guard pos < buffer.count else { return }
                let digit = buffer[pos]
                count |= Int(digit & 127) << (7 * (pos - 1))
                pos += 1
                if digit < 128 { break }
            }
            guard count <= 1024 * 1024 else { close(); return }
            guard buffer.count >= pos + count else { return }
            let kind = buffer[0], body = buffer.subdata(in: pos..<(pos + count))
            buffer = Data(buffer.dropFirst(pos + count))
            last = ProcessInfo.processInfo.systemUptime
            switch kind {
            case 0x20:
                guard body.count == 2, body[1] == 0 else { close(); return }
                send(packet(0x82, Data([0, 1]) + word(topic) + Data([0])))
            case 0x90:
                guard body == Data([0, 1, 0]) else { close(); return }
                ready = true
                owner?.connected()
            case 0x30:
                let header = word(topic)
                if ready && body.starts(with: header) { owner?.receive(Data(body.dropFirst(header.count))) }
            default: break
            }
        }
    }
}

@MainActor
final class Link {
    let mac: Computer
    private var brokers = [Broker]()
    private var greetings = [Greeting]()
    private var session: Conversation?
    private var timer: Timer?
    private var hello = -100.0, ping = -100.0, heard = -100.0
    private var pending: [String: (message: Message, start: Double, sent: Double)] = [:]
    private var now: Double { ProcessInfo.processInfo.systemUptime }
    var onMessage: ((Message) -> Void)?
    var onDigits: ((String) -> Void)?
    var onFrame: ((Data) -> Void)?
    var onPhoto: ((Data) -> Void)?
    var onOffline: (() -> Void)?
    var onTimeout: (() -> Void)?
    init(_ mac: Computer) { self.mac = mac }
    private func topic(_ side: String) -> String {
        let value = HMAC<SHA256>.authenticationCode(for: bytes("freefall topic " + side), using: SymmetricKey(data: mac.secret))
        return "freefall/" + hex(Data(value.prefix(16)))
    }
    func start() {
        brokers = mac.brokers.map { Broker($0, topic: topic("phone"), owner: self) }
        timer = Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.tick() }
        }
        tick()
    }
    func stop() {
        timer?.invalidate(); timer = nil
        brokers.forEach { $0.close() }
        brokers.removeAll()
        session = nil
        greetings.removeAll()
        pending.removeAll()
    }
    fileprivate func connected() { hello = -100; ping = -100; tick() }
    private func publish(_ data: Data) {
        let frame = packet(0x30, word(topic("pc")) + data)
        for b in brokers where b.ready { b.send(frame) }
    }
    private func post(_ message: Message) {
        if let d = try? session?.pack(message) { publish(d) }
    }
    func ask(_ type: String, _ args: Message = [:]) {
        guard session != nil else { onOffline?(); return }
        var m = args
        let id = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
        m["t"] = type; m["id"] = id
        if type == "stop" { pending.removeAll() }
        if !["screen", "leave", "seen", "live"].contains(type) { pending[id] = (m, now, now) }
        post(m)
    }
    private func tick() {
        let t = now
        for b in brokers { b.tick(t) }
        if session != nil && (t - heard > 20 || !brokers.contains(where: { $0.ready })) {
            session = nil; pending.removeAll(); onOffline?()
        }
        guard brokers.contains(where: { $0.ready }) else { return }
        if session == nil {
            if t - hello > 3.5 {
                hello = t
                let h = Greeting(secret: mac.secret)
                if let data = try? h.hello() {
                    greetings.append(h)
                    if greetings.count > 4 { greetings.removeFirst() }
                    publish(data)
                }
            }
            return
        }
        if t - ping >= 6 {
            ping = t
            post(["t": "ping", "over": brokers.filter { $0.ready }.compactMap { $0.url.host }.joined(separator: " ")])
        }
        for (id, w) in pending {
            if t - w.start > 12 { pending.removeValue(forKey: id); onTimeout?() }
            else if t - w.sent > 2 { pending[id]?.sent = t; post(w.message) }
        }
    }
    fileprivate func receive(_ data: Data) {
        if data.first == 2 && session == nil {
            for h in greetings {
                if let s = try? h.welcome(data) {
                    session = s; heard = now; ping = -100
                    greetings.removeAll()
                    onDigits?(s.digits)
                    tick()
                    return
                }
            }
        }
        guard let d = try? session?.unpack(data) else { return }
        heard = now
        if d.first == 2 { onFrame?(d); return }
        if d.first == 1 { onPhoto?(Data(d.dropFirst())); return }
        guard d.first == 0, let m = try? JSONSerialization.jsonObject(with: Data(d.dropFirst())) as? Message else { return }
        if m["t"] as? String == "got", let id = m["id"] as? String { pending.removeValue(forKey: id) }
        else { onMessage?(m) }
    }
}
