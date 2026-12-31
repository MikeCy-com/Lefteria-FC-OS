import Foundation

@main
struct NavigationChecks {
    static func dock() {
        for viewport: CGFloat in [240,320,360,390,568,640,768] {
            for scale: CGFloat in [1,2] {
                let natural: [CGFloat] = [42,80,64,27,54].map { $0 * scale }
                let available = viewport - 8
                let widths = MemberNavigation.dockWidths(natural,available:available)
                let total = widths.reduce(0,+)
                let minimum = natural.map { max(44,$0) }.reduce(0,+)
                precondition(widths.count == natural.count && abs(total-max(minimum,available)) < 0.001)
                for i in natural.indices { precondition(widths[i] >= max(44,natural[i])) }
                let start = MemberNavigation.scrollFraction(offset:0,visible:available,total:total)
                let end = MemberNavigation.scrollFraction(offset:total-available,visible:available,total:total)
                precondition(start == 0 && end == (minimum > available ? 1 : 0))
            }
        }
        precondition(MemberNavigation.dockWidths([20,20],available:300) == [150,150])
        precondition(MemberNavigation.dockWidths([],available:300).isEmpty)
        precondition(MemberNavigation.scrollFraction(offset:-100,visible:320,total:500) == 0)
        precondition(MemberNavigation.scrollFraction(offset:800,visible:320,total:500) == 1)
    }
    static func dockCaptions() {
        typealias Route = MemberNavigation.Route
        let compact: [Route:String] = [.calendar:"Πλάνο",.finance:"Ποσά",.journey:"Σχολή",
                                      .practice:"Φάσεις",.account:"Εγώ"]
        for route in Route.allCases {
            precondition(route.dockLabel(.full) == route.label)
            precondition(route.dockLabel(.compact) == (compact[route] ?? route.label))
            precondition(route.dockLabel(.shortest) == (route == .home ? "Αρχή" : route.dockLabel(.compact)))
            for style in MemberNavigation.DockStyle.allCases {
                let caption = route.dockLabel(style)
                precondition(!caption.isEmpty && !caption.contains("\n") && route.matches(caption))
            }
        }
        precondition(Route.account.dockLabel(.tasks) == "Προφίλ" && Route.home.dockLabel(.compact) == "Αρχική")
        precondition(Route.calendar.matches("πλανο") && Route.practice.matches("ΦΑΣΕΙΣ"))
        precondition(Route.calendar.title == "Πρόγραμμα" && Route.finance.title == "Οικονομικά")
        precondition(Route.account.title == "Ο λογαριασμός μου" && Route.account.matches("ΕΓΩ"))
        // Synthetic measured widths include padding. Never squeeze a label to avoid overflow.
        let full = MemberNavigation.dockWidths([54,99,81,39,62],available:310)
        let short = MemberNavigation.dockWidths([54,62,54,39,38],available:310)
        let large = MemberNavigation.dockWidths([83,101,93,66,74],available:310)
        precondition(full.reduce(0,+) > 310 && large.reduce(0,+) > 310)
        precondition(abs(short.reduce(0,+)-310) < 0.001 && short.allSatisfy { $0 >= 44 })
    }

    static func inventory() {
        typealias Route = MemberNavigation.Route
        typealias Quick = MemberNavigation.Quick
        var routes = Set<Route>(), tasks = Set<Quick>()
        let flags = [false,true]
        for role in ["parent","player","coach","management","fan","unknown"] {
            for school in flags {
                let valid = (school ? ["player","fan"] : ["parent","player","coach","management"]).contains(role)
                for ready in flags {
                    for active in flags {
                        for code in flags {
                            let n = MemberNavigation(school:school,role:role,agendaReady:ready,active:active,hasCode:code)
                            precondition(n.menu.isEmpty == !valid && n.tabs.isEmpty == !valid)
                            precondition(n.tabs.count <= 5 && Set(n.tabs).isSubset(of:Set(n.menu)))
                            precondition(Set(n.tabs).count == n.tabs.count && Set(n.menu).count == n.menu.count)
                            precondition(Set(n.shortcuts).count == n.shortcuts.count)
                            if valid && !school && !ready { precondition(n.menu == [.home,.account]) }
                            let studies = school && (role == "player" || role == "fan" && active)
                            precondition(n.visibleMenu.contains(.polls) == (valid && !school && ready))
                            precondition(!n.tabs.contains(.polls) && Route.polls.matches("ψηφος"))
                            precondition(n.menu.contains(.awards) == studies && n.menu.contains(.progress) == studies)
                            if studies {
                                precondition(n.tabs == [.home,.journey,.practice,.progress,.awards])
                                precondition(n.selectedTab(role == "player" ? .classes : .lesson) == .journey)
                            }
                            precondition(n.menu.allSatisfy { $0.matches($0.title) && $0.matches($0.label) })
                            precondition(n.shortcuts.allSatisfy { n.menu.contains($0.route) && $0.matches($0.title) })
                            precondition(n.tabs.allSatisfy { n.selectedTab($0) == $0 })
                            for style in MemberNavigation.DockStyle.allCases {
                                precondition(Set(n.tabs.map { $0.dockLabel(style) }).count == n.tabs.count)
                            }
                            let today: Route? = n.tabs.contains(.today) ? .today : n.tabs.contains(.calendar) ? .calendar : nil
                            precondition(n.selectedTab(.today) == today)
                            precondition(n.selectedTab(.alerts) == nil && n.selectedTab(.parents) == nil)
                            routes.formUnion(n.menu)
                            tasks.formUnion(n.shortcuts)
                        }
                    }
                }
            }
        }
        precondition(routes == Set(Route.allCases))
        let common: Set<Quick> = [.pending,.unread,.due,.receipts]
        precondition(tasks == common.union(MemberNavigation.Position.allCases.map(Quick.position)))
    }
    static func family() {
        typealias Family = MemberNavigation.Family
        let academy = "lefteria_fc_academy", team = "lefteria_fc"
        let one = ["id":"a","organization_id":academy,"name":"Αλέξης"]
        let two = ["id":"b","organization_id":team,"name":"Αλέξης"]
        let first = MemberNavigation.Child("a",academy)!
        let second = MemberNavigation.Child("b",team)!
        var page: [String:Any] = ["players":[one],"selected_player_id":"a","organization_id":academy]
        precondition(Family(page,expected:nil)?.current?.child == first)
        page["players"] = [one,two]
        let siblings = Family(page,expected:first)!
        precondition(siblings.profiles.map(\.label) == ["Αλέξης (1)","Αλέξης (2)"])
        precondition(Family(page,expected:second) == nil)
        page["selected_player_id"] = "b"
        precondition(Family(page,expected:nil) == nil)
        page["organization_id"] = team
        precondition(Family(page,expected:second)?.current?.child == second)
        page["players"] = [one]
        precondition(Family(page,expected:second) == nil)
        page["players"] = [two,two]
        precondition(Family(page,expected:nil) == nil)
        page["players"] = [two,["id":"c","organization_id":academy,"name":"   "]]
        precondition(Family(page,expected:nil) == nil)
        page = ["players":[[String:Any]](),"selected_player_id":NSNull(),"organization_id":NSNull()]
        precondition(Family(page,expected:nil)?.profiles.isEmpty == true)
        precondition(Family(page,expected:first) == nil)
    }

    static func main() {
        family()
        inventory()
        dockCaptions()
        dock()
        typealias Child = MemberNavigation.Child
        typealias Position = MemberNavigation.Position
        let academy = "lefteria_fc_academy", team = "lefteria_fc"
        let child = Child("selected",academy)!
        precondition(child.academy && child == Child("selected",academy))
        precondition(child != Child("sibling",academy) && child != Child("selected",team))
        precondition(Child("selected",team)?.academy == false)
        precondition(Child(" ",academy) == nil && Child("selected","other") == nil)
        precondition(Position.allCases.map(\.label) == ["Τερματοφύλακας","Αμυντικός","Μέσος","Επιθετικός"])
        precondition(Position(rawValue:"unknown") == nil && Position(rawValue:"forward") == .forward)
        for role in ["parent","player","coach","management"] {
            let n = MemberNavigation(school:false,role:role,agendaReady:true,active:true,hasCode:true)
            let sections: [String:MemberNavigation.Route] = ["parent":.children,"player":.team,"coach":.players,"management":.oversight]
            precondition(n.tabs == [.home,.calendar,sections[role]!, .messages,.more])
            precondition(n.roleTab == sections[role] && n.visibleMenu == [.today,.polls,.account])
            precondition(Set(n.visibleMenu).isDisjoint(with:n.tabs))
            precondition(!n.visibleMenu.contains(.news) && !n.visibleMenu.contains(.finance))
            precondition(Set(n.tabs + [.news,.calendar,.today,.alerts]).isSubset(of:n.menu))
            precondition(Set(n.menu).count == n.menu.count)
            precondition(n.menu.contains(.finance) == (role == "parent") && n.menu.contains(.parents) == (role == "parent"))
            precondition(n.menu.contains(.report) == (role == "coach") && n.menu.contains(.playerX) == (role == "player"))
            precondition(!n.menu.contains(.journey) && !n.menu.contains(.updates))
            precondition(n.shortcuts.contains(.unread))
            precondition(n.shortcuts.contains(.pending) == ["parent","player"].contains(role))
            precondition(n.shortcuts.contains(.due) == (role == "parent"))
            precondition(n.shortcuts.contains(.receipts) == (role == "parent"))
            precondition(n.shortcuts.allSatisfy { n.menu.contains($0.route) && $0.route != .practice })
        }
        precondition(MemberNavigation(school:false,role:"management",agendaReady:false,active:false,hasCode:false).menu == [.home,.account])
        precondition(MemberNavigation(school:false,role:"fan",agendaReady:true,active:true,hasCode:true).menu.isEmpty)
        precondition(MemberNavigation(school:true,role:"parent",agendaReady:true,active:true,hasCode:true).menu.isEmpty)
        precondition(MemberNavigation(school:false,role:"",agendaReady:true,active:true,hasCode:true).tabs.isEmpty)
        precondition(MemberNavigation(school:true,role:"player",agendaReady:false,active:false,hasCode:true).menu ==
            [.home,.journey,.practice,.progress,.awards,.classes,.account])
        precondition(MemberNavigation(school:false,role:"management",agendaReady:false,active:false,hasCode:false).shortcuts.isEmpty)
        precondition(MemberNavigation(school:false,role:"fan",agendaReady:true,active:true,hasCode:true).shortcuts.isEmpty)
        precondition(MemberNavigation(school:true,role:"parent",agendaReady:true,active:true,hasCode:true).shortcuts.isEmpty)
        typealias Quick = MemberNavigation.Quick
        precondition(Quick.receipts.matches("ΑΠΟΔΕΙΞΕΙΣ") && Quick.receipts.matches("αποδειξεισ"))
        precondition(Quick.receipts.matches("  pdf   Receipt ") && !Quick.receipts.matches("pdf match"))
        precondition(Quick.pending.matches("απαντηση χωρις") && Quick.unread.matches("UNREAD"))
        precondition(Quick.due.matches("due fees") && MemberNavigation.Route.calendar.matches("αγωνες"))
        precondition(Quick.position(.midfielder).matches("χαφ") && Quick.position(.forward).matches("striker"))
        precondition(Quick.position(.defender).matches("ΑΜΥΝΤΙΚΟΣ"))
        let school = MemberNavigation(school:true,role:"player",agendaReady:false,active:false,hasCode:false)
        precondition(school.shortcuts == Position.allCases.map(Quick.position))
        for position in Position.allCases {
            let item = Quick.position(position)
            precondition(item.route == .practice && item.matches(position.rawValue))
            precondition(item.matches("") && !item.matches("unknown") && !item.matches("αποδείξεις"))
        }
        for active in [false,true] {
            for code in [false,true] {
                let n = MemberNavigation(school:true,role:"fan",agendaReady:false,active:active,hasCode:code)
                precondition(active ? n.shortcuts == school.shortcuts : n.shortcuts.isEmpty)
                precondition(!n.menu.contains(.classes) && !n.menu.contains(.alerts))
                precondition(n.menu.contains(.journey) == active && n.menu.contains(.lesson) == active && n.menu.contains(.practice) == active)
                precondition(n.menu.contains(.updates) == code && n.tabs.count <= 5)
            }
        }
        typealias Route = MemberNavigation.Route
        precondition(Route.news.matches("  ΑΝΑΚΟΙΝΩΣΕΙΣ ") && !Route.news.matches("Συνδρομή"))
        precondition(Route.report.matches("παρουσιες") && Route.practice.matches("παιχνιδι") && Route.home.matches(""))
        print("Club and PlayerX navigation, scoped shortcuts, access and bilingual menu search passed")
    }
}
