import Foundation

/// The club service issues the players, intervals and confirmed step. Interpolate only the visible clock.
struct ClubRotation: Identifiable {
    struct Period: Equatable {
        let start,end: Int
        let field,enter,leave: [String]
    }
    let id = UUID()
    let sheet: ClubMatch
    let status: String
    let version,elapsed,duration,step: Int
    let stamp: Date
    let sampled: TimeInterval
    let periods: [Period]
    let players: [String:ClubMatch.Player]
    static func eligible(_ sheet: ClubMatch) -> Bool {
        sheet.role == "coach" && sheet.owner == "lefteria_fc_academy" && !sheet.ambiguousSquad && !sheet.stale && sheet.confirmed &&
        sheet.duration > 0 && sheet.version > 0 && (sheet.state == "selected" || sheet.completed)
    }

    init?(_ data: Record,sheet: ClubMatch,sampled: TimeInterval = ProcessInfo.processInfo.systemUptime) {
        let state = data["status"], raw = data["server_time"]
        let format = ISO8601DateFormatter()
        if raw.contains(".") { format.formatOptions = [.withInternetDateTime,.withFractionalSeconds] }
        guard Self.eligible(sheet), ["ready","running","paused","finished"].contains(state),
              let version = ClubDay.count(data.values["version"]), (1...Int(Int32.max)).contains(version),
              let total = ClubDay.count(data.values["duration_seconds"]), total == sheet.duration*60,
              let seconds = ClubDay.count(data.values["elapsed_seconds"]), seconds <= total,
              raw.count <= 64, let stamp = format.date(from:raw),
              let people = data.values["players"] as? [Payload], people.count == sheet.attendanceOrder.count,
              let blocks = data.values["periods"] as? [Payload], (1...60).contains(blocks.count),
              let step = ClubDay.count(data.values["confirmed_step"]), blocks.indices.contains(step)
        else { return nil }

        // Clock responses lack a match ID. Bind the scoped request to the exact frozen order and roster.
        var roster = [String:ClubMatch.Player]()
        for player in sheet.squad where sheet.present.contains(player.id) { roster[player.id] = player }
        for (row,key) in zip(people,sheet.attendanceOrder) {
            guard let player = roster[key], row["id"] as? String == key, row["name"] as? String == player.name,
                  ClubAgenda.boolean(row["number"]) == nil, row["number"] as? Int == player.number else { return nil }
        }
        let count = min(sheet.format,people.count)
        var plan = [Period](), previous = [String](), start = 0
        for row in blocks {
            guard let from = ClubDay.count(row["start_seconds"]), from == start,
                  let to = ClubDay.count(row["end_seconds"]), to > from, to <= total,
                  let field = row["on_field"] as? [String], field.count == count,
                  Set(field).count == count, sheet.present.isSuperset(of:field),
                  !plan.isEmpty || field == Array(sheet.attendanceOrder.prefix(count)),
                  let enter = row["enter"] as? [String], !enter.isEmpty,
                  let leave = row["leave"] as? [String],
                  enter == field.filter({ !previous.contains($0) }),
                  leave == previous.filter({ !field.contains($0) }) else { return nil }
            plan.append(Period(start:from,end:to,field:field,enter:enter,leave:leave))
            start = to
            previous = field
        }
        guard start == total, plan[step].start <= seconds,
              state != "ready" || (step == 0 && seconds == 0 && version == sheet.version),
              state != "paused" || seconds < total else { return nil }
        self.sheet = sheet
        self.sampled = sampled
        self.stamp = stamp
        status = state
        self.version = version
        elapsed = seconds
        duration = total
        self.step = step
        periods = plan
        players = roster
    }

    var next: Period? { periods.indices.contains(step+1) ? periods[step+1] : nil }
    func seconds(_ now: TimeInterval = ProcessInfo.processInfo.systemUptime) -> Int {
        status == "running" ? elapsed+Int(min(Double(duration-elapsed),max(0,now-sampled))) : elapsed
    }
    func names(_ ids: [String]) -> String { ids.compactMap { players[$0]?.label }.joined(separator:", ") }
    static func time(_ seconds: Int) -> String { String(format:"%02d:%02d",seconds/60,seconds%60) }
    func allows(_ action: String,at: Int,today: String = ClubDay.today()) -> Bool {
        guard version < Int(Int32.max), status != "finished", !sheet.completed || action == "finish" else { return false }
        switch action {
        case "start": return status == "ready" && sheet.state == "selected" && sheet.date == today
        case "pause": return status == "running" && at < duration
        case "resume": return status == "paused" && at < duration
        case "confirm": return status == "running" && at < duration && next.map { at >= $0.start } == true
        case "finish": return status == "running" || status == "paused"
        default: return false
        }
    }

    // A watch can acknowledge a change concurrently. Never reinterpret a tap as consent for the next one.
    func command(_ action: String,fresh: ClubRotation,today: String = ClubDay.today()) -> Payload? {
        guard sheet.sameSheet(fresh.sheet), fresh.periods == periods, fresh.status == status, version == fresh.version,
              step == fresh.step, fresh.elapsed >= elapsed, fresh.allows(action,at:fresh.elapsed,today:today)
        else { return nil }
        var body: Payload = ["action":action,"version":version]
        if action == "confirm" { body["step"] = step+1 }
        return body
    }

    func accepts(_ saved: ClubRotation,action: String) -> Bool {
        let status = ["start":"running","resume":"running","confirm":"running","pause":"paused","finish":"finished"][action]
        return saved.version == version+1 && saved.status == status && saved.elapsed >= elapsed &&
            saved.step == step+(action == "confirm" ? 1:0) && periods == saved.periods && sheet.sameSheet(saved.sheet)
    }
}
