// libraptra.dylib: what Raptra needs from macOS, as plain C functions. The other side is Native/Lib.cs.
// Texts go over as JSON. Whoever gets a pointer gives it back to raptra_free.

import AppKit
import ApplicationServices
import Foundation

typealias Chars = UnsafeMutablePointer<CChar>

@_cdecl("raptra_free") public func raptraFree(_ p: UnsafeMutableRawPointer?) { free(p) }

func give(_ s: String?) -> Chars? { s.flatMap { strdup($0) } }
func give(_ d: Data, _ n: UnsafeMutablePointer<Int32>) -> UnsafeMutableRawPointer? {
    guard d.count > 0, let p = malloc(d.count) else { return nil }
    d.copyBytes(to: p.assumingMemoryBound(to: UInt8.self), count: d.count)
    n.pointee = Int32(d.count)
    return p
}
func json(_ o: Any) -> Chars? {
    guard JSONSerialization.isValidJSONObject(o), let d = try? JSONSerialization.data(withJSONObject: o) else { return nil }
    return give(String(data: d, encoding: .utf8))
}
func text(_ p: UnsafePointer<CChar>?) -> String { p.map { String(cString: $0) } ?? "" }
/// JSON knows no infinity, and a window that is just closing sometimes has one.
func fine(_ v: CGFloat) -> Double { v.isFinite ? Double(v) : 0 }
func list(_ r: CGRect) -> [Double] { [fine(r.origin.x), fine(r.origin.y), fine(r.size.width), fine(r.size.height)] }

/// Some things may only be asked on the main thread.
func onMain<T>(_ f: () -> T) -> T { Thread.isMainThread ? f() : DispatchQueue.main.sync(execute: f) }

/// For the tests, which have no windows of their own: keeps the main thread at work, as an app does.
@_cdecl("raptra_run") public func raptraRun() {
    NSApplication.shared.setActivationPolicy(.accessory)
    NSApplication.shared.run()
}

// Displays, windows and apps. Places are in points, from the top left corner of the main display.

/// From AppKit's way of counting, which begins at the bottom.
func flipped(_ r: CGRect) -> CGRect {
    let height = CGDisplayBounds(CGMainDisplayID()).height
    return CGRect(x: r.origin.x, y: height - r.origin.y - r.size.height, width: r.size.width, height: r.size.height)
}

@_cdecl("raptra_displays") public func raptraDisplays() -> UnsafeMutablePointer<CChar>? {
    var n: UInt32 = 0
    CGGetActiveDisplayList(0, nil, &n)
    var ids = [CGDirectDisplayID](repeating: 0, count: Int(n))
    CGGetActiveDisplayList(n, &ids, &n)
    var out: [[String: Any]] = []
    for id in ids.prefix(Int(n)) {
        let screen = NSScreen.screens.first { ($0.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value == id }
        let bounds = CGDisplayBounds(id)
        out.append(["id": Int(id), "bounds": list(bounds), "work": list(screen.map { flipped($0.visibleFrame) } ?? bounds), "scale": fine(screen?.backingScaleFactor ?? 1),
                    "name": screen?.localizedName ?? "Display", "primary": id == CGMainDisplayID()])
    }
    return json(out)
}

@_cdecl("raptra_windows") public func raptraWindows() -> UnsafeMutablePointer<CChar>? {
    func read(_ how: CGWindowListOption) -> [[String: Any]] { CGWindowListCopyWindowInfo(how, kCGNullWindowID) as? [[String: Any]] ?? [] }
    var out: [[String: Any]] = [], seen = Set<Int>()
    func add(_ w: [String: Any], _ shown: Bool) {
        guard let id = w[kCGWindowNumber as String] as? Int, let pid = w[kCGWindowOwnerPID as String] as? Int, let b = w[kCGWindowBounds as String] as? NSDictionary,
              let r = CGRect(dictionaryRepresentation: b), !seen.contains(id) else { return }
        seen.insert(id)
        out.append(["id": id, "pid": pid, "layer": w[kCGWindowLayer as String] as? Int ?? 0, "owner": w[kCGWindowOwnerName as String] as? String ?? "", "title": w[kCGWindowName as String] as? String ?? "",
                    "rect": list(r), "alpha": w[kCGWindowAlpha as String] as? Double ?? 1, "shared": (w[kCGWindowSharingState as String] as? Int ?? 1) != 0, "shown": shown])
    }
    for w in read(.optionOnScreenOnly) { add(w, true) }
    // The ones that are minimised or on another desktop. Apps also keep many small ones that nobody ever sees.
    for w in read([.optionAll, .excludeDesktopElements]) where (w[kCGWindowLayer as String] as? Int ?? 1) == 0 {
        guard let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b), r.width > 80, r.height > 60, (w[kCGWindowAlpha as String] as? Double ?? 1) > 0 else { continue }
        add(w, false)
    }
    return json(out)
}

@_cdecl("raptra_front") public func raptraFront() -> Int32 { NSWorkspace.shared.frontmostApplication?.processIdentifier ?? 0 }

/// One window, also when it is minimised: then only the list of all windows has it.
func about(_ window: UInt32) -> [String: Any]? {
    guard window != 0 else { return nil }
    if let w = (CGWindowListCopyWindowInfo(.optionIncludingWindow, window) as? [[String: Any]])?.first { return w }
    return (CGWindowListCopyWindowInfo(.optionAll, kCGNullWindowID) as? [[String: Any]])?.first { ($0[kCGWindowNumber as String] as? Int) == Int(window) }
}

@_cdecl("raptra_window_pid") public func raptraWindowPid(_ window: UInt32) -> Int32 {
    guard let w = about(window) else { return 0 }
    return Int32(w[kCGWindowOwnerPID as String] as? Int ?? 0)
}

@_cdecl("raptra_process") public func raptraProcess(_ pid: Int32) -> UnsafeMutablePointer<CChar>? {
    guard let a = NSRunningApplication(processIdentifier: pid) else { return nil }
    let inside = a.bundleURL?.appendingPathComponent("Contents/Frameworks").path ?? ""
    let kits = (try? FileManager.default.contentsOfDirectory(atPath: inside)) ?? []
    let web = a.bundleIdentifier?.hasPrefix("org.mozilla") == true || kits.contains { $0 == "Electron Framework.framework" || $0 == "Chromium Framework.framework" || $0.hasPrefix("Google Chrome") || $0.hasPrefix("Microsoft Edge") || $0.hasPrefix("Brave Browser") || $0.hasPrefix("Vivaldi") || $0.hasPrefix("Opera") }
    return json(["name": a.localizedName ?? "", "exe": a.executableURL?.lastPathComponent ?? "", "path": a.bundleURL?.path ?? a.executableURL?.path ?? "", "bundle": a.bundleIdentifier ?? "", "web": web] as [String: Any])
}

/// When a program started, in millionths of a second. 0: there is none with that number.
@_cdecl("raptra_started") public func raptraStarted(_ pid: Int32) -> Int64 {
    var info = kinfo_proc(), size = MemoryLayout<kinfo_proc>.stride
    var mib: [Int32] = [CTL_KERN, KERN_PROC, KERN_PROC_PID, pid]
    guard sysctl(&mib, 4, &info, &size, nil, 0) == 0, size > 0, info.kp_proc.p_pid == pid, info.kp_proc.p_stat != SZOMB else { return 0 }
    let t = info.kp_proc.p_un.__p_starttime
    return Int64(t.tv_sec) * 1_000_000 + Int64(t.tv_usec)
}

@_cdecl("raptra_cursor") public func raptraCursor(_ x: UnsafeMutablePointer<Double>, _ y: UnsafeMutablePointer<Double>) {
    let p = CGEvent(source: nil)?.location ?? .zero
    (x.pointee, y.pointee) = (Double(p.x), Double(p.y))
}
