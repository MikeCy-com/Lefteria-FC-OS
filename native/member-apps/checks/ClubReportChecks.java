package cy.lefteria.member;

import java.time.YearMonth;
import java.util.*;
import static cy.lefteria.member.ClubAgenda.*;

final class ClubReportChecks {
    static final String key="10000000-0000-4040-8250-000000000001";
    static final String stamp="2026-09-10T12:15:00.0000000+03:00";
    static final YearMonth month=YearMonth.of(2026,9);
    static void check(boolean ok) { if (!ok) throw new AssertionError(); }
    static void reject(Runnable test) {
        try { test.run(); } catch (RuntimeException expected) { return; }
        throw new AssertionError("Unexpected report access");
    }
    static Map<String,Object> update(Map<String,Object> row,String name,Object value) {
        var changed=new HashMap<>(row);
        changed.put(name,value);
        return changed;
    }
    static void notes() {
        Map<String,Object> note=Map.of("id",key,"published_at",stamp,"text","Παρατήρηση.\nΣτόχος για το σπίτι.\tΔεύτερη γραμμή.");
        Map<String,Object> family=Map.of("player_id","p2","organization_id",TEAM,"training_hub_eligible",false,
                "coach_reports",List.of(note));
        check(ClubReports.notesPath("parent","p2",TEAM,0).equals("/api/mobile/family/children/p2/training-progress"));
        check(ClubReports.notes("parent","p2",TEAM,0,family).get(0).body().equals(note.get("text")));
        reject(()->ClubReports.notes("parent","p1",TEAM,0,family));
        reject(()->ClubReports.notes("parent","p2",ACADEMY,0,family));
        reject(()->ClubReports.notes("parent","p2",TEAM,20,family));
        reject(()->ClubReports.notes("player","p2",TEAM,0,family));
        reject(()->ClubReports.notesPath("parent","../p1",TEAM,0));
        reject(()->ClubReports.notesPath("management","p2",TEAM,0));
        Map<String,Object> message=Map.of("id",key,"sent_at",stamp,"organization_id",TEAM,
                "coach_name","Προπονητής","message","Κράτησε το κεφάλι ψηλά και κοίτα μπροστά πριν δώσεις πάσα.");
        Map<String,Object> inbox=Map.of("items",List.of(message));
        check(ClubReports.notesPath("player","p2",TEAM,20).equals("/api/mobile/player/coach-feedback?offset=20"));
        check(ClubReports.notes("player","p2",TEAM,20,inbox).get(0).author().equals("Προπονητής"));
        reject(()->ClubReports.notes("player","p2",TEAM,3,inbox));
        reject(()->ClubReports.notes("player","p2",ACADEMY,0,inbox));
        reject(()->ClubReports.notes("player","p2",TEAM,0,Map.of("items",List.of(message,message))));
        reject(()->ClubReports.notes("parent","p2",TEAM,0,inbox));
    }
    static void reports() {
        Map<String,Object> match=Map.of("id","m1","organization_id",TEAM,"kind","match","title","Φιλικός",
                "date","2026-09-10","status","completed","is_cancelled",false);
        var other=update(update(match,"id","m2"),"organization_id",ACADEMY);
        var rows=List.of(match,other,update(match,"is_cancelled",true),update(match,"status","scheduled"));
        var coach=ClubReports.games("coach",null,null,month,rows);
        check(coach.size()==2);
        var office=ClubReports.games("management",Workspace.BOTH,TEAM,month,rows);
        check(office.size()==1 && office.get(0).path().equals("/api/mobile/calendar/match/m1/matchday/staff"));
        reject(()->ClubReports.games("player",null,null,month,rows));
        reject(()->ClubReports.games("management",Workspace.ACADEMY_ONLY,null,month,rows));
        reject(()->ClubReports.games("management",Workspace.CHOOSE,null,month,rows));
        reject(()->ClubReports.games("coach",null,null,month,List.of(match,match)));
        reject(()->ClubReports.games("coach",null,null,month,List.of(update(match,"id","../bad"))));
        reject(()->ClubReports.next(Map.of("next_offset",200,"items",rows),0));
        check(ClubReports.next(Map.of("next_offset",200,"items",Collections.nCopies(200,match)),0)==200);
        var game=office.get(0);
        Map<String,Object> line=Map.of("id",key,"player_id","p2","name","Α","status","pending",
                "minutes_played",25,"goals",1,"assists",0,"home_score",2,"away_score",0);
        Map<String,Object> page=Map.of("match_id","m1","organization_id",TEAM,"reports",List.of(line));
        var review=ClubReports.read(game,page);
        check(review.pending()==1 && review.approved().isEmpty() && review.lines().get(0).proposed().equals("2 – 0"));
        var score=Map.of("home_score",1,"away_score",1);
        check(ClubReports.read(game,update(page,"approved_score",score)).approved().equals("1 – 1"));
        reject(()->ClubReports.read(game,update(page,"organization_id",ACADEMY)));
        reject(()->ClubReports.read(game,update(page,"match_id","m2")));
        reject(()->ClubReports.read(game,update(page,"reports",List.of(line,line))));
        reject(()->ClubReports.read(game,update(page,"reports",List.of(update(line,"minutes_played",0)))));
        reject(()->ClubReports.read(game,update(page,"reports",List.of(update(line,"goals",51)))));
        reject(()->ClubReports.read(game,update(page,"approved_score",Map.of("home_score",2))));
    }
    public static void main(String[] args) {
        notes();
        reports();
        System.out.println("Club OS Android private feedback, linked family and staff report checks passed");
    }
}
