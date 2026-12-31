import AppKit
import ApplicationServices
import Carbon.HIToolbox

@_silgen_name("_AXUIElementGetWindow") func axWindowNumber(_ e: AXUIElement, _ id: UnsafeMutablePointer<CGWindowID>) -> AXError

/// What the other side holds on to. A number stands for an element: the batch it came in, and its place there.
enum Shelf {
    static let gate = NSLock()
    static var next: Int64 = 1
    static var batches: [Int64: [AXUIElement]] = [:]
    static func put(_ all: [AXUIElement]) -> Int64 { gate.lock(); defer { gate.unlock() }; next += 1; batches[next] = all; return next }
    static func get(_ n: Int64) -> AXUIElement? { gate.lock(); defer { gate.unlock() }; let b = batches[n >> 16]; let i = Int(n & 0xFFFF); return b.flatMap { i < $0.count ? $0[i] : nil } }
}
@_cdecl("raptra_ax_free") public func raptraAxFree(_ batch: Int64) { Shelf.gate.lock(); let gone = Shelf.batches.removeValue(forKey: batch); Shelf.gate.unlock(); _ = gone }

/// An app that hangs must not hold Raptra up.
let patience: Void = { AXUIElementSetMessagingTimeout(AXUIElementCreateSystemWide(), 1.0) }()

func value(_ e: AXUIElement, _ name: String) -> CFTypeRef? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, name as CFString, &v) == .success ? v : nil }
func element(_ v: CFTypeRef?) -> AXUIElement? { v.flatMap { CFGetTypeID($0) == AXUIElementGetTypeID() ? ($0 as! AXUIElement) : nil } }
func elements(_ v: CFTypeRef?) -> [AXUIElement] { (v as? [AXUIElement]) ?? [] }

func appElement(_ pid: Int32) -> AXUIElement { _ = patience; return AXUIElementCreateApplication(pid) }

func windowElement(_ pid: Int32, _ window: UInt32) -> AXUIElement? {
    let app = appElement(pid)
    for w in elements(value(app, kAXWindowsAttribute)) { var id: CGWindowID = 0; if axWindowNumber(w, &id) == .success, id == window { return w } }
    // An open menu or a panel is not in that list. What lies in its middle belongs to it.
    guard let info = about(window), let b = info[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b) else { return nil }
    var hit: AXUIElement?
    guard AXUIElementCopyElementAtPosition(app, Float(r.midX), Float(r.midY), &hit) == .success, var e = hit else { return nil }
    for _ in 0..<30 {
        let role = value(e, kAXRoleAttribute) as? String ?? ""
        if role == "AXMenu" || role == "AXWindow" || role == "AXSheet" || role == "AXPopover" { return e }
        guard let up = element(value(e, kAXParentAttribute)), value(up, kAXRoleAttribute) as? String != "AXApplication" else { return e }
        e = up
    }
    return e
}

let asked = [kAXRoleAttribute, kAXSubroleAttribute, kAXTitleAttribute, kAXDescriptionAttribute, kAXHelpAttribute, kAXIdentifierAttribute, kAXValueAttribute, kAXEnabledAttribute, kAXFocusedAttribute,
             kAXPositionAttribute, kAXSizeAttribute, kAXSelectedAttribute, kAXPlaceholderValueAttribute, kAXModalAttribute, kAXExpandedAttribute, kAXDisclosingAttribute, kAXTitleUIElementAttribute, kAXChildrenAttribute] as [String]

/// One element, with the elements in it.
final class Leaf {
    var o: [String: Any], kids: [Leaf] = []
    /// Where it is on the screen, and which one of its siblings it is: they are not always read in their order.
    let at: CGRect
    var n = 0
    init(_ o: [String: Any], _ at: CGRect) { self.o = o; self.at = at }
    var made: [String: Any] { var m = o; if !kids.isEmpty { m["c"] = kids.sorted { $0.n < $1.n }.map { $0.made } }; return m }
}

final class Reader {
    var all: [AXUIElement] = []
    /// What lies outside the window, further down in a long list. It is read last: a list of a thousand chats must not use
    /// up the time before the field for the message is reached.
    var later: [(Leaf, ArraySlice<AXUIElement>, Int)] = [], shown = CGRect.null
    /// From so many on it is a long list, and after so many in a row that cannot be seen the rest cannot be seen either.
    let long = 60, unseen = 12
    let end: Date, whole: Bool, most = 3000
    let batch: Int64
    let pid: Int32
    init(_ pid: Int32, whole: Bool, seconds: Double) { self.pid = pid; self.whole = whole; end = Date().addingTimeInterval(seconds); batch = Shelf.put([]) }
    func done() { Shelf.gate.lock(); Shelf.batches[batch] = all; Shelf.gate.unlock() }

    func read(_ e: AXUIElement) -> [String: Any]? {
        guard let top = leaf(e, 0) else { return nil }
        var i = 0
        while i < later.count, all.count < most, Date() < end { let (l, kids, depth) = later[i]; fill(l, kids, depth, all: true); i += 1 }
        return top.made
    }

    func fill(_ into: Leaf, _ kids: ArraySlice<AXUIElement>, _ depth: Int, all every: Bool = false) {
        // Asking each of a thousand chats where it is takes seconds on an older Mac. So: straight to the ones that can be seen.
        let parted = !every && kids.count > long && !shown.isEmpty, from = parted ? start(kids) : kids.startIndex
        var i = from, out = 0
        while i < kids.endIndex, all.count < most, Date() < end, !parted || out < unseen {
            if let k = leaf(kids[i], depth + 1), k.o["r"] as? String != "AXColumn", k.o["r"] as? String != "AXScrollBar" {
                k.n = i
                into.kids.append(k)
                out = k.at.isEmpty || k.at.intersects(shown) ? 0 : out + 1
            }
            i += 1
        }
        if parted { later.append((into, kids[i...], depth)); later.append((into, kids[..<from], depth)) }
    }

    /// The first one of a list that can be seen. They lie one after the other, down or up, so halving finds it.
    func start(_ kids: ArraySlice<AXUIElement>) -> Int {
        func place(_ i: Int) -> CGRect {
            var at = CGPoint.zero, size = CGSize.zero
            if let p = value(kids[i], kAXPositionAttribute), CFGetTypeID(p) == AXValueGetTypeID() { AXValueGetValue(p as! AXValue, .cgPoint, &at) }
            if let s = value(kids[i], kAXSizeAttribute), CFGetTypeID(s) == AXValueGetTypeID() { AXValueGetValue(s as! AXValue, .cgSize, &size) }
            return CGRect(origin: at, size: size)
        }
        var low = kids.startIndex, high = kids.endIndex
        let first = place(low), last = place(high - 1), up = first.minY > last.minY
        while low < high {
            let mid = low + (high - low) / 2, p = place(mid)
            // Not there yet: above the window, or below it when the list runs upwards.
            if !p.isEmpty, up ? p.minY >= shown.maxY : p.maxY <= shown.minY || p.maxX <= shown.minX { low = mid + 1 } else { high = mid }
        }
        // Nothing in sight: a list that is sorted in another way. Then from its beginning.
        return low == kids.endIndex ? kids.startIndex : low
    }

    func leaf(_ e: AXUIElement, _ depth: Int) -> Leaf? {
        var raw: CFArray?
        guard AXUIElementCopyMultipleAttributeValues(e, asked as CFArray, AXCopyMultipleAttributeOptions(), &raw) == .success, let v = raw as? [AnyObject], v.count == asked.count else { return nil }
        func str(_ i: Int) -> String? { (v[i] as? String).flatMap { $0.isEmpty ? nil : String($0.prefix(600)) } }
        // The number of an element: its batch, and its place in it.
        var o: [String: Any] = ["n": batch << 16 | Int64(all.count), "p": Int(pid)]
        all.append(e)
        let role = str(0) ?? "", sub = str(1) ?? ""
        o["r"] = role
        if !sub.isEmpty { o["s"] = sub }
        var at = CGPoint.zero, size = CGSize.zero
        if CFGetTypeID(v[9]) == AXValueGetTypeID() { AXValueGetValue(v[9] as! AXValue, .cgPoint, &at) }
        if CFGetTypeID(v[10]) == AXValueGetTypeID() { AXValueGetValue(v[10] as! AXValue, .cgSize, &size) }
        let place = CGRect(origin: at, size: size)
        if depth == 0 { shown = place }
        o["b"] = list(place)
        if let on = v[7] as? Bool, !on { o["e"] = false }
        if let on = v[8] as? Bool, on { o["f"] = true }
        // Of a password field nothing goes over but its place.
        if sub == "AXSecureTextField" { return Leaf(o, place) }
        if let s = str(2) { o["t"] = s } else if let label = element(v[16]), let s = (value(label, kAXValueAttribute) as? String) ?? (value(label, kAXTitleAttribute) as? String), !s.isEmpty { o["t"] = String(s.prefix(200)) }
        if let s = str(3) { o["d"] = s }
        if let s = str(4) { o["h"] = s }
        if let s = str(5) { o["i"] = s }
        if let s = str(6) { o["v"] = s } else if let n = v[6] as? NSNumber, n.doubleValue.isFinite { o["v"] = n }
        if let on = v[11] as? Bool { o["sel"] = on; o["ss"] = true }
        if let s = str(12) { o["ph"] = s }
        if let on = v[13] as? Bool, on { o["m"] = true }
        if let on = v[14] as? Bool { o["x"] = on } else if role == "AXRow", sub == "AXOutlineRow", let on = v[15] as? Bool { o["x"] = on }
        // To ask what an element can do takes another call, so words and plain boxes in a long list are left out.
        if !whole || !["AXStaticText", "AXGroup", "AXScrollArea", "AXSplitGroup", "AXColumn", "AXScrollBar", "AXUnknown", "AXWindow", "AXCell"].contains(role) {
            var names: CFArray?
            if AXUIElementCopyActionNames(e, &names) == .success { if let a = names as? [String], !a.isEmpty { o["a"] = a } }
            // An app whose elements cannot say it. A button is there to be pressed, and the press itself tells when it is not.
            else if ["AXButton", "AXMenuButton", "AXPopUpButton", "AXLink", "AXMenuItem", "AXCheckBox", "AXRadioButton"].contains(role) { o["a"] = ["AXPress"] }
        }
        let l = Leaf(o, place)
        if whole, depth < 60 {
            let kids = elements(v[17])
            // Without a size it says nothing about where it is: then it is read at once.
            if !kids.isEmpty, size.width > 0, size.height > 0, shown.width > 0, shown.height > 0, !place.intersects(shown) { later.append((l, kids[...], depth)) } else { fill(l, kids[...], depth) }
        }
        return l
    }
}

func answer(_ e: AXUIElement?, _ whole: Bool, _ seconds: Double, _ batch: UnsafeMutablePointer<Int64>) -> UnsafeMutablePointer<CChar>? {
    batch.pointee = 0
    guard let e else { return nil }
    var pid: pid_t = 0
    AXUIElementGetPid(e, &pid)
    let r = Reader(pid, whole: whole, seconds: seconds)
    let o = r.read(e)
    r.done()
    guard let o, let s = json(o) else { raptraAxFree(r.batch); return nil }
    batch.pointee = r.batch
    return s
}

@_cdecl("raptra_ax_window") public func raptraAxWindow(_ pid: Int32, _ window: UInt32, _ batch: UnsafeMutablePointer<Int64>) -> UnsafeMutablePointer<CChar>? { answer(windowElement(pid, window), true, 1.6, batch) }
@_cdecl("raptra_ax_focused") public func raptraAxFocused(_ pid: Int32, _ batch: UnsafeMutablePointer<Int64>) -> UnsafeMutablePointer<CChar>? { answer(element(value(appElement(pid), kAXFocusedUIElementAttribute)), false, 1, batch) }
@_cdecl("raptra_ax_at") public func raptraAxAt(_ pid: Int32, _ x: Double, _ y: Double, _ batch: UnsafeMutablePointer<Int64>) -> UnsafeMutablePointer<CChar>? {
    var hit: AXUIElement?
    return AXUIElementCopyElementAtPosition(appElement(pid), Float(x), Float(y), &hit) == .success ? answer(hit, false, 1, batch) : nil
}
@_cdecl("raptra_ax_parent") public func raptraAxParent(_ node: Int64, _ batch: UnsafeMutablePointer<Int64>) -> UnsafeMutablePointer<CChar>? {
    guard let e = Shelf.get(node), let up = element(value(e, kAXParentAttribute)), value(up, kAXRoleAttribute) as? String != "AXApplication" else { return nil }
    return answer(up, false, 1, batch)
}
@_cdecl("raptra_ax_again") public func raptraAxAgain(_ node: Int64, _ whole: Int32, _ batch: UnsafeMutablePointer<Int64>) -> UnsafeMutablePointer<CChar>? { answer(Shelf.get(node), whole == 1, 1, batch) }

/// The places of all password fields in a window. Nothing: it could not be read.
@_cdecl("raptra_ax_secrets") public func raptraAxSecrets(_ pid: Int32, _ window: UInt32) -> UnsafeMutablePointer<CChar>? {
    guard let top = windowElement(pid, window) else { return nil }
    let names = [kAXSubroleAttribute, kAXPositionAttribute, kAXSizeAttribute, kAXChildrenAttribute] as CFArray
    var out: [[Double]] = [], count = 0
    let end = Date().addingTimeInterval(1.2)
    func walk(_ e: AXUIElement, _ depth: Int) {
        count += 1
        var raw: CFArray?
        guard count < 5000, depth < 70, Date() < end, AXUIElementCopyMultipleAttributeValues(e, names, AXCopyMultipleAttributeOptions(), &raw) == .success, let v = raw as? [AnyObject], v.count == 4 else { return }
        if v[0] as? String == "AXSecureTextField", CFGetTypeID(v[1]) == AXValueGetTypeID(), CFGetTypeID(v[2]) == AXValueGetTypeID() {
            var at = CGPoint.zero, size = CGSize.zero
            AXValueGetValue(v[1] as! AXValue, .cgPoint, &at)
            AXValueGetValue(v[2] as! AXValue, .cgSize, &size)
            out.append(list(CGRect(origin: at, size: size)))
            return
        }
        for c in elements(v[3]) { walk(c, depth + 1) }
    }
    walk(top, 0)
    return json(out)
}

/// Raptra's own windows. Avalonia's elements ask AppKit for the list of their actions in a way that AppKit does not answer
/// for them, so a screen reader finds nothing to press. This list is made from what each element says it allows.
/// 0: there are no such elements. +2: AppKit does have that way.
@_cdecl("raptra_ax_own") public func raptraAxOwn() -> Int32 {
    guard let kind = NSClassFromString("AvnAccessibilityElement") else { return 0 }
    let names = NSSelectorFromString("accessibilityActionNames"), perform = NSSelectorFromString("accessibilityPerformAction:")
    let had = NSAccessibilityElement.instancesRespond(to: names)
    let can: [(name: String, allowed: Selector, act: (NSAccessibilityElement) -> Bool)] = [
        ("AXPress", NSSelectorFromString("accessibilityPerformPress"), { $0.accessibilityPerformPress() }),
        ("AXShowMenu", NSSelectorFromString("accessibilityPerformShowMenu"), { $0.accessibilityPerformShowMenu() }),
        ("AXIncrement", NSSelectorFromString("accessibilityPerformIncrement"), { $0.accessibilityPerformIncrement() }),
        ("AXDecrement", NSSelectorFromString("accessibilityPerformDecrement"), { $0.accessibilityPerformDecrement() }),
    ]
    typealias Perform = @convention(c) (AnyObject, Selector, NSString) -> Void
    let before = class_getInstanceMethod(kind, perform).map { unsafeBitCast(method_getImplementation($0), to: Perform.self) }
    let list: @convention(block) (NSAccessibilityElement) -> NSArray = { e in (can.filter { e.isAccessibilitySelectorAllowed($0.allowed) }.map { $0.name } + ["AXScrollToVisible"]) as NSArray }
    let act: @convention(block) (NSAccessibilityElement, NSString) -> Void = { e, what in
        if let c = can.first(where: { $0.name == what as String }) { _ = c.act(e) } else { before?(e, perform, what) }
    }
    class_replaceMethod(kind, names, imp_implementationWithBlock(list), "@@:")
    class_replaceMethod(kind, perform, imp_implementationWithBlock(act), "v@:@")
    return had ? 3 : 1
}

@_cdecl("raptra_ax_do") public func raptraAxDo(_ node: Int64, _ action: UnsafePointer<CChar>?) -> Int32 { Shelf.get(node).map { AXUIElementPerformAction($0, text(action) as CFString).rawValue } ?? AXError.invalidUIElement.rawValue }
@_cdecl("raptra_ax_set") public func raptraAxSet(_ node: Int64, _ name: UnsafePointer<CChar>?, _ on: Int32) -> Int32 {
    Shelf.get(node).map { AXUIElementSetAttributeValue($0, text(name) as CFString, (on == 1 ? kCFBooleanTrue : kCFBooleanFalse)!).rawValue } ?? AXError.invalidUIElement.rawValue
}
@_cdecl("raptra_ax_write") public func raptraAxWrite(_ node: Int64, _ s: UnsafePointer<CChar>?) -> Int32 {
    guard let e = Shelf.get(node) else { return AXError.invalidUIElement.rawValue }
    var may = DarwinBoolean(false)
    guard AXUIElementIsAttributeSettable(e, kAXValueAttribute as CFString, &may) == .success, may.boolValue else { return AXError.attributeUnsupported.rawValue }
    return AXUIElementSetAttributeValue(e, kAXValueAttribute as CFString, text(s) as CFString).rawValue
}
@_cdecl("raptra_ax_text") public func raptraAxText(_ node: Int64) -> UnsafeMutablePointer<CChar>? {
    guard let e = Shelf.get(node), value(e, kAXSubroleAttribute) as? String != "AXSecureTextField" else { return nil }
    return give(value(e, kAXValueAttribute) as? String)
}
@_cdecl("raptra_ax_wake") public func raptraAxWake(_ pid: Int32) {
    let app = appElement(pid)
    AXUIElementSetAttributeValue(app, "AXManualAccessibility" as CFString, kCFBooleanTrue)
    AXUIElementSetAttributeValue(app, "AXEnhancedUserInterface" as CFString, kCFBooleanTrue)
}
@_cdecl("raptra_secure") public func raptraSecure() -> Int32 { IsSecureEventInputEnabled() ? 1 : 0 }

// Windows as a whole

@_cdecl("raptra_activate") public func raptraActivate(_ pid: Int32, _ window: UInt32) -> Int32 {
    guard let a = NSRunningApplication(processIdentifier: pid) else { return 0 }
    if a.isHidden { a.unhide() }
    if window != 0, let w = windowElement(pid, window) {
        if value(w, kAXMinimizedAttribute) as? Bool == true { AXUIElementSetAttributeValue(w, kAXMinimizedAttribute as CFString, kCFBooleanFalse) }
        AXUIElementSetAttributeValue(w, kAXMainAttribute as CFString, kCFBooleanTrue)
        AXUIElementPerformAction(w, kAXRaiseAction as CFString)
    }
    // An app in the background may not simply bring another one forward. Accessibility may.
    if AXUIElementSetAttributeValue(appElement(pid), kAXFrontmostAttribute as CFString, kCFBooleanTrue) != .success { a.activate() }
    return 1
}

/// 0 minimise, 1 bring back, 2 close (without a window: quit the app), 3 set the place, 4 is it minimised, 5 does it fill the screen.
@_cdecl("raptra_window_do") public func raptraWindowDo(_ pid: Int32, _ window: UInt32, _ what: Int32, _ x: Double, _ y: Double, _ w: Double, _ h: Double) -> Int32 {
    if what == 2, window == 0 { return NSRunningApplication(processIdentifier: pid)?.terminate() == true ? 1 : 0 }
    guard let e = windowElement(pid, window) else { return 0 }
    func set(_ name: String, _ v: CFTypeRef) -> Bool { AXUIElementSetAttributeValue(e, name as CFString, v) == .success }
    switch what {
    case 0: return set(kAXMinimizedAttribute, kCFBooleanTrue) ? 1 : 0
    case 1:
        if value(e, "AXFullScreen") as? Bool == true { _ = set("AXFullScreen", kCFBooleanFalse) }
        return set(kAXMinimizedAttribute, kCFBooleanFalse) ? 1 : 0
    case 2:
        guard let b = element(value(e, kAXCloseButtonAttribute)) else { return 0 }
        let err = AXUIElementPerformAction(b, kAXPressAction as CFString)
        return err == .success || err == .cannotComplete ? 1 : 0
    case 3:
        if value(e, "AXFullScreen") as? Bool == true { _ = set("AXFullScreen", kCFBooleanFalse); Thread.sleep(forTimeInterval: 0.8) }
        var p = CGPoint(x: x, y: y), s = CGSize(width: w, height: h)
        guard let pv = AXValueCreate(.cgPoint, &p), let sv = AXValueCreate(.cgSize, &s) else { return 0 }
        // The size first and last: a window that is too large for where it goes would be cut on the way.
        _ = set(kAXSizeAttribute, sv)
        let moved = set(kAXPositionAttribute, pv)
        _ = set(kAXSizeAttribute, sv)
        return moved ? 1 : 0
    case 4: return value(e, kAXMinimizedAttribute) as? Bool == true ? 1 : 0
    default: return value(e, "AXFullScreen") as? Bool == true ? 1 : 0
    }
}
