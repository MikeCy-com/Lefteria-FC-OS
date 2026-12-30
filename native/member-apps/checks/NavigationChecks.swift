import Foundation

@main
struct NavigationChecks {
    static func main() {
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
            precondition(n.tabs.count == 5 && n.tabs.first == .home && n.tabs.last == .account)
            precondition(Set(n.tabs + [.news,.calendar,.today,.alerts]).isSubset(of:n.menu))
            precondition(Set(n.menu).count == n.menu.count)
            precondition(n.menu.contains(.finance) == (role == "parent") && n.menu.contains(.parents) == (role == "parent"))
            precondition(n.menu.contains(.report) == (role == "coach") && n.menu.contains(.playerX) == (role == "player"))
            precondition(!n.menu.contains(.journey) && !n.menu.contains(.updates))
        }
        precondition(MemberNavigation(school:false,role:"management",agendaReady:false,active:false,hasCode:false).menu == [.home,.account])
        precondition(MemberNavigation(school:false,role:"fan",agendaReady:true,active:true,hasCode:true).menu.isEmpty)
        precondition(MemberNavigation(school:true,role:"parent",agendaReady:true,active:true,hasCode:true).menu.isEmpty)
        precondition(MemberNavigation(school:false,role:"",agendaReady:true,active:true,hasCode:true).tabs.isEmpty)
        precondition(MemberNavigation(school:true,role:"player",agendaReady:false,active:false,hasCode:true).menu ==
            [.home,.journey,.practice,.classes,.account])
        for active in [false,true] {
            for code in [false,true] {
                let n = MemberNavigation(school:true,role:"fan",agendaReady:false,active:active,hasCode:code)
                precondition(!n.menu.contains(.classes) && !n.menu.contains(.alerts))
                precondition(n.menu.contains(.journey) == active && n.menu.contains(.lesson) == active && n.menu.contains(.practice) == active)
                precondition(n.menu.contains(.updates) == code && n.tabs.count <= 5)
            }
        }
        typealias Route = MemberNavigation.Route
        precondition(Route.news.matches("  ΑΝΑΚΟΙΝΩΣΕΙΣ ") && !Route.news.matches("Συνδρομή"))
        precondition(Route.report.matches("παρουσιες") && Route.practice.matches("παιχνιδι") && Route.home.matches(""))
        print("Club and PlayerX navigation, scoped choices, eligibility and Greek menu search passed")
    }
}
