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

    struct Line: Identifiable {
        let id: UUID
        let name,status: String
        let minutes,goals,assists: Int
        let proposed,reason: String
        var pending: Bool { status == "pending" }
        var label: String { pending ? "Σε αναμονή" : status == "approved" ? "Εγκρίθηκε" : "Απορρίφθηκε" }
    }
    struct Review {
        let approved: String
        let lines: [Line]
        var pending: Int { lines.filter(\.pending).count }
    }

    private static func score(_ row: Payload) throws -> String {
        let home = row["home_score"], away = row["away_score"]
        if (home == nil || home is NSNull) && (away == nil || away is NSNull) { return "" }
        guard let h = ClubDay.count(home), let a = ClubDay.count(away), h <= 99, a <= 99
        else { throw ApiError.transport }
        return "\(h) – \(a)"
    }

    static func read(_ data: Record,game: Game) throws -> Review {
        guard data["match_id"] == game.id, data["organization_id"] == game.owner,
              let rows = data.values["reports"] as? [Payload], rows.count <= 5000 else { throw ApiError.changed }
        var approved = ""
        if let raw = data.values["approved_score"], !(raw is NSNull) {
            guard let pair = raw as? Payload else { throw ApiError.transport }
            approved = try score(pair)
            guard !approved.isEmpty else { throw ApiError.transport }
        }
        var seen = Set<UUID>()
        let lines = try rows.map { row -> Line in
            let id = try uuid(row["id"]), status = try text(row["status"],10)
            _ = try text(row["player_id"],128)
            guard seen.insert(id).inserted, ["pending","approved","rejected"].contains(status),
                  let minutes = ClubDay.count(row["minutes_played"]), minutes <= 180,
                  let goals = ClubDay.count(row["goals"]), goals <= 50,
                  let assists = ClubDay.count(row["assists"]), assists <= 50,
                  minutes > 0 || goals+assists == 0 else { throw ApiError.transport }
            var reason = ""
            if status == "rejected", let why = row["review_reason"], !(why is NSNull), why as? String != "" {
                reason = try text(why,500)
            }
            return Line(id:id,name:try text(row["name"],200),status:status,minutes:minutes,
                        goals:goals,assists:assists,proposed:try score(row),reason:reason)
        }
        return Review(approved:approved,lines:lines)
    }
}
