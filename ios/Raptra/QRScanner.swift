import UIKit
import AVFoundation

/// Only the QR result is returned to the companion. No camera frame is stored or sent.
final class QRScanner: UIViewController, AVCaptureMetadataOutputObjectsDelegate {
    private let capture = AVCaptureSession()
    private let queue = DispatchQueue(label: "app.raptra.ios.camera")
    private var preview: AVCaptureVideoPreviewLayer?
    private let instruction = UILabel()
    private let result: (String) -> Void
    private var completed = false

    init(result: @escaping (String) -> Void) { self.result = result; super.init(nibName: nil, bundle: nil) }
    required init?(coder: NSCoder) { fatalError("Use init(result:)") }

    override func viewDidLoad() {
        super.viewDidLoad()
        title = "Scan the code"
        view.backgroundColor = .black
        navigationItem.leftBarButtonItem = UIBarButtonItem(barButtonSystemItem: .cancel, target: self, action: #selector(cancel))
        instruction.text = "Open Settings → Phone on your computer and point the camera at the Raptra code."
        instruction.textColor = .white
        instruction.textAlignment = .center
        instruction.numberOfLines = 0
        instruction.translatesAutoresizingMaskIntoConstraints = false
        view.addSubview(instruction)
        NSLayoutConstraint.activate([
            instruction.leadingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.leadingAnchor, constant: 24),
            instruction.trailingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.trailingAnchor, constant: -24),
            instruction.bottomAnchor.constraint(equalTo: view.safeAreaLayoutGuide.bottomAnchor, constant: -24)
        ])
        AVCaptureDevice.requestAccess(for: .video) { [weak self] granted in
            guard let self else { return }
            if granted { self.queue.async { self.prepare() } }
            else { DispatchQueue.main.async { self.instruction.text = "Camera access is off. Allow it in Settings, or paste the pairing code instead." } }
        }
    }

    private func prepare() {
        guard let camera = AVCaptureDevice.default(for: .video),
              let input = try? AVCaptureDeviceInput(device: camera) else { unavailable(); return }
        let output = AVCaptureMetadataOutput()
        guard capture.canAddInput(input), capture.canAddOutput(output) else { unavailable(); return }
        capture.beginConfiguration()
        capture.addInput(input)
        capture.addOutput(output)
        guard output.availableMetadataObjectTypes.contains(.qr) else { capture.commitConfiguration(); unavailable(); return }
        output.setMetadataObjectsDelegate(self, queue: .main)
        output.metadataObjectTypes = [.qr]
        capture.commitConfiguration()
        DispatchQueue.main.async { [weak self] in
            guard let self, !self.completed else { return }
            let layer = AVCaptureVideoPreviewLayer(session: self.capture)
            layer.videoGravity = .resizeAspectFill
            self.view.layer.insertSublayer(layer, at: 0)
            self.preview = layer
            layer.frame = self.view.bounds
            self.queue.async { self.capture.startRunning() }
        }
    }
    private func unavailable() { DispatchQueue.main.async { self.instruction.text = "No camera is available. Cancel and paste the pairing code instead." } }
    override func viewDidLayoutSubviews() { super.viewDidLayoutSubviews(); preview?.frame = view.bounds }
    override func viewWillDisappear(_ animated: Bool) { super.viewWillDisappear(animated); completed = true; queue.async { self.capture.stopRunning() } }
    @objc private func cancel() { completed = true; dismiss(animated: true) }

    func metadataOutput(_ output: AVCaptureMetadataOutput, didOutput metadataObjects: [AVMetadataObject], from connection: AVCaptureConnection) {
        guard !completed, let code = metadataObjects.compactMap({ ($0 as? AVMetadataMachineReadableCodeObject)?.stringValue }).first else { return }
        completed = true
        dismiss(animated: true) { self.result(code) }
    }
}
