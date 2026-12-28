import AppKit
import Carbon.HIToolbox
import CoreGraphics

let hands = CGEventSource(stateID: .hidSystemState)

func post(_ e: CGEvent, _ pid: Int32, _ window: UInt32, _ tag: Int64) -> Int32 {
    guard AXIsProcessTrusted() else { return 0 } // macOS would drop it without a word
    e.setIntegerValueField(.eventSourceUserData, value: tag)
    if pid == 0 { e.post(tap: .cghidEventTap); return 1 }
    if window != 0, let below = CGEventField(rawValue: 91), let under = CGEventField(rawValue: 92) {
        // The window it is meant for, as if the pointer were above it.
        e.setIntegerValueField(below, value: Int64(window))
        e.setIntegerValueField(under, value: Int64(window))
    }
    e.postToPid(pid)
    return 1
}

/// 0 moves, 1 goes down, 2 goes up, 3 is dragged.
@_cdecl("raptra_mouse") public func raptraMouse(_ what: Int32, _ x: Double, _ y: Double, _ button: Int32, _ clicks: Int32, _ flags: UInt64, _ pid: Int32, _ window: UInt32, _ tag: Int64) -> Int32 {
    let types: [[CGEventType]] = [[.mouseMoved, .mouseMoved, .mouseMoved], [.leftMouseDown, .rightMouseDown, .otherMouseDown], [.leftMouseUp, .rightMouseUp, .otherMouseUp], [.leftMouseDragged, .rightMouseDragged, .otherMouseDragged]]
    let b = Int(min(2, max(0, button)))
    guard what >= 0, what < 4, let e = CGEvent(mouseEventSource: hands, mouseType: types[Int(what)][b], mouseCursorPosition: CGPoint(x: x, y: y), mouseButton: [.left, .right, .center][b]) else { return 0 }
    if what == 1 || what == 2 { e.setIntegerValueField(.mouseEventClickState, value: Int64(max(1, clicks))) }
    e.flags = CGEventFlags(rawValue: flags)
    return post(e, pid, window, tag)
}

/// In lines of 40 points: up and left are above zero.
@_cdecl("raptra_wheel") public func raptraWheel(_ x: Double, _ y: Double, _ dy: Int32, _ dx: Int32, _ pid: Int32, _ window: UInt32, _ tag: Int64) -> Int32 {
    // In parts, as a hand would do it: many apps take only so much at once.
    var (up, left) = (dy * 40, dx * 40), ok: Int32 = 1
    while ok == 1, up != 0 || left != 0 {
        let (v, h) = (max(-400, min(400, up)), max(-400, min(400, left)))
        guard let e = CGEvent(scrollWheelEvent2Source: hands, units: .pixel, wheelCount: 2, wheel1: v, wheel2: h, wheel3: 0) else { return 0 }
        e.location = CGPoint(x: x, y: y)
        ok = post(e, pid, window, tag)
        (up, left) = (up - v, left - h)
        if up != 0 || left != 0 { usleep(12_000) }
    }
    return ok
}

@_cdecl("raptra_key") public func raptraKey(_ code: UInt16, _ down: Int32, _ flags: UInt64, _ pid: Int32, _ tag: Int64) -> Int32 {
    guard let e = CGEvent(keyboardEventSource: hands, virtualKey: code, keyDown: down == 1) else { return 0 }
    e.flags = CGEventFlags(rawValue: flags)
    let ok = post(e, pid, 0, tag)
    usleep(4_000)
    return ok
}

@_cdecl("raptra_text") public func raptraText(_ s: UnsafePointer<UInt16>, _ n: Int32, _ pid: Int32, _ tag: Int64) -> Int32 {
    var ok: Int32 = 1
    // A letter that is on the keyboard goes out as its key, with Shift where a hand would hold it: some apps look at that.
    let found = n == 1 ? raptraLayout(s[0]) : -1, key = max(0, found)
    for down in [true, false] where ok == 1 {
        guard let e = CGEvent(keyboardEventSource: hands, virtualKey: UInt16(key & 0xFFFF), keyDown: down) else { return 0 }
        e.flags = key & 0x10000 != 0 ? .maskShift : []
        e.keyboardSetUnicodeString(stringLength: Int(n), unicodeString: s)
        ok = post(e, pid, 0, tag)
    }
    return ok
}

@_cdecl("raptra_flags") public func raptraFlags() -> UInt64 { CGEventSource.flagsState(.hidSystemState).rawValue }

// Which key writes which letter. macOS answers that on the main thread only, so it is kept.

enum Layout {
    static let gate = NSLock()
    static var keys: [UInt16: Int32]?
    static func read() -> [UInt16: Int32] {
        var out: [UInt16: Int32] = [:]
        // With an Indian or Chinese input method shortcuts go by the Latin layout behind it.
        guard let s = TISCopyCurrentASCIICapableKeyboardLayoutInputSource()?.takeRetainedValue(), let p = TISGetInputSourceProperty(s, kTISPropertyUnicodeKeyLayoutData) else { return out }
        let data = Unmanaged<CFData>.fromOpaque(p).takeUnretainedValue() as Data
        data.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
            guard let layout = raw.bindMemory(to: UCKeyboardLayout.self).baseAddress else { return }
            for (shift, mark) in [(UInt32(0), Int32(0)), (UInt32(2), Int32(0x10000))] {
                for code in UInt16(0)..<127 where !(0x41...0x5C).contains(code) {
                    var dead: UInt32 = 0, n = 0, chars = [UniChar](repeating: 0, count: 4)
                    guard UCKeyTranslate(layout, code, UInt16(kUCKeyActionDown), shift, UInt32(LMGetKbdType()), OptionBits(kUCKeyTranslateNoDeadKeysBit), &dead, 4, &n, &chars) == noErr, n == 1, chars[0] > 32, out[chars[0]] == nil else { continue }
                    out[chars[0]] = Int32(code) | mark
                }
            }
        }
        return out
    }
    static func forget() { gate.lock(); keys = nil; gate.unlock() }
}
@_cdecl("raptra_layout") public func raptraLayout(_ letter: UInt16) -> Int32 {
    Layout.gate.lock()
    var k = Layout.keys
    Layout.gate.unlock()
    if k == nil { k = onMain { Layout.read() }; Layout.gate.lock(); Layout.keys = k; Layout.gate.unlock() }
    return k?[letter] ?? -1
}

// The watcher

public typealias Seen = @convention(c) (Int32, Int64, UInt32, UInt64) -> Int32
enum Watcher { static var tap: CFMachPort?; static var seen: Seen? }

@_cdecl("raptra_hooks") public func raptraHooks(_ seen: @escaping Seen) -> Int32 {
    Watcher.seen = seen
    if Watcher.tap != nil { return 1 }
    guard AXIsProcessTrusted() else { return 0 }
    let kinds: [CGEventType] = [.keyDown, .keyUp, .flagsChanged, .leftMouseDown, .rightMouseDown, .otherMouseDown, .leftMouseUp, .rightMouseUp, .otherMouseUp, .mouseMoved, .leftMouseDragged, .rightMouseDragged, .otherMouseDragged, .scrollWheel]
    let mask = kinds.reduce(CGEventMask(0)) { $0 | (1 << CGEventMask($1.rawValue)) }
    let ready = DispatchSemaphore(value: 0)
    let t = Thread {
        Watcher.tap = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap, eventsOfInterest: mask, callback: { _, type, e, _ in
            // macOS takes a watcher out that once answered too late. It goes straight back in.
            if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput { if let t = Watcher.tap { CGEvent.tapEnable(tap: t, enable: true) }; return Unmanaged.passUnretained(e) }
            let kind: Int32, code: Int64
            switch type {
            case .keyDown: (kind, code) = (1, e.getIntegerValueField(.keyboardEventKeycode))
            case .keyUp: (kind, code) = (2, e.getIntegerValueField(.keyboardEventKeycode))
            case .flagsChanged: (kind, code) = (3, e.getIntegerValueField(.keyboardEventKeycode))
            case .leftMouseDown, .rightMouseDown, .otherMouseDown: (kind, code) = (4, e.getIntegerValueField(.mouseEventButtonNumber))
            case .leftMouseUp, .rightMouseUp, .otherMouseUp: (kind, code) = (5, e.getIntegerValueField(.mouseEventButtonNumber))
            case .scrollWheel: (kind, code) = (7, 0)
            default: (kind, code) = (6, 0)
            }
            let keep = Watcher.seen?(kind, e.getIntegerValueField(.eventSourceUserData), UInt32(truncatingIfNeeded: code), e.flags.rawValue) == 1
            return keep ? nil : Unmanaged.passUnretained(e)
        }, userInfo: nil)
        if let tap = Watcher.tap, let from = CFMachPortCreateRunLoopSource(nil, tap, 0) { CFRunLoopAddSource(CFRunLoopGetCurrent(), from, .commonModes); CGEvent.tapEnable(tap: tap, enable: true) }
        ready.signal()
        if Watcher.tap != nil { CFRunLoopRun() }
    }
    t.name = "raptra-hooks"
    t.qualityOfService = .userInteractive
    t.start()
    ready.wait()
    return Watcher.tap != nil ? 1 : 0
}
