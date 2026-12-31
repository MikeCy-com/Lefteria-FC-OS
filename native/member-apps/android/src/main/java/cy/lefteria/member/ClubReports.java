package cy.lefteria.member;

import java.net.URLEncoder;
import java.io.UnsupportedEncodingException;
import java.time.*;
import java.util.*;

/** Separate projections for published family notes, private player guidance and staff match reports. */
final class ClubReports {
    private static String text(Object raw,int limit) {
        String value=ClubDay.text(raw,limit);
        if (value.length()>limit) throw new SecurityException();
        return value;
    }
    private static UUID uuid(Object raw) {
        String value=text(raw,36);
        UUID id=UUID.fromString(value);
        if (!id.toString().equalsIgnoreCase(value) || id.equals(new UUID(0,0))) throw new SecurityException();
        return id;
    }
    private static String segment(String value) {
        if (!text(value,128).equals(value.trim()) || value.equals(".") || value.contains("..")
                || value.contains("/") || value.contains("\\")) throw new SecurityException();
        try { return URLEncoder.encode(value,"UTF-8").replace("+","%20"); }
        catch (UnsupportedEncodingException impossible) { throw new AssertionError(impossible); }
    }

    static String notesPath(String role,String player,String owner,int offset) {
        if (!ClubAgenda.known(owner)) throw new SecurityException();
        String id=segment(player);
        if ("parent".equals(role) && offset==0) return "/api/mobile/family/children/"+id+"/training-progress";
        if ("player".equals(role) && offset>=0 && offset<=10000 && offset%20==0)
            return "/api/mobile/player/coach-feedback?offset="+offset;
        throw new SecurityException();
    }

    record Note(UUID id,String author,String body,Instant sent) {}
    static List<Note> notes(String role,String player,String owner,int offset,Map<String,Object> page) {
        notesPath(role,player,owner,offset);
        boolean family=role.equals("parent");
        if (family && (!player.equals(page.get("player_id")) || !owner.equals(page.get("organization_id"))
                || !(page.get("training_hub_eligible") instanceof Boolean eligible)
                || eligible && !ClubAgenda.ACADEMY.equals(owner))) throw new SecurityException();
        var result=new ArrayList<Note>();
        var seen=new HashSet<UUID>();
        for (var entry:ClubDay.rows(page,family?"coach_reports":"items",20)) {
            var id=uuid(entry.get("id"));
            if (!seen.add(id) || !family && !owner.equals(entry.get("organization_id"))) throw new SecurityException();
            Object value=entry.get(family?"text":"message");
            if (!(value instanceof String body) || !(family ? ClubCoachFeedback.validReport(body)
                    : ClubCoachFeedback.valid(body,30,1600))) throw new SecurityException();
            String author=family?"Αναφορά προπονητή":text(entry.get("coach_name"),200);
            Instant date=OffsetDateTime.parse(text(entry.get(family?"published_at":"sent_at"),64)).toInstant();
            result.add(new Note(id,author,body,date));
        }
        return Collections.unmodifiableList(result);
    }

    record Game(String id,String owner,String title,LocalDate day) {
        String path() { return "/api/mobile/calendar/match/"+segment(id)+"/matchday/staff"; }
    }

    // Only the signed-in calendar supplies match links. The active management filter can only narrow it.
    static List<Game> games(String role,ClubAgenda.Workspace scope,String filter,YearMonth month,
                            List<Map<String,Object>> rows) {
        if (!"coach".equals(role) && !("management".equals(role) && scope!=null && scope!=ClubAgenda.Workspace.CHOOSE)
                || rows.size()>200) throw new SecurityException();
        var result=new ArrayList<Game>();
        var seen=new HashSet<String>();
        for (var row:rows) {
            String owner=text(row.get("organization_id"),32);
            if (!ClubAgenda.known(owner) || "management".equals(role) && !scope.allows(owner)
                    || !(row.get("is_cancelled") instanceof Boolean cancelled)) throw new SecurityException();
            if (filter!=null && !filter.equals(owner) || cancelled ||
                    !"match".equals(row.get("kind")) || !(row.get("status") instanceof String state)
                    || !ClubDay.finished("match",state)) continue;
            String id=text(row.get("id"),128);
            segment(id);
            LocalDate day=LocalDate.parse(text(row.get("date"),10));
            if (!seen.add(id) || !YearMonth.from(day).equals(month)) throw new SecurityException();
            result.add(new Game(id,owner,text(row.get("title"),512),day));
        }
        result.sort(Comparator.comparing(Game::day).reversed());
        return Collections.unmodifiableList(result);
    }

    static Integer next(Map<String,Object> data,int offset) {
        if (!data.containsKey("next_offset") || offset<0 || offset>100000 || offset%200!=0)
            throw new SecurityException();
        if (data.get("next_offset")==null) return null;
        int next=ClubDay.count(data.get("next_offset"));
        if (next!=offset+200 || next>100000 || ClubDay.rows(data,"items",200).size()!=200)
            throw new SecurityException();
        return next;
    }

    private static int number(Map<String,Object> row,String key,int limit) {
        int n=ClubDay.count(row.get(key));
        if (n>limit) throw new SecurityException();
        return n;
    }
    private static String score(Map<?,?> pair) {
        if (pair.containsKey("home_score")!=pair.containsKey("away_score")) throw new SecurityException();
        if (pair.get("home_score")==null && pair.get("away_score")==null) return "";
        int home=ClubDay.count(pair.get("home_score")),away=ClubDay.count(pair.get("away_score"));
        if (home>99 || away>99) throw new SecurityException();
        return home+" – "+away;
    }
    record Line(UUID id,String player,String name,String status,int minutes,int goals,int assists,
                String proposed,String reason,boolean scoreKnown,boolean reasonKnown) {
        boolean pending() { return "pending".equals(status); }
        String label() { return pending()?"Για έλεγχο":"approved".equals(status)?"Εγκρίθηκε":"Απορρίφθηκε"; }
        Line decided(boolean approve,String reason) {
            return new Line(id,player,name,approve?"approved":"rejected",minutes,goals,assists,proposed,reason,true,true);
        }
    }
    /** Missing fields come from an older server. Only two explicit nulls mean unopened. */
    record Window(Instant finished,Instant closes) {
        static Window read(Map<String,Object> page) {
            if (!page.containsKey("finished_at") || !page.containsKey("closes_at")) return null;
            if (page.get("finished_at")==null && page.get("closes_at")==null) return new Window(null,null);
            try {
                Instant start=OffsetDateTime.parse((String)page.get("finished_at")).toInstant();
                Instant end=OffsetDateTime.parse((String)page.get("closes_at")).toInstant();
                return start.plusSeconds(172800).equals(end) ? new Window(start,end) : null;
            } catch (RuntimeException invalid) { return null; }
        }
        static Window propose(LocalDate day,String time,Instant now) {
            if (!time.matches("(?:[01][0-9]|2[0-3]):[0-5][0-9]")) return null;
            var local=day.atTime(LocalTime.parse(time));
            var offsets=ClubDay.CYPRUS.getRules().getValidOffsets(local);
            if (offsets.size()!=1) return null;
            var start=local.toInstant(offsets.get(0));
            var end=start.plusSeconds(172800);
            return start.isAfter(now) || !now.isBefore(end) ? null : new Window(start,end);
        }
        boolean accepts(Game game,Map<String,Object> reply) {
            return finished!=null && game.id.equals(reply.get("match_id")) && equals(read(reply));
        }
    }

    record Review(Game game,String host,String approved,List<Line> lines,boolean scoreKnown,
                  Set<String> ambiguous,Set<String> approvedPlayers,Window window) {
        boolean unopened(Instant now) {
            LocalDate today=now.atZone(ClubDay.CYPRUS).toLocalDate();
            return host!=null && scoreKnown && approved.isEmpty() && lines.isEmpty() &&
                    window!=null && window.finished==null && ClubAgenda.ACADEMY.equals(game.owner) &&
                    !game.day.isAfter(today) && !game.day.isBefore(today.minusDays(2)) &&
                    game.day.plusDays(1).atStartOfDay(ClubDay.CYPRUS).toInstant().plusSeconds(172800).isAfter(now);
        }
        int pending() { return (int)lines.stream().filter(Line::pending).count(); }
        boolean canReview(Line line) {
            return host!=null && scoreKnown && line.scoreKnown && line.pending() && line.reasonKnown && line.reason.isEmpty()
                    && !ambiguous.contains(line.player);
        }
        boolean canApprove(Line line) {
            return canReview(line) && !approvedPlayers.contains(line.player)
                    && (approved.isEmpty() || line.proposed.isEmpty() || approved.equals(line.proposed));
        }
    }
    static Review read(Game game,Map<String,Object> data) {
        if (!ClubAgenda.known(game.owner) || !game.id.equals(data.get("match_id")) ||
                !game.owner.equals(data.get("organization_id")))
            throw new SecurityException();
        String host=data.get("host_id")==null ? null : text(data.get("host_id"),128);
        if (host!=null && !ClubCoachFeedback.valid(host,1,128)) throw new SecurityException();
        String confirmed="";
        if (data.get("approved_score")!=null) {
            if (!(data.get("approved_score") instanceof Map<?,?> pair) || (confirmed=score(pair)).isEmpty())
                throw new SecurityException();
        }
        var result=new ArrayList<Line>();
        var seen=new HashSet<UUID>();
        var playersByName=new HashMap<String,String>();
        var ambiguous=new HashSet<String>();
        var approvedPlayers=new HashSet<String>();
        for (var row:ClubDay.rows(data,"reports",5000)) {
            UUID id=uuid(row.get("id"));
            String state=text(row.get("status"),10);
            String player=text(row.get("player_id"),128),name=text(row.get("name"),200);
            int minutes=number(row,"minutes_played",180),goals=number(row,"goals",50),assists=number(row,"assists",50);
            if (!seen.add(id) || !Arrays.asList("pending","approved","rejected").contains(state)
                    || !ClubCoachFeedback.valid(player,1,128) || minutes==0 && goals+assists>0)
                throw new SecurityException();
            if ("approved".equals(state)) approvedPlayers.add(player);
            // Staff reports carry no shirt number or date of birth. A name collision is read-only.
            String folded=ClubAnnouncements.folded(name.replaceAll("\\p{Z}+"," "));
            String other=playersByName.putIfAbsent(folded,player);
            if (other!=null && !other.equals(player)) {
                ambiguous.add(other);
                ambiguous.add(player);
            }
            String reason=row.get("review_reason")!=null && !"".equals(row.get("review_reason"))
                    ?text(row.get("review_reason"),500):"";
            result.add(new Line(id,player,name,state,minutes,goals,assists,score(row),reason,
                    row.containsKey("home_score") && row.containsKey("away_score"),row.get("review_reason")!=null));
        }
        return new Review(game,host,confirmed,Collections.unmodifiableList(result),data.containsKey("approved_score"),
                Collections.unmodifiableSet(ambiguous),Collections.unmodifiableSet(approvedPlayers),Window.read(data));
    }

    /** A single confirmed management action. The API has neither a version nor an idempotency key. */
    static final class Decision {
        private enum State { READY, CHECKING, SENT, CLOSED }
        private State state=State.READY;
        private final String actor,filter,action;
        final String reason;
        private final Review shown;
        private final Line selected;

        Decision(String actor,String filter,Review review,Line line,String action,String reason) {
            if (!ClubCoachFeedback.valid(actor,1,128) || review==null || line==null ||
                    filter!=null && !filter.equals(review.game.owner) || !review.lines.contains(line) ||
                    !("approve".equals(action) ? review.canApprove(line) : "reject".equals(action) && review.canReview(line)))
                throw new SecurityException();
            this.actor=actor;
            this.filter=filter;
            shown=review;
            selected=line;
            this.action=action;
            this.reason=checkedReason(action,reason);
        }

        static String checkedReason(String action,String raw) {
            if ("approve".equals(action) && "".equals(raw)) return "";
            if (!"reject".equals(action) || raw==null || raw.codePoints().anyMatch(c->
                    Character.isISOControl(c) || Character.getType(c)==Character.FORMAT || c==0x2028 || c==0x2029))
                throw new SecurityException();
            int start=0,end=raw.length();
            while (start<end && Character.isSpaceChar(raw.charAt(start))) start++;
            while (end>start && Character.isSpaceChar(raw.charAt(end-1))) end--;
            String reason=raw.substring(start,end);
            if (!ClubCoachFeedback.valid(reason,1,500)) throw new SecurityException();
            return reason;
        }

        private boolean current(String actor,String filter) {
            return this.actor.equals(actor) && Objects.equals(this.filter,filter);
        }
        private boolean sameReportPage(Review page) {
            return page!=null && shown.game.equals(page.game) && shown.host.equals(page.host) && page.scoreKnown;
        }
        synchronized boolean begin(String actor,String filter,Game game) {
            state=state==State.READY && current(actor,filter) && shown.game.equals(game) ? State.CHECKING : State.CLOSED;
            return state==State.CHECKING;
        }
        synchronized Map<String,Object> claim(String actor,String filter,Review fresh) {
            boolean checking=state==State.CHECKING;
            state=State.CLOSED;
            if (!checking || !current(actor,filter) || !sameReportPage(fresh) || !shown.approved.equals(fresh.approved) ||
                    !fresh.lines.contains(selected) || !fresh.canReview(selected) ||
                    "approve".equals(action) && !fresh.canApprove(selected)) throw new SecurityException();
            Map<String,Object> command=new LinkedHashMap<>();
            command.put("report_id",selected.id.toString());
            command.put("action",action);
            command.put("reason",reason);
            state=State.SENT;
            return Collections.unmodifiableMap(command);
        }
        synchronized boolean accept(String actor,String filter,Review receipt) {
            boolean sent=state==State.SENT;
            state=State.CLOSED;
            boolean approve="approve".equals(action);
            String expected=approve && !selected.proposed.isEmpty() ? selected.proposed : shown.approved;
            return sent && current(actor,filter) && sameReportPage(receipt) && expected.equals(receipt.approved)
                    && receipt.lines.contains(selected.decided(approve,reason)) && (!approve || receipt.lines.stream()
                    .filter(row->selected.player.equals(row.player) && "approved".equals(row.status)).count()==1);
        }
    }
}
