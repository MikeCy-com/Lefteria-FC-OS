package cy.lefteria.member;

import java.text.Normalizer;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

/** A projection of the current session, never a permission grant or stored preference. */
final class MemberNavigation {
    /** Only explicit choices survive tab changes. Neither record holds a server response. */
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

    enum PracticeTarget { POSITIONS, TRACK, NEXT }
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
        PLAYER_X("PlayerX","Άνοιγμα PlayerX"), JOURNEY("Διαδρομή","Η διαδρομή μου"),
        PRACTICE("Εξάσκηση","Διάβασε το παιχνίδι"), CLASSES("Τάξεις","Οι τάξεις μου"),
        LESSON("Μάθημα","Επόμενο μάθημα"), UPDATES("Νέα","Ενημερώσεις συνδρομής"),
        ACCOUNT("Προφίλ","Ο λογαριασμός μου");

        final String label, title;
        Route(String label) { this(label,label); }
        Route(String label,String title) { this.label=label; this.title=title; }

        boolean matches(String query) {
            return fold(title+" "+label).contains(fold(query));
        }
        private static String fold(String s) {
            return Normalizer.normalize(s.trim(),Normalizer.Form.NFD)
                .replaceAll("\\p{M}+", "").toUpperCase(Locale.ROOT);
        }
    }

    final List<Route> tabs, menu;
    private MemberNavigation(List<Route> tabs, List<Route> menu) {
        this.tabs=Collections.unmodifiableList(tabs);
        this.menu=Collections.unmodifiableList(menu);
    }
    static MemberNavigation forMember(boolean school, String role, boolean agendaReady,
                                       boolean active, boolean hasCode) {
        List<Route> tabs=new ArrayList<>(), menu=new ArrayList<>();
        if (school ? !("player".equals(role) || "fan".equals(role))
                   : !Arrays.asList("parent","player","coach","management").contains(role))
            return new MemberNavigation(tabs,menu);
        tabs.add(Route.HOME);
        if (school) {
            if ("player".equals(role) || active) {
                Collections.addAll(tabs,Route.JOURNEY,Route.PRACTICE,
                        "player".equals(role) ? Route.CLASSES : Route.LESSON);
            } else if (hasCode) tabs.add(Route.UPDATES);
        } else if (agendaReady) {
            tabs.add(Route.CALENDAR);
            tabs.add(switch (role) {
                case "parent" -> Route.FINANCE;
                case "coach" -> Route.REPORT;
                case "player" -> Route.PLAYER_X;
                default -> Route.TODAY;
            });
            tabs.add(Route.NEWS);
        }
        menu.addAll(tabs);
        if (!school && agendaReady) {
            if (!menu.contains(Route.TODAY)) menu.add(1,Route.TODAY);
            menu.add(Route.ALERTS);
            if ("parent".equals(role)) menu.add(Route.PARENTS);
        }
        if (school && "fan".equals(role) && hasCode && !menu.contains(Route.UPDATES)) menu.add(Route.UPDATES);
        tabs.add(Route.ACCOUNT);
        menu.add(Route.ACCOUNT);
        return new MemberNavigation(tabs,menu);
    }
}
