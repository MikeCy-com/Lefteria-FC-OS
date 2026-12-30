package cy.lefteria.member;

import java.time.Clock;
import java.time.LocalDate;
import java.time.ZoneId;
import java.time.format.DateTimeParseException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

/** Only the selected players from a staff workspace may appear on the check-in sheet. */
final class ClubMatch {
    private static final String RESPONSES="/responses?offset=0";
    private static final ZoneId CYPRUS=ZoneId.of("Asia/Nicosia");
    final String id, owner, host, date, role, state;
    final int version, duration, format, settingsVersion;
    final List<String> attendanceOrder;
    final boolean completed, stale, confirmed, ambiguousSquad;
    final List<Player> squad;
    final Set<String> present;
    private final Set<String> selected=new HashSet<>();

    static final class Player {
        String label() { return (number>0 ? number+" · " : "")+name; }
        boolean matches(String query) {
            String text=fold(label());
            for (String word:fold(query).split("\\s+")) if (!text.contains(word)) return false;
            return true;
        }
        private static String fold(String raw) {
            return java.text.Normalizer.normalize(raw,java.text.Normalizer.Form.NFD)
                    .replaceAll("\\p{M}","").toUpperCase(java.util.Locale.ROOT).trim();
        }
        final String id, name;
        final int number;
        final boolean starter;
        Player(String id,Map<?,?> row,boolean starter) {
            this.id=id;
            name=text(row.get("name"),200);
            number=integer(row.get("number"),-1,100000);
            this.starter=starter;
        }
    }

    /** A player must have a distinguishable label, including on legacy attendance-only replies. */
    static final class PlayerNames {
        private final Map<String,Map<String,Integer>> groups=new HashMap<>();
        void add(String id,String name,int number) {
            String key=Player.fold(name).replaceAll("\\p{Z}+"," ").trim();
            groups.computeIfAbsent(key,unused->new HashMap<>()).put(id,number);
        }
        Set<String> ambiguous() {
            var result=new HashSet<String>();
            for (var group:groups.values())
                if (group.size()>1 && (group.values().stream().anyMatch(n->n<=0) ||
                        new HashSet<>(group.values()).size()!=group.size())) result.addAll(group.keySet());
            return Collections.unmodifiableSet(result);
        }
    }

    // Reuse the already scoped and encoded ClubAgenda.responsePath for this match.
    static String path(String checkedResponsePath) {
        if (checkedResponsePath==null || !checkedResponsePath.matches("/api/mobile/calendar/match/[^/?#]+/responses\\?offset=0")
                || checkedResponsePath.contains("..") || checkedResponsePath.contains("/./")) return null;
        return checkedResponsePath.substring(0,checkedResponsePath.length()-RESPONSES.length())+"/workspace";
    }

    ClubMatch(Map<String,Object> page,String id,String owner,String date,String role) {
        this.id=text(id,128);
        this.owner=owner;
        this.date=date;
        this.role=role;
        boolean academy=ClubAgenda.ACADEMY.equals(owner);
        if (!ClubAgenda.known(owner) || !("coach".equals(role) || "management".equals(role)) ||
                !id.equals(page.get("match_id")) || !owner.equals(page.get("organization_id")) ||
                !(academy?"grassroots":"first_team").equals(page.get("mode")) ||
                date==null || date.length()!=10) throw new SecurityException();
        try { LocalDate.parse(date); } catch (DateTimeParseException invalid) { throw new SecurityException(); }
        host=text(page.get("host_id"),128);
        version=integer(page.get("version"),0,1000000);
        state=text(page.get("state"),10);
        if (!Arrays.asList("draft","selected","submitted","approved","rejected").contains(state)) throw new SecurityException();
        completed=flag(page.get("completed"));
        stale=flag(page.get("roster_stale"));

        Map<String,Map<?,?>> roster=new HashMap<>();
        for (Object row:rows(page.get("roster"),500)) {
            Map<?,?> data=fields(row);
            String key=text(data.get("player_id"),128);
            if (roster.put(key,data)!=null) throw new SecurityException();
        }
        List<Player> players=new ArrayList<>();
        int starters=0;
        for (Object row:rows(page.get("squad"),60)) {
            Map<?,?> data=fields(row);
            String key=text(data.get("player_id"),128);
            boolean starter="starter".equals(data.get("assignment"));
            if ((!starter && !"reserve".equals(data.get("assignment"))) || !roster.containsKey(key) ||
                    !selected.add(key)) throw new SecurityException();
            if (starter) starters++;
            players.add(new Player(key,roster.get(key),starter));
        }
        squad=Collections.unmodifiableList(players);
        var names=new PlayerNames();
        for (var player:players) names.add(player.id,player.name,player.number);
        ambiguousSquad=!names.ambiguous().isEmpty();
        if (starters>11 || stale && !squad.isEmpty() || version==0 && (!state.equals("draft") || !squad.isEmpty()) ||
                !stale && !state.equals("draft") && (starters<1 || !academy && starters!=11) ||
                !completed && !state.equals("draft") && !state.equals("selected")) throw new SecurityException();

        Map<?,?> timing=fields(page.get("timing"));
        boolean frozen=flag(timing.get("frozen"));
        if (!timing.keySet().containsAll(Arrays.asList("settings_version","duration_minutes","players_on_field","attendance_ids")))
            throw new SecurityException();
        if (timing.get("settings_version")==null) {
            if (timing.get("duration_minutes")!=null || timing.get("players_on_field")!=null) throw new SecurityException();
            settingsVersion=0;
            duration=0;
            format=0;
        } else {
            settingsVersion=integer(timing.get("settings_version"),1,1000000);
            duration=integer(timing.get("duration_minutes"),1,180);
            format=integer(timing.get("players_on_field"),5,11);
            if (format%2==0 || !academy && format!=11) throw new SecurityException();
        }
        confirmed=timing.get("attendance_ids")!=null;
        Set<String> marks=new java.util.LinkedHashSet<>();
        if (confirmed) {
            if (!academy || !frozen || duration==0 || stale || state.equals("draft")) throw new SecurityException();
            for (Object key:rows(timing.get("attendance_ids"),60)) {
                if (!selected.contains(key) || !marks.add((String)key)) throw new SecurityException();
            }
            if (marks.isEmpty()) throw new SecurityException();
        }
        present=Collections.unmodifiableSet(marks);
        attendanceOrder=Collections.unmodifiableList(new ArrayList<>(marks));
    }

    boolean sameSheet(ClubMatch fresh) {
        if (!id.equals(fresh.id) || !host.equals(fresh.host) || !owner.equals(fresh.owner) || !role.equals(fresh.role) ||
                !date.equals(fresh.date) || !state.equals(fresh.state) || version!=fresh.version ||
                stale || fresh.stale || completed!=fresh.completed || duration!=fresh.duration || format!=fresh.format ||
                settingsVersion!=fresh.settingsVersion || !attendanceOrder.equals(fresh.attendanceOrder) ||
                squad.size()!=fresh.squad.size()) return false;
        for (int i=0;i<squad.size();i++) {
            var a=squad.get(i);
            var b=fresh.squad.get(i);
            if (!a.id.equals(b.id) || !a.name.equals(b.name) || a.number!=b.number || a.starter!=b.starter) return false;
        }
        return true;
    }

    // Kickoff requires confirmed attendance. Keep all previously confirmed sheets read-only.
    boolean canEdit(Clock clock) {
        return role.equals("coach") && owner.equals(ClubAgenda.ACADEMY) && state.equals("selected") &&
                !ambiguousSquad && !stale && !completed && !confirmed && duration>0 && version>0 && version<1000000 &&
                LocalDate.now(clock.withZone(CYPRUS)).toString().equals(date);
    }

    // The filter changes visibility only. Both sections always come from the complete squad.
    final class Review {
        final Set<String> ids;
        final String actor, summary;
        final int request;
        private Review(Set<String> checked,String actor,int request) {
            ids=Collections.unmodifiableSet(new HashSet<>(checked));
            this.actor=actor;
            this.request=request;
            StringBuilder here=new StringBuilder(),away=new StringBuilder();
            for (Player player:squad)
                (ids.contains(player.id) ? here : away).append("\n").append(player.label());
            summary="Παρόντες · "+ids.size()+here+"\n\nΑπόντες · "+(squad.size()-ids.size())+away;
        }
        boolean current(ClubMatch sheet,Set<String> checked,String identity,int revision,Clock clock) {
            return sheet==ClubMatch.this && ids.equals(checked) && actor.equals(identity) &&
                    request==revision && canEdit(clock);
        }
    }

    Review review(Set<String> ids,String actor,int request,Clock clock) {
        if (actor.isEmpty() || !canEdit(clock) || ids.isEmpty() || !selected.containsAll(ids)) return null;
        return new Review(ids,actor,request);
    }

    Map<String,Object> command(Set<String> ids,Clock clock) {
        if (!canEdit(clock) || ids.isEmpty() || !selected.containsAll(ids)) throw new SecurityException();
        List<String> checked=new ArrayList<>();
        for (Player player:squad) if (ids.contains(player.id)) checked.add(player.id);
        Map<String,Object> command=new HashMap<>();
        command.put("action","confirm_attendance");
        command.put("expected_version",version);
        command.put("attendance_ids",checked);
        return command;
    }

    // The server returns the rotation order, which need not match the order on screen.
    boolean accepts(ClubMatch saved,Set<String> ids) {
        return !ambiguousSquad && !saved.ambiguousSquad && !confirmed && role.equals("coach") && role.equals(saved.role) && saved.confirmed &&
                saved.version==version+1 && id.equals(saved.id) && owner.equals(saved.owner) &&
                host.equals(saved.host) && date.equals(saved.date) && state.equals("selected") &&
                state.equals(saved.state) && selected.equals(saved.selected) && saved.present.equals(ids);
    }

    private static String text(Object raw,int limit) {
        if (!(raw instanceof String s) || s.isEmpty() || s.length()>limit || !s.trim().equals(s) ||
                s.chars().anyMatch(Character::isISOControl)) throw new SecurityException();
        return s;
    }
    private static int integer(Object raw,int min,int max) {
        if (!(raw instanceof Integer || raw instanceof Long)) throw new SecurityException();
        long value=((Number)raw).longValue();
        if (value<min || value>max) throw new SecurityException();
        return (int)value;
    }
    private static boolean flag(Object raw) {
        if (!(raw instanceof Boolean value)) throw new SecurityException();
        return value;
    }
    private static Map<?,?> fields(Object raw) {
        if (!(raw instanceof Map<?,?> row)) throw new SecurityException();
        return row;
    }
    private static List<?> rows(Object raw,int max) {
        if (!(raw instanceof List<?> list) || list.size()>max) throw new SecurityException();
        return list;
    }
}
