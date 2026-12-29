import XCTest

final class CompanionTests: XCTestCase {
    func testInvalidCode() throws {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchEnvironment["RAPTRA_UI_TEST"] = "1"
        app.launchEnvironment["RAPTRA_RESET_TEST_LINK"] = "1"
        app.launch()
        XCTAssertTrue(app.buttons["Scan code"].waitForExistence(timeout: 40))
        XCTAssertEqual(app.webViews.count, 0)
        #if targetEnvironment(simulator)
        app.buttons["Scan code"].tap()
        XCTAssertTrue(app.navigationBars["Scan the code"].waitForExistence(timeout: 10))
        app.buttons["Cancel"].tap()
        #endif
        app.buttons["Paste a code instead"].tap()
        let field = app.secureTextFields["Code"]
        XCTAssertTrue(field.waitForExistence(timeout: 8))
        field.tap()
        field.typeText("invalid")
        app.buttons["Review code"].tap()
        XCTAssertTrue(app.staticTexts.matching(NSPredicate(format: "label BEGINSWITH 'Invalid code'")).firstMatch.waitForExistence(timeout: 10))
    }

    func testCompanion() throws {
        continueAfterFailure = false
        let app = XCUIApplication()
        app.launchEnvironment["RAPTRA_UI_TEST"] = "1"
        app.launchEnvironment["RAPTRA_RESET_TEST_LINK"] = "1"
        guard let code = ProcessInfo.processInfo.environment["RAPTRA_CODE"] else { throw XCTSkip("Run the local test host for the pairing test.") }
        app.launchEnvironment["RAPTRA_FIXTURE"] = code
        app.launch()
        XCTAssertTrue(app.buttons["Link Mac"].waitForExistence(timeout: 20))
        app.buttons["Link Mac"].tap()
        let linked = app.staticTexts.matching(NSPredicate(format: "label == 'Linked'")).firstMatch
        XCTAssertTrue(linked.waitForExistence(timeout: 45))
        app.terminate()
        app.launchEnvironment.removeValue(forKey: "RAPTRA_FIXTURE")
        app.launchEnvironment.removeValue(forKey: "RAPTRA_RESET_TEST_LINK")
        app.launch()
        XCTAssertTrue(linked.waitForExistence(timeout: 45))
        if ProcessInfo.processInfo.environment["RAPTRA_MIC_DENIED"] == "1" {
            app.buttons["Dictate"].tap()
            XCTAssertTrue(app.staticTexts["Microphone access is off."].waitForExistence(timeout: 8))
            XCTAssertTrue(app.buttons["Dictate"].isEnabled)
        }
        app.buttons["Screen"].tap()
        XCTAssertTrue(app.images["LiveFrame"].waitForExistence(timeout: 20))
        for name in ["Scroll down", "Tab"] {
            app.buttons["Controls"].tap()
            app.buttons[name].tap()
            XCTAssertTrue(app.buttons["Send command"].waitForExistence(timeout: 5))
            app.buttons["Send command"].tap()
        }
        app.buttons["Done"].tap()
        if ProcessInfo.processInfo.environment["RAPTRA_DROP_RELAY"] == "1" {
            let offline = app.staticTexts.matching(NSPredicate(format: "label == 'Connecting…'")).firstMatch
            XCTAssertTrue(offline.waitForExistence(timeout: 15))
            XCTAssertTrue(linked.waitForExistence(timeout: 60))
        }
        app.buttons["Settings"].tap()
        app.buttons["Reconnect"].tap()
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
