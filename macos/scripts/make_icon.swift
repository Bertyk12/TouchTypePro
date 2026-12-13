// Usage: make_icon <out.iconset>   — draws the app icon at all required sizes.
import AppKit

func draw(size: Int) -> Data {
    let s = CGFloat(size)
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size, bitsPerSample: 8,
                               samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB,
                               bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
    let inset = s * 0.055
    let body = NSRect(x: inset, y: inset, width: s - 2 * inset, height: s - 2 * inset)
    let bg = NSBezierPath(roundedRect: body, xRadius: s * 0.225, yRadius: s * 0.225)
    NSGradient(colors: [NSColor(calibratedRed: 0.13, green: 0.15, blue: 0.24, alpha: 1),
                        NSColor(calibratedRed: 0.05, green: 0.06, blue: 0.11, alpha: 1)])!.draw(in: bg, angle: -70)

    // keycap
    let cap = NSRect(x: s * 0.24, y: s * 0.30, width: s * 0.52, height: s * 0.50)
    let capPath = NSBezierPath(roundedRect: cap, xRadius: s * 0.08, yRadius: s * 0.08)
    NSGraphicsContext.saveGraphicsState()
    let sh = NSShadow(); sh.shadowColor = NSColor.black.withAlphaComponent(0.5)
    sh.shadowBlurRadius = s * 0.04; sh.shadowOffset = NSSize(width: 0, height: -s * 0.02); sh.set()
    NSGradient(colors: [NSColor(calibratedWhite: 0.99, alpha: 1), NSColor(calibratedWhite: 0.86, alpha: 1)])!.draw(in: capPath, angle: -90)
    NSGraphicsContext.restoreGraphicsState()
    let font = NSFont(name: "Menlo-Bold", size: s * 0.36) ?? NSFont.boldSystemFont(ofSize: s * 0.36)
    let attrs: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: NSColor(calibratedRed: 0.1, green: 0.12, blue: 0.2, alpha: 1)]
    let str = NSAttributedString(string: "T", attributes: attrs)
    let sz = str.size()
    str.draw(at: NSPoint(x: cap.midX - sz.width / 2, y: cap.midY - sz.height / 2 + s * 0.005))

    // cursor bar + small keys row
    let bar = NSBezierPath(roundedRect: NSRect(x: s * 0.24, y: s * 0.17, width: s * 0.22, height: s * 0.035),
                           xRadius: s * 0.0175, yRadius: s * 0.0175)
    NSColor(calibratedRed: 0.35, green: 0.85, blue: 0.6, alpha: 1).setFill(); bar.fill()
    let dots: [NSColor] = [NSColor(calibratedRed: 0.8, green: 0.7, blue: 1, alpha: 1), NSColor(calibratedRed: 0.6, green: 0.8, blue: 1, alpha: 1),
                           NSColor(calibratedRed: 0.6, green: 1, blue: 0.8, alpha: 1)]
    for (i, c) in dots.enumerated() {
        let r = NSBezierPath(roundedRect: NSRect(x: s * (0.52 + 0.08 * CGFloat(i)), y: s * 0.17, width: s * 0.06, height: s * 0.035),
                             xRadius: s * 0.0175, yRadius: s * 0.0175)
        c.setFill(); r.fill()
    }
    NSGraphicsContext.restoreGraphicsState()
    return rep.representation(using: .png, properties: [:])!
}

let out = CommandLine.arguments[1]
try? FileManager.default.createDirectory(atPath: out, withIntermediateDirectories: true)
for base in [16, 32, 128, 256, 512] {
    try! draw(size: base).write(to: URL(fileURLWithPath: "\(out)/icon_\(base)x\(base).png"))
    try! draw(size: base * 2).write(to: URL(fileURLWithPath: "\(out)/icon_\(base)x\(base)@2x.png"))
}
