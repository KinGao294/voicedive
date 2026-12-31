// Draws the background of the installer window, packaging/dmg.tiff, at normal and double size. Run: swift packaging/dmg.swift
// Finder writes the names under the icons in black or white, depending on the Mac's appearance, so the colour behind them is one on which both can be read.
import AppKit

let W: CGFloat = 660, H: CGFloat = 420
func draw(_ k: CGFloat) -> NSBitmapImageRep {
    let r = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(W * k), pixelsHigh: Int(H * k), bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    let g = NSGraphicsContext(bitmapImageRep: r)!, c = g.cgContext; NSGraphicsContext.current = g; c.scaleBy(x: k, y: k)
    func rgb(_ h: Int) -> CGColor { CGColor(srgbRed: CGFloat(h >> 16 & 255) / 255, green: CGFloat(h >> 8 & 255) / 255, blue: CGFloat(h & 255) / 255, alpha: 1) }
    c.drawLinearGradient(CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB)!, colors: [rgb(0x5CC6F0), rgb(0x1F86B8), rgb(0x1F86B8), rgb(0x06305A)] as CFArray, locations: [0, 0.52, 0.74, 1])!, start: CGPoint(x: 0, y: H), end: .zero, options: [])
    func text(_ s: String, _ size: CGFloat, _ w: NSFont.Weight, _ y: CGFloat, _ a: CGFloat) {
        let t = NSAttributedString(string: s, attributes: [.font: NSFont.systemFont(ofSize: size, weight: w), .foregroundColor: NSColor(white: 1, alpha: a)]); t.draw(at: CGPoint(x: (W - t.size().width) / 2, y: H - y - t.size().height))
    }
    text("Say it. Your Mac does it.", 26, .semibold, 38, 1)
    text("Drag VoiceDive onto Applications, then open it  ·  拖进“应用程序”，然后打开", 13.5, .regular, 366, 0.85)
    let y = H - 205; c.setStrokeColor(CGColor(gray: 1, alpha: 0.9)); c.setLineWidth(3.5); c.setLineCap(.round); c.setLineJoin(.round)
    c.move(to: CGPoint(x: 296, y: y)); c.addLine(to: CGPoint(x: 362, y: y)); c.move(to: CGPoint(x: 347, y: y + 15)); c.addLine(to: CGPoint(x: 363, y: y)); c.addLine(to: CGPoint(x: 347, y: y - 15)); c.strokePath()
    let s = r.retagging(with: .sRGB)!; s.size = NSSize(width: W, height: H); return s
}
let out = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appending(path: "dmg.tiff")
try! NSBitmapImageRep.representationOfImageReps(in: [draw(1), draw(2)], using: .tiff, properties: [.compressionMethod: NSBitmapImageRep.TIFFCompression.lzw.rawValue])!.write(to: out)
print("wrote \(out.path)")
