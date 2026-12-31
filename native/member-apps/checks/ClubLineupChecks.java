package cy.lefteria.member;

import java.util.*;
import static cy.lefteria.member.ClubLineup.*;

/** Disposable workspace replies only. Never starts an Android session. */
final class ClubLineupChecks {
    static final String ACTOR="coach-1", DATE="2027-01-01", TEAM=ClubAgenda.TEAM, ACADEMY=ClubAgenda.ACADEMY;
    static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected team-sheet result");
    }
    static void reject(Runnable test) {
        try { test.run(); } catch (SecurityException expected) { return; }
        throw new AssertionError("Unexpectedly accepted a workspace edit");
    }
    static final class Fixture {
        final Map<String,Object> page=new HashMap<>(),timing=new HashMap<>();
        final List<Map<String,Object>> roster=new ArrayList<>(),squad=new ArrayList<>(),stats=new ArrayList<>();
        Fixture(String owner,String state,boolean complete,int version) {
            boolean academy=ACADEMY.equals(owner);
            int size=academy?6:12;
            page.putAll(Map.of("match_id","fixture","organization_id",owner,"host_id","host",
                    "mode",academy?"grassroots":"first_team","completed",complete,"roster_stale",false,
                    "state",state,"version",version,"rotation_note","","review_reason",state.equals("rejected")?"Λεπτά":""));
            page.put("squad",squad);
            page.put("statistics",stats);
            page.put("roster",roster);
            timing.putAll(Map.of("settings_version",3,"duration_minutes",academy?40:90,"players_on_field",academy?5:11,
                    "frozen",complete || !academy && !state.equals("draft")));
            timing.put("attendance_ids",complete && academy ? List.of("p1","p2","p3","p5","p6") : null);
            page.put("timing",timing);
            for (int i=1;i<=size;i++) {
                boolean starter=i<size;
                String id="p"+i;
                Map<String,Object> row=new HashMap<>(Map.of("player_id",id,"name","Παίκτης "+i,
                        "number",i,"starts",0,"reserves",0));
                row.put("position",academy?null:"Μέσος");
                row.put("rotation_rank",academy?size-i+1:null);
                row.put("last_assignment",null);
                roster.add(row);
                if (!state.equals("draft")) {
                    var pick=new HashMap<String,Object>();
                    pick.put("player_id",id);
                    pick.put("assignment",starter?"starter":"reserve");
                    pick.put("position",academy?null:"Μέσος");
                    squad.add(pick);
                    if (!state.equals("selected")) stats.add(new HashMap<>(Map.of("player_id",id,
                            "minutes_played",i==4?0:25,"goals",i==1?1:0,"assists",0)));
                }
            }
        }
        ClubLineup read(String role) {
            return new ClubLineup(new ClubMatch(page,"fixture",(String)page.get("organization_id"),DATE,role),page);
        }
        ClubLineup coach() { return read("coach"); }
        ClubLineup office() { return read("management"); }
    }
    static Fixture draft() { return new Fixture(ACADEMY,"draft",false,0); }
    static Fixture selected() { return new Fixture(ACADEMY,"selected",false,1); }
    static Fixture finished() { return new Fixture(ACADEMY,"selected",true,4); }
    static Fixture submitted() { return new Fixture(ACADEMY,"submitted",true,5); }

    static void selection() {
        var empty=draft().coach();
        var chosen=selected().coach();
        var picks=new ArrayList<>(chosen.squad);
        var ranked=empty.balanced(picks);
        expect(ranked.get(0).id().equals("p1") && !ranked.get(0).starter() && ranked.get(5).starter());
        expect(empty.canSelect() && chosen.canSelect() && !empty.canSubmit() && !empty.canReview());
        var edit=empty.select(ACTOR,picks,"",true);
        picks.clear();
        expect(edit.begin(ACTOR,empty));
        var body=edit.claim(ACTOR,draft().coach());
        expect(body.size()==4 && body.get("action").equals("select_squad") && body.get("expected_version").equals(0)
                && body.get("squad").equals(selected().squad) && body.get("rotation_note").equals(""));
        expect(edit.accept(ACTOR,chosen) && !edit.accept(ACTOR,chosen) && !edit.begin(ACTOR,empty));
        reject(()->empty.select(ACTOR,List.of(),"",true));
        reject(()->empty.select(ACTOR,List.of(new Pick("p2",false,null)),"",true));
        reject(()->empty.select(ACTOR,List.of(new Pick("p1",true,"GK")),"",true));
        reject(()->empty.select(ACTOR,List.of(new Pick("other",true,null)),"",true));
        reject(()->empty.select(ACTOR,List.of(new Pick("p1",true,null),new Pick("p1",true,null)),"",false));
        reject(()->empty.select(ACTOR,chosen.squad,"\t",false));
        reject(()->empty.select(ACTOR,chosen.squad,"x".repeat(501),false));
        reject(()->draft().office().select("manager",chosen.squad,"",true));
        expect(empty.select(ACTOR,chosen.squad.subList(0,3),"",true).picks.size()==3);
        var draftEdit=chosen.select(ACTOR,List.of(),"",false);
        expect(draftEdit.begin(ACTOR,chosen) && draftEdit.claim(ACTOR,chosen).get("action").equals("save_squad"));
        expect(draftEdit.accept(ACTOR,new Fixture(ACADEMY,"draft",false,2).coach()));
        var repeated=draft();
        repeated.roster.get(0).put("last_assignment","starter");
        repeated.roster.get(5).put("last_assignment","reserve");
        var history=repeated.coach();
        expect(history.needsNote(chosen.squad));
        reject(()->history.select(ACTOR,chosen.squad,"  ",true));
        expect(history.select(ACTOR,chosen.squad,"  Εναλλαγές  ",true).note.equals("Εναλλαγές"));
        expect(history.select(ACTOR,chosen.squad,"",false).action.equals("save_squad"));
        var team=new Fixture(TEAM,"draft",false,0).coach();
        var teamChosen=new Fixture(TEAM,"selected",false,1).coach();
        var lineup=new ArrayList<>(teamChosen.squad);
        var teamEdit=team.select(ACTOR,lineup,"",true);
        expect(teamEdit.begin(ACTOR,team) && teamEdit.claim(ACTOR,team).size()==3 && teamEdit.accept(ACTOR,teamChosen));
        reject(()->team.select(ACTOR,lineup.subList(0,10),"",true));
        lineup.set(0,new Pick("p1",true,null));
        reject(()->team.select(ACTOR,lineup,"",true));
        expect(team.select(ACTOR,lineup,"",false).action.equals("save_squad"));
        lineup.set(0,new Pick("p1",true,"x".repeat(41)));
        reject(()->team.select(ACTOR,lineup,"",false));
        var locked=selected();
        locked.timing.put("frozen",true);
        locked.timing.put("attendance_ids",List.of("p6","p2"));
        expect(!locked.coach().canSelect());
        var duplicate=draft();
        duplicate.roster.get(1).put("number",1);
        duplicate.roster.get(1).put("name","ΠΑΙΚΤΗΣ 1");
        reject(()->duplicate.coach().select(ACTOR,chosen.squad,"",true));
    }

    static void statistics() {
        var sheet=finished().coach();
        var expected=submitted().coach();
        var rows=expected.statistics;
        var edit=sheet.submit(ACTOR,rows);
        expect(!sheet.canSelect() && sheet.canSubmit() && !expected.canSubmit());
        expect(edit.begin(ACTOR,sheet));
        expect(edit.claim(ACTOR,sheet).equals(Map.of("action","submit_statistics","expected_version",4,
                "statistics",submitted().stats)));
        expect(edit.accept(ACTOR,expected));
        reject(()->sheet.submit(ACTOR,rows.subList(0,5)));
        reject(()->finished().office().submit(ACTOR,rows));
        reject(()->selected().coach().submit(ACTOR,rows));
        for (var bad:List.of(new Stat("p2",1,0,0),new Stat("other",1,0,0),new Stat("p1",41,0,0),
                new Stat("p1",0,1,0),new Stat("p1",0,0,1),new Stat("p1",5,51,0),new Stat("p1",5,1,-1))) {
            var changed=new ArrayList<>(rows);
            changed.set(0,bad);
            reject(()->sheet.submit(ACTOR,changed));
        }
        var absent=new ArrayList<>(rows);
        absent.set(3,new Stat("p4",1,0,0));
        reject(()->sheet.submit(ACTOR,absent));
        var office=submitted().office();
        expect(office.canReview() && !office.canSubmit() && !office.canSelect());
        reject(()->expected.review(ACTOR,true,true,""));
        reject(()->office.review("manager",false,true,""));
        reject(()->office.review("manager",false,false,"Λεπτά"));
        reject(()->office.review("manager",true,true,"Λεπτά"));
        for (var invalid:List.of("","   ","\tΛεπτά","Λεπτά\n","α\u2029","x".repeat(501)))
            reject(()->office.review("manager",true,false,invalid));
        var approve=office.review("manager",true,true,"");
        expect(approve.begin("manager",office));
        expect(approve.claim("manager",office).equals(Map.of("action","approve","expected_version",5)));
        var approved=new Fixture(ACADEMY,"approved",true,6).office();
        expect(approve.accept("manager",approved) && !approved.canReview());
        var reject=office.review("manager",true,false,"  Λεπτά ");
        expect(reject.begin("manager",office));
        expect(reject.claim("manager",office).equals(Map.of("action","reject","review_reason","Λεπτά","expected_version",5)));
        var rejected=new Fixture(ACADEMY,"rejected",true,6);
        expect(reject.accept("manager",rejected.office()) && rejected.coach().canSubmit());
        var resubmit=rejected.coach().submit(ACTOR,rows);
        expect(resubmit.begin(ACTOR,rejected.coach()));
        resubmit.claim(ACTOR,rejected.coach());
        expect(resubmit.accept(ACTOR,new Fixture(ACADEMY,"submitted",true,7).coach()));
    }

    static void stale() {
        var sheet=finished().coach();
        var posted=submitted().coach();
        var host=finished(); host.page.put("host_id","new");
        var player=finished(); player.roster.get(0).put("name","Άλλος");
        var timing=finished(); timing.timing.put("settings_version",4);
        var order=finished(); order.timing.put("attendance_ids",List.of("p2","p1","p3","p5","p6"));
        var note=finished(); note.page.put("rotation_note","Αλλαγή");
        var version=finished(); version.page.put("version",5);
        var role=finished(); role.squad.get(0).put("assignment","reserve");
        for (var fresh:List.of(host.coach(),player.coach(),timing.coach(),order.coach(),note.coach(),
                version.coach(),role.coach(),finished().office(),posted)) {
            var edit=sheet.submit(ACTOR,posted.statistics);
            expect(edit.begin(ACTOR,sheet));
            reject(()->edit.claim(ACTOR,fresh));
            reject(()->edit.claim(ACTOR,sheet));
            expect(!edit.accept(ACTOR,posted));
        }
        var mismatch=sheet.submit(ACTOR,posted.statistics);
        expect(!mismatch.begin("other",sheet) && !mismatch.begin(ACTOR,sheet));
        var retry=sheet.submit(ACTOR,posted.statistics);
        expect(retry.begin(ACTOR,sheet));
        retry.claim(ACTOR,sheet);
        reject(()->retry.claim(ACTOR,sheet));
        var changed=submitted(); changed.stats.get(0).put("goals",2);
        for (var wrong:List.of(changed.coach(),submitted().office(),sheet,new Fixture(ACADEMY,"submitted",true,6).coach())) {
            var sent=sheet.submit(ACTOR,posted.statistics);
            expect(sent.begin(ACTOR,sheet));
            sent.claim(ACTOR,sheet);
            expect(!sent.accept(ACTOR,wrong) && !sent.accept(ACTOR,posted));
        }
        var duplicateRank=draft(); duplicateRank.roster.get(0).put("rotation_rank",1);
        reject(duplicateRank::coach);
        var missing=selected(); missing.squad.get(0).remove("position");
        reject(missing::coach);
        var legacy=selected(); legacy.page.remove("statistics");
        reject(legacy::coach);
        expect(new ClubMatch(legacy.page,"fixture",ACADEMY,DATE,"coach").squad.size()==6);
    }
    public static void main(String[] args) {
        selection();
        statistics();
        stale();
        System.out.println("Club OS Android lineup, rotation ranking and team review checks passed");
    }
}
