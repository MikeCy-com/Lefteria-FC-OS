package cy.lefteria.member;

import java.util.Arrays;
import java.util.HashSet;
import static cy.lefteria.member.MemberNavigation.Route.*;
import cy.lefteria.member.MemberNavigation.Quick;

public final class NavigationChecks {
    private static void check(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected member destination");
    }
    private static void reject(Runnable action) {
        try { action.run(); } catch (IllegalArgumentException expected) { return; }
        throw new AssertionError("Invalid choice accepted");
    }
    private static void inventory() {
        var routes=java.util.EnumSet.noneOf(MemberNavigation.Route.class);
        var tasks=java.util.EnumSet.noneOf(Quick.class);
        var flags=Arrays.asList(false,true);
        for (String role:Arrays.asList("parent","player","coach","management","fan","unknown"))
        for (boolean school:flags) for (boolean ready:flags)
        for (boolean active:flags) for (boolean code:flags) {
            var n=MemberNavigation.forMember(school,role,ready,active,code);
            boolean valid=(school ? Arrays.asList("player","fan")
                    : Arrays.asList("parent","player","coach","management")).contains(role);
            check(n.menu.isEmpty()==!valid && n.tabs.isEmpty()==!valid);
            check(n.tabs.size()<=5 && n.menu.containsAll(n.tabs));
            check(new HashSet<>(n.tabs).size()==n.tabs.size() && new HashSet<>(n.menu).size()==n.menu.size());
            check(new HashSet<>(n.shortcuts).size()==n.shortcuts.size());
            if (valid && !school && !ready) check(n.menu.equals(Arrays.asList(HOME,ACCOUNT)));
            for (var route:n.menu) check(route.matches(route.title) && route.matches(route.label));
            for (var task:n.shortcuts) check(n.menu.contains(task.route) && task.matches(task.title));
            routes.addAll(n.menu);
            tasks.addAll(n.shortcuts);
        }
        check(routes.equals(java.util.EnumSet.allOf(MemberNavigation.Route.class)));
        check(tasks.equals(java.util.EnumSet.allOf(Quick.class)));
    }
    public static void main(String[] args) {
        inventory();
        String academy="lefteria_fc_academy", team="lefteria_fc";
        var child=new MemberNavigation.Child("selected",academy);
        check(child.academy() && child.matches("selected",academy));
        check(!child.matches("sibling",academy) && !child.matches("selected",team));
        check(!child.matches(null,null) && !new MemberNavigation.Child("selected",team).academy());
        reject(()->new MemberNavigation.Child(" ",academy));
        reject(()->new MemberNavigation.Child("selected","other"));
        var practice=new MemberNavigation.Practice("forward","REVIEW");
        check(practice.label().equals("Επιθετικός") && practice.filterFor("forward").equals("REVIEW"));
        check(practice.listTitle("forward").equals("Φάσεις για επανάληψη"));
        check(practice.filterFor("defender").equals("ALL") && practice.listTitle("defender").equals("Όλες οι φάσεις"));
        check(new MemberNavigation.Practice("goalkeeper","CORE").listTitle("goalkeeper").equals("Βασικές φάσεις"));
        reject(()->new MemberNavigation.Practice("unknown","ALL"));
        reject(()->new MemberNavigation.Practice("midfielder","unknown"));
        for (String role:Arrays.asList("parent","player","coach","management")) {
            MemberNavigation n=MemberNavigation.forMember(false,role,true,true,true);
            check(n.tabs.size()==5 && n.tabs.get(0)==HOME && n.tabs.get(4)==ACCOUNT);
            check(n.menu.containsAll(n.tabs) && n.menu.containsAll(Arrays.asList(NEWS,CALENDAR,TODAY,ALERTS)));
            check(new HashSet<>(n.menu).size()==n.menu.size());
            check(n.menu.contains(FINANCE)==role.equals("parent") && n.menu.contains(PARENTS)==role.equals("parent"));
            check(n.menu.contains(REPORT)==role.equals("coach") && n.menu.contains(PLAYER_X)==role.equals("player"));
            check(!n.menu.contains(JOURNEY) && !n.menu.contains(UPDATES));
            check(n.shortcuts.contains(Quick.UNREAD));
            check(n.shortcuts.contains(Quick.PENDING)==(role.equals("parent") || role.equals("player")));
            check(n.shortcuts.contains(Quick.DUE)==role.equals("parent"));
            check(n.shortcuts.contains(Quick.RECEIPTS)==role.equals("parent"));
            check(n.shortcuts.stream().allMatch(task->n.menu.contains(task.route) && task.target==null));
        }
        check(MemberNavigation.forMember(false,"management",false,false,false).menu.equals(Arrays.asList(HOME,ACCOUNT)));
        check(MemberNavigation.forMember(false,"fan",true,true,true).menu.isEmpty());
        check(MemberNavigation.forMember(true,"parent",true,true,true).menu.isEmpty());
        check(MemberNavigation.forMember(false,"",true,true,true).tabs.isEmpty());
        check(MemberNavigation.forMember(true,"player",false,false,true).menu.equals(
                Arrays.asList(HOME,JOURNEY,PRACTICE,CLASSES,ACCOUNT)));
        check(MemberNavigation.forMember(false,"management",false,false,false).shortcuts.isEmpty());
        check(MemberNavigation.forMember(false,"fan",true,true,true).shortcuts.isEmpty());
        check(MemberNavigation.forMember(true,"parent",true,true,true).shortcuts.isEmpty());
        check(Quick.RECEIPTS.matches("ΑΠΟΔΕΙΞΕΙΣ") && Quick.RECEIPTS.matches("αποδειξεισ"));
        check(Quick.RECEIPTS.matches("  pdf   Receipt ") && !Quick.RECEIPTS.matches("pdf match"));
        check(Quick.PENDING.matches("απαντηση χωρις") && Quick.UNREAD.matches("UNREAD"));
        check(Quick.DUE.matches("due fees") && CALENDAR.matches("αγωνες") && NEWS.matches("news"));
        check(Quick.MIDFIELDER.matches("χαφ") && Quick.FORWARD.matches("striker") && Quick.DEFENDER.matches("ΑΜΥΝΤΙΚΟΣ"));
        var school=MemberNavigation.forMember(true,"player",false,false,false);
        check(school.shortcuts.size()==4 && new HashSet<>(school.shortcuts).size()==4);
        for (Quick task:school.shortcuts) {
            check(task.route==PRACTICE && task.target!=null && task.matches(task.target.position));
            check(task.matches("") && !task.matches("unknown") && !task.matches("αποδείξεις"));
            check(new MemberNavigation.Practice(task.target.position,"ALL").label().equals(task.title));
        }
        for (boolean active:new boolean[]{false,true}) for (boolean code:new boolean[]{false,true}) {
            MemberNavigation n=MemberNavigation.forMember(true,"fan",false,active,code);
            check(active ? n.shortcuts.equals(school.shortcuts) : n.shortcuts.isEmpty());
            check(!n.menu.contains(CLASSES) && !n.menu.contains(ALERTS));
            check(n.menu.contains(JOURNEY)==active && n.menu.contains(LESSON)==active && n.menu.contains(PRACTICE)==active);
            check(n.menu.contains(UPDATES)==code && n.tabs.size()<=5);
        }
        check(NEWS.matches("  ΑΝΑΚΟΙΝΩΣΕΙΣ ") && !NEWS.matches("Συνδρομή"));
        check(REPORT.matches("παρουσιες") && PRACTICE.matches("παιχνιδι") && HOME.matches(""));
        System.out.println("Club and PlayerX navigation, scoped shortcuts, access and bilingual menu search passed");
    }
}
