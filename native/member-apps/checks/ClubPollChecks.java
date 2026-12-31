package cy.lefteria.member;

import java.time.Instant;
import java.util.*;

final class ClubPollChecks {
    static final String owner=ClubAgenda.ACADEMY;
    static final UUID id=UUID.fromString("01ae4000-0611-4100-a000-000000000001");
    static final UUID a=UUID.fromString("01ae4000-0611-4100-a000-000000000002");
    static final UUID b=UUID.fromString("01ae4000-0611-4100-a000-000000000003");
    static final Instant now=Instant.parse("2028-01-03T10:00:00Z");
    static final Map<String,Object> first=Map.of("id",a.toString(),"label","Α","votes",1,"percent",100);
    static final Map<String,Object> second=Map.of("id",b.toString(),"label","Β","votes",0,"percent",0);

    static Map<String,Object> row() {
        var data=new HashMap<String,Object>();
        data.put("id",id.toString()); data.put("organization_id",owner); data.put("audience","academy");
        data.put("question","Πότε;"); data.put("allowed_roles",List.of()); data.put("is_active",true);
        data.put("multi_choice",false); data.put("options",List.of(first,second)); data.put("total_votes",1);
        data.put("user_vote",null); data.put("expires_at","2028-01-04T10:00:00Z");
        return data;
    }
    static void check(boolean ok) { if (!ok) throw new AssertionError(); }
    static void reject(Runnable test) {
        try { test.run(); } catch (RuntimeException expected) { return; }
        throw new AssertionError("Invalid ballot accepted");
    }
    static ClubPolls.Poll change(String key,Object value) {
        var changed=row(); changed.put(key,value);
        return ClubPolls.read(changed,owner,"parent");
    }
    public static void main(String[] args) {
        for (String role:List.of("parent","player","coach","management")) {
            var data=row(); data.put("allowed_roles",List.of(role));
            var page=ClubPolls.page(Map.of("polls",List.of(data)),owner,role,now);
            check(page.size()==1 && page.get(0).previous().isEmpty());
            reject(() -> ClubPolls.read(data,ClubAgenda.TEAM,role));
            reject(() -> ClubPolls.read(data,owner,role.equals("parent")?"player":"parent"));
            reject(() -> ClubPolls.page(Map.of("polls",List.of(data,data)),owner,role,now));
            check(ClubPolls.page(Map.of("polls",List.of(data)),owner,role,page.get(0).expires()).isEmpty());
        }
        check(ClubPolls.listPath(owner).equals("/api/mobile/polls?organization_id="+owner));
        check(ClubPolls.votePath(owner,id).equals("/api/mobile/polls/"+id+"/vote?organization_id="+owner));
        reject(() -> ClubPolls.listPath("all"));
        var poll=ClubPolls.read(row(),owner,"parent");
        check(poll.nextCheckMillis(now)==3_600_000);
        check(poll.nextCheckMillis(poll.expires().minusMillis(875))==875);
        check(poll.nextCheckMillis(poll.expires().minusNanos(1))==1);
        check(poll.nextCheckMillis(poll.expires())==0);
        check(change("expires_at",null).nextCheckMillis(now)==0);
        check(poll.canSubmit(poll,Set.of(a),now));
        check(!poll.canSubmit(poll,Set.of(a),poll.expires()));
        check(poll.command(Set.of(),now).isEmpty() && poll.command(Set.of(id),now).isEmpty());
        check(poll.command(Set.of(a,b),now).isEmpty());
        check(!poll.canSubmit(change("question","Πού;"),Set.of(a),now));
        check(!poll.canSubmit(change("options",List.of(second,first)),Set.of(a),now));
        check(poll.canSubmit(change("total_votes",2),Set.of(a),now));
        var voted=change("user_vote",List.of(b.toString()));
        check(!poll.canSubmit(voted,Set.of(a),now) && voted.command(Set.of(b),now).isEmpty());
        check(voted.command(Set.of(a),now).equals(List.of(a.toString())));
        var multi=change("multi_choice",true);
        check(multi.command(Set.of(b,a),now).equals(List.of(a.toString(),b.toString())));
        check(change("expires_at",null).open(poll.expires()));
        reject(() -> change("expires_at","later"));
        reject(() -> change("is_active",false));
        reject(() -> change("options",List.of(first,first)));
        reject(() -> change("user_vote",List.of(id.toString())));
        reject(() -> change("user_vote",List.of(a.toString(),b.toString())));
        reject(() -> change("audience","first_team"));
        System.out.println("Club poll checks passed");
    }
}
