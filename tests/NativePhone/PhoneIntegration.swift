import Foundation

// Run against the loopback-only Raptra.Mac.Tests test fixture.
@main
struct PhoneIntegration {
    @MainActor
    static func main() async throws {
        guard let code = readLine(), let relay = code.range(of: "&r="),
              let local = String(code[relay.upperBound...]).removingPercentEncoding,
              let url = URL(string: local), url.host == "127.0.0.1", let port = url.port,
              let parsed = Computer.parse(String(code[..<relay.lowerBound])),
              let localURL = URL(string: "ws://127.0.0.1:\(port)/mqtt")
        else { fatalError("Invalid test fixture") }
        precondition(Computer.parse("not a code") == nil)
        precondition(Computer.parse("https://example.com/#s=bad") == nil)
        let webCode = String(code[..<relay.lowerBound]).replacingOccurrences(of: "raptra://pair?", with: "https://example.com/#")
        precondition(Computer.parse(webCode)?.secret == parsed.secret)
        let fixture = Computer(name: parsed.name, secret: parsed.secret, brokers: [localURL])
        var active: Link? = Link(fixture)
        var confirmed = false, requested = false, refused = false, finished = false
        var mac: Computer?
        active?.onDigits = { digits in
            confirmed = digits.count == 4
            print("Four digits calculated")
        }
        active?.onMessage = { event in
            guard event["t"] as? String == "paired", confirmed, let pc = fixture.paired(event) else { return }
            active?.stop()
            mac = pc
            print("Accepted and provisioned")
            active = Link(pc)
            active?.onMessage = { state in
                guard state["t"] as? String == "state" else { return }
                if !requested {
                    requested = true
                    print("Received Mac state")
                    active?.ask("do", ["text": "delete my account", "spoken": false])
                } else if !refused, let question = state["question"] as? Message, let id = question["id"] as? String {
                    refused = true
                    print("Refusing simulated risk")
                    active?.ask("answer", ["q": id, "yes": false])
                } else if refused, state["question"] as? Message == nil, !finished {
                    finished = true
                }
            }
            active?.start()
        }
        active?.start()
        for _ in 0..<450 {
            try await Task.sleep(nanoseconds: 100_000_000)
            if finished { break }
        }
        guard finished, let pc = mac else {
            print("Failed at digits=\(confirmed), paired=\(mac != nil), state=\(requested), refused=\(refused)")
            exit(1)
        }
        active?.stop()
        active = Link(pc)
        var reconnected = false
        active?.onMessage = { state in
            guard !reconnected, state["t"] as? String == "state" else { return }
            reconnected = true
            active?.ask("leave")
        }
        active?.start()
        for _ in 0..<160 {
            try await Task.sleep(nanoseconds: 100_000_000)
            if reconnected { break }
        }
        try await Task.sleep(nanoseconds: 700_000_000)
        active?.stop()
        guard reconnected else { print("Reconnect failed"); exit(1) }
        print("Reconnected and requested unlink")
    }
}
