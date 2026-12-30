package cy.lefteria.member;

import java.util.Arrays;
import java.util.HashSet;
import static cy.lefteria.member.MemberNavigation.Route.*;

public final class NavigationChecks {
    private static void check(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected member destination");
    }
    private static void reject(Runnable action) {
        try { action.run(); } catch (IllegalArgumentException expected) { return; }
        throw new AssertionError("Invalid choice accepted");
    }
    public static void main(String[] args) {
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
        }
        check(MemberNavigation.forMember(false,"management",false,false,false).menu.equals(Arrays.asList(HOME,ACCOUNT)));
        check(MemberNavigation.forMember(false,"fan",true,true,true).menu.isEmpty());
        check(MemberNavigation.forMember(true,"parent",true,true,true).menu.isEmpty());
        check(MemberNavigation.forMember(false,"",true,true,true).tabs.isEmpty());
        check(MemberNavigation.forMember(true,"player",false,false,true).menu.equals(
                Arrays.asList(HOME,JOURNEY,PRACTICE,CLASSES,ACCOUNT)));
        for (boolean active:new boolean[]{false,true}) for (boolean code:new boolean[]{false,true}) {
            MemberNavigation n=MemberNavigation.forMember(true,"fan",false,active,code);
            check(!n.menu.contains(CLASSES) && !n.menu.contains(ALERTS));
            check(n.menu.contains(JOURNEY)==active && n.menu.contains(LESSON)==active && n.menu.contains(PRACTICE)==active);
            check(n.menu.contains(UPDATES)==code && n.tabs.size()<=5);
        }
        check(NEWS.matches("  ΑΝΑΚΟΙΝΩΣΕΙΣ ") && !NEWS.matches("Συνδρομή"));
        check(REPORT.matches("παρουσιες") && PRACTICE.matches("παιχνιδι") && HOME.matches(""));
        System.out.println("Club and PlayerX navigation, scoped choices, eligibility and Greek menu search passed");
    }
}
