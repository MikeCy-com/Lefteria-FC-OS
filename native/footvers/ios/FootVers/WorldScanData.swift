import Foundation

struct WorldScanList: Decodable {
    enum Stage: Equatable {
        case queued, processing, ready(Int), insufficient, failed, unavailable
    }

    struct Pending: Identifiable, Decodable {
        let id: UUID
        let state: String
        let created_at: Date
        var reconstruction: String?
        var point_count: Int?
        var tile: Int?
        var registered: Bool?

        var tileNumber: Int? {
            guard let tile, (0..<784).contains(tile) else { return nil }
            return tile + 1
        }

        var placement: Bool? {
            guard tileNumber != nil, case .ready = stage else { return nil }
            return registered
        }

        // An unknown processing status must not take away the withdrawal
        // action. Never present an unsupported count as a successful result.
        var stage: Stage? {
            switch (reconstruction, point_count) {
            case (nil, nil): return nil
            case ("queued", nil): return .queued
            case ("processing", nil): return .processing
            case ("ready", let count?) where (32...4096).contains(count): return .ready(count)
            case ("insufficient", nil): return .insufficient
            case ("failed", nil): return .failed
            default: return .unavailable
            }
        }
    }

    let enabled, can_submit: Bool
    let items: [Pending]
    var can_reconstruct: Bool?
    var can_locate: Bool?

    var valid: Bool {
        items.count <= 2 && Set(items.map(\.id)).count == items.count &&
            items.allSatisfy { $0.state == "pending" }
    }
    // Keep withdrawal and ordinary processing status available even after
    // the much shorter permission to display a map label expires.
    var statusOnly: Self {
        var rows = items
        for index in rows.indices {
            rows[index].tile = nil
            rows[index].registered = nil
        }
        return Self(enabled: enabled, can_submit: can_submit, items: rows,
                    can_reconstruct: can_reconstruct, can_locate: can_locate)
    }

    var accepts: Bool { valid && enabled && can_submit && items.count < 2 }
    var offersReconstruction: Bool { accepts && can_reconstruct == true }
    var offersLocation: Bool { offersReconstruction && can_locate == true }

    func upload(id: UUID, frames: [String], consent: Bool, reconstruct: Bool) -> [String: Any]? {
        guard accepts, consent, frames.count == 3, !items.contains(where: { $0.id == id }),
              !reconstruct || offersReconstruction else { return nil }
        var body: [String: Any] = [
            "id": id.uuidString.lowercased(), "site": "limassol-tsirion", "consent": true, "frames": frames
        ]
        if reconstruct { body["reconstruct"] = true }
        return body
    }

    // Gallery submissions never call this method. A located submission must
    // retain its exact sequence even if the response was lost on a prior try.
    func locatedUpload(id: UUID, shots: [LocatedFrame], consent: Bool, reconstruct: Bool,
                       locationConsent: Bool, now: Int64) -> [String: Any]? {
        guard offersLocation, consent, reconstruct, locationConsent,
              ScanFix.valid(shots.map(\.fix), now: now),
              shots.allSatisfy({ (1...ScanJPEG.maxBytes).contains($0.jpeg.count) }),
              Set(shots.map(\.jpeg)).count == 3,
              var body = upload(id: id, frames: shots.map { $0.jpeg.base64EncodedString() },
                                consent: consent, reconstruct: reconstruct) else { return nil }
        body["location_consent"] = true
        body["fixes"] = shots.map { $0.fix.payload }
        return body
    }
}

struct ScanMapLabel {
    let cell: Int
    let fit: Bool?
    let until: ContinuousClock.Instant

    init?(_ item: WorldScanList.Pending, server: Date, started: ContinuousClock.Instant,
          now: ContinuousClock.Instant) {
        let age = server.timeIntervalSince(item.created_at)
        guard let cell = item.tileNumber, age >= 0, age < 86_400, now >= started else { return nil }
        until = started.advanced(by: .seconds(min(30, 86_400 - age)))
        guard now < until else { return nil }
        self.cell = cell
        fit = item.placement
    }
}

struct LocatedFrame {
    let jpeg: Data
    let fix: ScanFix
}

// The camera clock is monotonic. Establish one epoch offset at session start
// and fail closed on a discontinuity. A tap or completion is only a bound.
struct ScanExposureClock {
    let host: Double
    let epoch: Double

    static func milliseconds(_ seconds: Double) -> Int64? {
        guard seconds.isFinite, seconds > 0, seconds < 253_402_300_800 else { return nil }
        return Int64(floor(seconds * 1000))
    }

    func exposure(at instant: Double, requested: Double, returned: Double, wall: Double) -> Int64? {
        guard host.isFinite, host > 0, requested >= host, instant >= requested, instant <= returned,
              returned - requested <= 20, abs(epoch + (returned - host) - wall) <= 0.5 else { return nil }
        return Self.milliseconds(epoch + (instant - host))
    }
}

struct ScanObservation {
    let latitude, longitude, accuracy: Double
    let observed: Int64
    var east: Double { (longitude - 33.023) * 91_620 }
    var north: Double { (latitude - 34.7013) * 110_940 }

    var precise: Bool {
        accuracy > 0 && accuracy <= 10 && east.isFinite && north.isFinite &&
            abs(east) + accuracy <= 700 && abs(north) + accuracy <= 700
    }

    func usable(started: Int64, at now: Int64) -> Bool {
        precise && started > 0 && observed >= started && observed <= now && now - observed <= 3_000
    }

    func distance(to other: Self) -> Double { hypot(east - other.east, north - other.north) }
    func close(to other: Self) -> Bool { distance(to: other) <= 100 }
}

// Advisory only. A weak baseline can still produce a useful relative model.
// The worker also verifies image geometry before it can estimate placement.
enum ScanPlacementHint {
    case close, aligned, spaced, triangle

    static func assess(_ points: [ScanObservation]) -> Self? {
        guard (2...3).contains(points.count), points.allSatisfy(\.precise),
              let uncertainty = points.map(\.accuracy).max() else { return nil }
        let a = points[0], b = points[1]
        let ab = a.distance(to: b)
        let baseline = max(2, 3 * uncertainty)
        guard ab >= baseline else { return .close }
        guard points.count == 3 else { return .spaced }
        let c = points[2]
        let ac = a.distance(to: c), bc = b.distance(to: c)
        guard min(ac, bc) >= baseline else { return .close }
        let cross = (b.east - a.east) * (c.north - a.north) - (b.north - a.north) * (c.east - a.east)
        let height = abs(cross) / max(ab, ac, bc)
        return height > max(0.75, 2 * uncertainty) ? .triangle : .aligned
    }
}

struct ScanFix {
    let observation: ScanObservation
    let captured: Int64
    var payload: [String: Any] {
        ["latitude": observation.latitude, "longitude": observation.longitude,
         "accuracy_m": observation.accuracy, "observed_ms": observation.observed, "captured_ms": captured]
    }

    init?(_ observation: ScanObservation, started: Int64, captured: Int64, previous: [Self]) {
        guard previous.count < 3, observation.usable(started: started, at: captured),
              previous.allSatisfy({ $0.observation.observed < observation.observed && $0.captured < captured &&
                  captured - $0.captured <= 180_000 && observation.close(to: $0.observation) }) else { return nil }
        self.observation = observation
        self.captured = captured
    }

    static func valid(_ fixes: [Self], now: Int64) -> Bool {
        guard fixes.count == 3, let first = fixes.first, let last = fixes.last, now > 0,
              now - first.observation.observed <= 600_000, last.captured - now <= 30_000 else { return false }
        for (index, fix) in fixes.enumerated() {
            guard Self(fix.observation, started: first.observation.observed,
                       captured: fix.captured, previous: Array(fixes.prefix(index))) != nil else { return false }
        }
        return true
    }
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

// Local video uses one current fix, never an array of positions. ARFrame
// timestamps and the host clock are in monotonic seconds. A callback time
// bounds the age of an exposure and must never be substituted for it.
struct LiveScanTiming {
    let ticket = UUID()
    private let origin: ScanExposureClock
    private let started: Int64
    private(set) var position: ScanObservation?
    private var firstFix: Double?
    private var lastFrame: Double?
    private(set) var tracking = false

    init?(host: Double, wall: Double) {
        guard host.isFinite, host > 0, let start = ScanExposureClock.milliseconds(wall) else { return nil }
        origin = ScanExposureClock(host: host, epoch: wall)
        started = start
    }

    private func milliseconds(_ host: Double) -> Int64? {
        guard host >= origin.host else { return nil }
        return ScanExposureClock.milliseconds(origin.epoch + (host - origin.host))
    }

    func active(host: Double, wall: Double) -> Bool {
        guard let ms = milliseconds(host), host - origin.host < 180,
              abs(origin.epoch + (host - origin.host) - wall) <= 0.5 else { return false }
        guard let firstFix, let position else { return host - origin.host < 30 }
        guard position.usable(started: started, at: ms), tracking || host - firstFix < 20 else { return false }
        if let lastFrame { return host - lastFrame < 1.5 }
        return host - firstFix < 8
    }

    mutating func update(_ fix: ScanObservation, host: Double, wall: Double) -> Bool {
        guard active(host: host, wall: wall), let ms = milliseconds(host),
              fix.usable(started: started, at: ms),
              fix.observed > (position?.observed ?? 0) else { return false }
        if firstFix == nil { firstFix = host }
        position = fix
        return true
    }

    mutating func accept(_ timestamp: Double, ticket generation: UUID, host: Double,
                         wall: Double, normal: Bool) -> Bool {
        guard ticket == generation, active(host: host, wall: wall), let position, let firstFix,
              timestamp >= firstFix, timestamp > (lastFrame ?? 0), timestamp <= host, host - timestamp < 0.5,
              let exposure = milliseconds(timestamp), position.usable(started: started, at: exposure)
        else { return false }
        // An initializing tracker may supply video before it supplies geometry.
        // Once tracking has begun, its loss must end the session.
        guard normal || !tracking else { return false }
        lastFrame = timestamp
        tracking = normal
        return normal
    }
}

struct LiveScanMarker {
    let x, y: Double
    let cell, accuracy: Int

    init?(_ fix: ScanObservation) {
        guard fix.precise else { return nil }
        x = (fix.east + 700) / 1400
        y = (700 - fix.north) / 1400
        cell = Int(floor((fix.north + 700) / 50)) * 28 + Int(floor((fix.east + 700) / 50)) + 1
        accuracy = Int(ceil(fix.accuracy))
    }
}

// Intrinsics refer to the unrotated camera image, which can have a higher
// resolution than the depth map. The world camera looks along local -Z.
struct LiveDepthCamera {
    typealias Point = SIMD3<Float>
    let focal, centre, scale: SIMD2<Float>
    let right, up, back, origin: Point

    func world(x: Int, y: Int, depth: Float, confidence: UInt8) -> Point? {
        guard (1...2).contains(confidence), depth >= 0.25, depth <= 6, x >= 0, y >= 0,
              focal.x > 0, focal.y > 0, focal.x.isFinite, focal.y.isFinite, scale.x > 0, scale.y > 0 else { return nil }
        let u = (Float(x) + 0.5) * scale.x
        let v = (Float(y) + 0.5) * scale.y
        let dx = (u - centre.x) * depth / focal.x
        let dy = (centre.y - v) * depth / focal.y
        let result = origin + right * dx + up * dy - back * depth
        guard result.x.isFinite, result.y.isFinite, result.z.isFinite else { return nil }
        return result
    }
}

// One measured sample per 5 cm cube. Replace older cubes in bounded storage
// as the camera sees new surfaces. No frames, location history or paths.
struct LiveScanCloud {
    typealias Point = SIMD3<Float>
    static let limit = 4096
    private(set) var vertices = [Point]()
    private var cells = [SIMD3<Int32>: Int]()
    private var cursor = 0

    private func key(_ p: Point) -> SIMD3<Int32> {
        SIMD3(Int32(floor(p.x * 20)), Int32(floor(p.y * 20)), Int32(floor(p.z * 20)))
    }

    @discardableResult
    mutating func add(_ p: Point, from camera: Point) -> Bool {
        guard abs(p.x) < 80, abs(p.y) < 80, abs(p.z) < 80 else { return false }
        let d = p - camera
        let distance2 = d.x * d.x + d.y * d.y + d.z * d.z
        guard distance2 >= 0.04, distance2 <= 1600 else { return false }
        let cell = key(p)
        if let existing = cells[cell] {
            vertices[existing] = p
        } else if vertices.count < Self.limit {
            cells[cell] = vertices.count
            vertices.append(p)
        } else {
            cells.removeValue(forKey: key(vertices[cursor]))
            cells[cell] = cursor
            vertices[cursor] = p
            cursor = (cursor + 1) % Self.limit
        }
        return true
    }
}

// The inspection camera orbits the measured model. It has no connection
// to GPS coordinates, which describe the phone's location only.
struct LiveScanProjection {
    private let centre: SIMD3<Float>
    private let radius, sy, cy, sp, cp: Float

    init?(_ vertices: [SIMD3<Float>], yaw: Float, pitch: Float) {
        guard var low = vertices.first, yaw.isFinite, pitch.isFinite else { return nil }
        var high = low
        for p in vertices {
            low = SIMD3(min(low.x, p.x), min(low.y, p.y), min(low.z, p.z))
            high = SIMD3(max(high.x, p.x), max(high.y, p.y), max(high.z, p.z))
        }
        let v = high - low
        centre = (high + low) / 2
        radius = max(0.1, sqrt(v.x * v.x + v.y * v.y + v.z * v.z) / 2)
        sy = sin(yaw)
        cy = cos(yaw)
        sp = sin(pitch)
        cp = cos(pitch)
    }

    func project(_ vertex: SIMD3<Float>) -> SIMD3<Float> {
        let v = (vertex - centre) / radius
        let z = cy * v.z - sy * v.x
        let depth = sp * v.y + cp * z
        let perspective = 3 / (3 - depth)
        return SIMD3((cy * v.x + sy * v.z) * perspective, (cp * v.y - sp * z) * perspective, depth)
    }
}

// Mesh one current depth map only. Every original pixel covered by a
// downsampled quad must support its surface, including interior pixels.
// A gap, low confidence, large edge or depth step leaves an actual hole.
struct LiveScanSurface {
    typealias Point = SIMD3<Float>
    typealias Sample = (depth: Float, confidence: UInt8)
    private(set) var vertices = [Point]()
    private(set) var indices = [UInt16]()

    init?(width: Int, height: Int, camera: LiveDepthCamera, read: (Int, Int) -> Sample) {
        guard (2...512).contains(width), (2...512).contains(height), width * height <= 131_072 else { return nil }
        let step = (max(width, height) - 1 + 31) / 32
        for y in stride(from: 0, to: height - 1, by: step) {
            for x in stride(from: 0, to: width - 1, by: step) {
                let x1 = min(width - 1, x + step), y1 = min(height - 1, y + step)
                let tl = read(x, y), tr = read(x1, y), bl = read(x, y1), br = read(x1, y1)
                guard tl.confidence == 2, tr.confidence == 2, bl.confidence == 2, br.confidence == 2,
                      let a = camera.world(x: x, y: y, depth: tl.depth, confidence: tl.confidence),
                      let b = camera.world(x: x1, y: y, depth: tr.depth, confidence: tr.confidence),
                      let c = camera.world(x: x, y: y1, depth: bl.depth, confidence: bl.confidence),
                      let d = camera.world(x: x1, y: y1, depth: br.depth, confidence: br.confidence),
                      Self.short(a, b), Self.short(a, c), Self.short(b, c), Self.short(b, d), Self.short(c, d)
                else { continue }
                let near = min(tl.depth, tr.depth, bl.depth, br.depth)
                let far = max(tl.depth, tr.depth, bl.depth, br.depth)
                guard far - near <= min(0.10, near * 0.05) else { continue }
                let tolerance = min(0.04, near * 0.02)
                var supported = true
                pixels: for row in y...y1 {
                    let v = Float(row - y) / Float(y1 - y)
                    for column in x...x1 {
                        let s = read(column, row)
                        let u = Float(column - x) / Float(x1 - x)
                        // Test against the same b–c diagonal we draw.
                        let expected: Float
                        if u + v <= 1 {
                            expected = tl.depth + u * (tr.depth - tl.depth) + v * (bl.depth - tl.depth)
                        } else {
                            expected = br.depth + (1 - u) * (bl.depth - br.depth) + (1 - v) * (tr.depth - br.depth)
                        }
                        if s.confidence != 2 || !(0.25...6).contains(s.depth) || !(abs(expected - s.depth) <= tolerance) {
                            supported = false
                            break pixels
                        }
                    }
                }
                guard supported else { continue }
                let i = UInt16(vertices.count)
                vertices.append(contentsOf: [a, b, c, d])
                indices.append(contentsOf: [i, i + 2, i + 1, i + 1, i + 2, i + 3])
            }
        }
        guard !indices.isEmpty else { return nil }
    }

    private static func short(_ a: Point, _ b: Point) -> Bool {
        let v = a - b
        let distance2 = v.x * v.x + v.y * v.y + v.z * v.z
        return distance2 > 0 && distance2 <= 0.0625 // 25 cm maximum edge
    }
}
