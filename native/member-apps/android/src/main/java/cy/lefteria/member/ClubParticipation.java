package cy.lefteria.member;

import java.time.*;
import java.util.*;

/** One authenticated account, one match and the selected participant.
 * The ballot belongs to the account, even when two siblings played. */
final class ClubParticipation {
    record Candidate(String id,String name,int number) {
        String label() { return number>0 ? number+" · "+name : name; }
    }
    record Score(int home,int away) {
        String label() { return home+" – "+away; }
    }
    record Metrics(int minutes,int goals,int assists,Score score) {}
    record Report(UUID id,UUID request,String status,Metrics values) {
        String label() {
            return switch (status) {
                case "pending" -> "Σε αναμονή";
                case "approved" -> "Εγκρίθηκε";
                default -> "Απορρίφθηκε";
            };
        }
    }
    record Winner(Candidate member,int votes) {}

    final String role,match,owner,player,date;
    final Instant closes;
    final boolean open;
    final int duration;
    final Score approved;
    final List<Candidate> candidates;
    final Candidate selected,vote;
    final List<Winner> winners;
    final List<Report> reports;
    final Set<String> ambiguous;
    private final String actor;
    private final Set<String> own;

    private static void require(boolean valid) { if (!valid) throw new SecurityException(); }
    private static String text(Object raw,int limit) {
        String value=ClubDay.text(raw,limit);
        require(value.length()<=limit && value.trim().equals(value) && !value.matches("[\\p{Z}]*"));
        return value;
    }
    private static UUID uuid(Object value) {
        String raw=text(value,36);
        try {
            UUID id=UUID.fromString(raw);
            require(id.toString().equalsIgnoreCase(raw) && !id.equals(new UUID(0,0)));
            return id;
        } catch (IllegalArgumentException ex) { throw new SecurityException(); }
    }
    private static Score score(Integer home,Integer away) {
        if (home==null && away==null) return null;
        require(home!=null && away!=null && home>=0 && home<=99 && away>=0 && away<=99);
        return new Score(home,away);
    }
    private static Score score(Map<?,?> row) {
        require(row.containsKey("home_score") && row.containsKey("away_score"));
        Object h=row.get("home_score"),a=row.get("away_score");
        return h==null && a==null ? null : score(ClubDay.count(h),ClubDay.count(a));
    }
    private Metrics metrics(int minutes,int goals,int assists,Score score) {
        require(minutes>=0 && minutes<=duration && goals>=0 && goals<=50 && assists>=0 && assists<=50 &&
                (minutes>0 || goals+assists==0));
        return new Metrics(minutes,goals,assists,score);
    }

    ClubParticipation(String actor,String role,String match,String owner,String player,String date,Map<String,Object> page) {
        this.actor=text(actor,128);
        this.player=text(player,128);
        this.role=role;
        this.match=text(match,128);
        this.owner=owner;
        this.date=text(date,10);
        require(ClubAgenda.member(role) && ClubAgenda.known(owner) && match.equals(page.get("match_id")) &&
                owner.equals(page.get("organization_id")) && page.get("open") instanceof Boolean &&
                page.containsKey("approved_score") && page.containsKey("my_vote_player_id"));
        try {
            require(date.length()==10 && LocalDate.parse(date).getYear()>0);
            closes=OffsetDateTime.parse(text(page.get("closes_at"),64)).toInstant();
        } catch (DateTimeException ex) { throw new SecurityException(); }
        open=(Boolean)page.get("open");
        duration=ClubDay.count(page.get("duration_minutes"));
        require(duration>=1 && duration<=180);
        if (page.get("approved_score")==null) approved=null;
        else {
            if (!(page.get("approved_score") instanceof Map<?,?> raw)) throw new SecurityException();
            approved=score(raw);
            require(approved!=null);
        }
        if (!(page.get("own_player_ids") instanceof List<?> ids) || ids.size()>60 || !ids.contains(player) ||
                ("player".equals(role) && ids.size()!=1)) throw new SecurityException();
        var owned=new HashSet<String>();
        for (Object id:ids) require(owned.add(text(id,128)));
        own=Collections.unmodifiableSet(owned);

        var people=new LinkedHashMap<String,Candidate>();
        var labels=new HashMap<String,String>();
        var duplicates=new HashSet<String>();
        for (var row:ClubDay.rows(page,"candidates",60)) {
            String id=text(row.get("id"),128),name=text(row.get("name"),200);
            if (!(row.get("number") instanceof Integer number) || number< -1 || number>100000)
                throw new SecurityException();
            var member=new Candidate(id,name,number);
            require(people.put(id,member)==null);
            String key=ClubAnnouncements.folded(member.label().replaceAll("\\p{Z}+"," "));
            String prior=labels.putIfAbsent(key,id);
            if (prior!=null) { duplicates.add(prior); duplicates.add(id); }
        }
        require(people.keySet().containsAll(own));
        candidates=Collections.unmodifiableList(new ArrayList<>(people.values()));
        ambiguous=Collections.unmodifiableSet(duplicates);
        selected=people.get(player);
        Object previous=page.get("my_vote_player_id");
        vote=previous==null ? null : people.get(text(previous,128));
        require(previous==null || vote!=null);

        var winners=new ArrayList<Winner>();
        var winnersSeen=new HashSet<String>();
        for (var row:ClubDay.rows(page,"winners",60)) {
            String id=text(row.get("player_id"),128);
            int votes=ClubDay.count(row.get("votes"));
            require(!open && people.containsKey(id) && winnersSeen.add(id) && votes>0 &&
                    (winners.isEmpty() || winners.get(0).votes==votes));
            winners.add(new Winner(people.get(id),votes));
        }
        this.winners=Collections.unmodifiableList(winners);
        var reports=new ArrayList<Report>();
        var seen=new HashSet<UUID>();
        var requests=new HashSet<UUID>();
        var active=new HashSet<String>();
        for (var row:ClubDay.rows(page,"reports",500)) {
            String target=text(row.get("player_id"),128),status=text(row.get("status"),10);
            UUID id=uuid(row.get("id")),request=uuid(row.get("request_id"));
            require(own.contains(target) && seen.add(id) && requests.add(request) &&
                    ("rejected".equals(status) || (("pending".equals(status) || "approved".equals(status)) && active.add(target))));
            if (!target.equals(player)) continue;
            Metrics values=metrics(ClubDay.count(row.get("minutes_played")),ClubDay.count(row.get("goals")),
                    ClubDay.count(row.get("assists")),score(row));
            reports.add(new Report(id,request,status,values));
        }
        this.reports=Collections.unmodifiableList(reports);
    }

    boolean available() {
        Instant now=Instant.now();
        return open && now.isBefore(closes) && !now.isBefore(closes.minusSeconds(48*3600));
    }
    boolean canSubmit() {
        return available() && !ambiguous.contains(player) && reports.stream().allMatch(r->r.status.equals("rejected"));
    }
    Edit submit(int minutes,int goals,int assists,Integer home,Integer away) {
        Score proposed=score(home,away);
        require(canSubmit() && (proposed==null || approved==null || approved.equals(proposed)));
        return new Edit("submit",selected,metrics(minutes,goals,assists,proposed));
    }
    Edit vote(String id) {
        require(available() && !ambiguous.contains(id));
        for (Candidate member:candidates)
            if (member.id.equals(id) && !member.equals(vote)) return new Edit("vote",member,null);
        throw new SecurityException();
    }

    private boolean sameScope(ClubParticipation other) {
        return other!=null && actor.equals(other.actor) && role.equals(other.role) && match.equals(other.match) &&
                owner.equals(other.owner) && player.equals(other.player) && date.equals(other.date) &&
                duration==other.duration && closes.equals(other.closes) && candidates.equals(other.candidates) &&
                own.equals(other.own) && Objects.equals(approved,other.approved);
    }

    /** Consume the confirmation once. A missing or changed response requires a fresh read. */
    final class Edit {
        final String action;
        final Candidate target;
        final Metrics values;
        private final UUID request;
        private enum Phase { READY, CHECKING, SENT, CLOSED }
        private Phase phase=Phase.READY;

        private Edit(String action,Candidate target,Metrics values) {
            this.action=action;
            this.target=target;
            this.values=values;
            request=values==null ? null : UUID.randomUUID();
        }
        boolean begin(String current,ClubParticipation shown) {
            boolean valid=phase==Phase.READY && actor.equals(current) && shown==ClubParticipation.this && available();
            phase=valid ? Phase.CHECKING : Phase.CLOSED;
            return valid;
        }
        Map<String,Object> claim(String current,ClubParticipation fresh) {
            boolean valid=phase==Phase.CHECKING;
            phase=Phase.CLOSED;
            require(valid && actor.equals(current) && sameScope(fresh) && fresh.available() &&
                    Objects.equals(vote,fresh.vote) && reports.equals(fresh.reports));
            var body=new LinkedHashMap<String,Object>();
            body.put("action",action);
            body.put("player_id",target.id);
            if (values!=null) {
                body.put("request_id",request.toString());
                body.put("minutes_played",values.minutes);
                body.put("goals",values.goals);
                body.put("assists",values.assists);
                if (values.score!=null) {
                    body.put("home_score",values.score.home);
                    body.put("away_score",values.score.away);
                }
            }
            phase=Phase.SENT;
            return Collections.unmodifiableMap(body);
        }
        boolean accept(String current,ClubParticipation saved) {
            boolean valid=phase==Phase.SENT;
            phase=Phase.CLOSED;
            if (!valid || !actor.equals(current) || !sameScope(saved)) return false;
            if (values==null) return target.equals(saved.vote) && reports.equals(saved.reports);
            if (!Objects.equals(vote,saved.vote) || saved.reports.size()!=reports.size()+1 ||
                    !saved.reports.containsAll(reports)) return false;
            for (Report row:saved.reports)
                if (row.request.equals(request) && "pending".equals(row.status) && values.equals(row.values)) return true;
            return false;
        }
    }
}
