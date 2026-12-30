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
        if (pair.get("home_score")==null && pair.get("away_score")==null) return "";
        int home=ClubDay.count(pair.get("home_score")),away=ClubDay.count(pair.get("away_score"));
        if (home>99 || away>99) throw new SecurityException();
        return home+" – "+away;
    }
    record Line(UUID id,String name,String status,int minutes,int goals,int assists,String proposed,String reason) {
        boolean pending() { return "pending".equals(status); }
        String label() { return pending()?"Σε αναμονή":"approved".equals(status)?"Εγκρίθηκε":"Απορρίφθηκε"; }
    }
    record Review(String approved,List<Line> lines) {
        int pending() { return (int)lines.stream().filter(Line::pending).count(); }
    }
    static Review read(Game game,Map<String,Object> data) {
        if (!game.id.equals(data.get("match_id")) || !game.owner.equals(data.get("organization_id")))
            throw new SecurityException();
        String confirmed="";
        if (data.get("approved_score")!=null) {
            if (!(data.get("approved_score") instanceof Map<?,?> pair) || (confirmed=score(pair)).isEmpty())
                throw new SecurityException();
        }
        var result=new ArrayList<Line>();
        var seen=new HashSet<UUID>();
        for (var row:ClubDay.rows(data,"reports",5000)) {
            UUID id=uuid(row.get("id"));
            String state=text(row.get("status"),10);
            text(row.get("player_id"),128);
            int minutes=number(row,"minutes_played",180),goals=number(row,"goals",50),assists=number(row,"assists",50);
            if (!seen.add(id) || !Arrays.asList("pending","approved","rejected").contains(state)
                    || minutes==0 && goals+assists>0) throw new SecurityException();
            String reason="rejected".equals(state) && row.get("review_reason")!=null && !"".equals(row.get("review_reason"))
                    ?text(row.get("review_reason"),500):"";
            result.add(new Line(id,text(row.get("name"),200),state,minutes,goals,assists,score(row),reason));
        }
        return new Review(confirmed,Collections.unmodifiableList(result));
    }
}
