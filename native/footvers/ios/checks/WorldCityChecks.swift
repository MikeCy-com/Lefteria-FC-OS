import Foundation

// Compile with FootVers/{WorldCityData,WorldScanData}.swift. Pass the exact
// bundled limassol.fvw path. No network, private media or device permission.
@main
struct WorldCityChecks {
    static func main() throws {
        let bytes = try Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[1]))
        guard let mesh = CityMesh(bytes) else { fatalError("Missing or invalid Limassol scene") }
        precondition(bytes.count == 48 + 16 * mesh.count && mesh.colors.count == 16 * mesh.count)
        precondition(mesh.count >= 30 && mesh.count % 3 == 0)
        var broken = Data(bytes.prefix(96))
        broken.replaceSubrange(4..<8, with: [3, 0, 0, 0])
        precondition(CityMesh(broken) != nil)
        for (byte, pattern) in [(0, [0]), (4, [4]), (8, [255]), (48, [0, 0, 128, 127]),
                                (52, [0, 0, 192, 127]), (56, [0, 0, 128, 68]), (63, [0])] {
            var damaged = broken
            damaged.replaceSubrange(byte..<(byte + pattern.count), with: pattern.map(UInt8.init))
            precondition(CityMesh(damaged) == nil)
        }
        broken.removeLast()
        precondition(CityMesh(broken) == nil)
        precondition(CityPoint(latitude: 34.7013, longitude: 33.023) == CityPoint(east: 0, north: 0))
        precondition(CityPoint(latitude: 34.712, longitude: 33.023) == nil)
        precondition(CityPoint(latitude: .nan, longitude: 33.023) == nil)

        var lens = CityLens()
        let frame = CGSize(width: 350, height: 310)
        let pitch = CityPoint(east: -11, north: -39)
        precondition(lens.project(pitch, in: frame) == CGPoint(x: 175, y: 155))
        let north = CityPoint(east: -11, north: -14)
        precondition(lens.project(north, in: frame)!.y < 155)
        lens.rotate(.pi / 2)
        precondition(lens.project(north, in: frame)!.x < 175)
        lens.pan(right: 20, forward: 10)
        precondition(abs(lens.north + 59) < 0.001 && abs(lens.east + 1) < 0.001)
        lens.zoom(100)
        precondition(lens.width == 72)
        lens.zoom(0.0001)
        precondition(lens.width == 2200)
        lens.zoom(.nan)
        precondition(lens.width == 2200)
        lens.pan(right: 5000, forward: 5000)
        precondition(lens.east == 700 && lens.north == -700)

        let landscape = ScanCrop(4032, 3024)!
        precondition(landscape.source == CGRect(x: 0, y: 378, width: 4032, height: 2268))
        precondition(landscape.width == 3840 && landscape.height == 2160)
        let portrait = ScanCrop(2160, 3840)!
        precondition(portrait.width == 2160 && portrait.height == 3840)
        precondition(ScanCrop(3839, 2160) == nil && ScanCrop(4000, 2159) == nil && ScanCrop(8192, 16385) == nil)

        // Exercise the post-encoding segment filter, including a stuffed FF and
        // a restart marker. The ImageIO codec itself requires the device check.
        let start = Data([255, 216])
        let coding = Data([255, 192, 0, 8, 8, 8, 112, 15, 0, 3, 255, 218, 0, 2, 9, 255, 0, 255, 208, 1])
        let end = Data([255, 217])
        let expected = start + coding + end
        func strip(_ photo: Data) -> Data? {
            ScanJPEG.withoutMetadata(photo, width: 3840, height: 2160)
        }
        for marker in (224...239).map(UInt8.init) + [254] {
            let metadata = Data([255, marker, 0, 6, 71, 80, 83, 0])
            precondition(strip(start + metadata + coding + metadata + end) == expected)
        }
        precondition(strip(expected + Data([0])) == nil && strip(start + coding) == nil)
        precondition(ScanJPEG.withoutMetadata(expected, width: 2160, height: 3840) == nil)
        precondition(strip(start + Data([255, 225, 0, 1]) + coding + end) == nil)
        precondition(strip(start + coding + Data(repeating: 1, count: ScanJPEG.maxBytes) + end) == nil)
        let item = WorldScanList.Pending(id: UUID(), state: "pending", created_at: .now)
        precondition(WorldScanList(enabled: true, can_submit: true, items: [item]).accepts)
        precondition(!WorldScanList(enabled: false, can_submit: true, items: [item]).accepts)
        precondition(!WorldScanList(enabled: true, can_submit: false, items: []).accepts)
        precondition(!WorldScanList(enabled: true, can_submit: true, items: [item, item]).valid)
        print("FootVers · \(mesh.count) vertices. Scene, projection, bounds, 4K crop, JPEG privacy and scan gate checks passed.")
    }
}
