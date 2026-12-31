#if !PLAYER_X
import Foundation

/// One published Academy session. Uptime interpolates the display between authoritative server reads.
struct ClubTraining: Identifiable {
    struct Step: Equatable {
        let title,kind: String
        let duration: Int
        var label: String { kind == "recovery" ? "Αποθεραπεία" : "Άσκηση" }
    }

    let id = UUID()
    let steps: [Step]
    let status: String
    let version,step,elapsed,total: Int
    let sampled: TimeInterval
    var current: Step { steps[step] }
    var next: Step? { step+1 < steps.count ? steps[step+1] : nil }

    init?(_ page: Record,sampled: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        guard sampled.isFinite, sampled >= 0,
              let status = page.values["status"] as? String,
              ["ready","running","paused","break","finished"].contains(status),
              let version = ClubDay.count(page.values["version"]), version > 0,
              let elapsed = ClubDay.count(page.values["elapsed_seconds"]),
              let step = ClubDay.count(page.values["step"]),
              let raw = page.values["steps"] as? [Payload], (1...24).contains(raw.count),
              raw.indices.contains(step) else { return nil }
        var steps = [Step](), total = 0
        for row in raw {
            guard let title = row["title"] as? String, (1...180).contains(title.unicodeScalars.count),
                  title.trimmingCharacters(in:.whitespacesAndNewlines) == title,
                  title.rangeOfCharacter(from:.controlCharacters.union(.newlines)) == nil,
                  let kind = row["kind"] as? String, ["drill","recovery"].contains(kind),
                  let duration = ClubDay.count(row["duration_seconds"]),
                  (60...7200).contains(duration), duration % 60 == 0 else { return nil }
            total += duration
            steps.append(Step(title:title,kind:kind,duration:duration))
        }
        guard total <= 14400, elapsed <= steps[step].duration,
              status != "ready" || (step == 0 && elapsed == 0),
              !["running","paused"].contains(status) || elapsed < steps[step].duration else { return nil }
        self.sampled = sampled
        self.status = status
        self.version = version
        self.elapsed = elapsed
        self.step = step
        self.total = total
        self.steps = steps
    }

    func seconds(_ now: TimeInterval = ProcessInfo.processInfo.systemUptime) -> Int {
        guard status == "running", now.isFinite else { return elapsed }
        return elapsed + Int(min(Double(current.duration-elapsed),max(0,now-sampled)))
    }
    static func time(_ remaining: Int) -> String {
        String(format:"%02d:%02d",remaining/60,remaining%60)
    }
    func allows(_ action: String) -> Bool {
        guard version < Int(Int32.max), status != "finished" else { return false }
        switch action {
        case "start": return status == "ready"
        case "pause": return status == "running"
        case "resume": return status == "paused"
        case "next","skip","finish": return status != "ready"
        default: return false
        }
    }
    private func advanced(_ value: Int) -> Bool {
        status == "running" ? value >= elapsed : value == elapsed
    }
    // A read can move to a break. A paired watch can start a different drill.
    // The original tap does not authorize either new state.
    func command(_ action: String,fresh: ClubTraining) -> Payload? {
        guard allows(action), version == fresh.version, step == fresh.step, status == fresh.status,
              steps == fresh.steps, advanced(fresh.elapsed) else { return nil }
        return ["action":action,"version":version]
    }
    func accepts(_ saved: ClubTraining,action: String) -> Bool {
        guard allows(action), saved.version == version+1, steps == saved.steps else { return false }
        if action == "skip" || (action == "next" && status == "break") {
            if next != nil { return saved.step == step+1 && saved.status == "running" && saved.elapsed == 0 }
            return saved.step == step && saved.status == "finished" && advanced(saved.elapsed)
        }
        let expected: String
        switch action {
        case "start","resume": expected = "running"
        case "pause": expected = "paused"
        case "next": expected = "break"
        case "finish": expected = "finished"
        default: return false
        }
        return saved.step == step && saved.status == expected && advanced(saved.elapsed)
    }

    /// Only the status of the selected event is returned to the phone.
    struct Watch: Identifiable {
        let id = UUID()
        let paired: Bool
        let expires: Date?
        // Foundation can round two distinct PostgreSQL timestamps to the same millisecond.
        private let stamp: String?

        init?(_ page: Record,now: Date = Date()) {
            guard let paired = ClubAgenda.boolean(page.values["paired"]),
                  let raw = page.values["expires_at"] else { return nil }
            self.paired = paired
            if paired {
                guard let stamp = raw as? String, stamp.utf8.count <= 64,
                      stamp.range(of:#"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,9})?(Z|[+-][0-9]{2}:[0-9]{2})\z"#,
                                  options:.regularExpression) != nil else { return nil }
                let format = ISO8601DateFormatter()
                if stamp.contains(".") { format.formatOptions = [.withInternetDateTime,.withFractionalSeconds] }
                guard let date = format.date(from:stamp) else { return nil }
                self.stamp = stamp
                expires = date
            } else {
                guard raw is NSNull else { return nil }
                stamp = nil
                expires = nil
            }
            guard valid(now) else { return nil }
        }
        func valid(_ now: Date = Date()) -> Bool {
            guard let expires else { return !paired }
            return expires > now && expires.timeIntervalSince(now) <= 4*3600
        }
        static func normalize(_ raw: String) -> String? {
            guard raw.utf8.count <= 29,
                  raw.range(of:#"\A(?:[0-9A-Fa-f]{24}|[0-9A-Fa-f]{4}(?:[ -][0-9A-Fa-f]{4}){5})\z"#,
                            options:.regularExpression) != nil else { return nil }
            return raw.replacingOccurrences(of:" ",with:"").replacingOccurrences(of:"-",with:"").lowercased()
        }
        func command(_ action: String,code: String?,fresh: Watch,canPair: Bool) -> Payload? {
            guard valid(), paired == fresh.paired, stamp == fresh.stamp else { return nil }
            if action == "pair", canPair, let code, let normalized = Self.normalize(code) {
                return ["action":action,"code":normalized]
            }
            guard action == "revoke", paired, code == nil else { return nil }
            return ["action":action]
        }
        func accepts(_ saved: Watch,action: String) -> Bool {
            saved.valid() && (action == "pair" ? saved.paired : action == "revoke" && paired && !saved.paired)
        }
    }
}
#endif
