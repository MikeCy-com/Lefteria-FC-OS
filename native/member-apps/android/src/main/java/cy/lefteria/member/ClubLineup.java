package cy.lefteria.member;

import java.util.*;

/** Snapshot of one authenticated team sheet. The attendance-only reader still works on older servers. */
final class ClubLineup {
    final ClubMatch sheet;
    final boolean academy;
    final Map<String,Player> roster;
    final List<Pick> squad;
    final List<Stat> statistics;
    final String rotationNote,reviewReason;
    final Set<String> ambiguous;
    private final boolean frozen;
    private final int settings;
    private final List<String> attendance;

    record Player(String id,String name,int number,String position,String last,int starts,int reserves,int rank) {
        String label() { return number>0 ? number+" · "+name : name; }
    }
    record Pick(String id,boolean starter,String position) {}
    record Stat(String id,int minutes,int goals,int assists) {}

    private static void require(boolean valid) { if (!valid) throw new SecurityException(); }
    private static String text(Object value,int max) {
        String text=ClubDay.text(value,max);
        require(text.equals(entry(text,max)));
        return text;
    }
    private static String entry(String value,int max) {
        require(value!=null && value.codePoints().noneMatch(c->Character.isISOControl(c)
                || Character.getType(c)==Character.FORMAT || c==0x2028 || c==0x2029));
        int start=0,end=value.length();
        while (start<end && Character.isSpaceChar(value.charAt(start))) start++;
        while (end>start && Character.isSpaceChar(value.charAt(end-1))) end--;
        require(end-start<=max);
        return value.substring(start,end);
    }
    private static String note(Object value) {
        require(value instanceof String);
        String text=(String)value;
        require(text.equals(entry(text,500)));
        return text;
    }
    private static String optional(Map<String,Object> row,String key,int limit) {
        require(row.containsKey(key));
        return row.get(key)==null ? null : text(row.get(key),limit);
    }

    // A player's profile can have a blank position. A saved starter must have an explicit, valid position.
    private String suggestion(Map<String,Object> row) {
        require(row.containsKey("position"));
        if (row.get("position")==null) return null;
        if (academy || !(row.get("position") instanceof String value)) throw new SecurityException();
        try {
            String position=entry(value,40);
            return position.isEmpty()?null:position;
        } catch (SecurityException invalid) { return null; }
    }

    ClubLineup(ClubMatch sheet,Map<String,Object> page) {
        this.sheet=sheet;
        academy=ClubAgenda.ACADEMY.equals(sheet.owner);
        require(sheet.id.equals(page.get("match_id")) && sheet.owner.equals(page.get("organization_id")) &&
                sheet.host.equals(page.get("host_id")) && (academy?"grassroots":"first_team").equals(page.get("mode")) &&
                sheet.version==ClubDay.count(page.get("version")) && sheet.state.equals(page.get("state")) &&
                Boolean.valueOf(sheet.completed).equals(page.get("completed")) &&
                Boolean.valueOf(sheet.stale).equals(page.get("roster_stale")) && !sheet.stale);
        if (!(page.get("timing") instanceof Map<?,?> timing) || !(timing.get("frozen") instanceof Boolean locked))
            throw new SecurityException();
        frozen=locked;
        require(timing.keySet().containsAll(Arrays.asList("settings_version","duration_minutes","players_on_field","attendance_ids")));
        settings=timing.get("settings_version")==null ? 0 : ClubDay.count(timing.get("settings_version"));
        require((sheet.duration==0 ? settings==0 && timing.get("duration_minutes")==null && timing.get("players_on_field")==null :
                settings>0 && settings<=1000000 && sheet.duration==ClubDay.count(timing.get("duration_minutes")) &&
                        sheet.format==ClubDay.count(timing.get("players_on_field"))) &&
                (!sheet.completed && !sheet.confirmed || frozen));
        var order=new ArrayList<String>();
        if (sheet.confirmed) {
            if (!(timing.get("attendance_ids") instanceof List<?> ids) || ids.size()!=sheet.present.size())
                throw new SecurityException();
            for (Object id:ids) order.add(text(id,128));
            require(new HashSet<>(order).equals(sheet.present));
        } else require(timing.get("attendance_ids")==null);
        attendance=Collections.unmodifiableList(order);

        var eligible=new LinkedHashMap<String,Player>();
        var names=new HashMap<String,List<Player>>();
        var duplicates=new HashSet<String>();
        var ranks=new HashSet<Integer>();
        var players=ClubDay.rows(page,"roster",500);
        for (var row:players) {
            String id=text(row.get("player_id"),128),name=text(row.get("name"),200);
            if (!(row.get("number") instanceof Integer number) || number< -1 || number>100000)
                throw new SecurityException();
            String position=suggestion(row),last=optional(row,"last_assignment",8);
            require(last==null || "starter".equals(last) || "reserve".equals(last));
            int rank=academy ? ClubDay.count(row.get("rotation_rank")) : 0;
            require(academy ? rank>0 && rank<=players.size() && ranks.add(rank) :
                    row.containsKey("rotation_rank") && row.get("rotation_rank")==null);
            var player=new Player(id,name,number,position,last,ClubDay.count(row.get("starts")),
                    ClubDay.count(row.get("reserves")),rank);
            require(eligible.put(id,player)==null);
            String key=ClubAnnouncements.folded(name.replaceAll("\\p{Z}+"," "));
            names.computeIfAbsent(key,unused->new ArrayList<>()).add(player);
        }
        for (var group:names.values()) {
            if (group.size()>1 && (group.stream().anyMatch(p->p.number<=0) ||
                    group.stream().map(Player::number).distinct().count()!=group.size()))
                for (Player player:group) duplicates.add(player.id);
        }
        ambiguous=Collections.unmodifiableSet(duplicates);
        roster=Collections.unmodifiableMap(eligible);
        var selected=new ArrayList<Pick>();
        var rows=ClubDay.rows(page,"squad",60);
        require(rows.size()==sheet.squad.size());
        for (var row:rows) {
            var actual=sheet.squad.get(selected.size());
            var player=roster.get(actual.id);
            String position=optional(row,"position",40);
            require(player!=null && actual.id.equals(row.get("player_id")) && actual.name.equals(player.name)
                    && actual.number==player.number && (actual.starter?"starter":"reserve").equals(row.get("assignment"))
                    && (academy ? position==null : !actual.starter || sheet.state.equals("draft") || position!=null));
            selected.add(new Pick(actual.id,actual.starter,position));
        }
        squad=Collections.unmodifiableList(selected);
        rotationNote=note(page.get("rotation_note"));
        reviewReason=note(page.get("review_reason"));
        require((academy || rotationNote.isEmpty()) && (sheet.state.equals("rejected") ? !reviewReason.isEmpty() :
                sheet.state.equals("approved") || reviewReason.isEmpty()));
        var stats=new ArrayList<Stat>();
        for (var row:ClubDay.rows(page,"statistics",60)) {
            stats.add(new Stat(text(row.get("player_id"),128),ClubDay.count(row.get("minutes_played")),
                    ClubDay.count(row.get("goals")),ClubDay.count(row.get("assists"))));
        }
        if ("selected".equals(sheet.state) || "draft".equals(sheet.state)) require(stats.isEmpty());
        else checkStats(stats);
        statistics=Collections.unmodifiableList(stats);
    }

    private boolean writable() {
        return sheet.version<1000000 && !sheet.stale && squad.stream().noneMatch(p->ambiguous.contains(p.id));
    }
    boolean canSelect() {
        return writable() && "coach".equals(sheet.role) && !sheet.completed && !sheet.confirmed &&
                ("draft".equals(sheet.state) || "selected".equals(sheet.state));
    }
    boolean canSubmit() {
        return writable() && "coach".equals(sheet.role) && sheet.completed && !squad.isEmpty() &&
                ("selected".equals(sheet.state) || "rejected".equals(sheet.state));
    }
    boolean canReview() {
        return writable() && "management".equals(sheet.role) && sheet.completed && "submitted".equals(sheet.state);
    }
    int capacity() { return academy && sheet.format>0 ? sheet.format : 11; }
    int maxMinutes(String id) { return !sheet.confirmed ? 180 : sheet.present.contains(id) ? sheet.duration : 0; }

    // The rank already includes prior appearances, confirmed attendance and starts for this host.
    List<Pick> balanced(List<Pick> picks) {
        require(academy && canSelect());
        checkPicks(picks,false);
        if (sheet.format==0) return new ArrayList<>(picks);
        var opening=new HashSet<String>();
        picks.stream().sorted(Comparator.comparingInt(p->roster.get(p.id).rank))
                .limit(sheet.format).forEach(p->opening.add(p.id));
        var balanced=new ArrayList<Pick>();
        for (Pick pick:picks) balanced.add(new Pick(pick.id,opening.contains(pick.id),null));
        return balanced;
    }
    boolean needsNote(List<Pick> picks) {
        return academy && picks.stream().anyMatch(p->p.starter && "starter".equals(roster.get(p.id).last))
                && picks.stream().anyMatch(p->!p.starter && "reserve".equals(roster.get(p.id).last));
    }
    private void checkPicks(List<Pick> picks,boolean confirm) {
        require(picks!=null && picks.size()<=60);
        int starters=0;
        var seen=new HashSet<String>();
        for (Pick pick:picks) {
            require(pick!=null && roster.containsKey(pick.id) && seen.add(pick.id) && !ambiguous.contains(pick.id));
            if (pick.starter) starters++;
            if (pick.position!=null) require(!academy && !pick.position.isEmpty() &&
                    pick.position.equals(entry(pick.position,40)));
            if (confirm && !academy && pick.starter) require(pick.position!=null);
        }
        require(starters<=11);
        if (confirm) require(academy ? starters>0 && (sheet.format==0 || starters==Math.min(sheet.format,picks.size())) :
                starters==11);
    }
    private void checkStats(List<Stat> rows) {
        require(rows!=null && !squad.isEmpty() && rows.size()==squad.size());
        var required=new HashSet<String>();
        for (var pick:squad) required.add(pick.id);
        for (var stat:rows) {
            require(stat!=null && required.remove(stat.id) && stat.minutes>=0 && stat.minutes<=maxMinutes(stat.id)
                    && stat.goals>=0 && stat.goals<=50 && stat.assists>=0 && stat.assists<=50
                    && (stat.minutes>0 || stat.goals+stat.assists==0));
        }
    }

    Edit select(String actor,List<Pick> picks,String note,boolean confirm) {
        require(canSelect());
        checkPicks(picks,confirm);
        String checked=entry(note,500);
        require(academy ? !confirm || !needsNote(picks) || !checked.isEmpty() : checked.isEmpty());
        return new Edit(actor,confirm?"select_squad":"save_squad",confirm?"selected":"draft",
                picks,statistics,checked,"");
    }
    Edit submit(String actor,List<Stat> rows) {
        require(canSubmit());
        checkStats(rows);
        return new Edit(actor,"submit_statistics","submitted",squad,rows,rotationNote,"");
    }
    Edit review(String actor,boolean checked,boolean approve,String reason) {
        require(canReview() && checked);
        String value=entry(reason,500);
        require(approve ? reason.isEmpty() : !value.isEmpty());
        return new Edit(actor,approve?"approve":"reject",approve?"approved":"rejected",
                squad,statistics,rotationNote,value);
    }

    private boolean sameScope(ClubLineup other) {
        if (other==null) return false;
        var next=other.sheet;
        return sheet.id.equals(next.id) && sheet.owner.equals(next.owner) && sheet.host.equals(next.host)
                && sheet.date.equals(next.date) && sheet.role.equals(next.role) && sheet.completed==next.completed
                && !next.stale && sheet.format==next.format && sheet.duration==next.duration && settings==other.settings
                && attendance.equals(other.attendance) &&
                new ArrayList<>(roster.values()).equals(new ArrayList<>(other.roster.values()));
    }
    private boolean current(ClubLineup other) {
        return sameScope(other) && frozen==other.frozen && sheet.state.equals(other.sheet.state) &&
                sheet.version==other.sheet.version && squad.equals(other.squad) && statistics.equals(other.statistics)
                && rotationNote.equals(other.rotationNote) && reviewReason.equals(other.reviewReason);
    }

    /** One immutable review. Even an invalid attempt consumes the current step. */
    final class Edit {
        private enum Phase { READY, CHECKING, SENT, CLOSED }
        private Phase phase=Phase.READY;
        final String action;
        final List<Pick> picks;
        final List<Stat> stats;
        final String note,reason;
        private final String actor,target;
        private Edit(String actor,String action,String target,List<Pick> picks,List<Stat> stats,String note,String reason) {
            this.actor=text(actor,128);
            this.action=action;
            this.target=target;
            this.picks=Collections.unmodifiableList(new ArrayList<>(picks));
            this.stats=Collections.unmodifiableList(new ArrayList<>(stats));
            this.note=note;
            this.reason=reason;
        }
        synchronized boolean begin(String actor,ClubLineup shown) {
            phase=phase==Phase.READY && this.actor.equals(actor) && current(shown) ? Phase.CHECKING : Phase.CLOSED;
            return phase==Phase.CHECKING;
        }
        synchronized Map<String,Object> claim(String actor,ClubLineup fresh) {
            boolean checking=phase==Phase.CHECKING;
            phase=Phase.CLOSED;
            require(checking && this.actor.equals(actor) && current(fresh));
            Map<String,Object> body=new LinkedHashMap<>();
            body.put("action",action);
            body.put("expected_version",sheet.version);
            List<Map<String,Object>> rows=new ArrayList<>();
            if ("select_squad".equals(action) || "save_squad".equals(action)) {
                for (Pick pick:picks) {
                    Map<String,Object> row=new LinkedHashMap<>();
                    row.put("player_id",pick.id);
                    row.put("assignment",pick.starter?"starter":"reserve");
                    row.put("position",pick.position);
                    rows.add(Collections.unmodifiableMap(row));
                }
                body.put("squad",Collections.unmodifiableList(rows));
                if (academy) body.put("rotation_note",note);
            } else if ("submit_statistics".equals(action)) {
                for (Stat stat:stats) {
                    Map<String,Object> row=new LinkedHashMap<>();
                    row.put("player_id",stat.id);
                    row.put("minutes_played",stat.minutes);
                    row.put("goals",stat.goals);
                    row.put("assists",stat.assists);
                    rows.add(Collections.unmodifiableMap(row));
                }
                body.put("statistics",Collections.unmodifiableList(rows));
            } else if ("reject".equals(action)) body.put("review_reason",reason);
            phase=Phase.SENT;
            return Collections.unmodifiableMap(body);
        }
        synchronized boolean accept(String actor,ClubLineup saved) {
            boolean sent=phase==Phase.SENT;
            phase=Phase.CLOSED;
            boolean locked=frozen || !academy && "select_squad".equals(action);
            return sent && this.actor.equals(actor) && sameScope(saved) && saved.frozen==locked &&
                    saved.sheet.version==sheet.version+1 && saved.sheet.state.equals(target) &&
                    saved.squad.equals(picks) && saved.statistics.equals(stats) &&
                    saved.rotationNote.equals(note) && saved.reviewReason.equals(reason);
        }
    }
}
