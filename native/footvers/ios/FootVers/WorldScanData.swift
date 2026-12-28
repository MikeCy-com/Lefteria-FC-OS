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
