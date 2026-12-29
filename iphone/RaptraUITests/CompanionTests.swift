import XCTest

final class CompanionTests: XCTestCase {
    func testCompanion() throws {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launch()
        XCTAssertTrue(app.buttons["Scan code"].waitForExistence(timeout: 40))
        XCTAssertEqual(app.webViews.count, 0)
        app.buttons["Paste a code instead"].tap()
        let field = app.secureTextFields["Code"]
        XCTAssertTrue(field.waitForExistence(timeout: 8))
        field.tap()
        field.typeText("invalid")
        app.buttons["Review code"].tap()
        XCTAssertTrue(app.staticTexts.matching(NSPredicate(format: "label BEGINSWITH 'Invalid code'")).firstMatch.waitForExistence(timeout: 10))
        guard let code = ProcessInfo.processInfo.environment["RAPTRA_CODE"] else { throw XCTSkip("Run the local test host for the pairing test.") }
        app.terminate()
        app.launchEnvironment["RAPTRA_FIXTURE"] = code
        app.launch()
        XCTAssertTrue(app.buttons["Link Mac"].waitForExistence(timeout: 20))
        app.buttons["Link Mac"].tap()
        let linked = app.staticTexts.matching(NSPredicate(format: "label == 'Linked'")).firstMatch
        XCTAssertTrue(linked.waitForExistence(timeout: 45))
        app.terminate()
        app.launchEnvironment.removeValue(forKey: "RAPTRA_FIXTURE")
        app.launch()
        XCTAssertTrue(linked.waitForExistence(timeout: 45))
        let command = app.descendants(matching: .any)["Command"].firstMatch
        XCTAssertTrue(command.waitForExistence(timeout: 15))
        command.tap()
        command.typeText("delete my account")
        app.buttons["Send"].tap()
        XCTAssertTrue(app.buttons["No"].waitForExistence(timeout: 20))
        XCTAssertTrue(app.buttons["Approve"].exists)
        app.buttons["No"].tap()
        app.buttons["Settings"].tap()
        app.buttons["Unlink Mac"].tap()
        app.buttons["Remove link"].tap()
        XCTAssertTrue(app.buttons["Scan code"].waitForExistence(timeout: 15))
    }
}
