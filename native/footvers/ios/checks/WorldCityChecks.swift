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
        boards()
        pair()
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

        var field = CityLens.touchline
        precondition(abs(field.distance - 68) < 0.0001 && !field.flat)
        precondition(field.project(CityPoint(east: -7, north: -25), in: frame) == CGPoint(x: 175, y: 155))
        field.zoom(1.7)
        precondition(field.width == CityLens.touchline.width)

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
        print("FootVers · \(mesh.count) vertices. Scene, projection, fresh billboards, private paired markers and deadlines, 4K crop, JPEG privacy and private reconstruction choices passed.")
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

    static func boards() {
        let now = ContinuousClock.now
        let first = CitySelection.Record(id: UUID(), revision: 1)
        let second = CitySelection.Record(id: UUID(), revision: 2)
        let listing = CitySelection.Record(id: UUID(), revision: 3)
        let campaign = CitySelection.Record(id: UUID(), revision: 4)
        let offer = CitySelection.Offer(campaign: campaign, delivery: UUID())
        func sign(_ venue: CitySelection.Record, _ text: String? = "A", _ item: CitySelection.Offer? = offer,
                  age: Int = 1, duration: Int = 10) -> CitySign {
            CitySign(id: .init(venue: venue, listing: listing, offer: item),
                     name: "Χώρος", copy: text, anchor: CityPoint(east: 40, north: 55),
                     issued: now.advanced(by: .seconds(-age)), until: now.advanced(by: .seconds(duration)))
        }
        let a = sign(first), b = sign(second, "B", .init(campaign: campaign, delivery: UUID()))
        let stale = sign(second, duration: 0)
        let plain = sign(second, nil, nil)
        let invalid = sign(second, " ")
        let deck = CityBoards(a, in: [a, stale, plain, invalid, b], at: now)!
        precondition(deck.index == 0 && deck.count == 2 && deck.selected == a)
        precondition(deck.step(-1) == b && deck.step(1) == b && deck.step(0) == nil)
        precondition(CityBoards(a, in: [a], at: now)?.step(1) == nil)
        precondition(CityBoards(a, in: [a, a], at: now) == nil)
        for replacement in [sign(first, "changed"), sign(first, age: 0),
                            sign(first, "A", .init(campaign: campaign, delivery: UUID())),
                            sign(.init(id: first.id, revision: first.revision + 1)), sign(first, nil, nil)] {
            precondition(CityBoards(a, in: [replacement], at: now) == nil)
        }
        precondition(CityBoards(a, in: [a], at: a.until) == nil)
        precondition(CityBoards(stale, in: [stale], at: now) == nil)
        precondition(CityBoards(plain, in: [plain], at: now) == nil)
    }

    static func pair() {
        let now = ContinuousClock.now
        func instant(_ seconds: Int) -> ContinuousClock.Instant { now.advanced(by: .seconds(seconds)) }
        let sample = PairFreshness(observed: instant(-16), own: instant(25), lease: instant(30),
                                   peer: instant(18), snapshot: instant(22), now: now)!
        precondition(sample.age(at: now) == 16 && sample.age(at: instant(13)) == 29)
        precondition(sample.until == instant(14) && sample.age(at: instant(14)) == nil)
        precondition(PairFreshness(observed: instant(-30), own: instant(40), lease: instant(40),
                                   peer: instant(40), snapshot: instant(40), now: now) == nil)
        for index in 0..<4 {
            var ends = Array(repeating: instant(40), count: 4)
            ends[index] = instant(7)
            let result = PairFreshness(observed: now, own: ends[0], lease: ends[1],
                                       peer: ends[2], snapshot: ends[3], now: now)
            precondition(result?.until == ends[index] && result?.age(at: instant(7)) == nil)
        }
        let screen = CGSize(width: 320, height: 310)
        let me = CityPoint(east: -40, north: 90)
        let peer = CityPoint(east: 120, north: -100)
        let center = CGPoint(x: 160, y: 155)
        let a = PairFocus.me.lens(me: me, peer: peer, in: screen)
        let b = PairFocus.friend.lens(me: me, peer: peer, in: screen)
        let group = PairFocus.together.lens(me: me, peer: peer, in: screen)
        precondition(a.project(me, in: screen) == center && b.project(peer, in: screen) == center)
        let apart = PairMarkers(me: group.project(me, in: screen), peer: group.project(peer, in: screen), in: screen)
        precondition(apart.me != nil && apart.peer != nil && apart.together == nil)
        let short = CGSize(width: 360, height: 140)
        let south = CityPoint(east: -650, north: -660), north = CityPoint(east: 690, north: 670)
        let fitted = PairFocus.together.lens(me: south, peer: north, in: short)
        for point in [south, north] {
            precondition(CGRect(origin: .zero, size: short).contains(fitted.project(point, in: short)!))
        }
        let close = PairMarkers(me: center, peer: center, in: screen)
        precondition(close.together == center && close.me == nil && close.peer == nil)
        let offscreen = PairMarkers(me: center, peer: CGPoint(x: -1, y: 40), in: screen)
        precondition(offscreen.me == center && offscreen.peer == nil && offscreen.together == nil)
        precondition(PairMarkers.initials("  Αντώνης   Κυριάκου ") == "ΑΚ")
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
