import Foundation
import CoreFoundation

// The management workspace, not a local picker, defines which owners may be displayed.
struct ClubWorkspace: Equatable {
    let owner: String?
    let options: [String]
    let requiresSelection: Bool
    var combined: Bool { owner == nil && !requiresSelection }

    init?(_ data: Record) {
        guard let required = ClubAgenda.boolean(data.values["requires_organization_selection"]),
              let rows = data.values["available_organizations"] as? [Payload] else { return nil }
        let ids = rows.compactMap { $0["id"] as? String }
        guard !ids.isEmpty, ids.count == rows.count, Set(ids).count == ids.count,
              ids.allSatisfy({ ClubAgenda.owners[$0] != nil }) else { return nil }
        if data.values["organization_id"] is NSNull {
            guard required || (data["scope_mode"] == "super_admin" && ids.count == 2) else { return nil }
            owner = nil
        } else {
            guard !required, let current = data.values["organization_id"] as? String, ids.contains(current)
            else { return nil }
            owner = current
        }
        options = ids
        requiresSelection = required
    }

    func allows(_ id: String) -> Bool {
        !requiresSelection && options.contains(id) && (combined || id == owner)
    }
}

enum ClubAgenda {
    static let owners = ["lefteria_fc":"Πρώτη ομάδα", "lefteria_fc_academy":"Ακαδημία"]
    static let titles = ["player":"Το πρόγραμμά μου", "parent":"Πρόγραμμα παιδιών",
                         "coach":"Πρόγραμμα ομάδων", "management":"Πρόγραμμα συλλόγου"]
    private static let cyprus: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "Asia/Nicosia")!
        return calendar
    }()

    static func boolean(_ value: Any?) -> Bool? {
        guard let n = value as? NSNumber, CFGetTypeID(n) == CFBooleanGetTypeID() else { return nil }
        return n.boolValue
    }

    private static func formatter(_ pattern: String, greek: Bool = false) -> DateFormatter {
        let f = DateFormatter()
        f.locale = Locale(identifier: greek ? "el_GR" : "en_US_POSIX")
        f.calendar = cyprus
        f.timeZone = cyprus.timeZone
        f.dateFormat = pattern
        return f
    }

    static func current(_ now: Date = Date()) -> String { formatter("yyyy-MM").string(from: now) }

    static func month(_ value: String, shift: Int = 0) -> String? {
        let f = formatter("yyyy-MM-dd")
        guard value.count == 7, let day = f.date(from: value+"-01"), current(day) == value,
              let next = cyprus.date(byAdding: .month, value: shift, to: day),
              cyprus.component(.era, from: next) == 1 else { return nil }
        let result = current(next)
        return result.count == 7 && result != "9999-12" ? result : nil
    }

    static func label(_ value: String, day: Bool = false) -> String {
        guard let date = formatter("yyyy-MM-dd").date(from: day ? value : value+"-01") else { return value }
        return formatter(day ? "EEEE d MMMM" : "LLLL yyyy", greek: true).string(from: date)
    }

    static func path(_ role: String, month requested: String, child: String, offset: Int) -> String? {
        guard titles[role] != nil, let shown = month(requested), (0...100000).contains(offset) else { return nil }
        var path = "/api/mobile/calendar?month=\(shown)&offset=\(offset)"
        if role == "parent" && !child.isEmpty {
            guard let id = child.addingPercentEncoding(withAllowedCharacters:.alphanumerics) else { return nil }
            path += "&player_id="+id
        }
        return path
    }

    static func accepts(_ page: Record, role: String, identity: String, workspace: ClubWorkspace?,
                        month: String, child: String) -> Bool {
        guard page["role"] == role, page["identity_id"] == identity, page["month"] == month,
              page.values["items"] is [Payload], page.values["players"] is [Payload] else { return false }
        let players = page.rows("players"), items = page.rows("items"), selected = page["selected_player_id"]
        let owner = page.values["organization_id"] as? String
        let noOwner = page.values["organization_id"] is NSNull
        let noPlayer = page.values["selected_player_id"] is NSNull
        switch role {
        case "player","parent":
            guard child.isEmpty || child == selected, role == "parent" || players.count <= 1 else { return false }
            if players.isEmpty { return items.isEmpty && noPlayer && noOwner }
            guard Set(players.map { $0["id"] }).count == players.count,
                  players.allSatisfy({ !$0["id"].isEmpty && owners[$0["organization_id"]] != nil })
            else { return false }
            let match = players.filter { $0["id"] == selected }
            guard !selected.isEmpty, match.count == 1, let owner, owners[owner] != nil,
                  match[0]["organization_id"] == owner else { return false }
        case "coach":
            guard players.isEmpty, noPlayer, noOwner else { return false }
        case "management":
            guard players.isEmpty, noPlayer, let workspace, !workspace.requiresSelection,
                  workspace.combined ? noOwner : owner == workspace.owner else { return false }
        default: return false
        }
        return items.allSatisfy { item in
            let id = item["organization_id"]
            return owners[id] != nil && (owner == nil || owner == id) &&
                (role != "management" || workspace?.allows(id) == true) &&
                boolean(item.values["is_cancelled"]) != nil
        }
    }

    static func canReply(_ item: Record, role: String, selected: String) -> Bool {
        ["parent","player"].contains(role) && !selected.isEmpty && !item["id"].isEmpty &&
            !(item["kind"] == "match" && ["completed","finished","ft","final"].contains(item["status"].lowercased())) &&
            ["match","event","training"].contains(item["kind"]) && boolean(item.values["is_cancelled"]) == false
    }

    static func unanswered(_ items: [Record], role: String, selected: String, now: Date = Date()) -> [Record] {
        guard ["player","parent"].contains(role), !selected.isEmpty else { return [] }
        let day = formatter("yyyy-MM-dd")
        let today = day.string(from: now)
        return items.filter { item in
            guard canReply(item,role: role,selected: selected),
                  let end = item.values["end_date"] as? String, end >= today,
                  let date = day.date(from: end), day.string(from: date) == end,
                  let replies = item.values["responses"] as? [Payload] else { return false }
            if replies.isEmpty { return true }
            guard replies.count == 1, let reply = replies.first, reply["player_id"] as? String == selected else { return false }
            return reply["status"] is NSNull || (reply["status"] as? String).flatMap(Answer.read) == .pending
        }
    }

    // An event can only be opened from the staff member's validated, visible month.
    struct ResponseTarget: Equatable {
        let id: String
        let kind: String
        let owner: String
        let title: String
        let date: String
        let path: String
        let offset: Int

        init?(_ item: Record, role: String, workspace: ClubWorkspace?, filter: String?, offset: Int) {
            guard let owner = item.values["organization_id"] as? String, owners[owner] != nil,
                  role == "coach" || (role == "management" && workspace?.allows(owner) == true),
                  filter == nil || owner == filter, boolean(item.values["is_cancelled"]) == false,
                  let kind = item.values["kind"] as? String, ["match","event","training"].contains(kind),
                  let id = item.values["id"] as? String, !id.isEmpty, id.utf16.count <= 128,
                  id.trimmingCharacters(in: .whitespacesAndNewlines) == id,
                  id != ".", !id.contains(".."), !id.contains("/"), !id.contains("\\"),
                  id.rangeOfCharacter(from: .controlCharacters) == nil,
                  let segment = id.addingPercentEncoding(withAllowedCharacters:.alphanumerics.union(CharacterSet(charactersIn:"-._~"))),
                  (0...100000).contains(offset), offset % 200 == 0 else { return nil }
            self.id = id
            self.kind = kind
            self.owner = owner
            title = item["title"]
            date = item["date"]
            self.offset = offset
            path = "/api/mobile/calendar/\(kind)/\(segment)/responses?offset=\(offset)"
        }
    }

    enum Answer: String, CaseIterable {
        case going, away = "not_going", pending = "no_response"

        // A legacy tentative reply still requires a definitive answer.
        static func read(_ raw: String) -> Answer? {
            raw == "maybe" ? .pending : Answer(rawValue:raw)
        }
        static func writable(_ raw: String) -> Bool {
            raw == going.rawValue || raw == away.rawValue
        }
        var title: String {
            switch self {
            case .going: return "Θα έρθουν"
            case .away: return "Δεν θα έρθουν"
            case .pending: return "Χωρίς απάντηση"
            }
        }
    }

    struct Replies {
        let names: [Answer:[String]]
        let next: Int?
        init?(_ page: Record, target: ResponseTarget) {
            guard page.values["event_id"] as? String == target.id,
                  page.values["event_type"] as? String == target.kind,
                  page.values["organization_id"] as? String == target.owner,
                  let rows = page.values["players"] as? [Payload], rows.count <= 200 else { return nil }
            if page.values["next_offset"] is NSNull {
                next = nil
            } else {
                guard boolean(page.values["next_offset"]) == nil, let value = page.values["next_offset"] as? Int,
                      value == target.offset + 200, value <= 100000, rows.count == 200 else { return nil }
                next = value
            }
            var seen = Set<String>(), groups = [Answer:[String]]()
            for player in rows {
                guard let id = player["id"] as? String, !id.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
                      seen.insert(id).inserted, let name = player["name"] as? String,
                      !name.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
                      player["number"] is Int, boolean(player["number"]) == nil, player["position"] is String
                else { return nil }
                let status = player["status"] is NSNull ? "no_response" : (player["status"] as? String ?? "")
                guard let answer = Answer.read(status) else { return nil }
                groups[answer,default:[]].append(name)
            }
            names = groups
        }
    }
}
