// A window to try Raptra on. It writes down what really reached it: Raptra-fixture <log>
import AppKit

final class Fixture: NSObject, NSApplicationDelegate, NSTextFieldDelegate {
    let log = FileHandle(forWritingAtPath: CommandLine.arguments[1])!
    var window: NSWindow!
    let name = NSTextField(frame: NSRect(x: 110, y: 180, width: 300, height: 24))

    func say(_ s: String) { log.seekToEndOfFile(); log.write((s + "\n").data(using: .utf8)!) }

    /// A chat app: a very long list first, and the field for the message after it.
    func chats() {
        window = NSWindow(contentRect: NSRect(x: 60, y: 90, width: 460, height: 420), styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        window.title = "Raptra chats"
        final class Upright: NSView { override var isFlipped: Bool { true } }
        let count = 4000, all = Upright(frame: NSRect(x: 0, y: 0, width: 420, height: count * 44))
        for i in 0..<count {
            let line = NSView(frame: NSRect(x: 0, y: i * 44, width: 420, height: 44))
            line.setAccessibilityElement(true); line.setAccessibilityRole(.group); line.setAccessibilityLabel("Person \(i + 1), Monday")
            for (n, s) in ["Person \(i + 1)", "Monday", "Hello \(i + 1)"].enumerated() { let t = NSTextField(labelWithString: s); t.frame = NSRect(x: 8 + n * 130, y: 12, width: 120, height: 20); line.addSubview(t) }
            all.addSubview(line)
        }
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 60, width: 460, height: 360))
        scroll.hasVerticalScroller = true
        scroll.documentView = all
        if CommandLine.arguments.last == "middle" { all.scroll(NSPoint(x: 0, y: 2000 * 44)) }
        name.frame = NSRect(x: 20, y: 18, width: 400, height: 24)
        name.delegate = self
        name.setAccessibilityLabel("Type a message to Person 1")
        window.contentView!.addSubview(scroll); window.contentView!.addSubview(name)
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        say("ready")
    }

    func applicationDidFinishLaunching(_: Notification) {
        if ["chats", "middle"].contains(CommandLine.arguments.last) { chats(); return }
        window = NSWindow(contentRect: NSRect(x: 60, y: 90, width: 460, height: 240), styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        window.title = "Raptra fixture"
        let view = window.contentView!
        let label = NSTextField(labelWithString: "Name")
        label.frame = NSRect(x: 30, y: 182, width: 70, height: 20)
        name.delegate = self
        name.setAccessibilityLabel("Name")
        let agree = NSButton(checkboxWithTitle: "Agree", target: self, action: #selector(ticked))
        agree.frame = NSRect(x: 108, y: 130, width: 120, height: 24)
        view.addSubview(label); view.addSubview(name); view.addSubview(agree)
        for (i, title) in ["Save", "Delete account"].enumerated() {
            let b = NSButton(title: title, target: self, action: #selector(pressed))
            b.frame = NSRect(x: 100 + i * 130, y: 60, width: i == 0 ? 110 : 160, height: 32)
            view.addSubview(b)
        }
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        if CommandLine.arguments.count > 2 { // every key as it arrives, with the modifiers it brings
            NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .flagsChanged]) { e in
                self.say("key \(e.keyCode) \(String(e.modifierFlags.rawValue, radix: 16)) \(e.type == .keyDown ? e.characters ?? "" : "-")")
                return e
            }
        }
        say("ready")
    }
    @objc func pressed(_ b: NSButton) { say("click " + b.title.lowercased()) }
    @objc func ticked(_ b: NSButton) { say("agree " + (b.state == .on ? "on" : "off")) }
    func controlTextDidChange(_: Notification) { say("name " + name.stringValue) }
}

let app = NSApplication.shared, fixture = Fixture()
app.setActivationPolicy(.regular)
// Without an Edit menu macOS gives nobody Cmd+A, Cmd+C and the like
let bar = NSMenu(), first = NSMenuItem(), second = NSMenuItem(), edit = NSMenu(title: "Edit")
first.submenu = NSMenu()
edit.addItem(withTitle: "Undo", action: Selector(("undo:")), keyEquivalent: "z")
edit.addItem(withTitle: "Cut", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
second.submenu = edit
bar.addItem(first)
bar.addItem(second)
app.mainMenu = bar
app.delegate = fixture
app.run()
