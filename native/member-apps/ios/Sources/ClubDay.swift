import Foundation

enum ClubDay {
    static func count(_ value: Any?) -> Int? {
        guard ClubAgenda.boolean(value) == nil, let number = value as? Int,
              (0...Int(Int32.max)).contains(number) else { return nil }
        return number
    }
    static func today(_ now: Date = Date()) -> String {
        var calendar = Calendar(identifier:.gregorian)
        calendar.timeZone = TimeZone(identifier:"Asia/Nicosia")!
        let c = calendar.dateComponents([.year,.month,.day],from:now)
        return String(format:"%04d-%02d-%02d",c.year!,c.month!,c.day!)
    }
    static func date(_ raw: String) -> Bool {
        guard raw.count == 10 else { return false }
        let format = DateFormatter()
        format.locale = Locale(identifier:"en_US_POSIX")
        format.timeZone = TimeZone(identifier:"Asia/Nicosia")
        format.dateFormat = "yyyy-MM-dd"
        guard let date = format.date(from:raw) else { return false }
        return format.string(from:date) == raw
    }
    static func onDay(_ event: Record,_ day: String) -> Bool {
        let start = event["date"], end = event["end_date"]
        return start <= day && day <= end && date(start) && date(end)
    }

    enum Kind: String, CaseIterable {
        case all, training, match, event
        var label: String {
            switch self {
            case .all: return "Όλες οι δραστηριότητες"
            case .training: return "Προπονήσεις"
            case .match: return "Αγώνες"
            case .event: return "Εκδηλώσεις"
            }
        }
        var title: String {
            switch self {
            case .all: return "Δραστηριότητα"
            case .training: return "Προπόνηση"
            case .match: return "Αγώνας"
            case .event: return "Εκδήλωση"
            }
        }
    }

    /// Keep the search on the same displayed fields as the Android calendar.
    static func matches(_ item: Record,kind: Kind,query: String) -> Bool {
        guard kind == .all || item["kind"] == kind.rawValue else { return false }
        if query.isEmpty { return true }
        let title = (Kind(rawValue:item["kind"]) ?? .all).title
        let text = ClubAnnouncements.folded([title,item["title"],item["location"],item["start_time"],
                                             item.flag("is_cancelled") ? "Ακυρώθηκε" : ""].joined(separator:" "))
        return ClubAnnouncements.folded(query).split(whereSeparator:{ $0.isWhitespace }).allSatisfy { text.contains($0) }
    }

    struct DayCount {
        let date, weekday, label: String
        var total = 0, cancelled = 0
    }

    /// The caller passes only the authorized rows on the displayed page.
    static func days(_ month: String, items: [Record]) -> [DayCount] {
        var calendar = Calendar(identifier:.gregorian)
        calendar.timeZone = TimeZone(identifier:"Asia/Nicosia")!
        let f = DateFormatter()
        f.calendar = calendar
        f.locale = Locale(identifier:"en_US_POSIX")
        f.timeZone = calendar.timeZone
        f.dateFormat = "yyyy-MM-dd"
        guard month.count == 7, let first = f.date(from:month+"-01"), f.string(from:first) == month+"-01",
              let range = calendar.range(of:.day,in:.month,for:first) else { return [] }
        let weekdays = ["Κυρ","Δευ","Τρί","Τετ","Πέμ","Παρ","Σάβ"]
        let label = DateFormatter()
        label.locale = Locale(identifier:"el_GR")
        label.timeZone = calendar.timeZone
        label.dateFormat = "EEEE d MMMM"
        var slots = [DayCount]()
        for day in range {
            guard let date = calendar.date(byAdding:.day,value:day-1,to:first) else { return [] }
            let weekday = weekdays[calendar.component(.weekday,from:date)-1]
            slots.append(DayCount(date:f.string(from:date),weekday:weekday,label:label.string(from:date)))
        }
        for item in items {
            let from = item["date"], to = item["end_date"]
            guard from.count == 10, to.count == 10, from <= to,
                  let a = f.date(from:from), f.string(from:a) == from,
                  let b = f.date(from:to), f.string(from:b) == to else { continue }
            for i in slots.indices where from <= slots[i].date && slots[i].date <= to {
                slots[i].total += 1
                if item.flag("is_cancelled") { slots[i].cancelled += 1 }
            }
        }
        return slots
    }

    static func finished(_ item: Record) -> Bool {
        item["kind"] == "match" && ["completed","finished","ft","final"].contains(item["status"].lowercased())
    }
    /// Only confirmed future starts on this authorized page can appear on Home.
    static func upcoming(_ items: [Record], now: Date = Date()) -> (item: Record,start: Date)? {
        let format = DateFormatter()
        format.locale = Locale(identifier:"en_US_POSIX")
        format.timeZone = TimeZone(identifier:"Asia/Nicosia")!
        format.dateFormat = "yyyy-MM-dd HH:mm:ss"
        let month = today(now).prefix(7)
        var first: (item: Record,start: Date)?
        for item in items {
            let time = item["start_time"], day = item["date"]
            guard ClubAgenda.boolean(item.values["is_cancelled"]) == false, ["match","event","training"].contains(item["kind"]),
                  !["completed","finished","ft","final","cancelled","canceled"].contains(item["status"].lowercased()),
                  day.prefix(7) == month, day <= item["end_date"], date(item["end_date"]),
                  time.count <= 16 else { continue }
            let parts = time.split(separator:".",omittingEmptySubsequences:false)
            guard let whole = parts.first, (whole.count == 5 && parts.count == 1) || whole.count == 8,
                  parts.count <= 2 else { continue }
            var fraction: TimeInterval = 0
            if parts.count == 2 {
                guard (1...7).contains(parts[1].count), parts[1].utf8.allSatisfy({ (48...57).contains($0) }),
                      let value = TimeInterval("0."+String(parts[1])) else { continue }
                fraction = value
            }
            let raw = day+" "+String(whole)+(whole.count == 5 ? ":00" : "")
            // Skip the local hour that disappears or occurs twice on a Cyprus clock change.
            guard let base = format.date(from:raw), format.string(from:base) == raw,
                  format.string(from:base.addingTimeInterval(-3600)) != raw,
                  format.string(from:base.addingTimeInterval(3600)) != raw else { continue }
            let start = base.addingTimeInterval(fraction)
            guard start > now else { continue }
            if first.map({ start < $0.start }) ?? true { first = (item,start) }
        }
        return first
    }

    /// Distinguish no reply from an invalid or cross-player response list.
    static func ownReply(_ item: Record, selected: String) -> ClubAgenda.Answer? {
        guard !selected.isEmpty, let replies = item.values["responses"] as? [Payload] else { return nil }
        if replies.isEmpty { return .pending }
        guard replies.count == 1, let row = replies.first, row["player_id"] as? String == selected else { return nil }
        if row["status"] is NSNull { return .pending }
        return (row["status"] as? String).flatMap(ClubAgenda.Answer.read)
    }

    /// A regular calendar row can be untimed. A Home detail must also still be next.
    static func confirmedReply(_ shown: Record, rows: [Record], role: String, selected: String,
                               focused: Bool, now: Date = Date()) -> Record? {
        let matches = rows.filter { $0["id"] == shown["id"] && $0["kind"] == shown["kind"] }
        guard matches.count == 1, let latest = matches.first,
              ClubAgenda.canReply(latest,role:role,selected:selected),
              !["cancelled","canceled"].contains(latest["status"].lowercased()),
              ["id","kind","organization_id","date","end_date"].allSatisfy({
                  !shown[$0].isEmpty && shown[$0] == latest[$0]
              }),
              shown["start_time"] == latest["start_time"],
              let prior = ownReply(shown,selected:selected), ownReply(latest,selected:selected) == prior,
              !focused || Focus(shown,rows:rows,now:now) != nil else { return nil }
        return latest
    }

    /// Rebuild the detail from a fresh, authorized month. Never act on the Home snapshot
    /// or silently replace it with a different or rescheduled event.
    struct Focus {
        let item: Record
        let start: Date

        init?(_ requested: Record, rows: [Record], now: Date = Date()) {
            let id = requested["id"], kind = requested["kind"]
            guard !id.isEmpty, let next = ClubDay.upcoming(rows,now:now),
                  rows.filter({ $0["id"] == id && $0["kind"] == kind }).count == 1,
                  ClubAgenda.owners[next.item["organization_id"]] != nil,
                  ["id","kind","organization_id","date","end_date","start_time"].allSatisfy({
                      !requested[$0].isEmpty && requested[$0] == next.item[$0]
                  }) else { return nil }
            item = next.item
            start = next.start
        }
    }

    static func recapPath(_ item: Record,role: String,player: String) -> String? {
        let id = item["id"]
        guard ["parent","player"].contains(role), !player.isEmpty, finished(item),
              ClubAgenda.boolean(item.values["is_cancelled"]) == false, ClubAgenda.owners[item["organization_id"]] != nil,
              (1...128).contains(id.utf16.count), id == id.trimmingCharacters(in:.whitespacesAndNewlines),
              id != ".", !id.contains(".."), !id.contains("/"), !id.contains("\\"),
              id.rangeOfCharacter(from:.controlCharacters) == nil,
              let segment = id.addingPercentEncoding(withAllowedCharacters:.alphanumerics) else { return nil }
        return "/api/mobile/calendar/match/"+segment+"/matchday"
    }
    static func recap(_ page: Record,item: Record,role: String,player: String) -> [String]? {
        guard recapPath(item,role:role,player:player) != nil,
              page["match_id"] == item["id"], page["organization_id"] == item["organization_id"],
              let duration = count(page.values["duration_minutes"]), (1...180).contains(duration),
              let own = page.values["own_player_ids"] as? [String], own.count <= 60,
              Set(own).count == own.count, own.contains(player),
              let candidates = page.values["candidates"] as? [Payload], candidates.count <= 60,
              let reports = page.values["reports"] as? [Payload], reports.count <= 500 else { return nil }
        let ids = Set(candidates.compactMap { $0["id"] as? String })
        guard ids.count == candidates.count, ids.isSuperset(of:own) else { return nil }
        var lines = [String](), found = false
        if let value = page.values["approved_score"], !(value is NSNull) {
            guard let score = value as? Payload, let home = count(score["home_score"]), home <= 99,
                  let away = count(score["away_score"]), away <= 99 else { return nil }
            lines.append("Εγκεκριμένο σκορ · \(home) – \(away)")
        }
        for row in reports {
            guard let id = row["player_id"] as? String, own.contains(id) else { return nil }
            if id != player || row["status"] as? String != "approved" { continue }
            guard !found, let minutes = count(row["minutes_played"]), minutes <= duration,
                  let goals = count(row["goals"]), goals <= 50, let assists = count(row["assists"]), assists <= 50,
                  minutes > 0 || (goals == 0 && assists == 0) else { return nil }
            found = true
            lines.append("Λεπτά · \(minutes)   Γκολ · \(goals)   Ασίστ · \(assists)")
        }
        if !found { lines.append("Δεν υπάρχουν ακόμη εγκεκριμένα ατομικά στοιχεία.") }
        return lines
    }
    struct Goal: Identifiable {
        let id: UUID
        let title: String
        let progress: Int
        let targetDate: String?
    }

    /// Created from an accepted calendar projection only. A player's route is always self-only.
    struct GoalTarget: Equatable {
        let role, actor, player, name, path: String

        init?(_ calendar: Record,role: String,actor: String) {
            let academy = "lefteria_fc_academy"
            guard ["parent","player"].contains(role), !actor.isEmpty,
                  calendar.values["identity_id"] as? String == actor, calendar["role"] == role,
                  calendar["organization_id"] == academy,
                  let id = calendar.values["selected_player_id"] as? String, (1...128).contains(id.utf16.count),
                  id == id.trimmingCharacters(in:.whitespacesAndNewlines),
                  id.rangeOfCharacter(from:.controlCharacters) == nil,
                  id != ".", !id.contains(".."), !id.contains("/"), !id.contains("\\"),
                  let segment = id.addingPercentEncoding(withAllowedCharacters:.alphanumerics),
                  let profiles = calendar.values["players"] as? [Payload], role == "parent" || profiles.count == 1
            else { return nil }
            let matches = profiles.filter { $0["id"] as? String == id }
            guard matches.count == 1, matches[0]["organization_id"] as? String == academy,
                  let name = (matches[0]["name"] as? String)?.trimmingCharacters(in:.whitespacesAndNewlines),
                  !name.isEmpty, name.rangeOfCharacter(from:.controlCharacters) == nil else { return nil }
            self.role = role
            self.actor = actor
            self.player = id
            self.name = name
            path = role == "player" ? "/api/mobile/player/athletic-goals" :
                "/api/mobile/family/children/"+segment+"/athletic-goals"
        }

        func goals(_ page: Record) -> [Goal]? {
            guard Set(page.values.keys) == ["goals","identity_id","organization_id","player_id"],
                  page.values["identity_id"] as? String == actor, page.values["player_id"] as? String == player,
                  page["organization_id"] == "lefteria_fc_academy",
                  let rows = page.values["goals"] as? [Payload], rows.count <= 100 else { return nil }
            var seen = Set<UUID>(), results = [Goal]()
            for row in rows {
                guard Set(row.keys) == ["id","progress","status","target_date","title"],
                      let raw = row["id"] as? String, let id = UUID(uuidString:raw),
                      id.uuidString == raw.uppercased(), raw != "00000000-0000-0000-0000-000000000000",
                      seen.insert(id).inserted, let title = row["title"] as? String,
                      (1...200).contains(title.utf16.count), title == title.trimmingCharacters(in:.whitespacesAndNewlines),
                      title.rangeOfCharacter(from:.controlCharacters) == nil,
                      let progress = ClubDay.count(row["progress"]), progress <= 100, progress % 10 == 0,
                      row["status"] as? String == (progress == 100 ? "completed" : "active")
                else { return nil }
                let date = row["target_date"] as? String
                guard row["target_date"] is NSNull || date.map(ClubDay.date) == true else { return nil }
                results.append(Goal(id:id,title:title,progress:progress,targetDate:date))
            }
            return results
        }
    }

    struct Report {
        let month: String
        let sessions,present,absent: Int
        init?(_ page: Record,role: String,month: String) {
            guard role == "coach", page["month"] == month, ClubAgenda.month(month) == month,
                  page["organization_id"] == "lefteria_fc_academy",
                  let sessions = count(page.values["sessions_with_marks"]),
                  let present = count(page.values["present"]), let absent = count(page.values["absent"]),
                  sessions <= present + absent, sessions > 0 || present+absent == 0 else { return nil }
            self.month = month
            self.sessions = sessions
            self.present = present
            self.absent = absent
        }
        var rate: String {
            sessions == 0 ? "Χωρίς καταχωρίσεις" :
                "\(Int((100 * Double(present)/Double(present+absent)).rounded()))% παρουσία"
        }
    }

    struct Inbox {
        let visible: [ClubAnnouncements.Notice]
        let unseen: Set<String>
        let enabled: Bool
        let unread, offset: Int
        let next: Int?
        init?(_ page: Record,offset: Int,role: String,scope: ClubWorkspace?,filter: String?) {
            guard (0...100000).contains(offset), offset % 30 == 0,
                  let enabled = ClubAgenda.boolean(page.values["enabled"]),
                  let total = count(page.values["unread_count"]), total <= 999,
                  let rows = page.values["notifications"] as? [Payload], rows.count <= 30,
                  enabled || (rows.isEmpty && total == 0 && page.values["next_offset"] is NSNull),
                  let notices = ClubAnnouncements.scoped(rows,role:role,scope:scope,filter:filter,alert:true)
            else { return nil }
            if page.values["next_offset"] is NSNull { next = nil }
            else {
                guard rows.count == 30, count(page.values["next_offset"]) == offset+30 else { return nil }
                next = offset+30 <= 100000 ? offset+30 : nil
            }
            var missing = Set<String>()
            for row in rows {
                guard let seen = ClubAgenda.boolean(row["seen"]), let id = row["announcement_id"] as? String
                else { return nil }
                if !seen { missing.insert(id) }
            }
            visible = notices
            unseen = missing.intersection(notices.map(\.id))
            unread = filter == nil ? total : unseen.count
            self.enabled = enabled
            self.offset = offset
        }
    }
}
