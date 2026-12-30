package cy.lefteria.member;

import java.util.Arrays;
import java.util.HashSet;
import static cy.lefteria.member.MemberNavigation.Route.*;

public final class NavigationChecks {
    private static void check(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected member destination");
    }
    public static void main(String[] args) {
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
        System.out.println("Club and PlayerX navigation, eligibility and Greek menu search passed");
    }
}
