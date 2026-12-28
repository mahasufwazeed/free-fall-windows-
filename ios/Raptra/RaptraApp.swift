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
    private var loaded = false, tries = 0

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
        NotificationCenter.default.addObserver(self, selector: #selector(back), name: UIApplication.willEnterForegroundNotification, object: nil)
        serve()
    }

    /// Hands the page to the web view. iOS may close this little server while the app sleeps: a page that is on the
    /// screen works on without it, and a page that has to be loaded again gets a new one.
    private func serve() {
        guard let root = Bundle.main.resourceURL?.appendingPathComponent("Web") else { fail("Companion files are missing."); return }
        server?.stop()
        do {
            let next = try LocalWeb(root: root)
            server = next
            next.start { [weak self, weak next] result in
                guard let self, let next, self.server === next else { return }
                switch result {
                case .success: if !self.loaded { self.web.load(URLRequest(url: LocalWeb.origin)) }
                case .failure: self.server = nil; if !self.loaded { self.again("Cannot start the companion. Quit Raptra and open it again.") }
                }
            }
        } catch { server = nil; if !loaded { again("Cannot start the companion. Quit Raptra and open it again.") } }
    }
    private func again(_ message: String) {
        guard tries < 5 else { fail(message); return }
        tries += 1
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { [weak self] in if let self, !self.loaded { self.serve() } }
    }
    @objc private func back() { if !loaded { tries = 0; serve() } }

    private func trusted(_ url: URL?) -> Bool {
        url?.scheme == "http" && url?.host == "127.0.0.1" && url?.port == Int(LocalWeb.port)
    }

    private func fail(_ message: String) { status.text = message; status.isHidden = false }
    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) { loaded = true; tries = 0; status.isHidden = true }
    func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) { again("The companion could not load. Quit and open Raptra again.") }
    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) { again("The companion could not load. Quit and open Raptra again.") }
    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { loaded = false; serve() }

    func webView(_ webView: WKWebView, decidePolicyFor navigationAction: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        decisionHandler(trusted(navigationAction.request.url) && navigationAction.targetFrame?.isMainFrame == true ? .allow : .cancel)
    }

    func webView(_ webView: WKWebView, requestMediaCapturePermissionFor origin: WKSecurityOrigin, initiatedByFrame frame: WKFrameInfo, type: WKMediaCaptureType, decisionHandler: @escaping (WKPermissionDecision) -> Void) {
        let allowed = origin.protocol == "http" && origin.host == "127.0.0.1" && origin.port == Int(LocalWeb.port) && frame.isMainFrame && type == .microphone
        decisionHandler(allowed ? .grant : .deny) // iOS itself asks for the microphone; once is enough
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
