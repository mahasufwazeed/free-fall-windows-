import SwiftUI
import UIKit
import WebKit
import AVFoundation

@main
struct RaptraApp: App {
    var body: some Scene {
        WindowGroup { Companion().ignoresSafeArea() }
    }
}

struct Companion: UIViewControllerRepresentable {
    func makeUIViewController(context: Context) -> CompanionController { CompanionController() }
    func updateUIViewController(_ uiViewController: CompanionController, context: Context) {}
}

final class WeakMessage: NSObject, WKScriptMessageHandler {
    weak var owner: CompanionController?
    init(_ owner: CompanionController) { self.owner = owner }
    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) {
        owner?.userContentController(controller, didReceive: message)
    }
}

/// The same phone UI and encryption code as Safari, but packaged with the app.
/// Never load a third-party page in the web view, or grant that page our bridge.
final class CompanionController: UIViewController, WKNavigationDelegate, WKUIDelegate, WKScriptMessageHandler {
    private var web: WKWebView!
    private var server: LocalWeb?
    private let status = UILabel()

    override func viewDidLoad() {
        super.viewDidLoad()
        view.backgroundColor = .systemBackground
        let config = WKWebViewConfiguration()
        config.websiteDataStore = .default()
        config.allowsInlineMediaPlayback = true
        config.userContentController.add(WeakMessage(self), name: "raptraNative")
        web = WKWebView(frame: .zero, configuration: config)
        web.navigationDelegate = self
        web.uiDelegate = self
        web.scrollView.bounces = false
        web.scrollView.contentInsetAdjustmentBehavior = .never
        web.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(web)
        status.text = "Starting Raptra…"
        status.numberOfLines = 0
        status.textAlignment = .center
        status.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(status)
        NSLayoutConstraint.activate([
            web.leadingAnchor.constraint(equalTo: view.leadingAnchor),
            web.trailingAnchor.constraint(equalTo: view.trailingAnchor),
            web.topAnchor.constraint(equalTo: view.topAnchor),
            web.bottomAnchor.constraint(equalTo: view.bottomAnchor),
            status.centerYAnchor.constraint(equalTo: view.centerYAnchor),
            status.leadingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.leadingAnchor, constant: 24),
            status.trailingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.trailingAnchor, constant: -24)
        ])
        guard let root = Bundle.main.resourceURL?.appendingPathComponent("Web") else { fail("Companion files are missing."); return }
        do {
            server = try LocalWeb(root: root)
            server?.start { [weak self] result in
                switch result {
                case .success: self?.web.load(URLRequest(url: LocalWeb.origin))
                case .failure: self?.fail("Cannot start the companion. Quit Raptra and open it again.")
                }
            }
        } catch { fail("Cannot start the companion. Quit Raptra and open it again.") }
    }

    private func trusted(_ url: URL?) -> Bool {
        url?.scheme == "http" && url?.host == "127.0.0.1" && url?.port == Int(LocalWeb.port)
    }

    private func fail(_ message: String) { status.text = message; status.isHidden = false }
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) { status.isHidden = true }
    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) { fail("The companion could not load. Quit and open Raptra again.") }
    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) { fail("The companion could not load. Quit and open Raptra again.") }
    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { webView.load(URLRequest(url: LocalWeb.origin)) }

    func webView(_ webView: WKWebView, decidePolicyFor navigationAction: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        decisionHandler(trusted(navigationAction.request.url) && navigationAction.targetFrame?.isMainFrame == true ? .allow : .cancel)
    }

    func webView(_ webView: WKWebView, requestMediaCapturePermissionFor origin: WKSecurityOrigin, initiatedByFrame frame: WKFrameInfo, type: WKMediaCaptureType, decisionHandler: @escaping (WKPermissionDecision) -> Void) {
        let allowed = origin.protocol == "http" && origin.host == "127.0.0.1" && origin.port == Int(LocalWeb.port) && frame.isMainFrame && type == .microphone
        decisionHandler(allowed ? .prompt : .deny)
    }

    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.name == "raptraNative", message.frameInfo.isMainFrame,
              trusted(message.frameInfo.request.url), message.body as? String == "scan", presentedViewController == nil else { return }
        let scanner = QRScanner { [weak self] code in
            guard let self else { return }
            self.web.callAsyncJavaScript("window.raptraNativeOffer(code)", arguments: ["code": code], in: nil, in: .page) { _ in }
        }
        present(UINavigationController(rootViewController: scanner), animated: true)
    }
}
