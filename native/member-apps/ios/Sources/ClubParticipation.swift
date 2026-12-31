#if !PLAYER_X
import Foundation

/// Reports are per selected player and submitter. The ballot is per account and match.
struct ClubParticipation: Identifiable {
    struct Candidate: Identifiable,Equatable {
        let id,name: String
        let number: Int
        var label: String { number > 0 ? "\(number) · "+name : name }
    }
    struct Score: Equatable {
        let home,away: Int
        var label: String { "\(home) – \(away)" }
    }
    struct Metrics: Equatable {
        let minutes,goals,assists: Int
        let score: Score?
    }
    struct Report: Identifiable,Equatable {
        let id,request: UUID
        let status: String
        let values: Metrics
        var label: String { status == "pending" ? "Σε αναμονή" : status == "approved" ? "Εγκρίθηκε" : "Απορρίφθηκε" }
    }
    struct Winner: Identifiable {
        let member: Candidate
        let votes: Int
        var id: String { member.id }
    }

    let id = UUID()
    let role,match,owner,player,date: String
    let closes: Date
    let open: Bool
    let duration: Int
    let approved: Score?
    let candidates: [Candidate]
    let selected: Candidate
    let vote: Candidate?
    let winners: [Winner]
    let reports: [Report]
    let ambiguous: Set<String>
    private let actor: String
    private let own: Set<String>

    private static func text(_ raw: Any?,_ max: Int = 128) -> String? {
        guard let value = raw as? String, (1...max).contains(value.utf16.count),
              value == value.trimmingCharacters(in:.whitespacesAndNewlines),
              value.rangeOfCharacter(from:.controlCharacters.union(.newlines)) == nil else { return nil }
        return value
    }
    private static func uuid(_ value: Any?) -> UUID? {
        guard let key = text(value,36), let id = UUID(uuidString:key), id.uuidString.lowercased() == key.lowercased(),
              key != "00000000-0000-0000-0000-000000000000" else { return nil }
        return id
    }
    private static func score(_ row: Payload) throws -> Score? {
        if row["home_score"] is NSNull && row["away_score"] is NSNull { return nil }
        guard let home = ClubDay.count(row["home_score"]), home <= 99,
              let away = ClubDay.count(row["away_score"]), away <= 99 else { throw ApiError.transport }
        return Score(home:home,away:away)
    }
    private static func valid(_ minutes: Int,_ goals: Int,_ assists: Int,_ duration: Int) -> Bool {
        (0...duration).contains(minutes) && (0...50).contains(goals) &&
        (0...50).contains(assists) && (minutes > 0 || goals + assists == 0)
    }

    init?(actor: String,role: String,match: String,owner: String,player: String,date: String,page: Record) {
        let fields = page.values
        guard Self.text(actor) != nil, Self.text(player) != nil, Self.text(match) != nil,
              role == "player" || role == "parent", ClubAgenda.owners[owner] != nil, ClubDay.date(date),
              fields["match_id"] as? String == match, fields["organization_id"] as? String == owner,
              let open = ClubAgenda.boolean(fields["open"]), let raw = Self.text(fields["closes_at"],64),
              let duration = ClubDay.count(fields["duration_minutes"]), (1...180).contains(duration),
              let own = fields["own_player_ids"] as? [String], own.count <= 60, own.contains(player),
              Set(own).count == own.count, role == "parent" || own.count == 1,
              let people = fields["candidates"] as? [Payload], people.count <= 60,
              let rows = fields["reports"] as? [Payload], rows.count <= 500,
              let results = fields["winners"] as? [Payload], results.count <= 60, !open || results.isEmpty,
              let previous = fields["my_vote_player_id"], let final = fields["approved_score"] else { return nil }
        let format = ISO8601DateFormatter()
        if raw.contains(".") { format.formatOptions = [.withInternetDateTime,.withFractionalSeconds] }
        guard let closes = format.date(from:raw) else { return nil }
        if final is NSNull { approved = nil }
        else {
            guard let pair = final as? Payload, let value = try? Self.score(pair) else { return nil }
            approved = value
        }

        var candidates = [Candidate](), members = [String:Candidate](), labels = [String:String]()
        var ambiguous = Set<String>()
        for row in people {
            guard let id = Self.text(row["id"]), members[id] == nil, let name = Self.text(row["name"],200),
                  ClubAgenda.boolean(row["number"]) == nil, let number = row["number"] as? Int,
                  (-1...100000).contains(number) else { return nil }
            let member = Candidate(id:id,name:name,number:number)
            let key = ClubAnnouncements.folded(member.label).split(whereSeparator:\.isWhitespace).joined(separator:" ")
            if let other = labels[key] { ambiguous.formUnion([other,id]) }
            labels[key] = id
            candidates.append(member)
            members[id] = member
        }
        guard let selected = members[player], Set(members.keys).isSuperset(of:own) else { return nil }
        if previous is NSNull { vote = nil }
        else {
            guard let key = Self.text(previous), let voted = members[key] else { return nil }
            vote = voted
        }
        var winners = [Winner](), winnersSeen = Set<String>()
        for row in results {
            guard let key = Self.text(row["player_id"]), let member = members[key], winnersSeen.insert(key).inserted,
                  let count = ClubDay.count(row["votes"]), count > 0, winners.isEmpty || winners.first?.votes == count
            else { return nil }
            winners.append(Winner(member:member,votes:count))
        }
        var reports = [Report](), seen = Set<UUID>(), requests = Set<UUID>(), active = Set<String>()
        for row in rows {
            guard let target = Self.text(row["player_id"]), own.contains(target),
                  let id = Self.uuid(row["id"]), seen.insert(id).inserted,
                  let request = Self.uuid(row["request_id"]), requests.insert(request).inserted,
                  let status = row["status"] as? String, ["approved","pending","rejected"].contains(status),
                  status == "rejected" || active.insert(target).inserted else { return nil }
            guard target == player else { continue }
            guard let minutes = ClubDay.count(row["minutes_played"]), let goals = ClubDay.count(row["goals"]),
                  let assists = ClubDay.count(row["assists"]), Self.valid(minutes,goals,assists,duration) else { return nil }
            do {
                let metrics = Metrics(minutes:minutes,goals:goals,assists:assists,score:try Self.score(row))
                reports.append(Report(id:id,request:request,status:status,values:metrics))
            } catch { return nil }
        }
        self.actor = actor
        self.role = role
        self.match = match
        self.owner = owner
        self.player = player
        self.date = date
        self.closes = closes
        self.open = open
        self.duration = duration
        self.own = Set(own)
        self.selected = selected
        self.candidates = candidates
        self.ambiguous = ambiguous
        self.winners = winners
        self.reports = reports
    }

    var available: Bool {
        let remaining = closes.timeIntervalSinceNow
        return open && remaining > 0 && remaining <= 48 * 3600
    }
    var canSubmit: Bool {
        available && !ambiguous.contains(player) && reports.allSatisfy { $0.status == "rejected" }
    }
    func submit(_ minutes: Int,_ goals: Int,_ assists: Int,_ home: Int?,_ away: Int?) -> Edit? {
        guard canSubmit, Self.valid(minutes,goals,assists,duration) else { return nil }
        var pair: Score?
        if home != nil || away != nil {
            guard let home, let away, (0...99).contains(home), (0...99).contains(away) else { return nil }
            pair = Score(home:home,away:away)
            guard approved == nil || pair == approved else { return nil }
        }
        let values = Metrics(minutes:minutes,goals:goals,assists:assists,score:pair)
        return Edit(self,action:"submit",target:selected,values:values)
    }
    func vote(_ id: String) -> Edit? {
        guard available, !ambiguous.contains(id), let member = candidates.first(where:{ $0.id == id }),
              vote != member else { return nil }
        return Edit(self,action:"vote",target:member,values:nil)
    }
    private func sameScope(_ other: ClubParticipation) -> Bool {
        actor == other.actor && role == other.role && match == other.match && owner == other.owner &&
        date == other.date && player == other.player && duration == other.duration && closes == other.closes &&
        own == other.own && candidates == other.candidates && approved == other.approved
    }

    final class Edit: Identifiable {
        let id = UUID()
        let action: String
        let target: Candidate
        let values: Metrics?
        private let before: ClubParticipation
        private enum Phase { case ready,checking,sent,closed }
        private var phase = Phase.ready

        fileprivate init(_ before: ClubParticipation,action: String,target: Candidate,values: Metrics?) {
            self.before = before
            self.action = action
            self.target = target
            self.values = values
        }
        func begin(actor: String,shown: ClubParticipation) -> Bool {
            let valid = phase == .ready && before.actor == actor && before.id == shown.id && before.available
            phase = valid ? .checking : .closed
            return valid
        }
        func claim(actor: String,fresh: ClubParticipation) throws -> Payload {
            guard phase == .checking, before.actor == actor, before.sameScope(fresh), fresh.available,
                  before.reports == fresh.reports, before.vote == fresh.vote else {
                phase = .closed
                throw ApiError.changed
            }
            phase = .sent
            var body: Payload = ["action":action,"player_id":target.id]
            if let values {
                body["request_id"] = id.uuidString.lowercased()
                body["minutes_played"] = values.minutes
                body["goals"] = values.goals
                body["assists"] = values.assists
                if let score = values.score {
                    body["home_score"] = score.home
                    body["away_score"] = score.away
                }
            }
            return body
        }
        func accept(actor: String,saved: ClubParticipation) -> Bool {
            defer { phase = .closed }
            guard phase == .sent, before.actor == actor, before.sameScope(saved) else { return false }
            guard let values else { return saved.vote == target && before.reports == saved.reports }
            guard saved.vote == before.vote, saved.reports.count == before.reports.count + 1,
                  before.reports.allSatisfy({ saved.reports.contains($0) }) else { return false }
            return saved.reports.contains { $0.request == id && $0.status == "pending" && $0.values == values }
        }
    }
}
#endif
