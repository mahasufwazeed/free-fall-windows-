import XCTest

/// Raptra on a simulated iPhone, used as a person would: with a finger and the phone's own keyboard.
/// tools/ios_test.mjs starts a PC for it, and checks what reached that PC. Never a user's computer.
@MainActor
class PhoneTest: XCTestCase {
    struct Missing: Error { let what: String }
    let env = ProcessInfo.processInfo.environment
    var board: XCUIApplication { XCUIApplication(bundleIdentifier: "com.apple.springboard") }
    var app: XCUIApplication!

    /// Kept in the log and in a file next to the pictures, where the other side of the test reads it.
    func say(_ line: String) {
        print("RAPTRA \(line)")
        guard let folder = env["RAPTRA_SHOTS"] else { return }
        let file = URL(fileURLWithPath: folder).appendingPathComponent("\(type(of: self)).txt")
        let before = (try? String(contentsOf: file, encoding: .utf8)) ?? ""
        try? (before + line + "\n").write(to: file, atomically: true, encoding: .utf8)
    }
    func shot(_ name: String) {
        guard let folder = env["RAPTRA_SHOTS"] else { return }
        try? XCUIScreen.main.screenshot().pngRepresentation.write(to: URL(fileURLWithPath: folder).appendingPathComponent("\(type(of: self))-\(name).png"))
    }

    /// The style sheet writes some words in capitals, so capitals do not count.
    func button(_ name: String) -> XCUIElement { app.webViews.buttons.matching(NSPredicate(format: "label ==[c] %@", name)).firstMatch }
    func words(_ part: String) -> XCUIElement { app.webViews.descendants(matching: .any).matching(NSPredicate(format: "label CONTAINS[c] %@", part)).firstMatch }

    /// iOS and Safari ask once each whether Raptra may listen.
    func permit() {
        for place in [board, app!] where place.alerts.firstMatch.exists {
            for name in ["Allow", "OK", "Continue"] where place.alerts.buttons[name].exists { say("allowed: \(place.alerts.firstMatch.label)"); place.alerts.buttons[name].tap(); return }
        }
    }
    @discardableResult
    func need(_ e: XCUIElement, _ what: String, _ seconds: TimeInterval = 25) throws -> XCUIElement {
        let end = Date().addingTimeInterval(seconds)
        while !(e.exists && e.isEnabled) {
            if Date() > end {
                shot("failed"); say("never: \(what)"); print("ON THE SCREEN\n\(app.debugDescription)")
                XCTFail("never: \(what)"); throw Missing(what: what)
            }
            permit()
            usleep(250_000)
        }
        return e
    }
    func tap(_ name: String, _ seconds: TimeInterval = 25) throws { try need(button(name), "the button “\(name)”", seconds).tap(); say("tapped \(name)") }

    /// Letter by letter through the keyboard of the iPhone, and what stands in the field afterwards.
    func write(_ text: String, in name: String) throws {
        let line = app.webViews.textFields[name], area = app.webViews.textViews[name], end = Date().addingTimeInterval(20)
        while !line.exists && !area.exists && Date() < end { usleep(250_000) }
        let field = try need(area.exists ? area : line, "the field “\(name)”", 2)
        field.tap()
        _ = app.keyboards.firstMatch.waitForExistence(timeout: 10)
        field.typeText(text)
        // The page lives in a process of its own, and what it shows is known here a moment later. Nothing is typed a second time.
        let typed = Date()
        var now = "", seen: [String] = []
        repeat {
            now = field.value as? String ?? ""
            if seen.last != "\(now.count)" { seen.append("\(now.count)") }
            if now.lowercased() == text.lowercased() { break }
            usleep(200_000)
        } while Date().timeIntervalSince(typed) < 12
        say(String(format: "in the field “%@”: %d of %d characters after %.1f s, seen on the way: %@", name, now.count, text.count, Date().timeIntervalSince(typed), seen.joined(separator: " ")))
        if now.lowercased() != text.lowercased() {
            shot("not-typed")
            say("the keyboard is \(app.keyboards.firstMatch.exists ? "there" : "not there"), the field has \(field.value(forKey: "hasKeyboardFocus") as? Bool == true ? "the" : "no") focus")
        }
        XCTAssertEqual(now.lowercased(), text.lowercased(), "the keyboard did not bring everything into “\(name)”")
    }
    /// The four digits are there for as long as the PC has not said yes, so they are read in one go.
    func digits() throws {
        let e = words("Digits "), end = Date().addingTimeInterval(45)
        while Date() < end {
            if let found = try? e.snapshot().label, let at = found.range(of: "[0-9]{4}", options: .regularExpression) { say("DIGITS \(found[at])"); shot("digits"); return }
            usleep(150_000)
        }
        try need(e, "the four digits", 1)
    }
    func cut() throws {
        try tap("Settings")
        try tap("Cut the link")
        try tap("Really cut the link?")
        try need(words("Link your PC"), "the first page again")
    }
}

/// The app of this folder, with the page inside it.
@MainActor
final class CompanionTests: PhoneTest {
    func testStartPairAndRefuseRisk() throws {
        continueAfterFailure = false
        app = XCUIApplication()
        app.launch()
        try need(button("Scan the code"), "the page inside the app", 60)
        shot("first")
        // Several times from a fresh start: in one of three runs the field was still empty right after the typing.
        for round in 1...5 {
            try tap("Paste the code", 40)
            say("round \(round)")
            try write("not a pairing code", in: "Code")
            if round < 5 { app.terminate(); app.launch() }
        }
        try tap("Connect")
        try need(words("That is not the code"), "that this is no code")
        guard let code = env["RAPTRA_CODE"], !code.isEmpty else { throw XCTSkip("Start with tools/ios_test.mjs to test the real encrypted link.") }

        // A fresh page after the wrong one.
        app.terminate()
        app.launch()
        try tap("Paste the code", 40)
        try write(code, in: "Code")
        try tap("Connect")
        try digits()
        try need(words("Linked · Shadow"), "the link", 60)
        shot("linked")

        try write("delete my account", in: "Type an order")
        try tap("Send")
        try need(button("Do it now"), "a question before something risky")
        shot("question")
        try tap("No")

        // iOS puts an app to sleep behind others. It has to be there again, and the link outlives the app itself.
        XCUIDevice.shared.press(.home)
        sleep(6)
        app.activate()
        try need(words("Linked · "), "the link after the home screen", 40)
        app.terminate()
        app.launch()
        try need(words("Linked · "), "the link after a new start", 40)
        shot("again")
        try cut()
    }
}

/// The +: a photo of this iPhone goes to the PC with an order. In the app of this folder, whose page gets the iPhone's own picker.
@MainActor
final class PlusTests: PhoneTest {
    func testSendPhoto() throws {
        continueAfterFailure = false
        guard let code = env["RAPTRA_CODE"], !code.isEmpty else { throw XCTSkip("Start with tools/ios_test.mjs.") }
        app = XCUIApplication()
        app.launch()
        try tap("Paste the code", 60)
        try write(code, in: "Code")
        try tap("Connect")
        try digits()
        try need(words("Linked · Shadow"), "the link", 60)
        let plus = app.webViews.descendants(matching: .any).matching(NSPredicate(format: "label ==[c] %@", "Add photos, videos or files")).firstMatch
        try need(plus, "the +").tap()
        // iOS asks where from, then shows its photos.
        let library = app.buttons.matching(NSPredicate(format: "label CONTAINS[c] %@", "Photo Library")).firstMatch
        if library.waitForExistence(timeout: 15) { shot("where"); library.tap() }
        let photo = app.images.matching(NSPredicate(format: "identifier == %@ OR label BEGINSWITH[c] %@", "PXGGridLayout-Info", "Photo,")).firstMatch
        if !photo.waitForExistence(timeout: 40) { shot("failed"); print("ON THE SCREEN\n\(app.debugDescription)"); throw Missing(what: "a photo") }
        sleep(2)
        shot("photos")
        // The photos belong to another program, so they are there but cannot be tapped by name.
        photo.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).tap()
        sleep(2)
        shot("chosen")
        for name in ["Add", "Done"] where app.buttons[name].exists { app.buttons[name].coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).tap(); say("chose with \(name)"); break }
        try need(app.webViews.descendants(matching: .any).matching(NSPredicate(format: "label BEGINSWITH[c] %@ AND label ENDSWITH[c] %@", "Take ", " off")).firstMatch, "the photo above the text", 40)
        shot("picked")
        try write("what is in this photo", in: "What to do with it?")
        try tap("Send")
        // On its way, or done already: a small photo is quicker than this test.
        try need(words("what is in this photo"), "the order that went with it", 20)
        try need(button("Add photos, videos or files").exists ? button("Add photos, videos or files") : plus, "the first page again", 60)
        sleep(6)
        shot("sent")
        try cut()
    }
}
