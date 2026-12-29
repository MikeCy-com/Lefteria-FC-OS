package cy.lefteria.member;

import java.time.Clock;
import java.time.LocalDate;
import java.time.YearMonth;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.Arrays;
import java.util.List;
import java.util.Locale;

/** Club calendar coordinates and workspace rules. All data still comes from scoped OS endpoints. */
final class ClubAgenda {
    static final String TEAM = "lefteria_fc", ACADEMY = "lefteria_fc_academy";
    private static final ZoneId CYPRUS = ZoneId.of("Asia/Nicosia");
    private static final Locale GREEK = Locale.forLanguageTag("el-GR");
    private static final DateTimeFormatter MONTH = DateTimeFormatter.ofPattern("LLLL yyyy", GREEK);
    private static final DateTimeFormatter DAY = DateTimeFormatter.ofPattern("EEEE d MMMM", GREEK);

    static YearMonth current(Clock clock) { return YearMonth.now(clock.withZone(CYPRUS)); }
    static String monthLabel(YearMonth month) { return month.format(MONTH); }
    static String dateLabel(String date) { return LocalDate.parse(date).format(DAY); }

    static String path(YearMonth month, int offset) {
        if (month.getYear()<1 || month.getYear()>9999 || month.toString().equals("9999-12") ||
                offset<0 || offset>100000) throw new IllegalArgumentException();
        return "/api/mobile/calendar?month="+month+"&offset="+offset;
    }

    static String schedule(String role) {
        return switch (role) {
            case "parent" -> "Πρόγραμμα παιδιών";
            case "player" -> "Το πρόγραμμά μου";
            case "coach" -> "Πρόγραμμα ομάδων";
            case "management" -> "Πρόγραμμα συλλόγου";
            default -> throw new IllegalArgumentException();
        };
    }

    static boolean member(String role) { return "parent".equals(role) || "player".equals(role); }
    static boolean known(String owner) { return TEAM.equals(owner) || ACADEMY.equals(owner); }
    static String label(String owner) {
        if (TEAM.equals(owner)) return "Πρώτη ομάδα";
        if (ACADEMY.equals(owner)) return "Ακαδημία";
        throw new IllegalArgumentException();
    }

    enum Workspace {
        TEAM_ONLY(TEAM), ACADEMY_ONLY(ACADEMY), BOTH(null), CHOOSE(null);
        final String owner;
        Workspace(String owner) { this.owner = owner; }
        boolean allows(String id) { return known(id) && (this == BOTH || id.equals(owner)); }
    }

    // Only the explicit combined Super Admin workspace can read rows from both owners.
    // The caller distinguishes the required JSON null from an omitted field.
    static Workspace workspace(String mode, Object required, String owner, List<String> options) {
        if (options.isEmpty() || options.size()>2 || options.stream().anyMatch(id -> !known(id)) ||
                options.size()==2 && options.get(0).equals(options.get(1))) return null;
        if (Boolean.TRUE.equals(required)) return owner==null ? Workspace.CHOOSE : null;
        if (!Boolean.FALSE.equals(required)) return null;
        if (owner==null) return "super_admin".equals(mode) && options.size()==2 ? Workspace.BOTH : null;
        if (!options.contains(owner)) return null;
        return TEAM.equals(owner) ? Workspace.TEAM_ONLY : Workspace.ACADEMY_ONLY;
    }

    static boolean accepts(String role, Workspace workspace, String owner, String rowOwner) {
        if (!known(rowOwner)) return false;
        if ("management".equals(role)) return workspace!=null && workspace.allows(rowOwner) &&
                java.util.Objects.equals(owner,workspace.owner);
        if ("coach".equals(role)) return owner==null;
        return member(role) && rowOwner.equals(owner);
    }

    static boolean canReply(String role, String selected, Object cancelled, String kind) {
        return member(role) && selected!=null && !selected.trim().isEmpty() && Boolean.FALSE.equals(cancelled)
            && Arrays.asList("match","event","training").contains(kind);
    }
}
