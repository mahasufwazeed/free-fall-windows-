import SwiftUI
import Speech
import AVFoundation

@main
struct RaptraApp: App {
    @StateObject private var model = Companion()
    @Environment(\.scenePhase) private var phase
    var body: some Scene {
        WindowGroup {
            Home(model: model)
                .preferredColorScheme(.dark)
                .onAppear { model.resume() }
                .onChange(of: phase) { state in
                    if state == .background { model.sleep() }
                    if state == .active { model.resume() }
                }
                .privacySensitive()
        }
    }
}

@MainActor
final class Companion: ObservableObject {
    @Published var computer: Computer?
    @Published var offer: Computer?
    @Published var digits = ""
    @Published var pairing = false
    @Published var online = false
    @Published var state = Message()
    @Published var error = ""
    @Published var command = ""
    @Published var sent = ""
    @Published var photo: UIImage?
    @Published var apps = [[String]]()
    @Published var listening = false
    private var link: Link?
    private var started = Date()
    private let engine = AVAudioEngine()
    private var recognition: SFSpeechRecognitionTask?
    private var speech: SFSpeechAudioBufferRecognitionRequest?
    private var speechID = UUID()
    private var recognizer: SFSpeechRecognizer?
    var hasLiveFrame: Bool { film.number > 0 }
    private var film = ScreenFilm()
    private var look: Int64 = 0
    private var watching: Timer?
    private var lastLiveRequest = Date.distantPast
    private var timeout: Timer?
    private var answered = ""
    var question: Message? {
        guard let q = state["question"] as? Message, let id = q["id"] as? String, !id.isEmpty, id != answered else { return nil }
        return q
    }
    init() {
        #if targetEnvironment(simulator) && DEBUG
        if ProcessInfo.processInfo.environment["RAPTRA_RESET_TEST_LINK"] == "1",
           ProcessInfo.processInfo.environment["RAPTRA_UI_TEST"] == "1" {
            _ = Computer.forget()
        }
        #endif
    }

    func resume() {
        #if targetEnvironment(simulator)
        if computer == nil, offer == nil, let s = ProcessInfo.processInfo.environment["RAPTRA_FIXTURE"] { scan(s); return }
        #endif
        guard link == nil else { return }
        if computer == nil { computer = Computer.load() }
        if let computer { open(computer, pair: false) }
    }
    func sleep() {
        stopSpeech(); watch(false)
        timeout?.invalidate()
        link?.stop(); link = nil; online = false; pairing = false
        digits = ""; offer = nil; state = [:]; apps = []
    }
    func scan(_ s: String) {
        error = ""
        offer = Computer.parse(s)
        if offer == nil { error = "Invalid code. Make a new iPhone code in Raptra on your Mac." }
    }
    func open(_ mac: Computer, pair: Bool) {
        link?.stop()
        timeout?.invalidate()
        let channel = Link(mac)
        link = channel
        pairing = pair; digits = ""; error = ""; online = false
        started = Date()
        channel.onDigits = { [weak self] d in if pair { self?.digits = d } }
        channel.onMessage = { [weak self] m in self?.received(m, mac: mac) }
        channel.onTimeout = { [weak self] in self?.error = "No confirmation from your Mac. Check its screen before retrying." }
        channel.onOffline = { [weak self] in
            self?.stopSpeech()
            self?.digits = ""
            self?.online = false; self?.state = [:]; self?.photo = nil
            self?.error = "Connection lost. Reconnecting…"
        }
        channel.onFrame = { [weak self] packet in
            guard let self, self.watching != nil, packet.count >= 16 else { return }
            let number = packet[1..<5].reduce(UInt32.zero) { ($0 << 8) | UInt32($1) }
            guard number > self.film.number else { return }
            let frame = self.film.render(packet, number: number)
            if let frame { self.photo = frame }
            self.link?.ask("seen", ["n": number, "whole": frame == nil])
        }
        channel.onPhoto = { [weak self] data in
            guard let self, self.watching != nil, self.film.number == 0 else { return }
            self.photo = UIImage(data: data)
        }
        channel.start()
        timeout = Timer.scheduledTimer(withTimeInterval: 5, repeats: true) { [weak self] timer in
            Task { @MainActor in
                guard let self else { timer.invalidate(); return }
                let elapsed = Date().timeIntervalSince(self.started)
                if self.pairing && elapsed > 120 {
                    self.sleep(); self.error = "Pairing timed out. Try a fresh code."
                } else if !self.online && elapsed > 15 && self.digits.isEmpty {
                    self.error = "No response yet. Check that your Mac is awake and Raptra is running."
                }
            }
        }
    }
    private func received(_ m: Message, mac: Computer) {
        let kind = m["t"] as? String ?? ""
        if pairing {
            if kind == "refused" { sleep(); error = "Your Mac declined the link."; return }
            guard kind == "paired", let pc = mac.paired(m) else { return }
            guard pc.save() else { sleep(); error = "Could not save the link in Keychain. Remove this phone on the Mac, then retry."; return }
            computer = pc; offer = nil
            open(pc, pair: false)
            return
        }
        switch kind {
        case "state":
            if !online { error = "" }
            state = m; online = true
            if question != nil { stopSpeech() }
        case "apps":
            apps = (m["apps"] as? [[String]] ?? []).filter { $0.count >= 2 }
            error = (m["why"] as? String) ?? (apps.isEmpty ? "No apps available." : "")
        case "opened": error = m["said"] as? String ?? ""
        case "noscreen": watch(false); error = m["why"] as? String ?? "Screen unavailable."
        case "gone": unlink(notify: false); error = "The Mac removed this phone."
        default: break
        }
    }
    func ask(_ type: String, _ data: Message = [:]) {
        guard online else { error = "Wait for the Mac to connect."; return }
        error = ""
        link?.ask(type, data)
    }
    func submit() {
        let text = command.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty, online, state["question"] as? Message == nil else { return }
        stopSpeech()
        sent = text; command = ""
        ask("do", ["text": text, "spoken": false])
    }
    func answer(_ yes: Bool) {
        guard online, let q = question, let id = q["id"] as? String, !(yes && q["hands"] as? Bool == true) else { return }
        answered = id
        objectWillChange.send()
        ask("answer", ["q": id, "yes": yes])
    }
    func unlink(notify: Bool = true) {
        guard Computer.forget() else { error = "Unable to remove this link from Keychain."; return }
        if notify, let old = link, online {
            old.ask("leave")
            link = nil
            Task { try? await Task.sleep(nanoseconds: 800_000_000); old.stop() }
        }
        sleep(); computer = nil; error = ""; command = ""; sent = ""; answered = ""
    }
    func watch(_ show: Bool) {
        if watching != nil, online { link?.ask("live", ["on": false, "look": look]) }
        watching?.invalidate()
        watching = nil
        film = ScreenFilm()
        photo = nil
        guard show, online, question == nil else { return }
        look = max(look + 1, Int64(Date().timeIntervalSince1970 * 1000))
        requestFrames()
        watching = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            Task { @MainActor in
                guard let self, self.watching != nil, self.online else { return }
                // The desktop expires a stream after 65 seconds without a keepalive.
                if self.film.number == 0 {
                    self.link?.ask("screen")
                }
                if Date().timeIntervalSince(self.lastLiveRequest) >= (self.film.number == 0 ? 4 : 20) {
                    self.requestFrames()
                }
            }
        }
    }

    private func requestFrames() {
        lastLiveRequest = Date()
        let lowPower = ProcessInfo.processInfo.isLowPowerModeEnabled
        link?.ask("live", ["on": true, "look": look, "edge": lowPower ? 800 : 1280,
                           "rate": lowPower ? 80 : 200,
                           "soft": true, "whole": film.number == 0])
    }

    func stopSpeech() {
        speechID = UUID()
        if speech != nil { engine.stop(); engine.inputNode.removeTap(onBus: 0) }
        speech?.endAudio(); recognition?.cancel()
        recognition = nil; speech = nil; recognizer = nil
        if listening { try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation) }
        listening = false
    }
    func dictate() {
        if listening { stopSpeech(); return }
        guard AVAudioSession.sharedInstance().recordPermission != .denied else {
            error = String(localized: "Microphone access is off.")
            return
        }
        let current = UUID()
        speechID = current; error = ""; listening = true
        SFSpeechRecognizer.requestAuthorization { status in
            Task { @MainActor in
                guard self.speechID == current else { return }
                guard status == .authorized else { self.stopSpeech(); self.error = "Enable Speech Recognition in Settings or type a command."; return }
                AVAudioSession.sharedInstance().requestRecordPermission { allowed in
                    Task { @MainActor in
                        guard self.speechID == current else { return }
                        guard allowed else { self.stopSpeech(); self.error = "Microphone access is off."; return }
                        self.record(current)
                    }
                }
            }
        }
    }
    private func record(_ current: UUID) {
        guard let r = SFSpeechRecognizer(locale: Locale.current), r.isAvailable else {
            stopSpeech(); error = "Dictation unavailable for the current locale."; return
        }
        do {
            recognizer = r
            let audio = AVAudioSession.sharedInstance()
            try audio.setCategory(.record, mode: .measurement)
            try audio.setActive(true)
            let node = engine.inputNode, format = node.outputFormat(forBus: 0)
            guard format.sampleRate > 0, format.channelCount > 0 else { stopSpeech(); error = "No microphone found."; return }
            let request = SFSpeechAudioBufferRecognitionRequest()
            request.shouldReportPartialResults = true
            request.requiresOnDeviceRecognition = r.supportsOnDeviceRecognition
            speech = request
            node.installTap(onBus: 0, bufferSize: 1024, format: format) { buffer, _ in request.append(buffer) }
            try engine.start()
            recognition = r.recognitionTask(with: request) { result, problem in
                Task { @MainActor in
                    guard self.speechID == current else { return }
                    if let result { self.command = result.bestTranscription.formattedString }
                    if problem != nil || result?.isFinal == true { self.stopSpeech() }
                }
            }
        } catch { stopSpeech(); self.error = "Could not record. Try typing instead." }
    }
}

struct Scanner: UIViewControllerRepresentable {
    let onCode: (String) -> Void
    func makeUIViewController(context: Context) -> UINavigationController {
        UINavigationController(rootViewController: QRScanner(result: onCode))
    }
    func updateUIViewController(_ controller: UINavigationController, context: Context) {}
}

private let lime = Color(red: 0.79, green: 1, blue: 0.18)
private let paper = Color(red: 0.064, green: 0.075, blue: 0.092)
private extension View {
    func panel() -> some View {
        padding(18).frame(maxWidth: .infinity, alignment: .leading)
            .background(.white.opacity(0.065), in: RoundedRectangle(cornerRadius: 20))
    }
}
struct Home: View {
    @ObservedObject var model: Companion
    @State private var camera = false
    @State private var paste = false
    @State private var code = ""
    @State private var forget = false
    @State private var control: String?
    @State private var screen = false
    @State private var apps = false
    @State private var query = ""
    @State private var lock = false
    @FocusState private var typing: Bool
    var body: some View {
        ZStack {
            paper.ignoresSafeArea()
            ScrollView {
                VStack(alignment: .leading, spacing: 20) {
                    HStack {
                        Image(systemName: "paperplane.fill").foregroundColor(lime)
                        Text("RAPTRA").font(.headline.weight(.black)).tracking(2)
                        Spacer()
                        if model.computer != nil {
                            Menu {
                                Button("Reconnect") { model.sleep(); model.resume() }
                                Button("Unlink Mac", role: .destructive) { forget = true }
                            } label: { Image(systemName: "ellipsis.circle").font(.title2).frame(width: 44, height: 44) }
                            .accessibilityLabel("Settings")
                        }
                    }
                    if let mac = model.computer { dashboard(mac) } else { connect }
                    if !model.error.isEmpty { Text(model.error).foregroundColor(.orange).font(.callout).panel() }
                }.padding(20).frame(maxWidth: 620)
            }.scrollDismissesKeyboard(.interactively)
        }
        .tint(lime)
        .sheet(isPresented: $camera) { Scanner { code in camera = false; model.scan(code) }.ignoresSafeArea() }
        .sheet(isPresented: $screen) {
            NavigationStack {
                ZStack {
                    paper.ignoresSafeArea()
                    if let photo = model.photo { Image(uiImage: photo).resizable().scaledToFit()
                            .accessibilityLabel("Remote screen")
                            .accessibilityIdentifier(model.hasLiveFrame ? "LiveFrame" : "Snapshot") }
                    else if !model.error.isEmpty { Text(model.error).padding() }
                    else { ProgressView("Requesting your Mac screen…") }
                }.navigationTitle("Mac screen").navigationBarTitleDisplayMode(.inline)
                    .toolbar {
                        ToolbarItem(placement: .navigationBarLeading) {
                            Menu("Controls") {
                                Button("Click") { control = "click" }
                                Button("Double click") { control = "double click" }
                                Button("Right click") { control = "right click" }
                                Button("Scroll up") { control = "scroll up" }
                                Button("Scroll down") { control = "scroll down" }
                                Button("Enter") { control = "press enter" }
                                Button("Tab") { control = "press tab" }
                                Button("Escape") { control = "press escape" }
                                Button("Space") { control = "press space" }
                            }.disabled(model.photo == nil || model.question != nil)
                        }
                        ToolbarItem(placement: .confirmationAction) { Button("Done") { screen = false } }
                    }
                    .confirmationDialog("Send this command to Raptra?", isPresented: Binding(
                        get: { control != nil }, set: { if !$0 { control = nil } }
                    ), titleVisibility: .visible, presenting: control) { action in
                        Button("Send command") {
                            guard model.online, model.state["question"] == nil else { return }
                            model.ask("do", ["text": action, "spoken": false])
                        }
                    } message: { action in Text(verbatim: action) }
            }.onAppear { model.watch(true) }.onDisappear { control = nil; model.watch(false) }
        }
        .sheet(isPresented: $apps) {
            NavigationStack {
                List {
                    if model.apps.isEmpty {
                        if model.error.isEmpty { ProgressView("Reading apps…") } else { Text(model.error) }
                    }
                    ForEach(model.apps.filter { query.isEmpty || $0[1].localizedCaseInsensitiveContains(query) }, id: \.self) { app in
                        Button(app[1]) { model.ask("open", ["app": app[0]]); apps = false }
                    }
                }.navigationTitle("Mac apps").searchable(text: $query)
                    .toolbar { Button("Done") { apps = false } }
            }
        }
        .confirmationDialog("Remove this Mac from your iPhone?", isPresented: $forget, titleVisibility: .visible) {
            Button("Remove link", role: .destructive) { model.unlink() }
        } message: { Text("If offline, also remove this iPhone from Raptra on your Mac.") }
        .confirmationDialog("Lock your Mac display and input?", isPresented: $lock, titleVisibility: .visible) {
            Button("Lock Mac", role: .destructive) { changeLock(true) }
        } message: { Text("To recover locally press Control–Command–Q on the Mac, then sign in.") }
        .onChange(of: model.question?["id"] as? String) { id in
            if id != nil { screen = false; apps = false; typing = false; lock = false }
        }
        .onChange(of: model.online) { value in if !value { screen = false; apps = false } }
    }
    private func changeLock(_ on: Bool) {
        model.ask("lock", ["display": on, "input": on, "n": Int64(Date().timeIntervalSince1970 * 1000)])
    }
    @ViewBuilder private var connect: some View {
        Image(systemName: "laptopcomputer.and.iphone").font(.system(size: 54)).foregroundColor(lime).padding(.top, 24)
        Text(model.pairing ? "Confirm on your Mac" : "Link your Mac").font(.largeTitle.bold())
        if let pc = model.offer {
            VStack(alignment: .leading, spacing: 14) {
                Text(pc.name).font(.title2.bold())
                if model.pairing {
                    if model.digits.isEmpty { ProgressView("Connecting…") }
                    else {
                        Text(model.digits).font(.system(size: 46, weight: .bold, design: .monospaced)).tracking(7).foregroundColor(lime)
                        Text("Choose Allow on your Mac only if these four digits match.")
                    }
                } else {
                    Text("Only connect to a computer you recognize.").foregroundColor(.secondary)
                    Text(pc.brokers.compactMap { $0.host }.joined(separator: " · ")).font(.caption).foregroundColor(.secondary)
                    Button("Link Mac") { model.open(pc, pair: true) }.buttonStyle(.borderedProminent).foregroundColor(.black)
                }
                Button("Cancel") { model.sleep(); model.error = "" }
            }.panel()
        } else {
            Text("On your Mac, open Raptra → Settings → Phone → Connect a phone → iPhone. Scan the code here.").foregroundColor(.secondary)
            Button { camera = true } label: {
                Label("Scan code", systemImage: "qrcode.viewfinder").font(.headline).frame(maxWidth: .infinity).padding(.vertical, 9)
            }.buttonStyle(.borderedProminent).foregroundColor(.black)
            if paste {
                SecureField("Pairing code", text: $code).textInputAutocapitalization(.never).autocorrectionDisabled()
                    .textFieldStyle(.roundedBorder).accessibilityIdentifier("Code")
                Button("Review code") { model.scan(code); code = "" }.disabled(code.isEmpty)
            } else {
                Button("Paste a code instead") { paste = true }
            }
            Label("Your saved link stays in this iPhone’s Keychain.", systemImage: "lock.shield")
                .font(.footnote).foregroundColor(.secondary).padding(.top, 16)
        }
    }
    @ViewBuilder private func dashboard(_ pc: Computer) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(pc.name).font(.largeTitle.bold())
            HStack {
                Circle().fill(model.online ? lime : Color.orange).frame(width: 8, height: 8)
                Text(model.online ? "Linked" : "Connecting…").accessibilityIdentifier("Connection")
                Text(model.state["mode"] as? String ?? "").foregroundColor(.secondary)
            }.font(.subheadline)
        }
        if let q = model.question {
            VStack(alignment: .leading, spacing: 12) {
                Label("Review request", systemImage: "exclamationmark.shield").foregroundColor(.orange)
                Text(q["ask"] as? String ?? "Allow this action?").font(.title3.bold())
                Text(q["why"] as? String ?? "")
                if q["hands"] as? Bool == true { Text("Approve on your Mac.") }
                HStack {
                    Button("No") { model.answer(false) }.buttonStyle(.borderedProminent).foregroundColor(.black)
                    if q["hands"] as? Bool != true {
                        Button("Approve", role: .destructive) { model.answer(true) }.buttonStyle(.bordered)
                    }
                }
            }.panel()
        } else {
            VStack(alignment: .leading, spacing: 12) {
                Text("COMMAND").font(.caption.bold()).tracking(1.5).foregroundColor(lime)
                TextField("Ask your Mac…", text: $model.command, axis: .vertical)
                    .focused($typing).lineLimit(2...6).font(.title3).accessibilityIdentifier("Command")
                HStack {
                    Button { model.dictate() } label: {
                        Image(systemName: model.listening ? "waveform.circle.fill" : "mic.fill").frame(width: 32, height: 32)
                    }.accessibilityLabel(model.listening ? "End dictation" : "Dictate").buttonStyle(.bordered)
                    Spacer()
                    Button { typing = false; model.submit() } label: { Label("Send", systemImage: "arrow.up.circle.fill") }
                        .buttonStyle(.borderedProminent).foregroundColor(.black).disabled(model.command.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || model.listening)
                }
                if model.listening { Text("Listening… Tap the waveform to finish.").font(.footnote) }
            }.panel().disabled(!model.online)
        }
        ViewThatFits(in: .horizontal) {
            HStack { remoteActions }.fixedSize(horizontal: true, vertical: false)
            VStack(alignment: .leading) { remoteActions }
        }.buttonStyle(.bordered).disabled(!model.online)
        statusPanel
    }

    @ViewBuilder private var remoteActions: some View {
        Button { screen = true } label: { Label("Screen", systemImage: "display") }
        Button { model.apps = []; model.ask("apps"); apps = true } label: { Label("Apps", systemImage: "square.grid.2x2") }
        Button("Stop", role: .destructive) { model.stopSpeech(); model.ask("stop") }
    }

    private var statusPanel: some View {
        VStack(alignment: .leading, spacing: 10) {
            if !model.sent.isEmpty { Text(model.sent).font(.subheadline).foregroundColor(.secondary) }
            Text(model.state["line"] as? String ?? "Waiting for your Mac…").font(.headline)
            if let reply = model.state["answer"] as? String { Text(reply).textSelection(.enabled) }
            if let note = model.state["note"] as? String { Text(note).foregroundColor(.orange) }
            if let locks = model.state["lock"] as? Message {
                if locks["display"] as? Bool == true || locks["input"] as? Bool == true {
                    Button("Unlock Mac") { changeLock(false) }
                } else { Button("Lock Mac") { lock = true } }
            }
        }.panel()
    }
}

// Raptra's ScreenFilm packets carry big-endian coordinates and JPEG rectangles.
// Keep the cursor out of the backing image so moving it leaves no trail.
private struct ScreenFilm {
    private(set) var number: UInt32 = 0
    private var canvas: UIImage?

    mutating func render(_ data: Data, number next: UInt32) -> UIImage? {
        func value(_ offset: Int, _ length: Int = 2) -> Int {
            data[offset..<(offset + length)].reduce(0) { ($0 << 8) | Int($1) }
        }
        let width = value(5), height = value(7), count = value(14)
        let bounds = CGRect(x: 0, y: 0, width: width, height: height)
        let whole = data[13] == 1
        guard (1...4096).contains(width), (1...4096).contains(height),
              width * height <= 8_388_608, count <= 24,
              whole ? count > 0 : (next == number + 1 && canvas?.size == bounds.size) else { return nil }
        var offset = 16
        var pieces = [(CGRect, UIImage)]()
        for _ in 0..<count {
            guard offset + 12 <= data.count else { return nil }
            let rect = CGRect(x: value(offset), y: value(offset + 2),
                              width: value(offset + 4), height: value(offset + 6))
            let size = value(offset + 8, 4)
            offset += 12
            guard !rect.isEmpty, bounds.contains(rect), offset + size <= data.count,
                  let image = UIImage(data: data.subdata(in: offset..<(offset + size))),
                  image.size.width <= rect.width, image.size.height <= rect.height else { return nil }
            pieces.append((rect, image))
            offset += size
        }
        guard offset == data.count else { return nil }
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1
        format.opaque = true
        let renderer = UIGraphicsImageRenderer(bounds: bounds, format: format)
        if !pieces.isEmpty {
            let base = whole ? nil : canvas
            canvas = renderer.image { context in
                UIColor.black.setFill()
                context.fill(bounds)
                base?.draw(in: bounds)
                for (rect, image) in pieces { image.draw(in: rect) }
            }
        }
        number = next
        let x = value(9), y = value(11)
        guard x < width, y < height, let canvas else { return canvas }
        return renderer.image { _ in
            canvas.draw(in: bounds)
            let cursor = UIBezierPath(ovalIn: CGRect(x: x - 8, y: y - 8, width: 16, height: 16))
            UIColor.white.setStroke()
            cursor.lineWidth = 4
            cursor.stroke()
            UIColor.black.setStroke()
            cursor.lineWidth = 2
            cursor.stroke()
        }
    }
}
