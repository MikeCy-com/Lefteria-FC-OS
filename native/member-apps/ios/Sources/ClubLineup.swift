#if !PLAYER_X
import Foundation

/// A full staff workspace adds selection, positions and team statistics to the
/// attendance sheet. Legacy attendance responses do not need these extra fields.
struct ClubLineup: Identifiable {
    struct Member: Identifiable,Equatable {
        let id,name: String
        let number: Int
        let position,last: String?
        let starts,reserves: Int
        let rank: Int?
        var label: String { (number > 0 ? "\(number) · " : "") + name }
        func matches(_ query: String) -> Bool {
            let text = fold(label)
            return fold(query).split(separator:" ").allSatisfy { text.contains(String($0)) }
        }
    }

    struct Slot: Identifiable,Equatable {
        let id: String
        var starter: Bool
        var position: String?
        var body: Payload {
            ["player_id":id,"assignment":starter ? "starter" : "reserve","position":position as Any? ?? NSNull()]
        }
    }

    struct Stat: Identifiable,Equatable {
        let id: String
        var minutes = 0, goals = 0, assists = 0
        var body: Payload {
            ["player_id":id,"minutes_played":minutes,"goals":goals,"assists":assists]
        }
    }

    let id = UUID()
    let sheet: ClubMatch
    let roster: [Member]
    let members: [String:Member]
    let squad: [Slot]
    let rotationNote, reviewReason: String
    let ambiguous: Set<String>
    private let statistics: [Stat]
    private let frozen: Bool

    var academy: Bool { sheet.owner == "lefteria_fc_academy" }
    var statLines: [Stat] { statistics.isEmpty ? squad.map { Stat(id:$0.id) } : statistics }
    var starterLimit: Int { sheet.format > 0 ? sheet.format : 11 }
    private var writable: Bool {
        !sheet.stale && sheet.version < 1_000_000 && !squad.contains { ambiguous.contains($0.id) }
    }
    var canSelect: Bool {
        writable && sheet.role == "coach" && !sheet.completed && !sheet.confirmed &&
        (sheet.state == "draft" || sheet.state == "selected")
    }
    private var completedSquad: Bool {
        writable && frozen && sheet.completed && !squad.isEmpty
    }
    var canSubmit: Bool {
        completedSquad && sheet.role == "coach" && (sheet.state == "selected" || sheet.state == "rejected")
    }
    var canReview: Bool { completedSquad && sheet.role == "management" && sheet.state == "submitted" }

    private static func fold(_ value: String) -> String {
        value.folding(options:[.caseInsensitive,.diacriticInsensitive],locale:Locale(identifier:"el_GR"))
            .replacingOccurrences(of:"ς",with:"σ").split(whereSeparator:\.isWhitespace).joined(separator:" ")
    }
    static func clean(_ raw: String,limit: Int = 500) -> String? {
        guard raw.rangeOfCharacter(from:.controlCharacters.union(.newlines)) == nil else { return nil }
        let value = raw.trimmingCharacters(in:.whitespaces)
        return value.utf16.count <= limit ? value : nil
    }
    private static func valid(_ value: String,limit: Int) -> Bool {
        !value.isEmpty && clean(value,limit:limit) == value
    }

    init?(sheet: ClubMatch,page: Record) {
        let academy = sheet.owner == "lefteria_fc_academy"
        guard let actual = ClubMatch(page,id:sheet.id,owner:sheet.owner,date:sheet.date,role:sheet.role),
              sheet.sameSheet(actual), let timing = page.values["timing"] as? Payload,
              let frozen = ClubAgenda.boolean(timing["frozen"]), !sheet.completed || frozen,
              let eligible = page.values["roster"] as? [Payload], let slots = page.values["squad"] as? [Payload],
              let lines = page.values["statistics"] as? [Payload], lines.count <= 60,
              let rotation = page.values["rotation_note"] as? String, Self.clean(rotation) == rotation,
              let reason = page.values["review_reason"] as? String, Self.clean(reason) == reason,
              academy || rotation.isEmpty, sheet.state != "rejected" || !reason.isEmpty,
              sheet.state == "rejected" || sheet.state == "approved" || reason.isEmpty
        else { return nil }

        var roster = [Member](), members = [String:Member](), ranks = Set<Int>()
        var names = [String:[Member]]()
        for row in eligible {
            guard let id = row["player_id"] as? String, Self.valid(id,limit:128), members[id] == nil,
                  let name = row["name"] as? String, Self.valid(name,limit:200),
                  ClubAgenda.boolean(row["number"]) == nil, let number = row["number"] as? Int,
                  (-1...100000).contains(number), let starts = ClubDay.count(row["starts"]),
                  let reserves = ClubDay.count(row["reserves"]), let last = row["last_assignment"],
                  last is NSNull || last as? String == "starter" || last as? String == "reserve",
                  let position = row["position"], position is NSNull || (!academy && position is String),
                  let rawRank = row["rotation_rank"] else { return nil }
            let rank = ClubDay.count(rawRank)
            if academy {
                guard let rank, rank > 0, rank <= eligible.count, ranks.insert(rank).inserted else { return nil }
            } else if !(rawRank is NSNull) { return nil }
            let suggested = position as? String
            if let suggested, !Self.valid(suggested,limit:40) { return nil }
            let member = Member(id:id,name:name,number:number,position:suggested,
                                last:last as? String,starts:starts,reserves:reserves,rank:rank)
            roster.append(member)
            members[id] = member
            names[Self.fold(name),default:[]].append(member)
        }
        // Two identical names are safe to distinguish only by distinct, visible shirt numbers.
        var ambiguous = Set<String>()
        for group in names.values where group.count > 1 {
            if group.contains(where:{ $0.number <= 0 }) || Set(group.map(\.number)).count != group.count {
                ambiguous.formUnion(group.map(\.id))
            }
        }
        var squad = [Slot]()
        for (row,player) in zip(slots,sheet.squad) {
            guard let raw = row["position"], raw is NSNull || (!academy && raw is String) else { return nil }
            let position = raw as? String
            if let position, !Self.valid(position,limit:40) { return nil }
            if !academy && player.starter && sheet.state != "draft" && position == nil { return nil }
            squad.append(Slot(id:player.id,starter:player.starter,position:position))
        }
        var stats = [Stat](), recorded = Set<String>()
        let submitted = ["submitted","approved","rejected"].contains(sheet.state)
        guard submitted ? lines.count == squad.count : lines.isEmpty else { return nil }
        for row in lines {
            guard let id = row["player_id"] as? String, recorded.insert(id).inserted,
                  let minutes = ClubDay.count(row["minutes_played"]), let goals = ClubDay.count(row["goals"]),
                  let assists = ClubDay.count(row["assists"]) else { return nil }
            let value = Stat(id:id,minutes:minutes,goals:goals,assists:assists)
            guard Self.valid(value,sheet:sheet) else { return nil }
            stats.append(value)
        }
        if submitted && recorded != Set(squad.map(\.id)) { return nil }
        self.sheet = sheet
        self.roster = roster
        self.members = members
        self.squad = squad
        self.statistics = stats
        self.rotationNote = rotation
        self.reviewReason = reason
        self.ambiguous = ambiguous
        self.frozen = frozen
    }

    func requiresNote(_ rows: [Slot]) -> Bool {
        academy && rows.contains { !$0.starter && members[$0.id]?.last == "reserve" } &&
        rows.contains { $0.starter && members[$0.id]?.last == "starter" }
    }

    /// The server ranks each eligible Academy player by prior starts and playing time.
    /// Only choose among those the coach selected, without submitting the suggestion.
    func fair(_ rows: [Slot]) -> [Slot] {
        guard academy && canSelect else { return rows }
        let order = rows.sorted { (members[$0.id]?.rank ?? Int.max) < (members[$1.id]?.rank ?? Int.max) }
        let count = sheet.format > 0 ? starterLimit : rows.filter(\.starter).count
        let opening = Set(order.prefix(count).map(\.id))
        return rows.map { Slot(id:$0.id,starter:opening.contains($0.id),position:nil) }
    }

    func select(actor: String,squad rows: [Slot],note: String,draft: Bool) -> Edit? {
        guard canSelect, Self.valid(actor,limit:128), rows.count <= 60, let note = Self.clean(note),
              academy || note.isEmpty, Set(rows.map(\.id)).count == rows.count else { return nil }
        let starters = rows.filter(\.starter)
        guard starters.count <= 11 else { return nil }
        for row in rows {
            guard members[row.id] != nil, !ambiguous.contains(row.id) else { return nil }
            if let position = row.position, academy || !Self.valid(position,limit:40) { return nil }
        }
        if !draft {
            guard !starters.isEmpty, !requiresNote(rows) || !note.isEmpty else { return nil }
            if academy {
                guard sheet.format == 0 || starters.count == min(sheet.format,rows.count) else { return nil }
            } else {
                guard starters.count == 11, starters.allSatisfy({ $0.position != nil }) else { return nil }
            }
        }
        return Edit(self,actor:actor,action:draft ? "save_squad" : "select_squad",squad:rows,
                    statistics:[],note:note,reason:"")
    }

    private static func valid(_ value: Stat,sheet: ClubMatch) -> Bool {
        let limit = sheet.confirmed ? (sheet.present.contains(value.id) ? sheet.duration : 0) : 180
        return (0...limit).contains(value.minutes) && (0...50).contains(value.goals) &&
            (0...50).contains(value.assists) && (value.minutes > 0 || value.goals + value.assists == 0)
    }

    func submit(actor: String,statistics rows: [Stat]) -> Edit? {
        guard canSubmit, Self.valid(actor,limit:128), rows.count == squad.count,
              Set(rows.map(\.id)) == Set(squad.map(\.id)), rows.allSatisfy({ Self.valid($0,sheet:sheet) })
        else { return nil }
        return Edit(self,actor:actor,action:"submit_statistics",squad:squad,statistics:rows,note:rotationNote,reason:"")
    }

    func review(actor: String,approve: Bool,checked: Bool,reason: String) -> Edit? {
        guard canReview, checked, Self.valid(actor,limit:128), let value = Self.clean(reason),
              approve ? reason.isEmpty : !value.isEmpty else { return nil }
        return Edit(self,actor:actor,action:approve ? "approve" : "reject",squad:squad,
                    statistics:statistics,note:rotationNote,reason:value)
    }

    private func sameFixture(_ other: ClubLineup) -> Bool {
        sheet.id == other.sheet.id && sheet.owner == other.sheet.owner && sheet.host == other.sheet.host &&
        sheet.date == other.sheet.date && sheet.role == other.sheet.role && sheet.completed == other.sheet.completed &&
        sheet.format == other.sheet.format && sheet.duration == other.sheet.duration &&
        sheet.settingsVersion == other.sheet.settingsVersion && sheet.attendanceOrder == other.sheet.attendanceOrder &&
        roster == other.roster
    }

    /// Keep a private immutable copy of the exact screen the user confirmed.
    /// Every stage, including a failed comparison, consumes the previous stage.
    final class Edit: Identifiable {
        let id = UUID()
        let action: String
        let squad: [Slot]
        let statistics: [Stat]
        let note,reason: String
        private let before: ClubLineup
        private let actor: String
        private enum Phase { case ready,checking,submitted,closed }
        private var phase = Phase.ready

        fileprivate init(_ before: ClubLineup,actor: String,action: String,squad: [Slot],
                         statistics: [Stat],note: String,reason: String) {
            self.before = before
            self.actor = actor
            self.action = action
            self.squad = squad
            self.statistics = statistics
            self.note = note
            self.reason = reason
        }
        func begin(actor: String,shown: ClubLineup) -> Bool {
            guard phase == .ready, self.actor == actor, before.id == shown.id else {
                phase = .closed
                return false
            }
            phase = .checking
            return true
        }
        func claim(actor: String,fresh: ClubLineup) throws -> Payload {
            guard phase == .checking, self.actor == actor, before.sameFixture(fresh),
                  before.sheet.version == fresh.sheet.version, before.sheet.state == fresh.sheet.state,
                  before.frozen == fresh.frozen, before.squad == fresh.squad, before.statistics == fresh.statistics,
                  before.rotationNote == fresh.rotationNote, before.reviewReason == fresh.reviewReason else {
                phase = .closed
                throw ApiError.changed
            }
            phase = .submitted
            var body: Payload = ["action":action,"expected_version":before.sheet.version]
            switch action {
            case "save_squad","select_squad":
                body["squad"] = squad.map(\.body)
                if before.academy { body["rotation_note"] = note }
            case "submit_statistics":
                body["statistics"] = statistics.map(\.body)
            case "reject":
                body["review_reason"] = reason
            case "approve":
                break
            default:
                phase = .closed
                throw ApiError.changed
            }
            return body
        }
        func accept(actor: String,saved: ClubLineup) -> Bool {
            defer { phase = .closed }
            let status: String
            switch action {
            case "save_squad": status = "draft"
            case "select_squad": status = "selected"
            case "submit_statistics": status = "submitted"
            case "approve": status = "approved"
            case "reject": status = "rejected"
            default: return false
            }
            let frozen = before.frozen || (action == "select_squad" && !before.academy)
            return phase == .submitted && self.actor == actor && before.sameFixture(saved) &&
                saved.sheet.version == before.sheet.version + 1 && saved.sheet.state == status &&
                saved.frozen == frozen && saved.squad == squad && saved.statistics == statistics &&
                saved.rotationNote == note && saved.reviewReason == reason
        }
    }
}
#endif
