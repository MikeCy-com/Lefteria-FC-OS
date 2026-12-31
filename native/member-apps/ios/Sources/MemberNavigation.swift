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

    enum Route: CaseIterable, Hashable {
        case home, today, calendar, news, alerts, finance, report, parents, playerX
        case journey, practice, classes, lesson, updates, account

        var label: String {
            switch self {
            case .home: return "Αρχική"
            case .today: return "Σήμερα"
            case .calendar: return "Πρόγραμμα"
            case .news, .updates: return "Νέα"
            case .alerts: return "Ειδοποιήσεις"
            case .finance: return "Χρεώσεις"
            case .report: return "Παρουσίες"
            case .parents: return "Μαθήματα"
            case .playerX: return "PlayerX"
            case .journey: return "Διαδρομή"
            case .practice: return "Εξάσκηση"
            case .classes: return "Τάξεις"
            case .lesson: return "Μάθημα"
            case .account: return "Προφίλ"
            }
        }
        var title: String {
            switch self {
            case .news: return "Ανακοινώσεις"
            case .finance: return "Οικονομικά"
            case .report: return "Παρουσίες προπόνησης"
            case .parents: return "Μαθήματα για γονείς"
            case .playerX: return "Άνοιγμα PlayerX"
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
            case .today: return "calendar.badge.clock"
            case .calendar: return "calendar"
            case .news: return "newspaper"
            case .alerts, .updates: return "bell"
            case .finance: return "wallet.pass"
            case .report: return "chart.bar"
            case .parents, .lesson: return "book"
            case .playerX: return "arrow.up.forward.app"
            case .journey: return "point.topleft.down.to.point.bottomright.curvepath"
            case .practice: return "soccerball"
            case .classes: return "graduationcap"
            case .account: return "person.crop.circle"
            }
        }
        func matches(_ text: String) -> Bool {
            let query = text.trimmingCharacters(in:.whitespacesAndNewlines)
            return query.isEmpty || (title+" "+label).range(of:query,options:[.diacriticInsensitive,.caseInsensitive],
                                                            locale:Locale(identifier:"el_GR")) != nil
        }
    }

    private(set) var tabs = [Route]()
    private(set) var menu = [Route]()
    init(school: Bool, role: String, agendaReady: Bool, active: Bool, hasCode: Bool) {
        let roles = school ? ["player","fan"] : ["parent","player","coach","management"]
        guard roles.contains(role) else { return }
        tabs = [.home]
        if school {
            if role == "player" || active {
                tabs += [.journey,.practice,role == "player" ? .classes : .lesson]
            } else if hasCode { tabs.append(.updates) }
        } else if agendaReady {
            let task: Route
            switch role {
            case "parent": task = .finance
            case "coach": task = .report
            case "player": task = .playerX
            default: task = .today
            }
            tabs += [.calendar,task,.news]
        }
        menu = tabs
        if !school && agendaReady {
            if !menu.contains(.today) { menu.insert(.today,at:1) }
            menu.append(.alerts)
            if role == "parent" { menu.append(.parents) }
        }
        if school && role == "fan" && hasCode && !menu.contains(.updates) { menu.append(.updates) }
        tabs.append(.account)
        menu.append(.account)
    }
}
