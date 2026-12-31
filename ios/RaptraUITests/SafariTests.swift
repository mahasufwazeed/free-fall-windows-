import XCTest

/// The page in Safari, as nearly everybody uses Raptra on an iPhone.
/// Safari's own test driver brings neither taps nor letters to a page in the simulator. This does.
@MainActor
final class SafariTests: PhoneTest {
    /// Safari already runs. Started again by the test it needs more than the minute that Xcode waits for it on a slow Mac.
    private func reach() throws {
        for _ in 0..<60 where app.state != .runningForeground { sleep(1) }
        if app.state == .runningForeground { return }
        shot("no-safari")
        XCTFail("Safari did not come to the front, its state is \(app.state.rawValue)")
    }
    func testLinkOrderLookAndCut() throws {
        continueAfterFailure = false
        guard let page = env["RAPTRA_PAGE"], let code = env["RAPTRA_CODE"], let secret = code.components(separatedBy: "?").last,
              let home = URL(string: page), let link = URL(string: page + "#" + secret) else { throw XCTSkip("Start with tools/ios_test.mjs.") }
        app = XCUIApplication(bundleIdentifier: "com.apple.mobilesafari")
        XCUIDevice.shared.system.open(link) // what the camera does with the code of the PC
        try reach()
        try need(words("to the home screen"), "the steps to the home screen", 90)
        shot("first")
        try tap("Link it here in Safari instead")
        try digits()
        try need(words("Linked · Shadow"), "the link", 60)
        shot("linked")

        try write("delete my account", in: "Type an order")
        try tap("Send")
        try need(button("Do it now"), "a question before something risky")
        shot("question")
        try tap("Do it now")
        try need(words("20:40"), "the answer")
        shot("answer")

        XCUIDevice.shared.system.open(home)
        sleep(3)
        try need(words("Linked · "), "the link without any code", 40)

        try tap("Live: see the PC and talk")
        try need(button("Close"), "the live view")
        for _ in 0..<12 { permit(); usleep(400_000) }
        shot("live")
        try tap("Close")

        try tap("Add apps")
        let first = app.webViews.descendants(matching: .any).matching(NSPredicate(format: "label ==[c] %@", env["RAPTRA_APP"] ?? "Activity Monitor")).firstMatch
        try need(first, "the apps of the PC", 40)
        let name = first.label
        first.tap()
        shot("apps")
        try tap("Done")
        try tap("Open \(name)")

        try tap("Lock display, keyboard and mouse")
        try need(button("Unlock"), "that both are locked")
        shot("sealed")
        try tap("Unlock")
        try need(button("Lock display, keyboard and mouse"), "that both are open again")
        try cut()
        shot("cut")
    }
}

/// The way the guide tells: the page goes to the home screen, and is linked from there. The code of the PC has to come along
/// in the address, because what Safari keeps does not.
@MainActor
final class HomeTests: PhoneTest {
    private func named(_ name: String) -> XCUIElement? {
        for all in [app.buttons, app.cells, app.collectionViews.staticTexts, app.menuItems] {
            let e = all.matching(NSPredicate(format: "label ==[c] %@ OR identifier ==[c] %@", name, name)).firstMatch
            if e.exists && e.isHittable { return e }
        }
        return nil
    }
    /// The button is somewhere else on each iOS: below, or inside •••, and further down in the sheet that opens.
    private func share() throws {
        var astray = false
        for step in 1...24 {
            if let e = named("Add to Home Screen") { e.tap(); say("found after \(step) steps"); return }
            // The row of apps in the sheet has a "More" of its own, and the list behind it is the wrong one.
            if app.navigationBars["Apps"].exists { app.navigationBars["Apps"].buttons["Done"].tap(); astray = true; say("left the list of apps") }
            else if astray { app.swipeUp(velocity: .slow) }
            else if app.collectionViews.firstMatch.exists, app.otherElements["ActivityListView"].exists || app.navigationBars["UIActivityContentView"].exists { app.swipeUp(velocity: .slow) }
            else if let e = named("ShareButton") ?? named("Share") { e.tap(); say("tapped Share") }
            else if let e = named("MoreMenuButton") ?? named("More") ?? named("Page Menu") { e.tap(); say("tapped More") }
            else { app.swipeDown(velocity: .slow) }
            sleep(2)
            shot("share-\(step % 6)")
        }
        print("ON THE SCREEN\n\(app.debugDescription)")
        throw Missing(what: "Add to Home Screen")
    }
    func testHomeScreen() throws {
        continueAfterFailure = false
        guard let page = env["RAPTRA_PAGE"], let secret = env["RAPTRA_CODE"]?.components(separatedBy: "?").last, let link = URL(string: page + "#" + secret) else { throw XCTSkip("Start with tools/ios_test.mjs.") }
        app = XCUIApplication(bundleIdentifier: "com.apple.mobilesafari")
        XCUIDevice.shared.system.open(link)
        for _ in 0..<60 where app.state != .runningForeground { sleep(1) }
        try need(words("to the home screen"), "the steps to the home screen", 90)
        try share()
        // Another name than that of the app of this folder, which is on this iPhone, too.
        // Behind the dialog of iOS 18 lies the address field of Safari, which is a field as well.
        let field = app.textFields.matching(NSPredicate(format: "identifier != %@", "TabBarItemTitle")).firstMatch
        XCTAssertTrue(field.waitForExistence(timeout: 20), "no name can be given")
        shot("add")
        field.tap()
        let had = field.value as? String ?? ""
        field.typeText(String(repeating: XCUIKeyboardKey.delete.rawValue, count: had.count) + "Falcon")
        guard let add = named("Add") else { shot("failed"); throw Missing(what: "Add") }
        add.tap()
        sleep(4)
        XCUIDevice.shared.press(.home)
        let icon = board.icons["Falcon"]
        for _ in 0..<4 where !icon.waitForExistence(timeout: 4) || !icon.isHittable { board.swipeLeft() }
        shot("icon")
        icon.tap()
        app = XCUIApplication(bundleIdentifier: "com.apple.webapp")
        for _ in 0..<30 where app.state != .runningForeground { sleep(1) }
        say("the page on the home screen: state \(app.state.rawValue)")
        shot("opened")
        // The code came along: it knows the PC by its name.
        try tap("Link TEST-PC", 60)
        try digits()
        try need(words("Linked · Shadow"), "the link", 60)
        shot("linked")
        // The page has to reach the lower edge: what lies below it would stay empty.
        let whole = app.frame, shown = app.webViews.descendants(matching: .any).matching(NSPredicate(format: "label == %@", "Raptra")).allElementsBoundByIndex.map(\.frame).max { $0.height < $1.height } ?? .zero
        say("the page is \(shown), the display \(whole)")
        let keys = try keyboard(for: "Type an order")
        if keys { try write("tell me when the download is finished", in: "Type an order"); try tap("Send") } else { try tap("Tell me when the download is finished") }
        try need(words("Keeping watch"), "what the PC watches")
        sleep(1)
        say("messages while it is closed: \(button("Also tell me while Raptra is closed").exists ? "offered" : "not offered")")
        shot("watch")
        try cut()
        XCTAssertTrue(keys, "the keyboard never came")
        XCTAssertGreaterThan(shown.maxY, whole.maxY - 2, "the page ends above the lower edge")
    }
    /// Does a finger on the field bring the keyboard? Each way is written down, because on the home screen it is not the same as in Safari.
    private func keyboard(for name: String) throws -> Bool {
        let field = try need(app.webViews.textViews[name], "the field “\(name)”")
        for (n, way) in ["a tap", "another tap", "a tap after a pause", "a tap after the app was away"].enumerated() {
            if n == 2 { sleep(5) }
            if n == 3 { XCUIDevice.shared.press(.home); sleep(2); app.activate(); sleep(3) }
            if n == 0 { field.tap() } else { field.coordinate(withNormalizedOffset: CGVector(dx: 0.4, dy: 0.5)).tap() }
            let own = app.keyboards.firstMatch.waitForExistence(timeout: 5), other = board.keyboards.firstMatch.exists
            say("\(way): the keyboard is \(own ? "there" : other ? "there, in another program" : "not there")")
            shot("keys-\(n)")
            if own || other { return own }
        }
        return false
    }
}
