import Accelerate
import AppKit
import ScreenCaptureKit
import UniformTypeIdentifiers

/// What can be shown, kept for a moment: to ask for it takes longer than the picture itself.
enum Stage {
    static let gate = NSLock()
    static var known: SCShareableContent?, at = Date.distantPast
    static func now(_ fresh: Bool = false) -> SCShareableContent? {
        gate.lock()
        defer { gate.unlock() }
        if !fresh, let known, Date().timeIntervalSince(at) < 2 { return known }
        let ready = DispatchSemaphore(value: 0)
        var got: SCShareableContent?
        SCShareableContent.getExcludingDesktopWindows(false, onScreenWindowsOnly: true) { c, _ in got = c; ready.signal() }
        _ = ready.wait(timeout: .now() + 4)
        if let got { (known, at) = (got, Date()) }
        return got
    }
}

/// `why`: 1 not allowed, 2 the display is off or locked, 3 something else.
@_cdecl("raptra_shot") public func raptraShot(_ display: UInt32, _ only: UnsafePointer<UInt32>?, _ n: Int32, _ x: Double, _ y: Double, _ w: Int32, _ h: Int32, _ why: UnsafeMutablePointer<Int32>) -> UnsafeMutableRawPointer? {
    why.pointee = 1
    guard CGPreflightScreenCaptureAccess() else { return nil }
    why.pointee = CGDisplayIsAsleep(display) != 0 || (CGSessionCopyCurrentDictionary() as? [String: Any])?["CGSSessionScreenIsLocked"] as? Bool == true ? 2 : 3
    let wanted = Set((0..<Int(max(0, n))).compactMap { only?[$0] })
    guard var stage = Stage.now() else { return nil }
    if !wanted.isEmpty, stage.windows.filter({ wanted.contains($0.windowID) }).count < wanted.count, let again = Stage.now(true) { stage = again }
    guard let d = stage.displays.first(where: { $0.displayID == display }) else { return nil }
    let filter = wanted.isEmpty ? SCContentFilter(display: d, excludingApplications: stage.applications.filter { $0.processID == getpid() }, exceptingWindows: [])
        : SCContentFilter(display: d, including: stage.windows.filter { wanted.contains($0.windowID) })
    let c = SCStreamConfiguration()
    (c.width, c.height) = (Int(w), Int(h))
    c.sourceRect = CGRect(x: x - d.frame.origin.x, y: y - d.frame.origin.y, width: Double(w), height: Double(h))
    c.pixelFormat = kCVPixelFormatType_32BGRA
    c.showsCursor = false
    c.backgroundColor = .black
    c.colorSpaceName = CGColorSpace.sRGB
    let ready = DispatchSemaphore(value: 0)
    var out: UnsafeMutableRawPointer?
    let gate = NSLock()
    var late = false
    SCScreenshotManager.captureSampleBuffer(contentFilter: filter, configuration: c) { s, _ in
        gate.lock()
        defer { gate.unlock(); ready.signal() }
        guard !late, let p = s.flatMap({ CMSampleBufferGetImageBuffer($0) }) else { return }
        CVPixelBufferLockBaseAddress(p, .readOnly)
        defer { CVPixelBufferUnlockBaseAddress(p, .readOnly) }
        guard let from = CVPixelBufferGetBaseAddress(p), let to = calloc(Int(w) * Int(h), 4) else { return }
        let row = CVPixelBufferGetBytesPerRow(p), wide = min(Int(w), CVPixelBufferGetWidth(p)) * 4
        for r in 0..<min(Int(h), CVPixelBufferGetHeight(p)) { memcpy(to + r * Int(w) * 4, from + r * row, wide) }
        out = to
    }
    if ready.wait(timeout: .now() + 4) == .timedOut { gate.lock(); late = true; gate.unlock() }
    return out
}

@_cdecl("raptra_scale") public func raptraScale(_ bits: UnsafeMutableRawPointer, _ w: Int32, _ h: Int32, _ row: Int32, _ nw: Int32, _ nh: Int32) -> UnsafeMutableRawPointer? {
    guard nw > 0, nh > 0, let to = malloc(Int(nw) * Int(nh) * 4) else { return nil }
    var a = vImage_Buffer(data: bits, height: vImagePixelCount(h), width: vImagePixelCount(w), rowBytes: Int(row))
    var b = vImage_Buffer(data: to, height: vImagePixelCount(nh), width: vImagePixelCount(nw), rowBytes: Int(nw) * 4)
    if vImageScale_ARGB8888(&a, &b, nil, vImage_Flags(kvImageHighQualityResampling)) == kvImageNoError { return to }
    free(to)
    return nil
}

/// JPEG, or PNG when the quality is 0.
@_cdecl("raptra_pack") public func raptraPack(_ bits: UnsafeMutableRawPointer, _ w: Int32, _ h: Int32, _ row: Int32, _ quality: Int32, _ n: UnsafeMutablePointer<Int32>) -> UnsafeMutableRawPointer? {
    let info = CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)
    let size = Int(row) * (Int(h) - 1) + Int(w) * 4
    guard let from = CGDataProvider(dataInfo: nil, data: bits, size: size, releaseData: { _, _, _ in }), let space = CGColorSpace(name: CGColorSpace.sRGB),
          let image = CGImage(width: Int(w), height: Int(h), bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: Int(row), space: space, bitmapInfo: info, provider: from, decode: nil, shouldInterpolate: false, intent: .defaultIntent) else { return nil }
    let d = NSMutableData()
    guard let to = CGImageDestinationCreateWithData(d, (quality == 0 ? UTType.png : UTType.jpeg).identifier as CFString, 1, nil) else { return nil }
    CGImageDestinationAddImage(to, image, quality == 0 ? nil : [kCGImageDestinationLossyCompressionQuality: Double(quality) / 100] as CFDictionary)
    return CGImageDestinationFinalize(to) ? give(d as Data, n) : nil
}

@_cdecl("raptra_pdf") public func raptraPdf(_ path: UnsafePointer<CChar>?, _ to: UnsafePointer<CChar>?, _ most: Int32, _ edge: Int32, _ pages: UnsafeMutablePointer<Int32>) -> Int32 {
    pages.pointee = 0
    guard let doc = CGPDFDocument(URL(fileURLWithPath: text(path)) as CFURL), doc.isUnlocked, let space = CGColorSpace(name: CGColorSpace.sRGB) else { return 0 }
    pages.pointee = Int32(doc.numberOfPages)
    var made: Int32 = 0
    for i in 0..<min(Int(most), doc.numberOfPages) {
        guard let page = doc.page(at: i + 1) else { break }
        let box = page.getBoxRect(.cropBox), turned = page.rotationAngle % 180 != 0
        let size = turned ? CGSize(width: box.height, height: box.width) : box.size
        guard size.width > 0, size.height > 0 else { break }
        let scale = CGFloat(edge) / max(size.width, size.height), w = max(1, Int((size.width * scale).rounded())), h = max(1, Int((size.height * scale).rounded()))
        guard let c = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: space, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue) else { break }
        c.setFillColor(CGColor(red: 1, green: 1, blue: 1, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: w, height: h))
        c.scaleBy(x: scale, y: scale)
        // Its own way to fit a page never makes it larger, so the scale is set before.
        c.concatenate(page.getDrawingTransform(.cropBox, rect: CGRect(origin: .zero, size: size), rotate: 0, preserveAspectRatio: true))
        c.drawPDFPage(page)
        guard let image = c.makeImage(), let file = CGImageDestinationCreateWithURL(URL(fileURLWithPath: "\(text(to))-\(i + 1).jpg") as CFURL, UTType.jpeg.identifier as CFString, 1, nil) else { break }
        CGImageDestinationAddImage(file, image, [kCGImageDestinationLossyCompressionQuality: 0.85] as CFDictionary)
        guard CGImageDestinationFinalize(file) else { break }
        made += 1
    }
    return made
}

@_cdecl("raptra_copy_files") public func raptraCopyFiles(_ paths: UnsafePointer<CChar>?) -> Int32 {
    let all = text(paths).split(separator: "\n").map { NSURL(fileURLWithPath: String($0)) }
    return onMain { NSPasteboard.general.clearContents(); return NSPasteboard.general.writeObjects(all) ? 1 : 0 }
}

@_cdecl("raptra_grey") public func raptraGrey(_ jpeg: UnsafePointer<UInt8>, _ n: Int32, _ x: Int32, _ y: Int32, _ size: Int32, _ to: UnsafeMutablePointer<UInt8>) -> Int32 {
    guard let s = CGImageSourceCreateWithData(Data(bytes: jpeg, count: Int(n)) as CFData, nil), let all = CGImageSourceCreateImageAtIndex(s, 0, nil),
          let part = all.cropping(to: CGRect(x: Int(x), y: Int(y), width: Int(size), height: Int(size))),
          let c = CGContext(data: to, width: Int(size), height: Int(size), bitsPerComponent: 8, bytesPerRow: Int(size), space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return 0 }
    c.draw(part, in: CGRect(x: 0, y: 0, width: Int(size), height: Int(size)))
    return 1
}

@_cdecl("raptra_icon") public func raptraIcon(_ path: UnsafePointer<CChar>?, _ edge: Int32, _ n: UnsafeMutablePointer<Int32>) -> UnsafeMutableRawPointer? {
    let p = text(path), e = Int(edge)
    guard FileManager.default.fileExists(atPath: p), let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: e, pixelsHigh: e, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0),
          let c = NSGraphicsContext(bitmapImageRep: rep) else { return nil }
    let icon = NSWorkspace.shared.icon(forFile: p)
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = c
    c.imageInterpolation = .high
    icon.draw(in: NSRect(x: 0, y: 0, width: e, height: e))
    NSGraphicsContext.restoreGraphicsState()
    return rep.representation(using: .png, properties: [:]).flatMap { give($0, n) }
}
