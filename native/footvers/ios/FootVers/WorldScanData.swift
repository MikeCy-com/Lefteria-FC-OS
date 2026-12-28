import Foundation

struct WorldScanList: Decodable {
    struct Pending: Identifiable, Decodable {
        let id: UUID
        let state: String
        let created_at: Date
    }

    let enabled, can_submit: Bool
    let items: [Pending]

    var valid: Bool {
        items.count <= 2 && Set(items.map(\.id)).count == items.count &&
            items.allSatisfy { $0.state == "pending" }
    }
    var accepts: Bool { valid && enabled && can_submit && items.count < 2 }
}

// Fit an exact integer 16:9 rectangle inside the decoded, oriented image.
// Always reject undersized originals. Never add detail by upscaling.
struct ScanCrop {
    let source: CGRect
    let width: Int
    let height: Int

    init?(_ w: Int, _ h: Int) {
        guard (2160...16384).contains(w), (2160...16384).contains(h) else { return nil }
        let x = w >= h ? 16 : 9
        let y = w >= h ? 9 : 16
        let unit = min(w / x, h / y)
        guard unit >= 240 else { return nil }
        source = CGRect(x: (w - x * unit) / 2, y: (h - y * unit) / 2, width: x * unit, height: y * unit)
        width = x * 240
        height = y * 240
    }
}

enum ScanJPEG {
    static let maxBytes = 3 * 1024 * 1024

    // ImageIO can attach a colour profile or EXIF even to a fresh bitmap.
    // Copy only JPEG coding segments and entropy-coded data. No APP or comment
    // payload (including thumbnails, GPS, ICC or source-device data) goes out.
    static func withoutMetadata(_ encoded: Data, width: Int, height: Int) -> Data? {
        guard (width == 3840 && height == 2160) || (width == 2160 && height == 3840),
              encoded.count >= 4, encoded.prefix(2).elementsEqual([0xff, 0xd8]) else { return nil }
        return encoded.withUnsafeBytes { (bytes: UnsafeRawBufferPointer) -> Data? in
            var clean = Data([0xff, 0xd8])
            var position = 2
            var dimensions = false, scanned = false
            func word(_ index: Int) -> Int { Int(bytes[index]) * 256 + Int(bytes[index + 1]) }

            while position + 1 < bytes.count {
                guard bytes[position] == 0xff else { return nil }
                while position + 1 < bytes.count && bytes[position + 1] == 0xff { position += 1 }
                guard position + 1 < bytes.count else { return nil }
                let marker = bytes[position + 1]
                if marker == 0xd9 {
                    guard scanned, dimensions, position + 2 == bytes.count, clean.count + 2 <= maxBytes else { return nil }
                    clean.append(contentsOf: [0xff, 0xd9])
                    return clean
                }
                guard position + 4 <= bytes.count else { return nil }
                let count = word(position + 2)
                let end = position + 2 + count
                guard count >= 2, end <= bytes.count else { return nil }
                switch marker {
                case 0xe0...0xef, 0xfe:
                    position = end
                    continue
                case 0xc0, 0xc2:
                    guard !dimensions, count >= 8, bytes[position + 4] == 8,
                          word(position + 5) == height, word(position + 7) == width else { return nil }
                    dimensions = true
                case 0xda:
                    guard dimensions else { return nil }
                    scanned = true
                case 0xc4, 0xdb, 0xdd: break
                default: return nil
                }
                var next = end
                if marker == 0xda {
                    while next + 1 < bytes.count {
                        if bytes[next] != 0xff { next += 1; continue }
                        let code = bytes[next + 1]
                        guard code == 0 || (0xd0...0xd7).contains(code) else { break }
                        next += 2
                    }
                }
                guard clean.count + next - position <= maxBytes else { return nil }
                guard let start = bytes.bindMemory(to: UInt8.self).baseAddress else { return nil }
                clean.append(start.advanced(by: position), count: next - position)
                position = next
            }
            return nil
        }
    }
}
