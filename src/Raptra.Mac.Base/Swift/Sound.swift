import AVFoundation
import CoreAudio
import Speech

let rate = 24000.0

func inputs() -> [(id: AudioDeviceID, name: String)] {
    var at = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDevices, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain), size: UInt32 = 0
    guard AudioObjectGetPropertyDataSize(AudioObjectID(kAudioObjectSystemObject), &at, 0, nil, &size) == noErr else { return [] }
    var ids = [AudioDeviceID](repeating: 0, count: Int(size) / MemoryLayout<AudioDeviceID>.size)
    guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &at, 0, nil, &size, &ids) == noErr else { return [] }
    return ids.compactMap { id in
        var streams = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyStreams, mScope: kAudioDevicePropertyScopeInput, mElement: kAudioObjectPropertyElementMain), n: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(id, &streams, 0, nil, &n) == noErr, n > 0 else { return nil }
        var name = AudioObjectPropertyAddress(mSelector: kAudioObjectPropertyName, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain), s: Unmanaged<CFString>?, len = UInt32(MemoryLayout<CFString?>.size)
        guard AudioObjectGetPropertyData(id, &name, 0, nil, &len, &s) == noErr, let s else { return nil }
        return (id, s.takeRetainedValue() as String)
    }
}
@_cdecl("raptra_mics") public func raptraMics() -> UnsafeMutablePointer<CChar>? { json(inputs().map(\.name)) }

public typealias Heard = @convention(c) (UnsafePointer<Int16>, Int32) -> Void
enum Ear { static let gate = NSLock(); static var engine: AVAudioEngine? }

@_cdecl("raptra_mic") public func raptraMic(_ device: UnsafePointer<CChar>?, _ heard: @escaping Heard) -> Int32 {
    raptraMicStop()
    let e = AVAudioEngine(), wanted = text(device)
    if !wanted.isEmpty, var id = inputs().first(where: { $0.name == wanted })?.id, let unit = e.inputNode.audioUnit {
        AudioUnitSetProperty(unit, kAudioOutputUnitProperty_CurrentDevice, kAudioUnitScope_Global, 0, &id, UInt32(MemoryLayout<AudioDeviceID>.size))
    }
    let from = e.inputNode.outputFormat(forBus: 0)
    guard from.sampleRate > 0, from.channelCount > 0, let to = AVAudioFormat(commonFormat: .pcmFormatInt16, sampleRate: rate, channels: 1, interleaved: true), let change = AVAudioConverter(from: from, to: to) else { return 0 }
    e.inputNode.installTap(onBus: 0, bufferSize: 2048, format: from) { b, _ in
        guard let o = AVAudioPCMBuffer(pcmFormat: to, frameCapacity: AVAudioFrameCount(Double(b.frameLength) * rate / from.sampleRate) + 64) else { return }
        var given = false
        change.convert(to: o, error: nil) { _, status in
            if given { status.pointee = .noDataNow; return nil }
            (given, status.pointee) = (true, .haveData)
            return b
        }
        if o.frameLength > 0, let p = o.int16ChannelData?[0] { heard(p, Int32(o.frameLength)) }
    }
    do { try e.start() } catch { e.inputNode.removeTap(onBus: 0); return 0 }
    Ear.gate.lock(); Ear.engine = e; Ear.gate.unlock()
    return 1
}
@_cdecl("raptra_mic_stop") public func raptraMicStop() {
    Ear.gate.lock(); let e = Ear.engine; Ear.engine = nil; Ear.gate.unlock()
    e?.inputNode.removeTap(onBus: 0)
    e?.stop()
}

func buffer(_ pcm: UnsafePointer<UInt8>, _ bytes: Int32) -> AVAudioPCMBuffer? {
    let n = Int(bytes) / 2
    guard n > 0, let f = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: rate, channels: 1, interleaved: false), let b = AVAudioPCMBuffer(pcmFormat: f, frameCapacity: AVAudioFrameCount(n)), let to = b.floatChannelData?[0] else { return nil }
    b.frameLength = AVAudioFrameCount(n)
    for i in 0..<n { to[i] = Float(Int16(bitPattern: UInt16(pcm[i * 2]) | UInt16(pcm[i * 2 + 1]) << 8)) / 32768 }
    return b
}

enum Mouth { static let gate = NSLock(); static var engine: AVAudioEngine?; static var player: AVAudioPlayerNode? }
@_cdecl("raptra_play") public func raptraPlay(_ pcm: UnsafePointer<UInt8>, _ bytes: Int32) -> Int32 {
    guard let b = buffer(pcm, bytes) else { return 0 }
    Mouth.gate.lock()
    defer { Mouth.gate.unlock() }
    if Mouth.engine?.isRunning != true {
        let (e, p) = (AVAudioEngine(), AVAudioPlayerNode())
        e.attach(p)
        e.connect(p, to: e.mainMixerNode, format: b.format)
        do { try e.start() } catch { return 0 }
        (Mouth.engine, Mouth.player) = (e, p)
    }
    Mouth.player?.scheduleBuffer(b)
    if Mouth.player?.isPlaying != true { Mouth.player?.play() }
    return 1
}
@_cdecl("raptra_play_stop") public func raptraPlayStop() { Mouth.gate.lock(); Mouth.player?.stop(); Mouth.gate.unlock() }

// Speaking

public typealias Done = @convention(c) () -> Void
final class Voice: NSObject, AVSpeechSynthesizerDelegate {
    static let one = Voice()
    let synth = AVSpeechSynthesizer()
    var done: Done?
    override init() { super.init(); synth.delegate = self }
    func speechSynthesizer(_ s: AVSpeechSynthesizer, didFinish u: AVSpeechUtterance) { done?() }
    func speechSynthesizer(_ s: AVSpeechSynthesizer, didCancel u: AVSpeechUtterance) { done?() }
}
/// 0: this Mac has no voice for the language.
@_cdecl("raptra_say") public func raptraSay(_ s: UnsafePointer<CChar>?, _ voice: UnsafePointer<CChar>?, _ speed: Double, _ tongue: UnsafePointer<CChar>?, _ done: @escaping Done) -> Int32 {
    let (s, name, code) = (text(s), text(voice), text(tongue))
    let all = AVSpeechSynthesisVoice.speechVoices(), short = String(code.prefix(2))
    let fits = all.filter { $0.language.hasPrefix(short) }
    guard let v = fits.first(where: { $0.name == name }) ?? fits.sorted(by: { ($0.quality.rawValue, $0.language == code ? 1 : 0) > ($1.quality.rawValue, $1.language == code ? 1 : 0) }).first else { return 0 }
    onMain {
        let u = AVSpeechUtterance(string: s)
        u.voice = v
        u.rate = Float(0.3 + 0.4 * min(1, max(0, speed)))
        Voice.one.done = nil // the end of the last one is no news
        Voice.one.synth.stopSpeaking(at: .immediate)
        Voice.one.done = done
        Voice.one.synth.speak(u)
    }
    return 1
}
@_cdecl("raptra_say_stop") public func raptraSayStop() { DispatchQueue.main.async { Voice.one.synth.stopSpeaking(at: .immediate) } }
@_cdecl("raptra_voices") public func raptraVoices() -> UnsafeMutablePointer<CChar>? {
    json(["voices": Array(Set(AVSpeechSynthesisVoice.speechVoices().map(\.name))).sorted(), "languages": SFSpeechRecognizer.supportedLocales().map { $0.identifier.replacingOccurrences(of: "_", with: "-") }.sorted()])
}

// Writing down. Only on this Mac: a language that macOS would send to Apple for it counts as missing.

public typealias Wrote = @convention(c) (Int32, UnsafePointer<CChar>?, Double, UnsafePointer<CChar>?) -> Void
enum Scribe { static let gate = NSLock(); static var tasks: [Int32: (SFSpeechRecognizer, SFSpeechRecognitionTask)] = [:] }

@_cdecl("raptra_listen") public func raptraListen(_ pcm: UnsafePointer<UInt8>, _ bytes: Int32, _ tongue: UnsafePointer<CChar>?, _ number: Int32, _ wrote: @escaping Wrote) {
    func over(_ s: String, _ sure: Double, _ wrong: String? = nil) {
        Scribe.gate.lock(); Scribe.tasks[number] = nil; Scribe.gate.unlock()
        s.withCString { p in if let wrong { wrong.withCString { wrote(number, p, sure, $0) } } else { wrote(number, p, sure, nil) } }
    }
    guard let r = SFSpeechRecognizer(locale: Locale(identifier: text(tongue))), r.supportsOnDeviceRecognition else { over("", 0, "no_language"); return }
    guard let b = buffer(pcm, bytes) else { over("", 0); return }
    let ask = SFSpeechAudioBufferRecognitionRequest()
    ask.requiresOnDeviceRecognition = true
    ask.shouldReportPartialResults = false
    ask.append(b)
    ask.endAudio()
    r.queue = OperationQueue()
    var told = false
    let t = r.recognitionTask(with: ask) { got, error in
        guard !told else { return }
        if let got, got.isFinal {
            told = true
            let parts = got.bestTranscription.segments
            over(got.bestTranscription.formattedString, parts.isEmpty ? 0 : Double(parts.map(\.confidence).reduce(0, +)) / Double(parts.count))
        } else if let error = error as NSError? {
            told = true
            // 203 and 1110: nobody said anything.
            if error.code == 203 || error.code == 1110 { over("", 0) } else { over("", 0, "macOS could not write that down: \(error.localizedDescription)") }
        }
    }
    Scribe.gate.lock(); if !told { Scribe.tasks[number] = (r, t) }; Scribe.gate.unlock()
}
