package cy.lefteria.member;

import java.time.Clock;
import java.time.LocalDate;
import java.time.YearMonth;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.Arrays;
import java.util.List;
import java.util.Locale;
import java.util.ArrayList;
import java.util.EnumMap;
import java.util.HashSet;
import java.util.Set;
import java.net.URLEncoder;
import java.io.UnsupportedEncodingException;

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

    // Existing undecided answers remain readable, but are never a command.
    static final List<String> CHOICES=java.util.Collections.unmodifiableList(Arrays.asList("going","not_going"));
    static boolean maySubmit(String role,String selected,Object cancelled,String kind,String current,String requested) {
        return canReply(role,selected,cancelled,kind) && CHOICES.contains(requested) && !requested.equals(current)
                && (current==null || "no_response".equals(current) || "maybe".equals(current) || CHOICES.contains(current));
    }

    static boolean outstanding(String role, String selected, Object cancelled, String kind,
                               String end, String status, Clock clock) {
        if (!canReply(role,selected,cancelled,kind) ||
                !(status==null || status.equals("no_response") || status.equals("maybe"))) return false;
        try {
            return !LocalDate.parse(end).isBefore(LocalDate.now(clock.withZone(CYPRUS)));
        } catch (java.time.format.DateTimeParseException e) { return false; }
    }

    static String responsePath(String role, Workspace scope, String filter, String owner,
                               String kind, String id, Object cancelled, int offset) {
        boolean allowed = "coach".equals(role) || ("management".equals(role) &&
                scope!=null && scope.allows(owner));
        if (!allowed || !known(owner) || filter!=null && !filter.equals(owner) ||
            !Boolean.FALSE.equals(cancelled) || !Arrays.asList("match","event","training").contains(kind) ||
            id==null || id.isEmpty() || id.length()>128 || !id.equals(id.trim()) ||
            id.equals(".") || id.contains("..") || id.contains("/") || id.contains("\\") ||
            id.chars().anyMatch(Character::isISOControl) ||
            offset<0 || offset>100000 || offset%200!=0) return null;
        try {
            String segment=URLEncoder.encode(id,"UTF-8").replace("+","%20");
            return "/api/mobile/calendar/"+kind+"/"+segment+"/responses?offset="+offset;
        } catch (UnsupportedEncodingException impossible) { throw new AssertionError(impossible); }
    }
    enum Answer {
        GOING("Θα έρθουν"), AWAY("Δεν θα έρθουν"), PENDING("Χωρίς απάντηση");
        final String label;
        Answer(String label) { this.label=label; }
        static Answer read(String value) {
            if (value==null || value.equals("no_response")) return PENDING;
            return switch (value) {
                case "going" -> GOING;
                case "maybe" -> PENDING;
                case "not_going" -> AWAY;
                default -> throw new SecurityException();
            };
        }
    }
    // Validate the entire staff page before creating a single row on screen.
    // Keep only names and availability categories, never photo URLs or contact details.
    static final class Replies {
        final EnumMap<Answer,List<String>> names=new EnumMap<>(Answer.class);
        final int next;
        private final Set<String> seen=new HashSet<>();

        Replies(String id, String kind, String owner, Object event, Object type, Object organization,
                int count, int offset, Object cursor) {
            if (!id.equals(event) || !kind.equals(type) || !owner.equals(organization) ||
                !known(owner) || count<0 || count>200 || offset<0 || offset>100000 || offset%200!=0)
                throw new SecurityException();
            if (cursor==null) next=-1;
            else if (cursor instanceof Integer && (int)cursor==offset+200 && count==200 && offset<=99800)
                next=(int)cursor;
            else throw new SecurityException();
            for (Answer status : Answer.values()) names.put(status,new ArrayList<>());
        }
        void add(Object id, Object name, Object number, Object position, String status) {
            if (!(id instanceof String key) || key.trim().isEmpty() || !seen.add(key) ||
                !(name instanceof String display) || display.trim().isEmpty() ||
                !(number instanceof Integer) || !(position instanceof String)) throw new SecurityException();
            names.get(Answer.read(status)).add(display);
        }
    }
}
