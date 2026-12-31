import Foundation

/// A family report and a player's private inbox use different scopes and response shapes.
enum ClubReports {
    private static func text(_ value: Any?,_ limit: Int) throws -> String {
        guard let raw = value as? String, raw.utf16.count <= limit,
              !raw.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
              raw.rangeOfCharacter(from:.controlCharacters) == nil else { throw ApiError.transport }
        return raw
    }
    private static func uuid(_ value: Any?) throws -> UUID {
        let raw = try text(value,36)
        guard let id = UUID(uuidString:raw), id.uuidString.lowercased() == raw.lowercased(),
              raw != "00000000-0000-0000-0000-000000000000" else { throw ApiError.transport }
        return id
    }
    private static func segment(_ id: String) -> String? {
        guard (1...128).contains(id.utf16.count), id == id.trimmingCharacters(in:.whitespacesAndNewlines),
              id != ".", !id.contains(".."), !id.contains("/"), !id.contains("\\"),
              id.rangeOfCharacter(from:.controlCharacters) == nil else { return nil }
        return id.addingPercentEncoding(withAllowedCharacters:.alphanumerics.union(CharacterSet(charactersIn:"-._~")))
    }
    static func notesPath(_ role: String,player: String,owner: String,offset: Int) -> String? {
        guard ClubAgenda.owners[owner] != nil, let id = segment(player) else { return nil }
        if role == "parent", offset == 0 { return "/api/mobile/family/children/"+id+"/training-progress" }
        if role == "player", (0...10000).contains(offset), offset % 20 == 0 {
            return "/api/mobile/player/coach-feedback?offset=\(offset)"
        }
        return nil
    }
    struct Note: Identifiable {
        let id: UUID
        let author,body: String
        let sent: Date
    }
    static func notes(_ data: Record,role: String,player: String,owner: String,offset: Int) throws -> [Note] {
        let family = role == "parent"
        guard notesPath(role,player:player,owner:owner,offset:offset) != nil,
              let rows = data.values[family ? "coach_reports" : "items"] as? [Payload], rows.count <= 20 else {
            throw ApiError.transport
        }
        if family {
            guard data["player_id"] == player, data["organization_id"] == owner,
                  let eligible = ClubAgenda.boolean(data.values["training_hub_eligible"]),
                  !eligible || owner == "lefteria_fc_academy" else { throw ApiError.changed }
        }
        var seen = Set<UUID>()
        let format = ISO8601DateFormatter()
        return try rows.map { row in
            let id = try uuid(row["id"])
            let body: String
            if family {
                guard let published = row["text"] as? String, ClubCoachFeedback.validReport(published)
                else { throw ApiError.transport }
                body = published
            } else {
                body = try text(row["message"],1600)
            }
            let raw = try text(row[family ? "published_at" : "sent_at"],64)
            format.formatOptions = raw.contains(".") ? [.withInternetDateTime,.withFractionalSeconds] : [.withInternetDateTime]
            guard seen.insert(id).inserted, let sent = format.date(from:raw),
                  family || (row["organization_id"] as? String == owner && body.utf16.count >= 30)
            else { throw ApiError.transport }
            let name = family ? "Αναφορά προπονητή" : try text(row["coach_name"],200)
            return Note(id:id,author:name,body:body,sent:sent)
        }
    }

    struct Game: Identifiable,Equatable {
        let id,owner,title,day,path: String
    }
    static func games(_ rows: [Record],month: String,role: String,scope: ClubWorkspace?,filter: String?) throws -> [Game] {
        guard rows.count <= 200, role == "coach" || (role == "management" && scope?.requiresSelection == false)
        else { throw ApiError.denied }
        var games = [Game](), seen = Set<String>()
        for item in rows {
            let owner = item["organization_id"]
            guard ClubAgenda.owners[owner] != nil, role == "coach" || scope?.allows(owner) == true,
                  let cancelled = ClubAgenda.boolean(item.values["is_cancelled"]) else { throw ApiError.denied }
            guard !cancelled, filter == nil || filter == owner, ClubDay.finished(item) else { continue }
            let key = item["id"], day = item["date"]
            guard let safe = segment(key), seen.insert(key).inserted,
                  ClubDay.date(day), day.hasPrefix(month+"-") else { throw ApiError.transport }
            games.append(Game(id:key,owner:owner,title:try text(item.values["title"],512),day:day,
                              path:"/api/mobile/calendar/match/"+safe+"/matchday/staff"))
        }
        return games.sorted { $0.day > $1.day }
    }
    static func next(_ page: Record,offset: Int) throws -> Int? {
        guard (0...100000).contains(offset), offset % 200 == 0,
              let cursor = page.values["next_offset"] else { throw ApiError.transport }
        if cursor is NSNull { return nil }
        guard let n = ClubDay.count(cursor), n == offset+200, n <= 100000,
              page.rows("items").count == 200 else { throw ApiError.transport }
        return n
    }

    struct Line: Identifiable,Equatable {
        let id: UUID
        let player,name,status: String
        let minutes,goals,assists: Int
        let proposed,reason: String
        let hasScore,hasReason: Bool
        var pending: Bool { status == "pending" }
        var label: String { pending ? "Σε αναμονή" : status == "approved" ? "Εγκρίθηκε" : "Απορρίφθηκε" }

        func sameReport(_ other: Line) -> Bool {
            id == other.id && player == other.player && name == other.name &&
            minutes == other.minutes && goals == other.goals && assists == other.assists &&
            proposed == other.proposed && hasScore && other.hasScore
        }
    }

    /// Distinguish two explicit nulls (unopened) from missing or inconsistent data.
    struct Window: Equatable {
        let finished,closes: Date?
        static func read(_ page: Record) -> Window? {
            guard let start = page.values["finished_at"], let end = page.values["closes_at"] else { return nil }
            if start is NSNull, end is NSNull { return Window(finished:nil,closes:nil) }
            func stamp(_ value: Any) -> Date? {
                guard let text = value as? String else { return nil }
                let format = ISO8601DateFormatter()
                format.formatOptions = text.contains(".") ? [.withInternetDateTime,.withFractionalSeconds] : [.withInternetDateTime]
                return format.date(from:text)
            }
            guard let first = stamp(start), let last = stamp(end), last == first.addingTimeInterval(172800) else { return nil }
            return Window(finished:first,closes:last)
        }
        static func propose(day: String,time: String,now: Date = Date()) -> Window? {
            let f = DateFormatter()
            f.timeZone = TimeZone(identifier:"Asia/Nicosia")
            f.locale = Locale(identifier:"en_US_POSIX")
            f.dateFormat = "yyyy-MM-dd HH:mm"
            let raw = day+" "+time
            guard time.utf8.count == 5, let date = f.date(from:raw), f.string(from:date) == raw,
                  f.string(from:date.addingTimeInterval(3600)) != raw,
                  f.string(from:date.addingTimeInterval(-3600)) != raw,
                  date <= now, now < date.addingTimeInterval(172800) else { return nil }
            return Window(finished:date,closes:date.addingTimeInterval(172800))
        }
        func accepts(_ reply: Record,game: Game) -> Bool {
            finished != nil && reply["match_id"] == game.id && Self.read(reply) == self
        }
    }

    struct Review {
        let snapshot = UUID()
        let game: Game
        let host: String?
        let approved: String
        let hasApprovedScore: Bool
        let lines: [Line]
        let ambiguous,approvedPlayers: Set<String>
        let window: Window?
        func unopened(now: Date = Date()) -> Bool {
            host != nil && hasApprovedScore && approved.isEmpty && lines.isEmpty &&
                window != nil && window?.finished == nil && game.owner == "lefteria_fc_academy" &&
                game.day <= ClubDay.today(now) && game.day >= ClubDay.today(now.addingTimeInterval(-172800))
        }
        var pending: Int { lines.filter(\.pending).count }

        func canReview(_ line: Line) -> Bool {
            host != nil && hasApprovedScore && line.pending && line.hasScore && line.hasReason &&
            line.reason.isEmpty && !ambiguous.contains(line.player)
        }

        func canApprove(_ line: Line) -> Bool {
            canReview(line) && !approvedPlayers.contains(line.player) &&
            (line.proposed.isEmpty || approved.isEmpty || approved == line.proposed)
        }
    }

    // Missing score fields on older servers permit reading only. A pair of
    // explicit nulls means no proposed score. An actual 0–0 is a result.
    private static func score(_ row: Payload) throws -> String {
        let home = row["home_score"], away = row["away_score"]
        if (home == nil && away == nil) || (home is NSNull && away is NSNull) { return "" }
        guard let h = ClubDay.count(home), let a = ClubDay.count(away), h <= 99, a <= 99
        else { throw ApiError.transport }
        return "\(h) – \(a)"
    }

    static func read(_ data: Record,game: Game) throws -> Review {
        guard data["match_id"] == game.id, data["organization_id"] == game.owner,
              let rows = data.values["reports"] as? [Payload], rows.count <= 5000 else { throw ApiError.changed }
        var host: String?
        if let raw = data.values["host_id"], !(raw is NSNull) {
            let key = try text(raw,128)
            guard key == key.trimmingCharacters(in:.whitespacesAndNewlines) else { throw ApiError.transport }
            host = key
        }
        var approved = ""
        if let raw = data.values["approved_score"], !(raw is NSNull) {
            guard let pair = raw as? Payload else { throw ApiError.transport }
            approved = try score(pair)
            guard !approved.isEmpty else { throw ApiError.transport }
        }
        var seen = Set<UUID>(), names = [String:String]()
        var ambiguous = Set<String>(), approvedPlayers = Set<String>()
        let greek = Locale(identifier:"el_GR")
        let lines = try rows.map { row -> Line in
            let id = try uuid(row["id"]), status = try text(row["status"],10)
            let player = try text(row["player_id"],128), name = try text(row["name"],200)
            guard seen.insert(id).inserted, ["pending","approved","rejected"].contains(status),
                  player == player.trimmingCharacters(in:.whitespacesAndNewlines),
                  let minutes = ClubDay.count(row["minutes_played"]), minutes <= 180,
                  let goals = ClubDay.count(row["goals"]), goals <= 50,
                  let assists = ClubDay.count(row["assists"]), assists <= 50,
                  minutes > 0 || goals+assists == 0 else { throw ApiError.transport }
            let key = name.folding(options:[.caseInsensitive,.diacriticInsensitive],locale:greek)
                .replacingOccurrences(of:"ς",with:"σ")
                .split(whereSeparator:\.isWhitespace).joined(separator:" ")
            if let other = names[key], other != player {
                ambiguous.insert(other)
                ambiguous.insert(player)
            }
            names[key] = player
            if status == "approved", !approvedPlayers.insert(player).inserted { throw ApiError.transport }
            var reason = ""
            if let why = row["review_reason"], !(why is NSNull), why as? String != "" {
                reason = try text(why,500)
            }
            return Line(id:id,player:player,name:name,status:status,minutes:minutes,
                        goals:goals,assists:assists,proposed:try score(row),reason:reason,
                        hasScore:row["home_score"] != nil,hasReason:row["review_reason"] is String)
        }
        return Review(game:game,host:host,approved:approved,hasApprovedScore:data.values["approved_score"] != nil,
                      lines:lines,ambiguous:ambiguous,approvedPlayers:approvedPlayers,window:Window.read(data))
    }

    /// The API accepts a report ID without a revision. Keep exactly what the
    /// manager confirmed, check it again on a fresh page and consume it once.
    final class Decision: Identifiable {
        let id = UUID()
        let game: Game
        let line: Line
        let host,approved,reason: String
        let approve: Bool
        private let actor: String
        private let filter: String?
        private enum Phase { case ready,checking,submitted,closed }
        private var phase = Phase.ready

        static func rejectionReason(_ raw: String) -> String? {
            guard raw.rangeOfCharacter(from:.controlCharacters.union(.newlines)) == nil else { return nil }
            let value = raw.trimmingCharacters(in:.whitespaces)
            return (1...500).contains(value.utf16.count) ? value : nil
        }

        init?(actor: String?,filter: String?,review: Review,line: Line,approve: Bool,reason: String) {
            guard let actor, (1...128).contains(actor.utf16.count),
                  actor == actor.trimmingCharacters(in:.whitespacesAndNewlines),
                  actor.rangeOfCharacter(from:.controlCharacters.union(.newlines)) == nil,
                  filter == nil || filter == review.game.owner, let host = review.host,
                  review.lines.contains(line), approve ? review.canApprove(line) : review.canReview(line)
            else { return nil }
            if approve {
                guard reason.isEmpty else { return nil }
                self.reason = ""
            } else {
                guard let value = Self.rejectionReason(reason) else { return nil }
                self.reason = value
            }
            self.actor = actor
            self.filter = filter
            self.host = host
            self.game = review.game
            self.line = line
            self.approved = review.approved
            self.approve = approve
        }

        func begin(as actor: String?,filter: String?,game: Game) -> Bool {
            guard phase == .ready, actor == self.actor, filter == self.filter, game == self.game else {
                phase = .closed
                return false
            }
            phase = .checking
            return true
        }

        func claim(as actor: String?,filter: String?,fresh: Review) throws -> Payload {
            guard phase == .checking, actor == self.actor, filter == self.filter,
                  fresh.game == game, fresh.host == host, fresh.approved == approved,
                  fresh.lines.contains(line), approve ? fresh.canApprove(line) : fresh.canReview(line)
            else {
                phase = .closed
                throw ApiError.changed
            }
            phase = .submitted
            return ["report_id":line.id.uuidString.lowercased(),"action":approve ? "approve" : "reject","reason":reason]
        }

        func accept(as actor: String?,filter: String?,receipt: Review) -> Bool {
            defer { phase = .closed }
            let expected = approve && !line.proposed.isEmpty ? line.proposed : approved
            guard phase == .submitted, actor == self.actor, filter == self.filter,
                  receipt.game == game, receipt.host == host, receipt.hasApprovedScore, receipt.approved == expected,
                  let updated = receipt.lines.first(where:{ $0.id == line.id }), line.sameReport(updated),
                  updated.status == (approve ? "approved" : "rejected"), updated.hasReason, updated.reason == reason
            else { return false }
            return true
        }
    }
}
