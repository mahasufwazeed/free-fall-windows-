import Foundation
import Network

/// Serve only the immutable companion assets on the device's loopback interface.
/// A stable origin lets WebKit keep the non-exportable pairing keys in IndexedDB.
final class LocalWeb {
    static let port: UInt16 = 48327
    static let origin = URL(string: "http://127.0.0.1:\(port)/")!
    private let queue = DispatchQueue(label: "app.raptra.ios.web")
    private let listener: NWListener
    private let root: URL
    private let allowed: [String: String] = [
        "/": "text/html; charset=utf-8", "/index.html": "text/html; charset=utf-8",
        "/app.webmanifest": "application/manifest+json", "/app.css": "text/css; charset=utf-8", "/tongues.txt": "text/plain; charset=utf-8",
        "/icons/64.png": "image/png", "/icons/180.png": "image/png", "/icons/512.png": "image/png",
        "/js/app.js": "text/javascript", "/js/audio.js": "text/javascript", "/js/bells.js": "text/javascript",
        "/js/dom.js": "text/javascript", "/js/draw.js": "text/javascript",
        "/js/film.js": "text/javascript", "/js/live.js": "text/javascript",
        "/js/order.js": "text/javascript", "/js/parcel.js": "text/javascript", "/js/replies.js": "text/javascript",
        "/js/sound.js": "text/javascript", "/js/speak.js": "text/javascript",
        "/js/store.js": "text/javascript", "/js/tongue.js": "text/javascript",
        "/js/wire.js": "text/javascript", "/js/worklet.js": "text/javascript"
    ]

    init(root: URL) throws {
        self.root = root
        let options = NWParameters.tcp
        options.requiredInterfaceType = .loopback
        options.allowLocalEndpointReuse = true // the one before may still be closing
        options.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: NWEndpoint.Port(rawValue: Self.port)!)
        listener = try NWListener(using: options)
    }

    func start(ready: @escaping (Result<Void, Error>) -> Void) {
        listener.newConnectionHandler = { [weak self] connection in
            guard let self else { connection.cancel(); return }
            connection.start(queue: self.queue)
            self.receive(connection, Data())
            self.queue.asyncAfter(deadline: .now() + 10) { connection.cancel() }
        }
        listener.stateUpdateHandler = { state in
            switch state {
            case .ready: DispatchQueue.main.async { ready(.success(())) }
            case .failed(let error): DispatchQueue.main.async { ready(.failure(error)) }
            default: break
            }
        }
        listener.start(queue: queue)
    }

    private func receive(_ connection: NWConnection, _ previous: Data) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 8192) { [weak self] bytes, _, done, error in
            guard let self, error == nil else { connection.cancel(); return }
            var data = previous
            if let bytes { data.append(bytes) }
            guard data.count <= 8192 else { self.respond(connection, 431, "text/plain", Data()); return }
            if let end = data.range(of: Data("\r\n\r\n".utf8)) {
                self.request(connection, Data(data[..<end.lowerBound]))
            } else if done { connection.cancel() }
            else { self.receive(connection, data) }
        }
    }

    private func request(_ connection: NWConnection, _ data: Data) {
        guard let header = String(data: data, encoding: .utf8) else {
            respond(connection, 400, "text/plain", Data()); return
        }
        let lines = header.components(separatedBy: "\r\n")
        let parts = (lines.first ?? "").split(separator: " ")
        let hosts = lines.dropFirst().filter { $0.lowercased().hasPrefix("host:") }
        guard parts.count == 3, parts[0] == "GET",
              hosts.count == 1,
              hosts[0].dropFirst(5).trimmingCharacters(in: .whitespaces) == "127.0.0.1:\(Self.port)" else {
            respond(connection, 400, "text/plain", Data()); return
        }
        let path = String(parts[1])
        guard let type = allowed[path],
              let body = try? Data(contentsOf: root.appendingPathComponent(path == "/" ? "index.html" : String(path.dropFirst()))) else {
            respond(connection, 404, "text/plain", Data()); return
        }
        respond(connection, 200, type, body)
    }

    private func respond(_ connection: NWConnection, _ code: Int, _ type: String, _ body: Data) {
        let reason = [200: "OK", 400: "Bad Request", 404: "Not Found", 431: "Request Header Fields Too Large"][code]!
        var bytes = Data("HTTP/1.1 \(code) \(reason)\r\nContent-Type: \(type)\r\nContent-Length: \(body.count)\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n".utf8)
        bytes.append(body)
        connection.send(content: bytes, completion: .contentProcessed { _ in connection.cancel() })
    }

    func stop() { listener.cancel() }
    deinit { listener.cancel() }
}
