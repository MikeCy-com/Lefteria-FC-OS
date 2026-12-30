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

    static final String actor="manager", other="10000000-0000-4040-8250-000000000002";
    static final ClubReports.Game game=new ClubReports.Game("m1",TEAM,"Φιλικός",month.atDay(10));
    static final Map<String,Object> pending=Map.of("id",key,"player_id","p2","name","Λέων","status","pending",
            "minutes_played",25,"goals",1,"assists",0,"home_score",2,"away_score",0,"review_reason","");
    static final Map<String,Object> approved=update(pending,"status","approved");
    static final Map<String,Object> result=Map.of("home_score",2,"away_score",0);
    static Map<String,Object> page(Map<String,Object> row,Object score) {
        return update(Map.of("match_id","m1","organization_id",TEAM,"host_id","h1","reports",List.of(row)),
                "approved_score",score);
    }
    static ClubReports.Review review(Map<String,Object> row,Object score) {
        return ClubReports.read(game,page(row,score));
    }
    static ClubReports.Decision approval(ClubReports.Review initial) {
        return new ClubReports.Decision(actor,null,initial,initial.lines().get(0),"approve","");
    }
    static ClubReports.Decision sent(ClubReports.Review initial) {
        var decision=approval(initial);
        check(decision.begin(actor,null,game));
        check(decision.claim(actor,null,initial).equals(Map.of("report_id",key,"action","approve","reason","")));
        return decision;
    }
    static void decisions() {
        var initial=review(pending,null);
        var selected=initial.lines().get(0);
        var receipt=review(approved,result);
        check(initial.game().equals(game) && initial.host().equals("h1") && selected.player().equals("p2"));
        reject(()->new ClubReports.Decision(null,null,initial,selected,"approve",""));
        reject(()->new ClubReports.Decision(actor,ACADEMY,initial,selected,"approve",""));
        reject(()->new ClubReports.Decision(actor,TEAM,initial,selected,"approve","note"));
        reject(()->new ClubReports.Decision(actor,TEAM,initial,selected,"publish",""));
        reject(()->approval(receipt));
        for (String invalid:List.of("","  ","\u00a0","\tΛάθος","Λάθος\n","\u2028α","α\u2029","α".repeat(501),
                "⚽".repeat(499)+"🏆"))
            reject(()->new ClubReports.Decision(actor,TEAM,initial,selected,"reject",invalid));
        var decision=sent(initial);
        check(decision.accept(actor,null,receipt));
        check(!decision.accept(actor,null,receipt) && !decision.begin(actor,null,game));
        var doubleTap=approval(initial);
        check(doubleTap.begin(actor,null,game) && !doubleTap.begin(actor,null,game));
        reject(()->doubleTap.claim(actor,null,initial));
        var uncertain=sent(initial);
        reject(()->uncertain.claim(actor,null,initial));
        check(!uncertain.accept(actor,null,receipt));
        var early=approval(initial);
        reject(()->early.claim(actor,null,initial));
        check(!early.begin(actor,null,game));
        var changed=new ClubReports.Game(game.id(),TEAM,game.title(),month.atDay(11));
        check(!approval(initial).begin(actor,null,changed));
        check(!approval(initial).begin(null,null,game));
        check(!approval(initial).begin(actor,TEAM,game));
        for (var fresh:List.of(ClubReports.read(changed,page(pending,null)),
                ClubReports.read(game,update(page(pending,null),"host_id","h2")),
                review(update(pending,"id",other),null),review(update(pending,"player_id","p3"),null),
                review(update(pending,"name","Α"),null),review(update(pending,"minutes_played",26),null),
                review(update(pending,"goals",2),null),review(update(pending,"assists",1),null),
                review(update(pending,"away_score",1),null),review(pending,result),receipt)) {
            var stale=approval(initial);
            check(stale.begin(actor,null,game));
            reject(()->stale.claim(actor,null,fresh));
            reject(()->stale.claim(actor,null,initial));
        }
        var switched=approval(initial);
        check(switched.begin(actor,null,game));
        reject(()->switched.claim("another",null,initial));
        var filtered=approval(initial);
        check(filtered.begin(actor,null,game));
        reject(()->filtered.claim(actor,TEAM,initial));
        check(!sent(initial).accept(null,null,receipt));
        check(!sent(initial).accept(actor,TEAM,receipt));
        for (var wrong:List.of(initial,review(approved,null),review(update(approved,"review_reason",null),result),
                review(update(approved,"review_reason","x"),result),review(update(approved,"player_id","p1"),result),
                review(update(approved,"home_score",1),result),review(update(approved,"minutes_played",24),result),
                ClubReports.read(game,update(page(approved,result),"host_id","h2")),
                ClubReports.read(game,update(page(approved,result),"reports",List.of(approved,update(approved,"id",other)))))) {
            var posted=sent(initial);
            check(!posted.accept(actor,null,wrong) && !posted.accept(actor,null,receipt));
        }
        var conflict=review(pending,Map.of("home_score",1,"away_score",1));
        reject(()->approval(conflict));
        var rejection=new ClubReports.Decision(actor,TEAM,conflict,selected,"reject","  Άλλα λεπτά\u00a0");
        check(rejection.begin(actor,TEAM,game));
        check(rejection.claim(actor,TEAM,conflict).equals(Map.of("report_id",key,"action","reject","reason","Άλλα λεπτά")));
        var rejected=update(update(pending,"status","rejected"),"review_reason","Άλλα λεπτά");
        check(rejection.accept(actor,TEAM,review(rejected,Map.of("home_score",1,"away_score",1))));
        for (var wrong:List.of(review(rejected,result),review(update(rejected,"review_reason","άλλο"),null))) {
            var sent=new ClubReports.Decision(actor,TEAM,initial,selected,"reject","Άλλα λεπτά");
            check(sent.begin(actor,TEAM,game));
            sent.claim(actor,TEAM,initial);
            check(!sent.accept(actor,TEAM,wrong));
        }
    }

    static void scoreAndIdentity() {
        var draw=update(update(pending,"goals",0),"home_score",0);
        check(sent(review(draw,null)).accept(actor,null,
                review(update(draw,"status","approved"),Map.of("home_score",0,"away_score",0))));
        var none=update(update(pending,"home_score",null),"away_score",null);
        check(sent(review(none,null)).accept(actor,null,review(update(none,"status","approved"),null)));
        check(sent(review(none,result)).accept(actor,null,review(update(none,"status","approved"),result)));
        reject(()->ClubReports.read(game,update(page(pending,null),"host_id"," h1")));
        reject(()->review(update(pending,"player_id","p2 "),null));
        var partial=new HashMap<>(none);
        partial.remove("home_score");
        reject(()->review(partial,null));
        partial.remove("away_score");
        reject(()->approval(review(partial,null)));
        for (String key:List.of("host_id","approved_score")) {
            var legacy=page(pending,null);
            legacy.remove(key);
            var readOnly=ClubReports.read(game,legacy);
            check(readOnly.pending()==1);
            reject(()->approval(readOnly));
        }
        var missing=new HashMap<>(pending);
        missing.remove("review_reason");
        var legacy=review(missing,null);
        check(!legacy.canReview(legacy.lines().get(0)));
        var duplicate=update(approved,"id",other);
        var another=ClubReports.read(game,update(page(pending,null),"reports",List.of(pending,duplicate)));
        check(another.canReview(another.lines().get(0)) && !another.canApprove(another.lines().get(0)));
        var sameName=update(update(duplicate,"player_id","p3"),"name"," ΛΕΩΝ ");
        var ambiguous=ClubReports.read(game,update(page(pending,null),"reports",List.of(pending,sameName)));
        check(!ambiguous.canReview(ambiguous.lines().get(0)));
        for (var stale:List.of(legacy,ambiguous,another)) {
            var decision=approval(review(pending,null));
            check(decision.begin(actor,null,game));
            reject(()->decision.claim(actor,null,stale));
        }
    }
    public static void main(String[] args) {
        notes();
        reports();
        decisions();
        scoreAndIdentity();
        System.out.println("Club OS Android feedback, linked family, staff reports and management decision checks passed");
    }
}
