import Foundation
import CoreFoundation

// The management workspace, not a local picker, defines which owners may be displayed.
struct ClubWorkspace {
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
            ["match","event","training"].contains(item["kind"]) && boolean(item.values["is_cancelled"]) == false
    }
}
