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
