import Foundation

// Compile with FootVers/{WorldCityData,WorldScanData}.swift. Pass the exact
// bundled limassol.fvw path. No network, private media or device permission.
@main
struct WorldCityChecks {
    static func main() throws {
        let file = URL(fileURLWithPath: CommandLine.arguments[1])
        let bytes = try Data(contentsOf: file)
        guard let mesh = CityMesh(bytes) else { fatalError("Missing or invalid Limassol scene") }
        precondition(bytes.count == 48 + 16 * mesh.count && mesh.colors.count == 16 * mesh.count)
        precondition(mesh.count >= 30 && mesh.count % 3 == 0)
        try texture(file, vertices: mesh.count)
        layout()
        try reconstruction()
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
        precondition(lens.width == 335 && lens.elevation == 42 && lens.bearing == -.pi / 4)
        precondition(lens.project(north, in: frame)!.y < 155)
        precondition(lens.project(north, in: frame)!.x > 175)
        lens.bearing = 0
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
        print("FootVers · \(mesh.count) vertices. Scene, projection, billboards, 4K crop, JPEG privacy and private reconstruction choices passed.")
    }

    static func texture(_ file: URL, vertices: Int) throws {
        let basic = Data("FVU1".utf8) + Data([3, 0, 0, 0, 0, 0, 255, 255, 255, 255, 0, 0, 0, 128, 0, 64])
        guard let uv = CityTextureCoordinates(basic, vertices: 3) else { fatalError("UV decoding failed") }
        let values = uv.pairs.withUnsafeBytes { Array($0.bindMemory(to: Float.self)) }
        let expected: [Float] = [0, 1, 1, 0, Float(32768) / 65535, Float(16384) / 65535]
        precondition(values == expected)
        precondition(CityTextureCoordinates(basic, vertices: 6) == nil)
        precondition(CityTextureCoordinates(Data(basic.dropLast()), vertices: 3) == nil)
        var damaged = basic
        damaged[0] = 0
        precondition(CityTextureCoordinates(damaged, vertices: 3) == nil)
        damaged = basic
        damaged[4] = 6
        precondition(CityTextureCoordinates(damaged, vertices: 3) == nil)
        let sidecar = file.deletingPathExtension().appendingPathExtension("fvu")
        let atlas = file.deletingPathExtension().appendingPathExtension("jpg")
        if FileManager.default.fileExists(atPath: sidecar.path) || FileManager.default.fileExists(atPath: atlas.path) {
            let data = try Data(contentsOf: sidecar)
            let image = try Data(contentsOf: atlas)
            guard let actual = CityTextureCoordinates(data, vertices: vertices) else { fatalError("Asset UV mismatch") }
            precondition(actual.pairs.count == vertices * 8)
            precondition(image.starts(with: [255, 216]) && image.suffix(2).elementsEqual([255, 217]))
            print("Matched FVU1 · \(vertices) pairs and \(image.count) JPEG bytes")
        }
    }

    static func layout() {
        var compact = CitySignLayout(CGSize(width: 280, height: 352))
        precondition(compact.place(at: CGPoint(x: 140, y: 176), advert: true) != nil)
        var layout = CitySignLayout(CGSize(width: 350, height: 350))
        precondition(layout.place(at: CGPoint(x: 70, y: 76), advert: false) == nil)
        precondition(layout.place(at: CGPoint(x: 280, y: 77), advert: false) == nil)
        precondition(layout.place(at: CGPoint(x: 190, y: 40), advert: true) == nil)
        precondition(layout.place(at: CGPoint(x: 175, y: 200), advert: true) != nil)
        precondition(layout.place(at: CGPoint(x: 180, y: 209), advert: false) == nil)
        precondition(layout.place(at: CGPoint(x: 260, y: 300), advert: false) != nil)
        let page = CitySelection.Record(id: UUID(), revision: 1)
        let listing = CitySelection.Record(id: UUID(), revision: 2)
        let campaign = CitySelection.Record(id: UUID(), revision: 3)
        let delivery = UUID()
        let ad = CitySelection.Offer(campaign: campaign, delivery: delivery)
        let ticket = CitySelection(venue: page, listing: listing, offer: ad)
        precondition(ticket != CitySelection(venue: page, listing: listing, offer: nil))
        precondition(ticket != CitySelection(venue: .init(id: page.id, revision: 2), listing: listing, offer: ad))
        precondition(ticket != CitySelection(venue: page, listing: .init(id: listing.id, revision: 3), offer: ad))
        precondition(ticket != CitySelection(venue: page, listing: listing,
                                            offer: .init(campaign: campaign, delivery: UUID())))
        precondition(ticket != CitySelection(venue: page, listing: listing,
            offer: .init(campaign: .init(id: campaign.id, revision: 4), delivery: delivery)))
    }

    static func reconstruction() throws {
        let old = Data(#"{"enabled":true,"can_submit":true,"items":[]}"#.utf8)
        let access = try JSONDecoder().decode(WorldScanList.self, from: old)
        let id = UUID()
        let frames = ["frame1", "frame2", "frame3"]
        precondition(access.accepts && !access.offersReconstruction)
        precondition(access.upload(id: id, frames: frames, consent: true, reconstruct: true) == nil)
        let updated = Data(#"{"enabled":true,"can_submit":true,"can_reconstruct":true,"items":[]}"#.utf8)
        let pilot = try JSONDecoder().decode(WorldScanList.self, from: updated)
        precondition(pilot.offersReconstruction)
        precondition(pilot.upload(id: id, frames: frames, consent: false, reconstruct: true) == nil)
        let regular = pilot.upload(id: id, frames: frames, consent: true, reconstruct: false)
        precondition(regular != nil && regular?["reconstruct"] == nil)
        let opted = pilot.upload(id: id, frames: frames, consent: true, reconstruct: true)
        precondition(opted?["reconstruct"] as? Bool == true)
        precondition(opted?["frames"] as? [String] == frames)
        var item = WorldScanList.Pending(id: id, state: "pending", created_at: .now)
        precondition(item.stage == nil)
        item.reconstruction = "queued"
        precondition(item.stage == .queued)
        item.reconstruction = "processing"
        precondition(item.stage == .processing)
        item.reconstruction = "insufficient"
        precondition(item.stage == .insufficient)
        item.reconstruction = "failed"
        precondition(item.stage == .failed)
        item.reconstruction = "ready"
        precondition(item.stage == .unavailable)
        for count in [31, 32, 4096, 4097] {
            item.point_count = count
            precondition(item.stage == ((32...4096).contains(count) ? .ready(count) : .unavailable))
        }
        let retained = WorldScanList(enabled: false, can_submit: false, items: [item], can_reconstruct: true)
        precondition(retained.valid && !retained.offersReconstruction && retained.items.first?.id == id)
    }
}
