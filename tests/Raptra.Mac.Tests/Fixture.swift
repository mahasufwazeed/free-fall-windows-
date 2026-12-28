// A window to try Raptra on. It writes down what really reached it: Raptra-fixture <log>
import AppKit

final class Fixture: NSObject, NSApplicationDelegate, NSTextFieldDelegate {
    let log = FileHandle(forWritingAtPath: CommandLine.arguments[1])!
    var window: NSWindow!
    let name = NSTextField(frame: NSRect(x: 110, y: 180, width: 300, height: 24))

    func say(_ s: String) { log.seekToEndOfFile(); log.write((s + "\n").data(using: .utf8)!) }

    func applicationDidFinishLaunching(_: Notification) {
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
