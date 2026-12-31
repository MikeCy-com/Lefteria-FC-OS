import Foundation

/// A projection of the current session. Route membership never replaces server authorization.
struct MemberNavigation {
    struct Child: Equatable {
        let id,organization: String
        init?(_ id: String, _ organization: String) {
            guard !id.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
                  ["lefteria_fc","lefteria_fc_academy"].contains(organization) else { return nil }
            self.id = id
            self.organization = organization
        }
        var academy: Bool { organization == "lefteria_fc_academy" }
    }
    /// Rebuild from each authorized parent calendar, including the first server-selected child.
    /// No display name is used as an identity, even when two siblings share a name.
    struct Family {
        struct Profile: Identifiable {
            let child: Child
            let label: String
            var id: String { child.id }
        }
        let profiles: [Profile]
        let current: Profile?

        init?(_ page: [String:Any], expected: Child?) {
            guard let rows = page["players"] as? [[String:Any]] else { return nil }
            if rows.isEmpty {
                guard expected == nil, page["selected_player_id"] is NSNull, page["organization_id"] is NSNull
                else { return nil }
                profiles = []
                current = nil
                return
            }
            guard let id = page["selected_player_id"] as? String, let owner = page["organization_id"] as? String,
                  let selected = Child(id,owner), expected == nil || selected == expected else { return nil }
            var seen = Set<String>(), choices = [(Child,String)](), counts = [String:Int]()
            for row in rows {
                guard let id = row["id"] as? String, seen.insert(id).inserted,
                      let owner = row["organization_id"] as? String, let child = Child(id,owner),
                      let name = (row["name"] as? String)?.trimmingCharacters(in:.whitespacesAndNewlines),
                      !name.isEmpty, name.rangeOfCharacter(from:.controlCharacters) == nil else { return nil }
                choices.append((child,name))
                counts[name,default:0] += 1
            }
            var order = [String:Int]()
            let members = choices.map { child,name in
                order[name,default:0] += 1
                let label = counts[name] == 1 ? name : "\(name) (\(order[name,default:0]))"
                return Profile(child:child,label:label)
            }
            guard let match = members.first(where:{ $0.child == selected }) else { return nil }
            profiles = members
            current = match
        }
    }

    enum Position: String, CaseIterable {
        case goalkeeper, defender, midfielder, forward
        var label: String {
            switch self {
            case .goalkeeper: return "Τερματοφύλακας"
            case .defender: return "Αμυντικός"
            case .midfielder: return "Μέσος"
            case .forward: return "Επιθετικός"
            }
        }
    }

    /// Each step keeps more familiar captions whenever the measured row still fits.
    enum DockStyle: Int, CaseIterable {
        case full, tasks, compact, shortest
    }

    enum Route: CaseIterable, Hashable {
        case children, team, players, oversight, messages, polls, more
        case home, today, calendar, news, alerts, finance, report, parents, playerX
        case journey, practice, classes, lesson, updates, account, progress, awards

        var label: String {
            switch self {
            case .home: return "Αρχική"
            case .children: return "Παιδιά"
            case .team: return "Ομάδα"
            case .players: return "Παίκτες"
            case .oversight: return "Εποπτεία"
            case .messages: return "Μηνύματα"
            case .polls: return "Δημοσκοπήσεις"
            case .more: return "Μενού"
            case .today: return "Σήμερα"
            case .calendar: return "Πρόγραμμα"
            case .news, .updates: return "Νέα"
            case .alerts: return "Ειδοποιήσεις"
            case .finance: return "Χρεώσεις"
            case .report: return "Παρουσίες"
            case .parents: return "Μαθήματα"
            case .playerX: return "PlayerX"
            case .journey: return "Σχολή"
            case .progress: return "Πρόοδος"
            case .awards: return "Βραβεία"
            case .practice: return "Γήπεδο"
            case .classes: return "Τάξεις"
            case .lesson: return "Μάθημα"
            case .account: return "Προφίλ"
            }
        }
        func dockLabel(_ style: DockStyle) -> String {
            guard style != .full else { return label }
            switch self {
            case .calendar: return "Πλάνο"
            case .finance: return "Ποσά"
            case .journey: return "Σχολή"
            case .practice: return "Φάσεις"
            case .account where style == .compact || style == .shortest: return "Εγώ"
            case .home where style == .shortest: return "Αρχή"
            default: return label
            }
        }

        var title: String {
            switch self {
            case .news: return "Ανακοινώσεις"
            case .finance: return "Οικονομικά"
            case .report: return "Παρουσίες προπόνησης"
            case .parents: return "Μαθήματα για γονείς"
            case .playerX: return "Άνοιγμα PlayerX"
            case .progress: return "Η πρόοδός μου"
            case .awards: return "Τα βραβεία μου"
            case .journey: return "Η διαδρομή μου"
            case .practice: return "Διάβασε το παιχνίδι"
            case .classes: return "Οι τάξεις μου"
            case .lesson: return "Επόμενο μάθημα"
            case .updates: return "Ενημερώσεις συνδρομής"
            case .account: return "Ο λογαριασμός μου"
            default: return label
            }
        }
        var symbol: String {
            switch self {
            case .home: return "house"
            case .children: return "person.2"
            case .team: return "tshirt"
            case .players: return "person.2"
            case .oversight: return "chart.bar"
            case .messages: return "bubble.left.and.bubble.right"
            case .polls: return "chart.bar.xaxis"
            case .more: return "square.grid.2x2"
            case .today: return "calendar.badge.clock"
            case .calendar: return "calendar"
            case .news: return "newspaper"
            case .alerts, .updates: return "bell"
            case .finance: return "wallet.pass"
            case .report: return "chart.bar"
            case .parents, .lesson: return "book"
            case .playerX: return "arrow.up.forward.app"
            case .journey: return "book"
            case .progress: return "chart.bar"
            case .awards: return "trophy"
            case .practice: return "soccerball"
            case .classes: return "graduationcap"
            case .account: return "person.crop.circle"
            }
        }
        private var aliases: String {
            switch self {
            case .home: return "home"
            case .children: return "family children παιδιά"
            case .team: return "team ομάδα"
            case .players: return "players roster παίκτες"
            case .oversight: return "oversight διοίκηση εποπτεία"
            case .messages: return "messages chat συνομιλίες"
            case .polls: return "polls votes ψηφοφορία ψήφος"
            case .more: return "menu μενού"
            case .today: return "today ημερήσιο"
            case .calendar: return "calendar schedule αγώνες αγώνας προπόνηση προπονήσεις ημερολόγιο"
            case .news: return "news announcements"
            case .alerts: return "alerts notifications inbox"
            case .finance: return "fees finance συνδρομές πληρωμές"
            case .report: return "attendance report"
            case .parents: return "parents lessons"
            case .playerX: return "σχολή player x"
            case .journey: return "journey πορεία διαδρομή μάθημα υπενθύμιση τεστ"
            case .progress: return "progress football iq πάσες αποφάσεις ιστορικό"
            case .awards: return "awards trophies επιτεύγματα στόχοι μετάλλια"
            case .practice: return "practice training ασκήσεις θέσεις εξάσκηση οδηγός βίντεο τακτική"
            case .classes: return "classes quiz τάξη κουίζ"
            case .lesson: return "lesson"
            case .updates: return "subscription updates"
            case .account: return "profile account logout αποσύνδεση"
            }
        }
        func matches(_ text: String) -> Bool {
            MemberNavigation.search(text,in:[title,label,dockLabel(.shortest),aliases].joined(separator:" "))
        }
    }

    enum Quick: Hashable {
        case pending, unread, due, receipts, position(Position)
        var route: Route {
            switch self {
            case .pending: return .calendar
            case .unread: return .alerts
            case .due,.receipts: return .finance
            case .position: return .practice
            }
        }
        var title: String {
            switch self {
            case .pending: return "Χωρίς απάντηση"
            case .unread: return "Αδιάβαστες"
            case .due: return "Οφειλές έως σήμερα"
            case .receipts: return "Αποδείξεις"
            case .position(let position): return position.label
            }
        }
        var symbol: String {
            switch self {
            case .pending: return "calendar.badge.clock"
            case .unread: return "bell.badge"
            case .due: return "wallet.pass"
            case .receipts: return "doc.text"
            case .position: return "soccerball"
            }
        }
        private var terms: String {
            switch self {
            case .pending: return "συμμετοχή απαντήσεις εκκρεμείς πρόγραμμα pending replies rsvp unanswered"
            case .unread: return "ειδοποιήσεις ειδοποίηση unread alerts notifications"
            case .due: return "οφειλή χρεώσεις πληρωμή υπόλοιπο due fees balance"
            case .receipts: return "απόδειξη εξοφλημένες χρεώσεις receipts pdf"
            case .position(let position):
                let names: String
                switch position {
                case .goalkeeper: names = "τερματοφύλακες τέρμα gk"
                case .defender: names = "άμυνα αμυντικοί cb"
                case .midfielder: names = "κέντρο χαφ μέσοι cm"
                case .forward: names = "επίθεση επιθετικοί φορ striker cf"
                }
                return "θέση εξάσκηση practice "+position.rawValue+" "+names
            }
        }
        func matches(_ text: String) -> Bool { MemberNavigation.search(text,in:title+" "+terms) }
    }
    private static func search(_ query: String,in text: String) -> Bool {
        func fold(_ value: String) -> String {
            value.folding(options:.diacriticInsensitive,locale:Locale(identifier:"el_GR")).uppercased()
        }
        let index = fold(text)
        return fold(query).split(whereSeparator:\.isWhitespace).allSatisfy { index.contains($0) }
    }

    func selectedTab(_ current: Route) -> Route? {
        if tabs.contains(current) { return current }
        if [.classes, .lesson].contains(current), menu.contains(current) { return .journey }
        return current == .today && tabs.contains(.calendar) ? .calendar : nil
    }

    // Preserve each measured caption first, then share the remaining points.
    static func dockWidths(_ measured: [CGFloat],available: CGFloat) -> [CGFloat] {
        guard !measured.isEmpty else { return [] }
        let widths = measured.map { max(44,ceil($0)) }
        let extra = max(0,available-widths.reduce(0,+))/CGFloat(widths.count)
        return widths.map { $0 + extra }
    }

    static func scrollFraction(offset: CGFloat,visible: CGFloat,total: CGFloat) -> CGFloat {
        guard total-visible > 0.5 else { return 0 }
        return max(0,min(1,offset/(total-visible)))
    }

    private(set) var shortcuts = [Quick]()
    private(set) var tabs = [Route]()
    private(set) var menu = [Route]()
    var roleTab: Route? { tabs.contains(.more) ? tabs[2] : nil }
    // A home shortcut may open a route without also listing it in the bottom sheet.
    var visibleMenu: [Route] {
        guard roleTab != nil else { return menu }
        return menu.filter { !tabs.contains($0) && ![.news,.finance,.parents,.report,.playerX,.alerts].contains($0) }
    }
    init(school: Bool, role: String, agendaReady: Bool, active: Bool, hasCode: Bool) {
        let roles = school ? ["player","fan"] : ["parent","player","coach","management"]
        guard roles.contains(role) else { return }
        tabs = [.home]
        if school {
            if role == "player" || active {
                tabs += [.journey,.practice,.progress,.awards]
            } else if hasCode { tabs.append(.updates) }
        } else if agendaReady {
            let task: Route
            switch role {
            case "parent": task = .children
            case "coach": task = .players
            case "player": task = .team
            default: task = .oversight
            }
            tabs += [.calendar,task,.messages,.more]
        }
        menu = tabs
        if !school && agendaReady {
            menu += [.today,.news,.alerts,.polls]
            if role == "parent" { menu += [.finance,.parents] }
            if role == "coach" { menu.append(.report) }
            if role == "player" { menu.append(.playerX) }
        }
        if school && role == "fan" && hasCode && !menu.contains(.updates) { menu.append(.updates) }
        if tabs.contains(.journey) { menu.append(role == "player" ? .classes : .lesson) }
        else if school || !agendaReady { tabs.append(.account) }
        menu.append(.account)
        if menu.contains(.calendar) && ["parent","player"].contains(role) { shortcuts.append(.pending) }
        if menu.contains(.alerts) { shortcuts.append(.unread) }
        if menu.contains(.finance) { shortcuts += [.due,.receipts] }
        if menu.contains(.practice) { shortcuts += Position.allCases.map(Quick.position) }
    }
}
