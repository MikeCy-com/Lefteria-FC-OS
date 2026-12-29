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
        try located()
        liveVideo()
        liveGeometry()
        liveSurface()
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
        print("FootVers · \(mesh.count) vertices. Scene, projection, fresh billboards, private paired markers and deadlines, 4K crop, JPEG privacy and private reconstruction, shot timing, GPS consent, located payloads, live frame expiry, calibrated 3D and measured surface checks passed.")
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

    static func liveVideo() {
        let start = 1_800_000_000_000 as Int64
        let wall = Double(start) / 1000
        func fix(_ ms: Int64, east: Double = 0, north: Double = 0, accuracy: Double = 5) -> ScanObservation {
            ScanObservation(latitude: 34.7013 + north / 110_940, longitude: 33.023 + east / 91_620,
                            accuracy: accuracy, observed: start + ms)
        }
        let marker = LiveScanMarker(fix(0))!
        precondition(marker.x == 0.5 && marker.y == 0.5 && marker.cell == 407 && marker.accuracy == 5)
        precondition(LiveScanMarker(fix(0, east: -680, north: -680))?.cell == 1)
        precondition(LiveScanMarker(fix(0, east: 680, north: 680))?.cell == 784)
        precondition(LiveScanMarker(fix(0, east: 699)) == nil)
        precondition(LiveScanTiming(host: .nan, wall: wall) == nil)
        var live = LiveScanTiming(host: 100, wall: wall)!
        let cycle = live.ticket
        precondition(!live.active(host: 130, wall: wall + 30))
        precondition(!live.accept(100.1, ticket: cycle, host: 100.2, wall: wall + 0.2, normal: true))
        for bad in [fix(-1), fix(260), fix(100, north: 699), fix(100, accuracy: 10.1)] {
            precondition(!live.update(bad, host: 100.25, wall: wall + 0.25))
        }
        precondition(live.update(fix(100), host: 100.25, wall: wall + 0.25))
        precondition(!live.update(fix(100), host: 100.35, wall: wall + 0.35))
        precondition(!live.accept(100.2, ticket: cycle, host: 100.4, wall: wall + 0.4, normal: true))
        precondition(!live.accept(100.3, ticket: cycle, host: 100.5, wall: wall + 0.5, normal: false))
        precondition(live.accept(100.6, ticket: cycle, host: 100.7, wall: wall + 0.7, normal: true))
        precondition(live.tracking)
        for t in [100.6, 100.59, 100.9, Double.nan] {
            precondition(!live.accept(t, ticket: cycle, host: 100.8, wall: wall + 0.8, normal: true))
        }
        precondition(!live.accept(100.75, ticket: cycle, host: 100.8, wall: wall + 0.8, normal: false))
        precondition(!live.accept(100.75, ticket: cycle, host: 101.3, wall: wall + 1.3, normal: true))
        precondition(!live.active(host: 100.8, wall: wall + 1.8))
        precondition(!live.active(host: 102.2, wall: wall + 2.2)) // frozen frame, still fresh GPS
        precondition(live.update(fix(1_000), host: 101.05, wall: wall + 1.05))
        precondition(!live.accept(100.95, ticket: cycle, host: 101.1, wall: wall + 1.1, normal: true))
        for t in [101.5, 102.5, 103.5] {
            precondition(live.accept(t, ticket: cycle, host: t + 0.1, wall: wall + (t - 99.9), normal: true))
        }
        precondition(!live.active(host: 104.01, wall: wall + 4.01)) // fresh video, stale GPS
        precondition(!live.update(fix(4_000), host: 104.01, wall: wall + 4.01))
        var restarted = LiveScanTiming(host: 104, wall: wall + 4)!
        precondition(restarted.position == nil && restarted.ticket != cycle && !restarted.tracking)
        precondition(restarted.update(fix(4_100), host: 104.2, wall: wall + 4.2))
        precondition(!restarted.accept(104.3, ticket: cycle, host: 104.4, wall: wall + 4.4, normal: true))
    }

    static func liveGeometry() {
        let calibration = LiveDepthCamera(focal: SIMD2(200, 200), centre: SIMD2(99, 99),
            scale: SIMD2(2, 2), right: SIMD3(0, 0, -1), up: SIMD3(0, 1, 0),
            back: SIMD3(1, 0, 0), origin: SIMD3(3, 5, 7))
        let p = calibration.world(x: 49, y: 49, depth: 2, confidence: 2)!
        precondition(p == SIMD3<Float>(1, 5, 7))
        precondition(calibration.world(x: 99, y: 24, depth: 2, confidence: 1) == SIMD3<Float>(1, 5.5, 6))
        precondition(calibration.world(x: 99, y: 24, depth: 2, confidence: 0) == nil)
        for bad in [Float.nan, .infinity, -1, 0, 0.1, 6.1] {
            precondition(calibration.world(x: 49, y: 49, depth: bad, confidence: 2) == nil)
        }
        var cloud = LiveScanCloud()
        precondition(!cloud.add(.zero, from: .zero))
        precondition(!cloud.add(SIMD3(.infinity, 1, 0), from: .zero))
        precondition(!cloud.add(SIMD3(41, 0, 0), from: .zero))
        precondition(cloud.add(p, from: .zero) && cloud.add(p, from: .zero))
        precondition(cloud.vertices == [p])
        for i in 0...LiveScanCloud.limit {
            let measured = SIMD3<Float>(Float(i % 100) / 10, Float(i / 100) / 10, -2)
            precondition(cloud.add(measured, from: .zero))
        }
        precondition(cloud.vertices.count == LiveScanCloud.limit && !cloud.vertices.contains(p))
        let ends: [SIMD3<Float>] = [SIMD3(-1, 0, 0), SIMD3(1, 0, 0)]
        let front = LiveScanProjection(ends, yaw: 0, pitch: 0)!
        let side = LiveScanProjection(ends, yaw: .pi / 2, pitch: 0)!
        precondition(front.project(ends[1]).x == 1 && abs(side.project(ends[1]).x) < 0.001)
        precondition(side.project(ends[0]).z > side.project(ends[1]).z)
        cloud = LiveScanCloud()
        precondition(cloud.vertices.isEmpty && LiveScanProjection(cloud.vertices, yaw: 0, pitch: 0) == nil)
    }

    static func liveSurface() {
        let camera = LiveDepthCamera(focal: SIMD2(200, 200), centre: SIMD2(1, 1),
            scale: SIMD2(2, 2), right: SIMD3(1, 0, 0), up: SIMD3(0, 1, 0),
            back: SIMD3(0, 0, 1), origin: SIMD3(0, 0, 0))
        let quad = LiveScanSurface(width: 2, height: 2, camera: camera) { _,_ in (1, 2) }!
        precondition(quad.vertices.count == 4 && quad.indices == [0,2,1,1,2,3])
        precondition(quad.vertices[0] == SIMD3<Float>(0, 0, -1))
        precondition(quad.vertices[3] == SIMD3<Float>(0.01, -0.01, -1))
        precondition(LiveScanSurface(width: 2, height: 2, camera: camera) { _,_ in (1, 1) } == nil)
        precondition(LiveScanSurface(width: 2, height: 2, camera: camera) { x,_ in (x == 0 ? 1 : 2, 2) } == nil)
        let wide = LiveDepthCamera(focal: SIMD2(5, 5), centre: camera.centre, scale: camera.scale,
            right: camera.right, up: camera.up, back: camera.back, origin: camera.origin)
        precondition(LiveScanSurface(width: 2, height: 2, camera: wide) { _,_ in (1, 2) } == nil)
        // Each quad spans 2x2 original pixels here. The hole is between
        // sampled corners, so checking just the four vertices would bridge it.
        for hole in [(Float.nan, UInt8(2)), (0, 2), (1, 0), (1, 1), (2, 2)] {
            let partial = LiveScanSurface(width: 65, height: 3, camera: camera) { x, y in
                x == 1 && y == 1 ? hole : (1, 2)
            }!
            precondition(partial.indices.count == 31 * 6 && partial.vertices.count == 31 * 4)
            precondition(partial.vertices.allSatisfy { $0.x >= 0.02 })
        }
        let bounded = LiveScanSurface(width: 257, height: 257, camera: camera) { _,_ in (1, 2) }!
        precondition(bounded.vertices.count == 4096 && bounded.indices.count == 2048 * 3)
        precondition(bounded.indices.allSatisfy { Int($0) < bounded.vertices.count })
        precondition(LiveScanSurface(width: 512, height: 512, camera: camera) { _,_ in fatalError() } == nil)
    }

    static func located() throws {
        let start: Int64 = 1_800_000_000_000
        let clock = ScanExposureClock(host: 200, epoch: Double(start) / 1000)
        // The shutter opens between the tap and a late completion. Neither
        // bound is an acceptable substitute for the physical timestamp.
        func shutter(_ value: Double, after: Double = 4, jump: Double = 0) -> Int64? {
            clock.exposure(at: value, requested: 201, returned: 200 + after, wall: clock.epoch + after + jump)
        }
        precondition(shutter(201.25) == start + 1250)
        precondition(shutter(200.9) == nil && shutter(204.01) == nil && shutter(.nan) == nil)
        precondition(shutter(202, after: 22) == nil && shutter(202, jump: 1) == nil)
        precondition(ScanExposureClock.milliseconds(.infinity) == nil && ScanExposureClock.milliseconds(-1) == nil)

        func observation(_ offset: Int64, east: Double = 0, north: Double = 0,
                         accuracy: Double = 10) -> ScanObservation {
            ScanObservation(latitude: 34.7013 + north / 110_940, longitude: 33.023 + east / 91_620,
                            accuracy: accuracy, observed: start + offset)
        }
        for error in [0, -1, 10.01, .nan, .infinity] { precondition(!observation(0, accuracy: error).precise) }
        for edge in [-691.0, 691, .nan, .infinity] {
            precondition(!observation(0, east: edge).precise && !observation(0, north: edge).precise)
        }
        precondition(observation(0, east: -689, north: 689).precise)
        // The soft hint changes with horizontal accuracy and the smallest
        // triangle height, including when the longest side is not first.
        let left = observation(0, accuracy: 1), right = observation(2_000, east: 8, accuracy: 1)
        let centre = observation(1_000, east: 4, north: 2.1, accuracy: 1)
        precondition(ScanPlacementHint.assess([left]) == nil)
        precondition(ScanPlacementHint.assess([left, right]) == .spaced)
        precondition(ScanPlacementHint.assess([left, observation(1_000, east: 2.9, accuracy: 0.1)]) == .close)
        precondition(ScanPlacementHint.assess([left, centre, right]) == .triangle)
        precondition(ScanPlacementHint.assess([right, centre, left]) == .triangle)
        precondition(ScanPlacementHint.assess([left, right, observation(3_000, east: 4, north: 1.9, accuracy: 1)]) == .aligned)
        precondition(ScanPlacementHint.assess([left, right, observation(3_000, east: 4, north: 4, accuracy: 3)]) == .close)
        let a0 = observation(0, accuracy: 0.1), a1 = observation(1_000, east: 8, accuracy: 0.1)
        precondition(ScanPlacementHint.assess([a0, observation(1_000, east: 1.9, accuracy: 0.1)]) == .close)
        precondition(ScanPlacementHint.assess([a0, a1, observation(2_000, east: 4, north: 0.74, accuracy: 0.1)]) == .aligned)
        precondition(ScanPlacementHint.assess([a0, a1, observation(2_000, east: 4, north: 0.76, accuracy: 0.1)]) == .triangle)
        precondition(!observation(-1).usable(started: start, at: start))
        precondition(!observation(1).usable(started: start, at: start))
        precondition(!observation(0).usable(started: start, at: start + 3_001))
        func shot(_ data: ScanObservation, _ captured: Int64, _ previous: [ScanFix] = []) -> ScanFix? {
            ScanFix(data, started: start, captured: start + captured, previous: previous)
        }
        let a = shot(observation(0), 3_000)!
        let b = shot(observation(20_000, east: 55), 20_000, [a])!
        let c = shot(observation(182_000, east: 80), 183_000, [a, b])!
        precondition(shot(observation(0), 3_000, [a]) == nil)
        precondition(shot(observation(19_999), 20_001, [a, b]) == nil)
        precondition(shot(observation(2_999), 3_000, [a]) == nil)
        precondition(shot(observation(182_000), 183_001, [a, b]) == nil)
        precondition(shot(observation(182_000, east: 101), 183_000, [a, b]) == nil)
        precondition(ScanPlacementHint.assess([a.observation, b.observation, c.observation]) == .close)
        precondition(ScanFix.valid([a,b,c], now: start + 600_000))
        precondition(!ScanFix.valid([a,b,c], now: start + 600_001))
        precondition(ScanFix.valid([a,b,c], now: start + 153_000))
        precondition(!ScanFix.valid([a,b,c], now: start + 152_999))

        let id = UUID()
        let photos = [a,b,c].enumerated().map { LocatedFrame(jpeg: Data([UInt8($0.offset)]), fix: $0.element) }
        let listing = Data(#"{"enabled":true,"can_submit":true,"can_reconstruct":true,"can_locate":true,"items":[]}"#.utf8)
        let pilot = try JSONDecoder().decode(WorldScanList.self, from: listing)
        func submit(_ list: WorldScanList = pilot, frames: [LocatedFrame] = photos,
                    _ rights: Bool = true, _ process: Bool = true, _ position: Bool = true,
                    at: Int64 = 200_000) -> [String: Any]? {
            list.locatedUpload(id: id, shots: frames, consent: rights, reconstruct: process,
                               locationConsent: position, now: start + at)
        }
        precondition(submit(pilot, false) == nil && submit(pilot, true, false) == nil)
        precondition(submit(pilot, true, true, false) == nil)
        precondition(submit(frames: [photos[0],photos[1]]) == nil && submit(frames: photos.reversed()) == nil)
        precondition(submit(frames: [photos[0],photos[1],LocatedFrame(jpeg: photos[0].jpeg, fix: c)]) == nil)
        precondition(submit(at: 600_001) == nil)
        precondition(submit(.init(enabled: true, can_submit: true, items: [], can_reconstruct: true)) == nil)
        precondition(submit(.init(enabled: false, can_submit: true, items: [], can_reconstruct: true, can_locate: true)) == nil)
        precondition(submit(.init(enabled: true, can_submit: false, items: [], can_reconstruct: true, can_locate: true)) == nil)
        precondition(submit(.init(enabled: true, can_submit: true, items: [], can_reconstruct: false, can_locate: true)) == nil)
        let body = submit()!
        let encoded = try JSONSerialization.data(withJSONObject: body, options: .sortedKeys)
        let replay = try JSONSerialization.data(withJSONObject: submit(at: 599_999)!, options: .sortedKeys)
        precondition(encoded == replay && body["id"] as? String == id.uuidString.lowercased())
        precondition(body["location_consent"] as? Bool == true && body["reconstruct"] as? Bool == true)
        precondition(body["frames"] as? [String] == ["AA==","AQ==","Ag=="])
        let fixes = body["fixes"] as! [[String:Any]]
        precondition(fixes.compactMap { $0["captured_ms"] as? Int64 } == [a,b,c].map(\.captured))
        precondition(fixes.compactMap { $0["observed_ms"] as? Int64 } == [a,b,c].map(\.observation.observed))
        precondition(fixes.compactMap { $0["longitude"] as? Double } == [a,b,c].map(\.observation.longitude))
        precondition(Set(fixes[0].keys) == ["latitude", "longitude", "accuracy_m", "observed_ms", "captured_ms"])
        let gallery = pilot.upload(id: UUID(), frames: ["a","b","c"], consent: true, reconstruct: true)!
        precondition(Set(gallery.keys) == ["id","site","consent","reconstruct","frames"])

        var item = WorldScanList.Pending(id: id, state: "pending", created_at: .now, reconstruction: "queued",
                                         tile: 0, registered: true)
        precondition(item.tileNumber == 1 && item.placement == nil)
        item.reconstruction = "ready"
        item.point_count = 64
        precondition(item.placement == true)
        item.tile = 783
        item.registered = false
        precondition(item.tileNumber == 784 && item.placement == false)
        let retained = WorldScanList(enabled: true, can_submit: false, items: [item],
                                     can_reconstruct: false, can_locate: false).statusOnly
        precondition(retained.items.first?.id == id && retained.items.first?.stage == .ready(64))
        precondition(retained.items.first?.tile == nil && retained.items.first?.registered == nil)
        let received = ContinuousClock.now
        func label(age: TimeInterval, elapsed: Int = 0) -> ScanMapLabel? {
            ScanMapLabel(item, server: item.created_at.addingTimeInterval(age), started: received,
                         now: received.advanced(by: .seconds(elapsed)))
        }
        precondition(label(age: -1) == nil && label(age: 86_400) == nil)
        precondition(label(age: 300, elapsed: 29)?.cell == 784 && label(age: 300, elapsed: 30) == nil)
        precondition(label(age: 86_398)?.until == received.advanced(by: .seconds(2)))
        precondition(label(age: 86_398, elapsed: 1)?.fit == false && label(age: 86_398, elapsed: 2) == nil)
        for outOfRange in [-1,784] {
            item.tile = outOfRange
            precondition(item.tileNumber == nil && item.placement == nil)
        }
        precondition(submit(.init(enabled: true, can_submit: true, items: [item],
                                  can_reconstruct: true, can_locate: true)) == nil)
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
