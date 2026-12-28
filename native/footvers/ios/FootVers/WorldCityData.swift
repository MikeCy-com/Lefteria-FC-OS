import Foundation

// Local metric coordinates of the bundled ODbL extract. Never snap a position
// to the edge of the city or infer a location from a missing coordinate.
struct CityPoint: Equatable {
    let east, north: Double

    init(east: Double, north: Double) {
        self.east = east
        self.north = north
    }

    init?(latitude: Double, longitude: Double) {
        let east = (longitude - 33.023) * 91_620
        let north = (latitude - 34.7013) * 110_940
        guard abs(east) <= 700, abs(north) <= 700 else { return nil }
        self.init(east: east, north: north)
    }
}

struct CityMesh {
    let count: Int
    let data: Data
    let colors: Data
    static let maximum = 600_000

    static func bundled() -> Self? {
        guard let file = Bundle.main.url(forResource: "limassol", withExtension: "fvw"),
              let size = try? file.resourceValues(forKeys: [.fileSizeKey]).fileSize,
              size <= 48 + maximum * 16,
              let data = try? Data(contentsOf: file, options: .mappedIfSafe) else { return nil }
        return Self(data)
    }

    init?(_ bytes: Data) {
        guard bytes.count >= 48, bytes.prefix(4).elementsEqual("FVW1".utf8) else { return nil }
        let count = bytes.withUnsafeBytes {
            Int(UInt32(littleEndian: $0.loadUnaligned(fromByteOffset: 4, as: UInt32.self)))
        }
        guard count > 0, count <= Self.maximum, count % 3 == 0,
              bytes.count == 48 + 16 * count else { return nil }
        // SceneKit constant materials use linear RGB. Convert each byte through
        // a single lookup table and avoid a separate node or material per roof.
        let linear: [Float] = (0...255).map { component in
            let v = Float(component) / 255
            return v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4)
        }
        var rgba = [SIMD4<Float>]()
        rgba.reserveCapacity(count)
        let valid = bytes.withUnsafeBytes { (raw: UnsafeRawBufferPointer) -> Bool in
            for (i, expected) in [34.7013, 33.023, 110940, 91620, 700].enumerated() {
                let bits = raw.loadUnaligned(fromByteOffset: 8 + 8 * i, as: UInt64.self)
                guard Double(bitPattern: UInt64(littleEndian: bits)) == expected else { return false }
            }
            for start in stride(from: 48, to: raw.count, by: 16) {
                func component(_ offset: Int) -> Float {
                    Float(bitPattern: UInt32(littleEndian: raw.loadUnaligned(fromByteOffset: start + offset, as: UInt32.self)))
                }
                guard abs(component(0)) <= 701, abs(component(4)) <= 701,
                      (-2...160).contains(component(8)), raw[start + 15] == 255 else { return false }
                rgba.append(SIMD4(linear[Int(raw[start + 12])], linear[Int(raw[start + 13])],
                                  linear[Int(raw[start + 14])], 1))
            }
            return true
        }
        guard valid else { return nil }
        self.count = count
        self.data = bytes
        self.colors = rgba.withUnsafeBytes { Data($0) }
    }
}

// FVU1 stores one unsigned, top-left-origin pair per triangle vertex.
// The atlas and UVs are optional. A mismatch leaves the baked mesh usable.
struct CityTextureCoordinates {
    let pairs: Data

    init?(_ bytes: Data, vertices: Int) {
        guard vertices > 0, vertices <= CityMesh.maximum, vertices % 3 == 0,
              bytes.count == 8 + 4 * vertices, bytes.prefix(4).elementsEqual("FVU1".utf8) else { return nil }
        let declared = bytes.withUnsafeBytes {
            Int(UInt32(littleEndian: $0.loadUnaligned(fromByteOffset: 4, as: UInt32.self)))
        }
        guard declared == vertices else { return nil }
        var values = [SIMD2<Float>]()
        values.reserveCapacity(vertices)
        bytes.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
            func value(_ index: Int) -> Float {
                Float(UInt16(littleEndian: raw.loadUnaligned(fromByteOffset: index, as: UInt16.self))) / 65535
            }
            for i in stride(from: 8, to: raw.count, by: 4) {
                values.append(SIMD2(value(i), value(i + 2)))
            }
        }
        pairs = values.withUnsafeBytes { Data($0) }
    }
}

// One camera model for the native perspective projection and the accessible
// overlay. SwiftUI controls stay at a readable size as the city moves.
struct CityLens: Equatable {
    static let field = 48.0
    var east = -11.0
    var north = -39.0
    var width = 335.0
    var bearing = -Double.pi / 4
    var elevation = 42.0
    var flat = false
    var pitch: Double { (flat ? 90 : elevation) * .pi / 180 }
    var distance: Double { width * 0.5 / tan(Self.field * .pi / 360) }

    mutating func zoom(_ factor: Double) {
        guard factor.isFinite, factor > 0 else { return }
        width = min(2200, max(72, width / factor))
    }

    mutating func rotate(_ angle: Double) {
        guard angle.isFinite else { return }
        bearing = (bearing + angle).truncatingRemainder(dividingBy: 2 * .pi)
    }

    mutating func pan(right: Double, forward: Double) {
        guard right.isFinite, forward.isFinite else { return }
        east = min(700, max(-700, east + right * cos(bearing) + forward * sin(bearing)))
        north = min(700, max(-700, north - right * sin(bearing) + forward * cos(bearing)))
    }

    func project(_ point: CityPoint, in size: CGSize) -> CGPoint? {
        let x = point.east - east
        let y = point.north - north
        let along = x * sin(bearing) + y * cos(bearing)
        let depth = distance + along * cos(pitch)
        guard depth > max(1, distance * 0.06), depth < 5000,
              size.width > 0, size.height > 0 else { return nil }
        let scale = Double(size.width) / width * distance / depth
        let dx = scale * (x * cos(bearing) - y * sin(bearing))
        return CGPoint(x: Double(size.width) / 2 + dx,
                       y: Double(size.height) / 2 - scale * along * sin(pitch))
    }
}

// A sign identifies the exact reviewed placement. Business identity alone
// cannot authorize an ad after a refresh, edit or delivery change.
struct CitySelection: Hashable {
    struct Record: Hashable {
        let id: UUID
        let revision: Int
    }

    struct Offer: Hashable {
        let campaign: Record
        let delivery: UUID
    }

    let venue: Record
    let listing: Record
    let offer: Offer?
}

// Include the pedestal and its footprint in collision checks. Keep controls
// usable even at dense zoom levels. All venues remain accessible in the list.
struct CitySignLayout {
    private let safe: CGRect
    private var reserved: [CGRect]
    static let stalk: CGFloat = 17

    init(_ size: CGSize) {
        safe = CGRect(origin: .zero, size: size).insetBy(dx: 5, dy: 5)
        reserved = [CGRect(x: 0, y: 0, width: 46, height: 46),
                    CGRect(x: size.width - 56, y: 0, width: 56, height: 56)]
    }

    mutating func place(at base: CGPoint, advert: Bool) -> CGRect? {
        let w: CGFloat = advert ? 184 : 124
        let h: CGFloat = advert ? 101 : 46
        let frame = CGRect(x: base.x - w / 2, y: base.y - h - Self.stalk, width: w, height: h)
        let footprint = CGRect(x: frame.minX, y: frame.minY, width: w, height: h + Self.stalk + 4)
        guard base.x.isFinite, base.y.isFinite, safe.contains(footprint),
              !reserved.contains(where: { $0.intersects(footprint) }) else { return nil }
        reserved.append(footprint.insetBy(dx: -6, dy: -6))
        return frame
    }
}
