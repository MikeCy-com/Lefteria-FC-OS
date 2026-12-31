package cy.lefteria.member;

import java.time.Instant;
import java.time.OffsetDateTime;
import java.util.*;

/** In-memory member ballots. The server owns eligibility, vote totals and the final choice. */
final class ClubPolls {
    private static final String BASE="/api/mobile/polls";
    private static final List<String> ROLES=Arrays.asList("parent","player","coach","management");

    static String listPath(String owner) {
        if (!ClubAgenda.known(owner)) throw new SecurityException();
        return BASE+"?organization_id="+owner;
    }

    static String votePath(String owner,UUID id) {
        if (!ClubAgenda.known(owner) || id==null) throw new SecurityException();
        return BASE+"/"+id+"/vote?organization_id="+owner;
    }

    private static UUID uuid(Object value) {
        String raw=ClubDay.text(value,36);
        UUID id=UUID.fromString(raw);
        if (!id.toString().equalsIgnoreCase(raw) || id.equals(new UUID(0,0))) throw new SecurityException();
        return id;
    }

    record Option(UUID id,String label,int votes,double percent,String image) {}
    record Poll(UUID id,String owner,String question,String details,String image,Instant expires,
                boolean multi,List<Option> options,int total,Set<UUID> previous) {
        boolean open(Instant now) { return expires==null || now.isBefore(expires); }
        // A wall-clock deadline is recalculated when the view returns or the timer fires.
        long nextCheckMillis(Instant now) {
            if (expires==null || !open(now)) return 0;
            if (expires.isAfter(now.plusSeconds(3600))) return 3_600_000;
            return Math.max(1,java.time.Duration.between(now,expires).toMillis());
        }
        List<String> command(Set<UUID> picks,Instant now) {
            if (!open(now) || picks.isEmpty() || (!multi && picks.size()!=1) || picks.equals(previous))
                return Collections.emptyList();
            var ordered=new ArrayList<String>();
            for (var option:options) if (picks.contains(option.id)) ordered.add(option.id.toString());
            return ordered.size()==picks.size() ? ordered : Collections.emptyList();
        }
        // Totals can move during review. A changed ballot or a competing vote needs another decision.
        boolean sameQuestion(Poll current) {
            if (current==null || !id.equals(current.id) || !owner.equals(current.owner) ||
                    !question.equals(current.question) || !details.equals(current.details) ||
                    !image.equals(current.image) || !Objects.equals(expires,current.expires) ||
                    multi!=current.multi || options.size()!=current.options.size()) return false;
            for (int i=0;i<options.size();i++) {
                Option a=options.get(i), b=current.options.get(i);
                if (!a.id.equals(b.id) || !a.label.equals(b.label) || !a.image.equals(b.image)) return false;
            }
            return true;
        }
        boolean canSubmit(Poll current,Set<UUID> picks,Instant now) {
            return sameQuestion(current) && previous.equals(current.previous) && !command(picks,now).isEmpty();
        }
    }

    private static String optional(Object value,int max) {
        if (value==null) return "";
        return ClubDay.text(value,max);
    }

    static Poll read(Map<String,Object> data,String owner,String role) {
        if (!ClubAgenda.known(owner) || !owner.equals(data.get("organization_id")) || !ROLES.contains(role)
                || !Boolean.TRUE.equals(data.get("is_active")) || !(data.get("multi_choice") instanceof Boolean multi)
                || !(data.get("allowed_roles") instanceof List<?> roles) || roles.size()>5 ||
                new HashSet<>(roles).size()!=roles.size() || !(roles.isEmpty() || roles.contains(role)))
            throw new SecurityException();
        for (Object value:roles) if (!ROLES.contains(value) && !"fan".equals(value)) throw new SecurityException();
        String audience=ClubDay.text(data.get("audience"),16);
        if (!"all".equals(audience) && !(owner.equals(ClubAgenda.TEAM)?"first_team":"academy").equals(audience))
            throw new SecurityException();
        int total=ClubDay.count(data.get("total_votes"));
        if (total>100000 || !data.containsKey("user_vote") || !data.containsKey("expires_at")) throw new SecurityException();
        Instant expires=data.get("expires_at")==null?null:OffsetDateTime.parse(ClubDay.text(data.get("expires_at"),64)).toInstant();
        var options=new ArrayList<Option>();
        var ids=new HashSet<UUID>();
        for (var row:ClubDay.rows(data,"options",8)) {
            UUID id=uuid(row.get("id"));
            int votes=ClubDay.count(row.get("votes"));
            if (votes>total || !ids.add(id) || !(row.get("percent") instanceof Number percent)
                    || !Double.isFinite(percent.doubleValue()) || percent.doubleValue()<0 || percent.doubleValue()>100)
                throw new SecurityException();
            options.add(new Option(id,ClubDay.text(row.get("label"),120),votes,percent.doubleValue(),optional(row.get("image_url"),2048)));
        }
        if (options.size()<2) throw new SecurityException();
        var previous=new HashSet<UUID>();
        if (data.get("user_vote")!=null) {
            if (!(data.get("user_vote") instanceof List<?> list) || list.size()>(multi?options.size():1))
                throw new SecurityException();
            for (Object entry:list) {
                UUID id=uuid(entry);
                if (!ids.contains(id) || !previous.add(id)) throw new SecurityException();
            }
        }
        return new Poll(uuid(data.get("id")),owner,ClubDay.text(data.get("question"),280),
                optional(data.get("description"),1000),optional(data.get("image_url"),2048),expires,multi,
                Collections.unmodifiableList(options),total,Collections.unmodifiableSet(previous));
    }

    static List<Poll> page(Map<String,Object> data,String owner,String role,Instant now) {
        var items=new ArrayList<Poll>();
        var seen=new HashSet<UUID>();
        for (var row:ClubDay.rows(data,"polls",50)) {
            var poll=read(row,owner,role);
            if (!seen.add(poll.id)) throw new SecurityException();
            if (poll.open(now)) items.add(poll);
        }
        return Collections.unmodifiableList(items);
    }
}
