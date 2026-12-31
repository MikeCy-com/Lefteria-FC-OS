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
    private static void invalidFamily(Runnable op) {
        try { op.run(); } catch (SecurityException expected) { return; }
        throw new AssertionError("Unexpected player selection");
    }
    private static void roster() {
        var a=new MemberNavigation.Child("a",ClubAgenda.ACADEMY);
        var b=new MemberNavigation.Child("b",ClubAgenda.TEAM);
        var first=new MemberNavigation.PlayerOption(a,"Άρης");
        var second=new MemberNavigation.PlayerOption(b,"Άρης");
        var both=Arrays.asList(first,second);
        var family=MemberNavigation.Roster.read("parent",both,"b",ClubAgenda.TEAM,null);
        check(family.selected().child().equals(b) && family.choices().size()==2);
        check(!family.choices().get(0).label().equals(family.selected().label()));
        var one=java.util.Collections.singletonList(first);
        check(MemberNavigation.Roster.read("parent",one,"a",ClubAgenda.ACADEMY,a).selected().child().academy());
        check(MemberNavigation.Roster.read("player",one,"a",ClubAgenda.ACADEMY,null).selected().equals(first));
        check(MemberNavigation.Roster.read("parent",java.util.Collections.emptyList(),null,null,null).selected()==null);
        invalidFamily(()->MemberNavigation.Roster.read("parent",java.util.Collections.emptyList(),null,ClubAgenda.ACADEMY,null));
        invalidFamily(()->MemberNavigation.Roster.read("parent",both,"a",ClubAgenda.TEAM,null));
        invalidFamily(()->MemberNavigation.Roster.read("parent",both,"a",ClubAgenda.ACADEMY,b));
        invalidFamily(()->MemberNavigation.Roster.read("parent",one,"b",ClubAgenda.TEAM,b));
        invalidFamily(()->MemberNavigation.Roster.read("parent",java.util.Collections.emptyList(),null,null,a));
        invalidFamily(()->MemberNavigation.Roster.read("parent",Arrays.asList(first,first),"a",ClubAgenda.ACADEMY,null));
        invalidFamily(()->MemberNavigation.Roster.read("player",both,"a",ClubAgenda.ACADEMY,null));
        invalidFamily(()->MemberNavigation.Roster.read("player",one,"a",ClubAgenda.ACADEMY,a));
        invalidFamily(()->MemberNavigation.Roster.read("coach",one,"a",ClubAgenda.ACADEMY,null));
    }
    private static void dock() {
        check(MemberNavigation.identity(155,132,84,84)==MemberNavigation.Identity.FULL);
        check(MemberNavigation.identity(110,132,84,84)==MemberNavigation.Identity.ROLE);
        check(MemberNavigation.identity(92,75,127,92)==MemberNavigation.Identity.ROLE);
        check(MemberNavigation.identity(91,75,127,92)==MemberNavigation.Identity.BELOW);
        check(MemberNavigation.identity(0,75,127,92)==MemberNavigation.Identity.BELOW);
        for (var route:MemberNavigation.Route.values()) {
            check(!route.compactLabel().isBlank() && route.matches(route.compactLabel()));
        }
        check(!CALENDAR.compactLabel().equals(TODAY.compactLabel()));
        check(REPORT.compactLabel().equals(REPORT.label));
        check(ACCOUNT.compactLabel().equals("Εγώ") && ACCOUNT.title.equals("Ο λογαριασμός μου"));
        int[] full={65,109,96,39,69}, tight={61,105,92,35,65}, shortText={61,56,92,35,36};
        check(MemberNavigation.tabLabels(432,48,full,tight,shortText)==MemberNavigation.TabLabels.FULL);
        check(MemberNavigation.tabLabels(374,48,full,tight,shortText)==MemberNavigation.TabLabels.TIGHT);
        check(MemberNavigation.tabLabels(320,48,full,tight,shortText)==MemberNavigation.TabLabels.SHORT);
        check(MemberNavigation.tabLabels(305,48,full,tight,shortText)==MemberNavigation.TabLabels.SHORT);
        check(MemberNavigation.tabLabels(304,48,full,tight,shortText)==MemberNavigation.TabLabels.FULL);
        // The labels fit after reclaiming a single pixel from the outer margin.
        int[] coach={54,80,75,48,56};
        check(MemberNavigation.dockGutter(320,48,4,coach)==3);
        check(MemberNavigation.dockGutter(360,48,4,coach)==4);
        check(MemberNavigation.dockGutter(280,48,4,coach)==0);
        check(MemberNavigation.dockGutter(240,48,4,new int[]{20,24,34,41,20})==0);
        // Synthetic measured sizes include label padding. The first and last targets
        // must remain whole even when the middle label is much wider than its peers.
        for (int viewport:new int[]{240,320,360,390,568,640,768}) for (int scale:new int[]{1,2}) {
            int[] stacked={42*scale,80*scale,64*scale,27*scale,54*scale};
            int[] inline=Arrays.stream(stacked).map(w->w+30).toArray();
            int available=viewport-2*MemberNavigation.dockGutter(viewport,48,4,stacked);
            var plan=MemberNavigation.dock(available,48,stacked,inline,viewport>=568);
            boolean fits=Arrays.stream(inline).map(w->Math.max(w,48)).sum()<=available;
            check(plan.inline()==(viewport>=568 && fits));
            int[] natural=plan.inline() ? inline : stacked;
            int total=0;
            for (int i=0;i<natural.length;i++) {
                check(plan.widths()[i]>=Math.max(48,natural[i]));
                total+=plan.widths()[i];
            }
            check(total==Math.max(available,Arrays.stream(natural).map(w->Math.max(w,48)).sum()));
            check(plan.total()==total);
            check(plan.offset(0,available)==0);
            check(plan.offset(4,available)==Math.max(0,total-available));
            check(plan.offset(-1,available)==0);
        }
        check(MemberNavigation.dock(300,48,new int[]{20,20},new int[]{75,75},false).widths()[0]==150);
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
            check(n.allowed.isEmpty()==!valid && n.tabs.isEmpty()==!valid);
            check(n.tabs.size()<=5 && n.allowed.containsAll(n.tabs));
            check(new HashSet<>(n.tabs).size()==n.tabs.size() && new HashSet<>(n.allowed).size()==n.allowed.size());
            check(new HashSet<>(n.shortcuts).size()==n.shortcuts.size());
            if (valid && !school && !ready) check(n.allowed.equals(Arrays.asList(HOME,ACCOUNT)));
            boolean studies=school && ("player".equals(role) || "fan".equals(role) && active);
            check(n.menu.contains(POLLS)==(valid && !school && ready));
            check(!n.tabs.contains(POLLS) && POLLS.matches("ψηφος"));
            check(n.allowed.contains(AWARDS)==studies && n.allowed.contains(PROGRESS)==studies);
            if (studies) {
                check(n.tabs.equals(Arrays.asList(HOME,JOURNEY,PRACTICE,PROGRESS,AWARDS)));
                check(n.selectedTab("player".equals(role) ? CLASSES : LESSON)==JOURNEY);
            }
            for (var route:n.allowed) check(route.matches(route.title) && route.matches(route.label));
            for (var task:n.shortcuts) check(n.allowed.contains(task.route) && task.matches(task.title));
            for (var tab:n.tabs) check(n.selectedTab(tab)==tab);
            check(n.selectedTab(TODAY)==(n.tabs.contains(TODAY) ? TODAY : n.tabs.contains(CALENDAR) ? CALENDAR : null));
            check(n.selectedTab(ALERTS)==null && n.selectedTab(PARENTS)==null);
            routes.addAll(n.allowed);
            tasks.addAll(n.shortcuts);
        }
        check(routes.equals(java.util.EnumSet.allOf(MemberNavigation.Route.class)));
        check(tasks.equals(java.util.EnumSet.allOf(Quick.class)));
    }
    public static void main(String[] args) {
        inventory();
        roster();
        dock();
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
            var middle=switch(role) {
                case "parent" -> CHILDREN;
                case "coach" -> PLAYERS;
                case "player" -> TEAM;
                default -> OVERSIGHT;
            };
            check(n.tabs.equals(Arrays.asList(HOME,CALENDAR,middle,MESSAGES,MENU)));
            check(n.menu.equals(Arrays.asList(TODAY,POLLS,KIT)) && java.util.Collections.disjoint(n.tabs,n.menu));
            check(n.allowed.contains(ACCOUNT) && n.allowed.containsAll(n.menu));
            for (var option:Arrays.asList(CHILDREN,PLAYERS,TEAM,OVERSIGHT)) check(n.allowed.contains(option)==(option==middle));
            check(n.allowed.containsAll(n.tabs) && n.allowed.containsAll(Arrays.asList(NEWS,CALENDAR,TODAY,ALERTS)));
            check(new HashSet<>(n.allowed).size()==n.allowed.size());
            check(n.allowed.contains(FINANCE)==role.equals("parent") && n.allowed.contains(PARENTS)==role.equals("parent"));
            check(n.allowed.contains(REPORT)==role.equals("coach") && n.allowed.contains(PLAYER_X)==role.equals("player"));
            check(!n.allowed.contains(JOURNEY) && !n.allowed.contains(UPDATES));
            check(n.shortcuts.contains(Quick.UNREAD));
            check(n.shortcuts.contains(Quick.PENDING)==(role.equals("parent") || role.equals("player")));
            check(n.shortcuts.contains(Quick.DUE)==role.equals("parent"));
            check(n.shortcuts.contains(Quick.RECEIPTS)==role.equals("parent"));
            check(n.shortcuts.stream().allMatch(task->n.allowed.contains(task.route) && task.target==null));
        }
        check(MemberNavigation.forMember(false,"management",false,false,false).menu.equals(Arrays.asList(HOME,ACCOUNT)));
        check(MemberNavigation.forMember(false,"fan",true,true,true).menu.isEmpty());
        check(MemberNavigation.forMember(true,"parent",true,true,true).menu.isEmpty());
        check(MemberNavigation.forMember(false,"",true,true,true).tabs.isEmpty());
        check(MemberNavigation.forMember(true,"player",false,false,true).menu.equals(
                Arrays.asList(HOME,JOURNEY,PRACTICE,PROGRESS,AWARDS,CLASSES,ACCOUNT)));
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
            check(!n.allowed.contains(CLASSES) && !n.allowed.contains(ALERTS));
            check(n.allowed.contains(JOURNEY)==active && n.allowed.contains(LESSON)==active && n.allowed.contains(PRACTICE)==active);
            check(n.allowed.contains(UPDATES)==code && n.tabs.size()<=5);
        }
        check(NEWS.matches("  ΑΝΑΚΟΙΝΩΣΕΙΣ ") && !NEWS.matches("Συνδρομή"));
        check(REPORT.matches("παρουσιες") && PRACTICE.matches("παιχνιδι") && HOME.matches(""));
        System.out.println("Club and PlayerX navigation, scoped shortcuts, access and bilingual menu search passed");
    }
}
