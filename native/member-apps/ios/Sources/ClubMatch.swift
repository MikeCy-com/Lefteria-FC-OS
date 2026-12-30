import Foundation

/// A staff match sheet contains the selected squad and the server's actual attendance only.
struct ClubMatch {
    struct Player: Identifiable,Equatable {
        let id, name: String
        let number: Int
        let starter: Bool
        var label: String { (number > 0 ? "\(number) · " : "") + name }
        func matches(_ query: String) -> Bool {
            let locale = Locale(identifier:"el_CY")
            func fold(_ s: String) -> String {
                s.folding(options:[.diacriticInsensitive],locale:locale).uppercased(with:locale)
            }
            let text = fold(label)
            return fold(query).split(whereSeparator:\.isWhitespace).allSatisfy { text.contains(String($0)) }
        }
    }
    let id, owner, host, date, role, state: String
    let version, duration, format, settingsVersion: Int
    let attendanceOrder: [String]
    let stale, completed, confirmed, ambiguousSquad: Bool
    let squad: [Player]
    let present: Set<String>
    private let selected: Set<String>

    /// Also used for the eligible roster and legacy sheets without lineup fields.
    static func ambiguousIDs(_ players: [(id:String,name:String,number:Int)]) -> Set<String> {
        let groups = Dictionary(grouping:players) { player in
            player.name.folding(options:[.caseInsensitive,.diacriticInsensitive],locale:Locale(identifier:"el_GR"))
                .replacingOccurrences(of:"ς",with:"σ").split(whereSeparator:\.isWhitespace).joined(separator:" ")
        }
        var result = Set<String>()
        for group in groups.values where group.count > 1 {
            if group.contains(where:{ $0.number <= 0 }) || Set(group.map { $0.number }).count != group.count {
                result.formUnion(group.map { $0.id })
            }
        }
        return result
    }

    static func path(_ target: ClubAgenda.ResponseTarget) -> String? {
        let suffix = "/responses?offset=0"
        guard target.kind == "match", target.offset == 0, target.path.hasSuffix(suffix) else { return nil }
        return String(target.path.dropLast(suffix.count)) + "/workspace"
    }

    private static func day() -> DateFormatter {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "Asia/Nicosia")
        f.dateFormat = "yyyy-MM-dd"
        return f
    }

    private static func text(_ raw: Any?, _ limit: Int = 128) -> String? {
        guard let value = raw as? String, !value.isEmpty, value.utf16.count <= limit,
              value.trimmingCharacters(in: .whitespacesAndNewlines) == value,
              value.rangeOfCharacter(from: .controlCharacters) == nil else { return nil }
        return value
    }

    private static func integer(_ raw: Any?, _ range: ClosedRange<Int>) -> Int? {
        guard ClubAgenda.boolean(raw) == nil, let n = raw as? Int, range.contains(n) else { return nil }
        return n
    }

    init?(_ page: Record, id: String, owner: String, date: String, role: String) {
        let academy = owner == "lefteria_fc_academy", day = Self.day()
        guard ClubAgenda.owners[owner] != nil, role == "coach" || role == "management",
              Self.text(page.values["match_id"]) == id, page.values["organization_id"] as? String == owner,
              page["mode"] == (academy ? "grassroots" : "first_team"),
              date.count == 10, let parsed = day.date(from: date), day.string(from: parsed) == date,
              let host = Self.text(page.values["host_id"]),
              let version = Self.integer(page.values["version"],0...1000000),
              let state = page.values["state"] as? String,
              ["draft","selected","submitted","approved","rejected"].contains(state),
              let completed = ClubAgenda.boolean(page.values["completed"]),
              let stale = ClubAgenda.boolean(page.values["roster_stale"]),
              let eligible = page.values["roster"] as? [Payload], eligible.count <= 500,
              let rows = page.values["squad"] as? [Payload], rows.count <= 60,
              let timing = page.values["timing"] as? Payload,
              let frozen = ClubAgenda.boolean(timing["frozen"]) else { return nil }
        self.id = id
        self.owner = owner
        self.host = host
        self.date = date
        self.role = role
        self.version = version
        self.state = state
        self.completed = completed
        self.stale = stale

        var roster: [String:Payload] = [:]
        for row in eligible {
            guard let key = Self.text(row["player_id"]), roster[key] == nil else { return nil }
            roster[key] = row
        }
        var players: [Player] = [], ids = Set<String>(), starters = 0
        for row in rows {
            guard let key = Self.text(row["player_id"]), let member = roster[key], ids.insert(key).inserted,
                  let name = Self.text(member["name"],200),
                  let number = Self.integer(member["number"],-1...100000),
                  let assignment = row["assignment"] as? String,
                  assignment == "starter" || assignment == "reserve" else { return nil }
            let starter = assignment == "starter"
            if starter { starters += 1 }
            players.append(Player(id:key,name:name,number:number,starter:starter))
        }
        guard starters <= 11, !stale || players.isEmpty, version != 0 || state == "draft" && players.isEmpty,
              stale || state == "draft" || starters > 0 && (academy || starters == 11),
              completed || state == "draft" || state == "selected" else { return nil }
        squad = players
        ambiguousSquad = !Self.ambiguousIDs(players.map { ($0.id,$0.name,$0.number) }).isEmpty
        selected = ids

        if timing["settings_version"] is NSNull {
            guard timing["duration_minutes"] is NSNull, timing["players_on_field"] is NSNull else { return nil }
            settingsVersion = 0
            duration = 0
            format = 0
        } else {
            guard let setting = Self.integer(timing["settings_version"],1...1000000),
                  let minutes = Self.integer(timing["duration_minutes"],1...180),
                  let count = Self.integer(timing["players_on_field"],5...11),
                  count % 2 == 1, academy || count == 11 else { return nil }
            settingsVersion = setting
            duration = minutes
            format = count
        }
        if timing["attendance_ids"] is NSNull {
            attendanceOrder = []
            confirmed = false
            present = []
        } else {
            guard academy, frozen, duration > 0, !stale, state != "draft",
                  let marks = timing["attendance_ids"] as? [String], (1...60).contains(marks.count),
                  Set(marks).count == marks.count, ids.isSuperset(of: marks) else { return nil }
            attendanceOrder = marks
            confirmed = true
            present = Set(marks)
        }
    }

    func sameSheet(_ other: ClubMatch) -> Bool {
        id == other.id && host == other.host && owner == other.owner && role == other.role &&
        date == other.date && state == other.state && version == other.version && !stale && !other.stale &&
        completed == other.completed && duration == other.duration && format == other.format &&
        settingsVersion == other.settingsVersion && attendanceOrder == other.attendanceOrder && squad == other.squad
    }

    // Kickoff requires confirmed attendance. Keep all previously confirmed sheets read-only.
    func canEdit(_ now: Date = Date()) -> Bool {
        role == "coach" && owner == "lefteria_fc_academy" && state == "selected" &&
            !ambiguousSquad && !stale && !completed && !confirmed && duration > 0 && (1...999999).contains(version) &&
            Self.day().string(from: now) == date
    }

    // Each verified response owns its review, even when a reload has the same server version.
    private let snapshot = UUID()
    struct Review: Identifiable {
        let id = UUID()
        fileprivate let snapshot: UUID, actor: String, request: Int
        let ids: Set<String>
        let here, away: [Player]
    }

    func review(_ ids: Set<String>, actor: String, request: Int, now: Date = Date()) -> Review? {
        guard !actor.isEmpty, canEdit(now), !ids.isEmpty, selected.isSuperset(of:ids) else { return nil }
        return Review(snapshot:snapshot, actor:actor, request:request, ids:ids,
                      here:squad.filter { ids.contains($0.id) }, away:squad.filter { !ids.contains($0.id) })
    }

    func current(_ review: Review, checked: Set<String>, actor: String, request: Int, now: Date = Date()) -> Bool {
        canEdit(now) && review.snapshot == snapshot && review.actor == actor &&
            review.request == request && review.ids == checked
    }

    func command(_ ids: Set<String>, now: Date = Date()) -> Payload? {
        guard canEdit(now), !ids.isEmpty, selected.isSuperset(of: ids) else { return nil }
        return ["action":"confirm_attendance","expected_version":version,
                "attendance_ids":squad.compactMap { ids.contains($0.id) ? $0.id : nil }]
    }

    // Rotation order is calculated on the server and can differ from squad order.
    func accepts(_ saved: ClubMatch, _ ids: Set<String>) -> Bool {
        !ambiguousSquad && !saved.ambiguousSquad && !confirmed && role == "coach" && saved.role == role && saved.confirmed &&
            saved.version == version + 1 && saved.id == id && saved.owner == owner &&
            saved.host == host && saved.date == date && state == "selected" &&
            saved.state == state && saved.selected == selected && saved.present == ids
    }
}
