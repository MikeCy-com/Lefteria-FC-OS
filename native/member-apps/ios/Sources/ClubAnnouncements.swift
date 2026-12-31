import Foundation

/// A validated page of previews. Never keep a response's media or reaction data.
struct ClubAnnouncements {
    static let size = 20
    let visible: [Notice]
    let offset: Int
    let next: Int?

    static func validOffset(_ offset: Int) -> Bool {
        (0...100000).contains(offset) && offset % size == 0
    }

    init?(_ page: Record, offset: Int, role: String, scope: ClubWorkspace?, filter: String?) {
        guard Self.validOffset(offset),
              let rows = page.values["announcements"] as? [Payload], rows.count <= Self.size
        else { return nil }
        self.offset = offset
        if page.values["next_offset"] is NSNull {
            next = nil
        } else {
            guard ClubAgenda.boolean(page.values["next_offset"]) == nil,
                  let value = page.values["next_offset"] as? Int, value == offset + Self.size,
                  Self.validOffset(value), rows.count == Self.size else { return nil }
            next = value
        }
        guard let scoped = Self.scoped(rows,role:role,scope:scope,filter:filter,alert:false) else { return nil }
        visible = scoped
    }

    static func scoped(_ rows: [Payload],role: String,scope: ClubWorkspace?,filter: String?,alert: Bool) -> [Notice]? {
        guard ClubAgenda.titles[role] != nil,
              role != "management" || scope?.requiresSelection == false,
              filter.map({ role == "management" && scope?.allows($0) == true }) ?? true else { return nil }
        var seen = Set<String>(), items = [Notice]()
        for row in rows {
            guard let item = Notice(row,alert:alert), seen.insert(item.id).inserted,
                  role != "management" || scope?.allows(item.owner) == true,
                  role != "parent" || item.audience != "players",
                  role != "player" || item.audience != "parents" else { return nil }
            if filter == nil || filter == item.owner { items.append(item) }
        }
        return items
    }

    private static func folded(_ value: String) -> String {
        value.folding(options:[.diacriticInsensitive,.caseInsensitive],locale:Locale(identifier:"el_GR"))
            .replacingOccurrences(of:"ς",with:"σ")
    }

    private static func localTime(_ value: String) -> String? {
        guard value.count <= 64,
              value.range(of:#"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})\z"#,
                          options:.regularExpression) != nil else { return nil }
        // .NET may emit up to seven fractional digits. The display is minute-precise.
        let seconds = value.replacingOccurrences(of:#"\.[0-9]+"#,with:"",options:.regularExpression)
        let format = DateFormatter()
        format.locale = Locale(identifier:"en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd'T'HH:mm:ssXXXXX"
        format.isLenient = false
        guard let date = format.date(from:seconds) else { return nil }
        format.timeZone = TimeZone(identifier:"Asia/Nicosia")
        format.dateFormat = "dd/MM/yyyy · HH:mm"
        return format.string(from:date)
    }

    struct Notice: Equatable, Identifiable {
        let id, owner, group, name, title, preview, audience, stamp, dateLabel: String
        private let search: String
        var expandable: Bool { preview.hasSuffix("…") && preview.unicodeScalars.count == 240 }
        var path: String { "/api/mobile/app/announcements/"+owner+"/"+group+"?notice="+id }

        let alert: Bool
        var seenPath: String { "/api/mobile/app/announcements/"+owner+"/"+group+"/"+id+"/seen" }
        init?(_ row: Payload, alert: Bool = false) {
            self.alert = alert
            guard let id = row[alert ? "announcement_id" : "id"] as? String, id.range(of:#"^ann_[a-f0-9]{32}\z"#,options:.regularExpression) != nil,
                  let owner = row["organization_id"] as? String, let label = ClubAgenda.owners[owner],
                  let group = row["group_id"] as? String,
                  group.range(of:#"^[a-zA-Z0-9_-]{1,128}\z"#,options:.regularExpression) != nil,
                  let name = row["group_name"] as? String, name.unicodeScalars.count <= 200,
                  let title = row["title"] as? String, title.unicodeScalars.count <= 140,
                  let preview = alert ? Optional("") : (row["body"] as? String), preview.unicodeScalars.count <= 240,
                  (alert ? [name,title] : [name,title,preview]).allSatisfy({ !$0.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty }),
                  let audience = row["audience"] as? String, ["players","parents","both"].contains(audience),
                  let stamp = row["published_at"] as? String, let dateLabel = localTime(stamp)
            else { return nil }
            self.id = id
            self.owner = owner
            self.group = group
            self.name = name
            self.title = title
            self.preview = preview
            self.audience = audience
            self.stamp = stamp
            self.dateLabel = dateLabel
            search = folded([label,name,title,preview].joined(separator:" "))
        }

        func matches(_ query: String) -> Bool {
            folded(query).split(whereSeparator:{ $0.isWhitespace }).allSatisfy { search.contains($0) }
        }

        func fullText(_ page: Record) -> String? {
            guard alert || expandable, page.values["next_offset"] is NSNull,
                  let rows = page.values["announcements"] as? [Payload], rows.count == 1, let row = rows.first,
                  row["status"] as? String == "published", row["id"] as? String == id,
                  row["organization_id"] as? String == owner, row["group_id"] as? String == group,
                  row["audience"] as? String == audience, row["title"] as? String == title,
                  row["published_at"] as? String == stamp, let body = row["body"] as? String,
                  (1...4000).contains(body.unicodeScalars.count) else { return nil }
            let summary = body.unicodeScalars.count > 240 ? String(body.unicodeScalars.prefix(239))+"…" : body
            return alert || preview.unicodeScalars.elementsEqual(summary.unicodeScalars) ? body : nil
        }
    }
}
