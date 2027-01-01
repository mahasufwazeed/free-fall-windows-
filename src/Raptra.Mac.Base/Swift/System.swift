import AppKit
import AVFoundation
import Carbon.HIToolbox
import CoreAudio
import IOKit.pwr_mgt
import Security
import ServiceManagement
import Speech

/// 0 accessibility, 1 the screen, 2 the microphone, 3 writing down speech. 1 allowed, 0 not, -1 not asked yet.
@_cdecl("raptra_allowed") public func raptraAllowed(_ what: Int32, _ ask: Int32) -> Int32 {
    switch what {
    case 0: return AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: ask == 1] as CFDictionary) ? 1 : 0
    case 1: return CGPreflightScreenCaptureAccess() || (ask == 1 && CGRequestScreenCaptureAccess()) ? 1 : 0
    case 2:
        let now = AVCaptureDevice.authorizationStatus(for: .audio)
        if now == .notDetermined { if ask == 1 { AVCaptureDevice.requestAccess(for: .audio) { _ in } }; return -1 }
        return now == .authorized ? 1 : 0
    default:
        // macOS ends an app that asks without having said why in its Info.plist.
        guard Bundle.main.object(forInfoDictionaryKey: "NSSpeechRecognitionUsageDescription") != nil else { return 0 }
        if SFSpeechRecognizer.authorizationStatus() == .notDetermined, ask == 1 {
            let ready = DispatchSemaphore(value: 0)
            SFSpeechRecognizer.requestAuthorization { _ in ready.signal() }
            if !Thread.isMainThread { _ = ready.wait(timeout: .now() + 60) }
        }
        let now = SFSpeechRecognizer.authorizationStatus()
        return now == .authorized ? 1 : now == .notDetermined ? -1 : 0
    }
}

// The Keychain

func item(_ vault: UnsafePointer<CChar>?, _ name: UnsafePointer<CChar>?) -> [String: Any] {
    [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: text(vault), kSecAttrAccount as String: text(name)]
}
@_cdecl("raptra_key_save") public func raptraKeySave(_ vault: UnsafePointer<CChar>?, _ name: UnsafePointer<CChar>?, _ value: UnsafePointer<CChar>?) -> Int32 {
    let q = item(vault, name), data = Data(text(value).utf8)
    if SecItemUpdate(q as CFDictionary, [kSecValueData as String: data] as CFDictionary) == errSecSuccess { return 1 }
    return SecItemAdd(q.merging([kSecValueData as String: data, kSecAttrLabel as String: "\(text(vault)): \(text(name))"]) { a, _ in a } as CFDictionary, nil) == errSecSuccess ? 1 : 0
}
@_cdecl("raptra_key_read") public func raptraKeyRead(_ vault: UnsafePointer<CChar>?, _ name: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    var out: CFTypeRef?
    guard SecItemCopyMatching(item(vault, name).merging([kSecReturnData as String: true, kSecMatchLimit as String: kSecMatchLimitOne]) { a, _ in a } as CFDictionary, &out) == errSecSuccess, let d = out as? Data else { return nil }
    return give(String(data: d, encoding: .utf8))
}
@_cdecl("raptra_key_delete") public func raptraKeyDelete(_ vault: UnsafePointer<CChar>?, _ name: UnsafePointer<CChar>?) -> Int32 { SecItemDelete(item(vault, name) as CFDictionary) == errSecSuccess ? 1 : 0 }
@_cdecl("raptra_key_names") public func raptraKeyNames(_ vault: UnsafePointer<CChar>?) -> UnsafeMutablePointer<CChar>? {
    var out: CFTypeRef?
    let q: [String: Any] = [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: text(vault), kSecReturnAttributes as String: true, kSecMatchLimit as String: kSecMatchLimitAll]
    guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let all = out as? [[String: Any]] else { return json([String]()) }
    return json(all.compactMap { $0[kSecAttrAccount as String] as? String })
}

// Apps

@_cdecl("raptra_apps") public func raptraApps() -> UnsafeMutablePointer<CChar>? {
    let files = FileManager.default, home = files.homeDirectoryForCurrentUser.path
    var out: [[String: String]] = [], seen = Set<String>()
    func add(_ p: String) {
        guard seen.insert(p).inserted, files.fileExists(atPath: p + "/Contents/Info.plist") else { return }
        var name = files.displayName(atPath: p)
        if name.hasSuffix(".app") { name.removeLast(4) }
        out.append(["name": name, "path": p])
    }
    func look(_ dir: String, _ deep: Int) {
        for f in (try? files.contentsOfDirectory(atPath: dir)) ?? [] where !f.hasPrefix(".") {
            let p = dir + "/" + f
            if f.hasSuffix(".app") { add(p) } else if deep > 0 { var folder: ObjCBool = false; if files.fileExists(atPath: p, isDirectory: &folder), folder.boolValue { look(p, deep - 1) } }
        }
    }
    look("/Applications", 2)
    look(home + "/Applications", 2)
    look("/System/Applications", 1)
    for p in ["/System/Library/CoreServices/Finder.app", "/System/Cryptexes/App/System/Applications/Safari.app"] where !out.contains(where: { $0["path"]?.hasSuffix((p as NSString).lastPathComponent) == true }) { add(p) }
    return json(out)
}

@_cdecl("raptra_open") public func raptraOpen(_ what: UnsafePointer<CChar>?) -> Int32 {
    let s = text(what)
    if s.hasPrefix("/") {
        guard FileManager.default.fileExists(atPath: s) else { return 0 }
        let url = URL(fileURLWithPath: s)
        if !s.hasSuffix(".app") { return NSWorkspace.shared.open(url) ? 1 : 0 }
        let how = NSWorkspace.OpenConfiguration()
        how.activates = true
        let ready = DispatchSemaphore(value: 0)
        var ok = false
        NSWorkspace.shared.openApplication(at: url, configuration: how) { app, error in ok = app != nil && error == nil; ready.signal() }
        // A large app takes a while. That it was asked is enough then.
        return ready.wait(timeout: .now() + 6) == .timedOut || ok ? 1 : 0
    }
    guard let url = URL(string: s), url.scheme != nil else { return 0 }
    return NSWorkspace.shared.open(url) ? 1 : 0
}
@_cdecl("raptra_handles") public func raptraHandles(_ scheme: UnsafePointer<CChar>?) -> Int32 { URL(string: text(scheme) + "://x").flatMap { NSWorkspace.shared.urlForApplication(toOpen: $0) } != nil ? 1 : 0 }

// Sound, light, power

/// A key such as Play on the keyboard: 16 play and pause, 17 next, 18 previous.
@_cdecl("raptra_media") public func raptraMedia(_ key: Int32) {
    for down in [true, false] {
        let e = NSEvent.otherEvent(with: .systemDefined, location: .zero, modifierFlags: NSEvent.ModifierFlags(rawValue: down ? 0xA00 : 0xB00), timestamp: 0, windowNumber: 0, context: nil, subtype: 8, data1: Int(key) << 16 | (down ? 0xA : 0xB) << 8, data2: -1)
        e?.cgEvent?.post(tap: .cghidEventTap)
    }
}

func output() -> AudioDeviceID? {
    var at = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultOutputDevice, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain), id = AudioDeviceID(0), size = UInt32(MemoryLayout<AudioDeviceID>.size)
    return AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &at, 0, nil, &size, &id) == noErr && id != 0 ? id : nil
}
/// In percent. Below 0 it is only read. -1: this output has no volume.
@_cdecl("raptra_volume") public func raptraVolume(_ set: Int32) -> Int32 {
    guard let id = output() else { return -1 }
    var at = AudioObjectPropertyAddress(mSelector: kAudioHardwareServiceDeviceProperty_VirtualMainVolume, mScope: kAudioDevicePropertyScopeOutput, mElement: kAudioObjectPropertyElementMain), v = Float32(0), size = UInt32(MemoryLayout<Float32>.size)
    guard AudioObjectHasProperty(id, &at) else { return -1 }
    if set >= 0 { v = Float32(min(100, set)) / 100; guard AudioObjectSetPropertyData(id, &at, 0, nil, size, &v) == noErr else { return -1 } }
    guard AudioObjectGetPropertyData(id, &at, 0, nil, &size, &v) == noErr else { return -1 }
    return Int32((v * 100).rounded())
}
@_cdecl("raptra_mute") public func raptraMute(_ set: Int32) -> Int32 {
    guard let id = output() else { return -1 }
    var at = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyMute, mScope: kAudioDevicePropertyScopeOutput, mElement: kAudioObjectPropertyElementMain), v = UInt32(0), size = UInt32(MemoryLayout<UInt32>.size)
    guard AudioObjectHasProperty(id, &at) else { return -1 }
    if set >= 0 { v = UInt32(set); guard AudioObjectSetPropertyData(id, &at, 0, nil, size, &v) == noErr else { return -1 } }
    guard AudioObjectGetPropertyData(id, &at, 0, nil, &size, &v) == noErr else { return -1 }
    return Int32(v)
}

/// Not part of what Apple describes, so Raptra has to live without it on a Mac that lacks it.
func secret<T>(_ library: String, _ name: String, _ type: T.Type) -> T? {
    guard let l = dlopen(library, RTLD_LAZY), let f = dlsym(l, name) else { return nil }
    return unsafeBitCast(f, to: type)
}
@_cdecl("raptra_brightness") public func raptraBrightness(_ set: Int32) -> Int32 {
    let kit = "/System/Library/PrivateFrameworks/DisplayServices.framework/DisplayServices", display = CGMainDisplayID()
    guard let read = secret(kit, "DisplayServicesGetBrightness", (@convention(c) (CGDirectDisplayID, UnsafeMutablePointer<Float>) -> Int32).self),
          let write = secret(kit, "DisplayServicesSetBrightness", (@convention(c) (CGDirectDisplayID, Float) -> Int32).self) else { return -1 }
    if set >= 0, write(display, Float(set) / 100) != 0 { return -1 }
    var v = Float(0)
    return read(display, &v) == 0 ? Int32((v * 100).rounded()) : -1
}
@_cdecl("raptra_lock") public func raptraLock() -> Int32 {
    guard let lock = secret("/System/Library/PrivateFrameworks/login.framework/login", "SACLockScreenImmediate", (@convention(c) () -> Int32).self) else { return 0 }
    return lock() == 0 ? 1 : 0
}

enum Vigil { static var held: [IOPMAssertionID] = [] }
@_cdecl("raptra_awake") public func raptraAwake(_ display: Int32, _ system: Int32) {
    for id in Vigil.held { IOPMAssertionRelease(id) }
    Vigil.held = []
    for (on, kind) in [(display, kIOPMAssertionTypePreventUserIdleDisplaySleep), (system, kIOPMAssertionTypePreventUserIdleSystemSleep)] where on == 1 {
        var id = IOPMAssertionID(0)
        if IOPMAssertionCreateWithName(kind as CFString, IOPMAssertionLevel(kIOPMAssertionLevelOn), "Raptra is connected with a phone" as CFString, &id) == kIOReturnSuccess { Vigil.held.append(id) }
    }
}

/// Start with the Mac: 1 yes, 0 no, -1 only look.
@_cdecl("raptra_login") public func raptraLogin(_ set: Int32) -> Int32 {
    if set == 1 { try? SMAppService.mainApp.register() } else if set == 0 { try? SMAppService.mainApp.unregister() }
    return SMAppService.mainApp.status == .enabled ? 1 : 0
}

public typealias Moment = @convention(c) (Int32) -> Void
@_cdecl("raptra_watch") public func raptraWatch(_ seen: @escaping Moment) {
    let far = DistributedNotificationCenter.default(), near = NSWorkspace.shared.notificationCenter
    _ = far.addObserver(forName: NSNotification.Name("com.apple.screenIsLocked"), object: nil, queue: .main) { _ in seen(1) }
    _ = far.addObserver(forName: NSNotification.Name("com.apple.screenIsUnlocked"), object: nil, queue: .main) { _ in seen(2) }
    _ = near.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { _ in seen(3) }
    _ = near.addObserver(forName: NSWorkspace.willSleepNotification, object: nil, queue: .main) { _ in seen(5) }
    _ = far.addObserver(forName: NSNotification.Name(kTISNotifySelectedKeyboardInputSourceChanged as String), object: nil, queue: .main) { _ in Layout.forget(); seen(4) }
}

/// One of Raptra's own windows: 0 normal, 1 above others, 2 above everything and clicks go through it, 3 covers the display.
@_cdecl("raptra_own") public func raptraOwn(_ window: UnsafeMutableRawPointer?, _ kind: Int32) -> UInt32 {
    guard let window else { return 0 }
    return onMain {
        let w = Unmanaged<NSWindow>.fromOpaque(window).takeUnretainedValue()
        switch kind {
        case 1:
            w.level = .floating
            w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        case 2:
            w.level = .screenSaver
            w.ignoresMouseEvents = true
            w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        case 3:
            w.level = NSWindow.Level(rawValue: Int(CGShieldingWindowLevel()))
            w.ignoresMouseEvents = true
            w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
            if let s = w.screen { w.setFrame(s.frame, display: true) }
        default: break
        }
        return UInt32(max(0, w.windowNumber))
    }
}

@_cdecl("raptra_event_tag") public func raptraEventTag() -> Int64 {
    onMain { NSApp?.currentEvent?.cgEvent?.getIntegerValueField(.eventSourceUserData) ?? 0 }
}

@_cdecl("raptra_dock") public func raptraDock(_ shown: Int32) {
    onMain { _ = NSApp?.setActivationPolicy(shown == 1 ? .regular : .accessory) }
}
