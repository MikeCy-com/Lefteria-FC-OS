package cy.lefteria.member;

import java.time.Instant;
import java.util.*;

public final class ClubParticipationChecks {
    private static final String ACTOR="parent-1", OWNER=ClubAgenda.ACADEMY, DAY="2026-12-30";
    private static final String CLOSE=Instant.now().plusSeconds(3600).toString();
    private static final List<Map<String,Object>> PEOPLE=List.of(person("one","Νίκος",9),
            person("two","Ανδρέας",7),person("three","Αλέξανδρος",16));
    private static Map<String,Object> person(String id,String name,int number) {
        return Map.of("id",id,"name",name,"number",number);
    }
    private static Map<String,Object> page() {
        var p=new HashMap<String,Object>();
        p.put("match_id","fixture"); p.put("organization_id",OWNER);
        p.put("duration_minutes",40); p.put("open",true); p.put("closes_at",CLOSE);
        p.put("own_player_ids",List.of("one","two")); p.put("candidates",PEOPLE);
        p.put("reports",List.of()); p.put("approved_score",null);
        p.put("my_vote_player_id",null); p.put("winners",List.of());
        return p;
    }
    private static Map<String,Object> report(String target,String request,String status) {
        var row=new HashMap<String,Object>();
        row.put("id",UUID.randomUUID().toString()); row.put("request_id",request);
        row.put("player_id",target); row.put("status",status);
        row.put("minutes_played",25); row.put("goals",1); row.put("assists",0);
        row.put("home_score",0); row.put("away_score",0);
        return row;
    }
    private static ClubParticipation read(Map<String,Object> p) {
        return new ClubParticipation(ACTOR,"parent","fixture",OWNER,"one",DAY,p);
    }
    private static ClubParticipation with(String field,Object value) {
        var p=page(); p.put(field,value); return read(p);
    }
    private static void test(boolean value) {
        if (!value) throw new AssertionError("Unexpected matchday decision");
    }
    private static void deny(Runnable action) {
        try { action.run(); } catch (SecurityException expected) { return; }
        throw new AssertionError("Unverified matchday data or action");
    }
    private static void members() {
        var d=read(page());
        test(d.selected.number()==9 && d.available());
        var sibling=report("two",UUID.randomUUID().toString(),"approved");
        var selected=with("reports",List.of(sibling));
        test(selected.canSubmit() && selected.reports.isEmpty());
        deny(()->new ClubParticipation(ACTOR,"player","fixture",OWNER,"one",DAY,page()));
        deny(()->new ClubParticipation(ACTOR,"management","fixture",OWNER,"one",DAY,page()));
        deny(()->new ClubParticipation(ACTOR,"coach","fixture",OWNER,"one",DAY,page()));
        deny(()->with("match_id","other"));
        deny(()->with("organization_id",ClubAgenda.TEAM));
        deny(()->with("own_player_ids",List.of("two")));
        deny(()->with("own_player_ids",List.of("one","one")));
        deny(()->with("candidates",List.of(PEOPLE.get(0),PEOPLE.get(0))));
        deny(()->with("my_vote_player_id","unknown"));
        deny(()->with("closes_at","tomorrow"));
        deny(()->with("duration_minutes",true));
        deny(()->with("approved_score",Map.of("home_score",1)));
        deny(()->with("reports",List.of(sibling,sibling)));
        deny(()->with("reports",List.of(report("three",UUID.randomUUID().toString(),"pending"))));
        var pending=report("one",UUID.randomUUID().toString(),"pending");
        test(!with("reports",List.of(pending)).canSubmit());
        pending.put("status","approved");
        test(!with("reports",List.of(pending)).canSubmit());
        pending.put("status","rejected");
        test(with("reports",List.of(pending)).canSubmit());
        pending.put("home_score",null);
        deny(()->with("reports",List.of(pending)));
        var both=with("candidates",List.of(PEOPLE.get(0),person("two","ΝΙΚΟΣ",9)));
        test(!both.canSubmit()); deny(()->both.vote("two"));
        var distinct=with("candidates",List.of(PEOPLE.get(0),person("two","ΝΙΚΟΣ",10)));
        test(distinct.canSubmit() && distinct.vote("two")!=null);
        deny(()->with("closes_at",Instant.now().minusSeconds(1).toString()).vote("two"));
        deny(()->with("closes_at",Instant.now().plusSeconds(175000).toString()).vote("two"));
    }
    private static void submissions() {
        var d=read(page());
        deny(()->d.submit(0,1,0,null,null));
        deny(()->d.submit(41,0,0,null,null));
        deny(()->d.submit(10,51,0,null,null));
        deny(()->d.submit(10,0,-1,null,null));
        deny(()->d.submit(10,0,1,null,1));
        deny(()->d.submit(10,0,1,1,100));
        deny(()->with("approved_score",Map.of("home_score",1,"away_score",0)).submit(25,1,0,0,0));
        for (boolean include:new boolean[]{true,false}) {
            var edit=d.submit(25,1,0,include?0:null,include?0:null);
            test(edit.begin(ACTOR,d));
            var body=edit.claim(ACTOR,read(page()));
            test(body.size()==(include?8:6) && "submit".equals(body.get("action")) && "one".equals(body.get("player_id")));
            test(body.containsKey("home_score")==include && body.containsKey("away_score")==include);
            var row=report("one",(String)body.get("request_id"),"pending");
            if (!include) { row.put("home_score",null); row.put("away_score",null); }
            var saved=with("reports",List.of(row));
            test(edit.accept(ACTOR,saved) && !edit.accept(ACTOR,saved));
            deny(()->edit.claim(ACTOR,d));
        }
        for (String key:List.of("minutes_played","goals","assists","home_score","away_score","status","player_id","request_id")) {
            var edit=d.submit(25,1,0,0,0);
            test(edit.begin(ACTOR,d));
            var body=edit.claim(ACTOR,d);
            var row=report("one",(String)body.get("request_id"),"pending");
            row.put(key,switch(key) {
                case "request_id" -> UUID.randomUUID().toString();
                case "player_id" -> "two";
                case "status" -> "approved";
                default -> 2;
            });
            test(!edit.accept(ACTOR,with("reports",List.of(row))));
        }
    }
    private static void ballots() {
        var d=read(page());
        deny(()->d.vote("unknown"));
        var previous=with("my_vote_player_id","one");
        deny(()->previous.vote("one"));
        var edit=previous.vote("three");
        test(edit.begin(ACTOR,previous));
        test(edit.claim(ACTOR,previous).equals(Map.of("action","vote","player_id","three")));
        test(edit.accept(ACTOR,with("my_vote_player_id","three")));
        var winners=List.of(Map.of("player_id","one","votes",3),Map.of("player_id","three","votes",3));
        deny(()->with("winners",winners));
        var closed=page(); closed.put("open",false); closed.put("winners",winners);
        var result=read(closed);
        test(result.winners.size()==2 && !result.canSubmit());
        deny(()->result.vote("one"));
        closed.put("winners",List.of(winners.get(0),Map.of("player_id","two","votes",1)));
        deny(()->read(closed));
        var player=page(); player.put("own_player_ids",List.of("one"));
        var me=new ClubParticipation("player-1","player","fixture",OWNER,"one",DAY,player);
        test(me.canSubmit() && me.vote("two")!=null);
        var no=d.vote("two");
        test(no.begin(ACTOR,d)); no.claim(ACTOR,d);
        test(!no.accept(ACTOR,previous) && !no.accept(ACTOR,with("my_vote_player_id","two")));
    }
    private static void stale() {
        var d=read(page());
        test(!d.vote("two").begin("other",d) && !d.vote("two").begin(ACTOR,read(page())));
        var skip=d.vote("two"); deny(()->skip.claim(ACTOR,d)); test(!skip.begin(ACTOR,d));
        for (var fresh:List.of(with("open",false),with("my_vote_player_id","three"),
                with("own_player_ids",List.of("one")),with("duration_minutes",60),
                with("candidates",List.of(PEOPLE.get(0),person("two","Άλλος",7))),
                new ClubParticipation(ACTOR,"parent","fixture",OWNER,"two",DAY,page()),
                new ClubParticipation(ACTOR,"parent","fixture",OWNER,"one","2026-12-31",page()),
                new ClubParticipation("other","parent","fixture",OWNER,"one",DAY,page()))) {
            var edit=d.vote("two"); test(edit.begin(ACTOR,d));
            deny(()->edit.claim(ACTOR,fresh)); deny(()->edit.claim(ACTOR,d));
        }
        var once=d.vote("two"); test(once.begin(ACTOR,d)); once.claim(ACTOR,d);
        deny(()->once.claim(ACTOR,d));
    }
    public static void main(String[] args) {
        members(); submissions(); ballots(); stale();
        System.out.println("Club OS Android member matchday reports and account ballots passed");
    }
}
