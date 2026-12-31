package cy.lefteria.member;

import java.text.Normalizer;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

/** A projection of the current session, never a permission grant or stored preference. */
final class MemberNavigation {
    /** Keep only the confirmed selection across tabs, never the full server response. */
    record Child(String id,String organization) {
        Child {
            if (id==null || id.trim().isEmpty() || !Arrays.asList("lefteria_fc","lefteria_fc_academy").contains(organization))
                throw new IllegalArgumentException();
        }
        boolean matches(String player,String owner) {
            return id.equals(player) && organization.equals(owner);
        }
        boolean academy() { return "lefteria_fc_academy".equals(organization); }
    }

    record PlayerOption(Child child,String label) {}
    record Roster(List<PlayerOption> choices,PlayerOption selected) {
        /** Validate the entire list before making even one sibling selectable. */
        static Roster read(String role,List<PlayerOption> players,String selected,String organization,Child requested) {
            if (!ClubAgenda.member(role) || ("player".equals(role) && (players.size()>1 || requested!=null)))
                throw new SecurityException();
            java.util.Set<String> ids=new java.util.HashSet<>();
            java.util.Map<String,Integer> totals=new java.util.HashMap<>();
            for (PlayerOption player:players) {
                if (!ids.add(player.child.id) || player.label==null || player.label.trim().isEmpty() ||
                        player.label.codePointCount(0,player.label.length())>200 ||
                        player.label.chars().anyMatch(Character::isISOControl)) throw new SecurityException();
                totals.merge(player.label,1,Integer::sum);
            }
            List<PlayerOption> options=new ArrayList<>();
            java.util.Map<String,Integer> sequence=new java.util.HashMap<>();
            PlayerOption active=null;
            for (PlayerOption player:players) {
                String name=player.label;
                if (totals.get(name)>1) name+=" ("+sequence.merge(name,1,Integer::sum)+")";
                PlayerOption item=new PlayerOption(player.child,name);
                options.add(item);
                if (item.child.matches(selected,organization)) active=item;
            }
            if (active==null && (!players.isEmpty() || selected!=null || organization!=null || requested!=null) ||
                    active!=null && requested!=null && !requested.equals(active.child)) throw new SecurityException();
            return new Roster(Collections.unmodifiableList(options),active);
        }
    }

    enum PracticeTarget {
        POSITIONS, TRACK, NEXT,
        GOALKEEPER("goalkeeper"), DEFENDER("defender"), MIDFIELDER("midfielder"), FORWARD("forward");
        final String position;
        PracticeTarget() { this(null); }
        PracticeTarget(String position) { this.position=position; }
    }
    record Practice(String position,String filter) {
        Practice {
            if (!Arrays.asList("goalkeeper","defender","midfielder","forward").contains(position) ||
                    !Arrays.asList("ALL","CORE","REVIEW").contains(filter)) throw new IllegalArgumentException();
        }
        String filterFor(String target) { return position.equals(target) ? filter : "ALL"; }
        String listTitle(String target) {
            return switch (filterFor(target)) {
                case "CORE" -> "Βασικές φάσεις";
                case "REVIEW" -> "Φάσεις για επανάληψη";
                default -> "Όλες οι φάσεις";
            };
        }
        String label() {
            return switch (position) {
                case "goalkeeper" -> "Τερματοφύλακας";
                case "defender" -> "Αμυντικός";
                case "midfielder" -> "Μέσος";
                default -> "Επιθετικός";
            };
        }
    }

    enum Route {
        HOME("Αρχική"), TODAY("Σήμερα"), CALENDAR("Πρόγραμμα"), NEWS("Νέα","Ανακοινώσεις"),
        ALERTS("Ειδοποιήσεις"), FINANCE("Χρεώσεις","Οικονομικά"),
        REPORT("Παρουσίες","Παρουσίες προπόνησης"), PARENTS("Μαθήματα","Μαθήματα για γονείς"),
        PLAYER_X("PlayerX","Άνοιγμα PlayerX"), JOURNEY("Σχολή","Η διαδρομή μου"),
        PROGRESS("Πρόοδος","Η πρόοδός μου"), AWARDS("Βραβεία","Τα βραβεία μου"),
        PRACTICE("Γήπεδο","Διάβασε το παιχνίδι"), CLASSES("Τάξεις","Οι τάξεις μου"),
        LESSON("Μάθημα","Επόμενο μάθημα"), UPDATES("Νέα","Ενημερώσεις συνδρομής"),
        CHILDREN("Παιδιά"), TEAM("Ομάδα"), PLAYERS("Παίκτες"), OVERSIGHT("Εποπτεία"),
        MESSAGES("Μηνύματα"), POLLS("Δημοσκοπήσεις"), MENU("Μενού"), KIT("Στολή","Επίσημη εμφάνιση"),
        ACCOUNT("Προφίλ","Ο λογαριασμός μου");

        final String label, title;
        Route(String label) { this(label,label); }
        Route(String label,String title) { this.label=label; this.title=title; }

        String compactLabel() {
            return switch (this) {
                case CALENDAR -> "Πλάνο";
                case FINANCE -> "Ποσά";
                case ACCOUNT -> "Εγώ";
                case JOURNEY -> "Σχολή";
                case PRACTICE -> "Φάσεις";
                default -> label;
            };
        }

        boolean matches(String query) {
            String aliases=switch (this) {
                case HOME -> "home";
                case CHILDREN -> "children family";
                case TEAM -> "team";
                case PLAYERS -> "players";
                case OVERSIGHT -> "oversight management διοίκηση";
                case MESSAGES -> "chat messages";
                case POLLS -> "polls votes ψηφοφορία ψήφος";
                case MENU -> "menu";
                case KIT -> "kit shirt";
                case TODAY -> "today ημερήσιο";
                case CALENDAR -> "calendar schedule αγώνες αγώνας προπόνηση προπονήσεις ημερολόγιο";
                case NEWS -> "news announcements";
                case ALERTS -> "alerts notifications inbox";
                case FINANCE -> "fees finance συνδρομές πληρωμές";
                case REPORT -> "attendance report";
                case PARENTS -> "parents lessons";
                case PLAYER_X -> "σχολή player x";
                case JOURNEY -> "journey πορεία διαδρομή μάθημα υπενθύμιση τεστ";
                case PROGRESS -> "progress football iq πάσες αποφάσεις ιστορικό";
                case AWARDS -> "awards trophies επιτεύγματα στόχοι μετάλλια";
                case PRACTICE -> "practice training ασκήσεις θέσεις εξάσκηση οδηγός βίντεο τακτική";
                case CLASSES -> "classes quiz τάξη κουίζ";
                case LESSON -> "lesson";
                case UPDATES -> "subscription updates";
                case ACCOUNT -> "profile account logout αποσύνδεση";
            };
            return search(query,title+" "+label+" "+compactLabel()+" "+aliases);
        }
    }

    /** Shortcuts refine an existing section. They never add a permission or a tab. */
    enum Quick {
        PENDING(Route.CALENDAR,"Χωρίς απάντηση","συμμετοχή απαντήσεις εκκρεμείς πρόγραμμα pending replies rsvp unanswered"),
        UNREAD(Route.ALERTS,"Αδιάβαστες","ειδοποιήσεις ειδοποίηση unread alerts notifications"),
        DUE(Route.FINANCE,"Οφειλές έως σήμερα","οφειλή χρεώσεις πληρωμή υπόλοιπο due fees balance"),
        RECEIPTS(Route.FINANCE,"Αποδείξεις","απόδειξη εξοφλημένες χρεώσεις receipts pdf"),
        GOALKEEPER("Τερματοφύλακας","τερματοφύλακες τέρμα gk",PracticeTarget.GOALKEEPER),
        DEFENDER("Αμυντικός","άμυνα αμυντικοί cb",PracticeTarget.DEFENDER),
        MIDFIELDER("Μέσος","κέντρο χαφ μέσοι cm",PracticeTarget.MIDFIELDER),
        FORWARD("Επιθετικός","επίθεση επιθετικοί φορ striker cf",PracticeTarget.FORWARD);

        final Route route;
        final String title, terms;
        final PracticeTarget target;
        Quick(Route route,String title,String terms) { this(route,title,terms,null); }
        Quick(String title,String terms,PracticeTarget target) {
            this(Route.PRACTICE,title,"θέση εξάσκηση practice "+target.position+" "+terms,target);
        }
        Quick(Route route,String title,String terms,PracticeTarget target) {
            this.route=route; this.title=title; this.terms=terms; this.target=target;
        }
        boolean matches(String query) { return search(query,title+" "+terms); }
    }

    private static String fold(String s) {
        return Normalizer.normalize(s.trim(),Normalizer.Form.NFD)
                .replaceAll("\\p{M}+", "").toUpperCase(Locale.ROOT);
    }
    private static boolean search(String query,String text) {
        String index=fold(text);
        for (String part:fold(query).split("\\s+")) if (!index.contains(part)) return false;
        return true;
    }

    /** Menu-only sections have no selected tab. Today belongs to the schedule unless it has its own tab. */
    Route selectedTab(Route current) {
        if (tabs.contains(current)) return current;
        if ((current==Route.CLASSES || current==Route.LESSON) && menu.contains(current)) return Route.JOURNEY;
        return current==Route.TODAY && tabs.contains(Route.CALENDAR) ? Route.CALENDAR : null;
    }

    record Dock(boolean inline,int[] widths,int total) {
        int offset(int index,int viewport) {
            if (index<0 || index>=widths.length || viewport>=total) return 0;
            int left=0;
            for (int i=0;i<index;i++) left+=widths[i];
            int inset=Math.max(0,viewport-widths[index])/2;
            return Math.max(0,Math.min(total-viewport,left-inset));
        }
    }

    enum Identity { FULL, ROLE, BELOW }

    static Identity identity(int available,int title,int caption,int longestWord) {
        if (Math.max(title,caption)<=available) return Identity.FULL;
        return longestWord<=available ? Identity.ROLE : Identity.BELOW;
    }

    enum TabLabels { FULL, TIGHT, SHORT }

    // Only switch labels if the entire row will fit. Keep full names for scrollable rows.
    static TabLabels tabLabels(int width,int minimum,int[] full,int[] tight,int[] shortened) {
        if (fits(width,minimum,full)) return TabLabels.FULL;
        if (fits(width,minimum,tight)) return TabLabels.TIGHT;
        return fits(width,minimum,shortened) ? TabLabels.SHORT : TabLabels.FULL;
    }

    private static boolean fits(int width,int minimum,int[] cells) {
        for (int w:cells) width-=Math.max(minimum,w);
        return width>=0;
    }

    // Give up the outer margin first when it would be the only cause of overflow.
    static int dockGutter(int width,int minimum,int preferred,int[] stacked) {
        for (int w:stacked) width-=Math.max(minimum,w);
        return Math.max(0,Math.min(preferred,width/2));
    }

    // Work in measured pixels. Never divide the viewport before reserving each label and touch target.
    static Dock dock(int available,int minimum,int[] stacked,int[] sideBySide,boolean preferInline) {
        int[] widths=new int[stacked.length];
        int inlineTotal=0;
        for (int w:sideBySide) inlineTotal+=Math.max(minimum,w);
        boolean inline=preferInline && inlineTotal<=available;
        int total=0;
        for (int i=0;i<widths.length;i++) {
            widths[i]=Math.max(minimum,inline ? sideBySide[i] : stacked[i]);
            total+=widths[i];
        }
        int spare=Math.max(0,available-total);
        for (int i=0;i<widths.length;i++) {
            int extra=spare/(widths.length-i);
            widths[i]+=extra;
            spare-=extra;
            total+=extra;
        }
        return new Dock(inline,widths,total);
    }

    final List<Route> tabs, menu, allowed;
    final List<Quick> shortcuts;
    private MemberNavigation(List<Route> tabs, List<Route> menu,String role) {
        List<Quick> actions=new ArrayList<>();
        for (Quick action:Quick.values()) {
            if (!menu.contains(action.route)) continue;
            if (action==Quick.PENDING && !("parent".equals(role) || "player".equals(role))) continue;
            actions.add(action);
        }
        shortcuts=Collections.unmodifiableList(actions);
        this.tabs=Collections.unmodifiableList(tabs);
        allowed=Collections.unmodifiableList(menu);
        // Keep Home and header actions addressable without listing them twice in the drawer.
        this.menu=tabs.contains(Route.MENU)
                ? Collections.unmodifiableList(Arrays.asList(Route.TODAY,Route.POLLS,Route.KIT)) : allowed;
    }
    static MemberNavigation forMember(boolean school, String role, boolean agendaReady,
                                       boolean active, boolean hasCode) {
        List<Route> tabs=new ArrayList<>(), menu=new ArrayList<>();
        if (school ? !("player".equals(role) || "fan".equals(role))
                   : !Arrays.asList("parent","player","coach","management").contains(role))
            return new MemberNavigation(tabs,menu,role);
        tabs.add(Route.HOME);
        if (school) {
            if ("player".equals(role) || active) {
                Collections.addAll(tabs,Route.JOURNEY,Route.PRACTICE,Route.PROGRESS,Route.AWARDS);
            } else if (hasCode) tabs.add(Route.UPDATES);
        } else if (agendaReady) {
            tabs.add(Route.CALENDAR);
            tabs.add(switch (role) {
                case "parent" -> Route.CHILDREN;
                case "coach" -> Route.PLAYERS;
                case "player" -> Route.TEAM;
                default -> Route.OVERSIGHT;
            });
            Collections.addAll(tabs,Route.MESSAGES,Route.MENU);
        }
        menu.addAll(tabs);
        if (!school && agendaReady) {
            Collections.addAll(menu,Route.TODAY,Route.ALERTS,Route.NEWS,Route.POLLS,Route.KIT);
            switch (role) {
                case "parent" -> Collections.addAll(menu,Route.FINANCE,Route.PARENTS);
                case "coach" -> menu.add(Route.REPORT);
                case "player" -> menu.add(Route.PLAYER_X);
            }
        }
        if (school && "fan".equals(role) && hasCode && !menu.contains(Route.UPDATES)) menu.add(Route.UPDATES);
        if (tabs.contains(Route.JOURNEY)) menu.add("player".equals(role) ? Route.CLASSES : Route.LESSON);
        else if (!tabs.contains(Route.MENU)) tabs.add(Route.ACCOUNT);
        menu.add(Route.ACCOUNT);
        return new MemberNavigation(tabs,menu,role);
    }
}
