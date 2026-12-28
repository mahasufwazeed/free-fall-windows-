import XCTest

final class CompanionTests: XCTestCase {
    func testStartPairAndRefuseRisk() throws {
        let app = XCUIApplication()
        app.launch()
        let scan = app.webViews.buttons["Scan the code"]
        XCTAssertTrue(scan.waitForExistence(timeout: 30), "Bundled companion did not load")
        app.webViews.buttons["Paste the code"].tap()
        let field = app.webViews.textFields["Code"]
        XCTAssertTrue(field.waitForExistence(timeout: 5))
        field.tap()
        field.typeText("not a pairing code")
        app.webViews.buttons["Connect"].tap()
        XCTAssertTrue(app.webViews.staticTexts.containing(NSPredicate(format: "label CONTAINS %@", "That is not the code")).firstMatch.waitForExistence(timeout: 10))
        let fixture = try XCTUnwrap(Bundle(for: Self.self).url(forResource: "Fixture", withExtension: "json"))
        let data = try Data(contentsOf: fixture)
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: String])
        guard let code = json["code"], !code.isEmpty else { throw XCTSkip("Start with tools/ios_test.mjs to test the real encrypted phone protocol.") }

        // A fresh page after the invalid input; pair with the repo's simulated PC, never a user's computer.
        app.terminate()
        app.launch()
        XCTAssertTrue(scan.waitForExistence(timeout: 20))
        app.webViews.buttons["Paste the code"].tap()
        field.tap()
        field.typeText(code + "\n")
        let linked = app.webViews.staticTexts.containing(NSPredicate(format: "label CONTAINS %@", "Linked · Shadow")).firstMatch
        XCTAssertTrue(linked.waitForExistence(timeout: 45), "Could not complete the encrypted pairing")

        let order = app.webViews.textViews["Type an order"]
        let alternative = app.webViews.textFields["Type an order"]
        let input = order.waitForExistence(timeout: 5) ? order : alternative
        XCTAssertTrue(input.exists)
        input.tap()
        input.typeText("delete my account")
        let send = app.webViews.buttons["Send"]
        XCTAssertTrue(send.waitForExistence(timeout: 5))
        send.tap()
        let refuse = app.webViews.buttons["No"]
        XCTAssertTrue(refuse.waitForExistence(timeout: 20), "A risky command must ask before doing anything")
        XCTAssertTrue(app.webViews.buttons["Do it now"].exists)
        refuse.tap()
    }
}
