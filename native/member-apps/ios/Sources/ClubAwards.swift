import Foundation

/// Pagination belongs to the account, while all visible data belongs to one player.
struct ClubAwards: Identifiable {
    static let base = "/api/mobile/profile/matchday-awards"
    static let labels = [
        "mvp":"Παίκτης του αγώνα",
        "first_goal":"Πρώτο γκολ",
        "brace":"Δύο γκολ σε αγώνα",
        "hat_trick":"Χατ τρικ",
        "four_goals":"Τέσσερα γκολ σε αγώνα",
        "first_assist":"Πρώτη ασίστ",
        "playmaker":"Τρεις ασίστ σε αγώνα",
        "training_week":"Προπονήσεις εβδομάδας",
        "training_month":"Προπονήσεις μήνα",
        "training_season":"Προπονήσεις σεζόν",
        "match_month":"Αγώνες μήνα",
        "match_season":"Αγώνες σεζόν"
    ]
    struct Badge: Identifiable {
        let id: String
        let progress,target: Int
        let detail: String
        var earned: Bool { progress >= target }
    }
    struct Entry: Identifiable {
        let id = UUID()
        let day,title,detail: String
    }
    struct Notice: Equatable,Identifiable {
        let id,code,day,context: String
    }
    let id = UUID()
    let actor,role,player,owner: String
    let offset: Int
    let more: Bool
    let collection: [Badge]
    let history: [Entry]
    let notices: [Notice]

    static func path(_ offset: Int) -> String? {
        guard (0...100000).contains(offset), offset % 50 == 0 else { return nil }
        return base+"?offset=\(offset)"
    }
    init(actor: String,role: String,player: String,owner: String,offset: Int,page: Record) throws {
        func text(_ value: Any?,_ limit: Int = 200) throws -> String {
            guard let raw = value as? String, raw.unicodeScalars.count <= limit,
                  !raw.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
                  raw.rangeOfCharacter(from:.controlCharacters) == nil else { throw ApiError.transport }
            return raw
        }
        func day(_ row: Payload,_ key: String) throws -> String {
            let raw = try text(row[key],10)
            guard ClubDay.date(raw) else { throw ApiError.transport }
            return raw
        }
        func stats(_ row: Payload) throws -> String {
            guard let raw = row["statistics"], !(raw is NSNull) else { return "" }
            guard let values = raw as? Payload, let minutes = ClubDay.count(values["minutes_played"]),
                  let goals = ClubDay.count(values["goals"]), let assists = ClubDay.count(values["assists"])
            else { throw ApiError.transport }
            return "\n\(minutes)′ · \(goals) γκολ · \(assists) ασίστ"
        }
        func rows(_ key: String,_ limit: Int) throws -> [Payload] {
            guard let result = page.values[key] as? [Payload], result.count <= limit else { throw ApiError.transport }
            return result
        }
        func own(_ row: Payload) throws -> Bool {
            try text(row["player_id"],128) == player && text(row["organization_id"],128) == owner
        }
        guard ["player","parent"].contains(role), ClubAgenda.owners[owner] != nil, Self.path(offset) != nil,
              ClubDay.count(page.values["offset"]) == offset, let more = ClubAgenda.boolean(page.values["has_more"])
        else { throw ApiError.denied }
        self.actor = try text(actor,128)
        self.player = try text(player,128)
        self.role = role
        self.owner = owner
        self.offset = offset
        self.more = more
        let wins = try rows("items",50)
        guard !more || wins.count == 50 else { throw ApiError.transport }
        var entries = [Entry](), badges = [Badge](), alerts = [Notice]()
        var seen = Set<String>(), evidence = Set<[String]>()
        for row in wins where try own(row) {
            let name = try text(row["player_name"]), title = try text(row["title"]), date = try day(row,"match_date")
            guard let votes = ClubDay.count(row["votes"]), votes > 0, let tied = ClubAgenda.boolean(row["shared_award"]),
                  seen.insert(try text(row["match_id"],128)).inserted else { throw ApiError.transport }
            let summary = (tied ? "Ισοψηφία · " : "")+(votes == 1 ? "1 ψήφος" : "\(votes) ψήφοι")
            entries.append(Entry(day:date,title:title,detail:summary+(try stats(row))))
            evidence.insert([name,"mvp",date,title])
        }
        seen.removeAll()
        for row in try rows("attendance_achievements",offset == 0 ? 1000 : 0) where try own(row) {
            let code = try text(row["activity"],16)+"_"+text(row["period"],16)
            let start = try day(row,"start_date"), end = try day(row,"end_date"), range = start+" – "+end
            guard let label = Self.labels[code], start <= end, let attended = ClubDay.count(row["attended"]),
                  let target = ClubDay.count(row["threshold"]), target > 0, attended >= target,
                  let closed = ClubAgenda.boolean(row["period_closed"]), seen.insert(code+" "+start).inserted
            else { throw ApiError.transport }
            let detail = range+"\n\(attended) παρουσίες · στόχος \(target)"+(closed ? "" : " · σε εξέλιξη")
            entries.append(Entry(day:start,title:label,detail:detail))
            evidence.insert([try text(row["player_name"]),code,start,range])
        }
        seen.removeAll()
        for row in try rows("collection",offset == 0 ? 1000 : 0) where try own(row) {
            let code = try text(row["code"],64), name = try text(row["player_name"])
            guard Self.labels[code] != nil else { continue }
            guard seen.insert(code).inserted, let progress = ClubDay.count(row["progress"]),
                  let target = ClubDay.count(row["target"]), target > 0,
                  ClubAgenda.boolean(row["earned"]) == (progress >= target) else { throw ApiError.transport }
            var detail = ""
            if let raw = row["match_evidence"], !(raw is NSNull) {
                guard let match = raw as? Payload else { throw ApiError.transport }
                _ = try text(match["match_id"],128)
                let date = try day(match,"match_date"), title = try text(match["title"])
                detail = title+" · "+date+(try stats(match))
                if progress >= target { evidence.insert([name,code,date,title]) }
            }
            badges.append(Badge(id:code,progress:progress,target:target,detail:detail))
        }
        seen.removeAll()
        for row in try rows("celebrations",offset == 0 && role == "player" ? 20 : 0) {
            let key = try text(row["key"],64), code = try text(row["code"],64), date = try day(row,"event_date")
            let name = try text(row["player_name"]), context = try text(row["context"])
            guard row["player_id"] as? String == player, key.utf8.count == 64,
                  key.utf8.allSatisfy({ (48...57).contains($0) || (97...102).contains($0) }),
                  seen.insert(key).inserted, evidence.contains([name,code,date,context]) else { throw ApiError.denied }
            alerts.append(Notice(id:key,code:code,day:date,context:context))
        }
        collection = badges.sorted { $0.earned && !$1.earned }
        history = entries.sorted { $0.day > $1.day }
        notices = alerts
    }
    func acknowledge(_ fresh: ClubAwards) throws -> Payload {
        guard role == "player", fresh.actor == actor, fresh.role == role, fresh.owner == owner, fresh.player == player,
              !notices.isEmpty, notices == fresh.notices else { throw ApiError.changed }
        return ["keys":notices.map(\.id)]
    }
    func accepts(_ reply: Record) -> Bool {
        !notices.isEmpty && reply.values["acknowledged"] as? [String] == notices.map(\.id)
    }
}
