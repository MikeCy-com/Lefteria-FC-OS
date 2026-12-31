package cy.lefteria.member;

import java.util.*;

final class PlayerProgressChecks {
    static void check(boolean value) {
        if (!value) throw new AssertionError();
    }
    static void invalid(Runnable read) {
        try { read.run(); throw new AssertionError("Invalid school record accepted"); }
        catch (IllegalArgumentException expected) {}
    }
    static Map<String,Object> queue(String... codes) {
        return Map.of("catalog_version",1,"status","available","pending",List.of(codes));
    }
    static Map<String,Object> samples(List<?> rows) {
        return Map.of("window_days",30,"sample_limit",100,"status","available","samples",rows);
    }
    static void journey() {
        var now=java.time.Instant.parse("2026-01-01T10:00:00Z");
        var unit=new HashMap<String,Object>();
        unit.put("assignment_id","a"); unit.put("unit_version_id","v");
        unit.put("unit_number",3); unit.put("estimated_minutes",8);
        unit.put("objective","Check your shoulder");
        unit.put("lesson",Map.of("title","A".repeat(180),"body","B".repeat(20000)));
        unit.put("lesson_completed_at",null); unit.put("assessment",null);
        var clock=new HashMap<String,Object>();
        unit.put("clock",clock);
        clock.put("quiz_ready",true); clock.put("next_ready",true);
        unit.put("status","no_approved_unit");
        check(PlayerProgress.journey(unit,now)==null);
        unit.put("status","released");
        check(PlayerProgress.journey(unit,now).stage()==PlayerProgress.Stage.READ);
        unit.put("lesson_completed_at","2025-12-29T12:00:00.123456+00:00");
        check(PlayerProgress.journey(unit,now).stage()==PlayerProgress.Stage.TEST);
        clock.put("quiz_ready","true");
        check(PlayerProgress.journey(unit,now)==null);
        clock.put("quiz_ready",false);
        check(PlayerProgress.journey(unit,now)==null);
        clock.put("quiz_at","2026-01-01T23:15:00.123456Z");
        var waiting=PlayerProgress.journey(unit,now);
        check(waiting.stage()==PlayerProgress.Stage.WAIT_TEST && waiting.schedule().equals("02/01/2026  ·  01:15"));
        var late=PlayerProgress.journey(unit,now.plusSeconds(86400));
        check(late.waiting() && late.schedule().isEmpty());
        unit.put("assessment",Map.of("score",4,"total",3));
        check(PlayerProgress.journey(unit,now)==null);
        unit.put("assessment",Map.of("score",0,"total",3));
        check(PlayerProgress.journey(unit,now).stage()==PlayerProgress.Stage.CHECK_NEXT);
        clock.put("next_ready",1);
        check(PlayerProgress.journey(unit,now)==null);
        clock.put("next_ready",false); clock.put("next_at","2026-07-01T13:30:00Z");
        var next=PlayerProgress.journey(unit,now);
        check(next.stage()==PlayerProgress.Stage.WAIT_NEXT && next.result().startsWith("0 / 3") &&
                next.schedule().equals("01/07/2026  ·  16:30"));
        unit.put("lesson_completed_at",null);
        check(PlayerProgress.journey(unit,now)==null);
        unit.remove("assessment");
        check(PlayerProgress.journey(unit,now)==null);
    }
    static void assessment() {
        var questions=new ArrayList<Map<String,Object>>();
        var answers=new ArrayList<Map<String,Object>>();
        var feedback=new ArrayList<Map<String,Object>>();
        for (int i=1;i<=4;i++) {
            String id=new UUID(0,i).toString();
            questions.add(Map.of("id",id,"sequence",i,"prompt","Q"+i,"choices",List.of("A","B","C","D")));
            answers.add(Map.of("question_id",id,"selected_index",i-1));
            feedback.add(new HashMap<>(Map.of("question_id",id,"sequence",i,"correct",i%2==1,
                    "explanation",i==2 ? "" : "Hint "+i)));
        }
        Map<String,Object> source=Map.of("status","ready","assignment_id","a","unit_version_id","v","questions",questions);
        Map<String,Object> submit=Map.of("operation","submit","assignment_id","a","unit_version_id","v","answers",answers);
        Map<String,Object> page=new HashMap<>(Map.of("status","assessed","assignment_id","a","unit_version_id","v",
                "score",2,"total",4,"feedback",feedback));
        var score=PlayerProgress.assessment(page,source,submit);
        var review=score.review(true);
        check(score.review(false).size()==4 && review.size()==2);
        check(review.get(0).number()==2 && review.get(0).answer().equals("B") && review.get(0).explanation().isEmpty());
        check(review.get(1).number()==4 && review.get(1).prompt().equals("Q4") && review.get(1).explanation().equals("Hint 4"));
        var row=feedback.get(1);
        for (var entry:Map.<String,Object>of("sequence",1,"question_id",questions.get(0).get("id"),
                "correct",0,"explanation","a".repeat(4001)).entrySet()) {
            var original=row.put(entry.getKey(),entry.getValue());
            check(PlayerProgress.assessment(page,source,submit).decisions().isEmpty());
            row.put(entry.getKey(),original);
        }
        page.put("score",4);
        check(PlayerProgress.assessment(page,source,submit).decisions().isEmpty());
        feedback.forEach(r->r.put("correct",true));
        var perfect=PlayerProgress.assessment(page,source,submit);
        check(perfect.review(true).isEmpty() && perfect.decisions().size()==4);
        page.remove("feedback");
        check(PlayerProgress.assessment(page,source,submit).score()==4 && PlayerProgress.assessment(page,source,submit).decisions().isEmpty());
        page.put("score",false);
        invalid(()->PlayerProgress.assessment(page,source,submit));
        page.put("score",2);
        page.put("unit_version_id","other");
        invalid(()->PlayerProgress.assessment(page,source,submit));
    }
    public static void main(String[] args) {
        journey();
        assessment();
        List<Map<String,Object>> rows=new ArrayList<>();
        int[] counts={1,1,4,4,1,2,2};
        for (var m:PlayerProgress.Medal.values()) {
            int n=counts[m.ordinal()];
            rows.add(new HashMap<>(Map.of("code",m.code,"target",m.target,"progress",n,"earned",n==m.target)));
        }
        Map<String,Object> catalog=Map.of("items",rows,"status","available","catalog_version",1);
        var album=new PlayerProgress(catalog);
        check(album.earned()==4 && album.goal().medal()==PlayerProgress.Medal.SCHOLAR);
        check(album.section(PlayerProgress.Shelf.EARNED,false).size()==3);
        check(album.section(PlayerProgress.Shelf.EARNED,true).size()==1);
        check(album.section(PlayerProgress.Shelf.GOALS,false).get(0)==album.items.get(3));
        check(album.section(PlayerProgress.Shelf.GOALS,true).get(0)==album.items.get(5));
        check(album.items.get(3).status().equals("6 ενότητες ακόμα"));
        check(album.celebrations(queue("first_assessment","learning_consistency"),null)
                .equals(List.of(album.items.get(1),album.items.get(2))));
        invalid(()->album.celebrations(queue("first_lesson","football_scholar"),null));
        invalid(()->album.celebrations(queue("first_lesson","other"),null));
        for (boolean full:new boolean[]{false,true}) {
            List<Map<String,Object>> copy=new ArrayList<>();
            for (var m:PlayerProgress.Medal.values())
                copy.add(Map.of("code",m.code,"target",m.target,"progress",full ? m.target : 0,"earned",full));
            var state=new PlayerProgress(Map.of("items",copy,"status","available","catalog_version",1));
            check(state.earned()==(full ? 7 : 0));
            if (!full) {
                check(state.items.get(4).status().equals("1 άσκηση ακόμα"));
                check(state.items.get(5).status().equals("5 ενότητες ακόμα"));
            }
            for (boolean iq:new boolean[]{false,true}) {
                check(state.section(full ? PlayerProgress.Shelf.GOALS : PlayerProgress.Shelf.EARNED,iq).isEmpty());
                check(state.section(PlayerProgress.Shelf.ALL,iq).size()==(iq ? 3 : 4));
            }
        }
        check(album.pending(queue("first_assessment","learning_consistency"),null)==album.items.get(1));
        check(album.pending(queue(),"first_assessment")==null);
        invalid(()->album.pending(queue("football_scholar"),null));
        invalid(()->album.pending(queue("first_lesson"),"first_lesson"));
        invalid(()->album.pending(queue("first_assessment","first_lesson"),null));
        invalid(()->album.pending(queue("first_lesson","first_lesson"),null));
        rows.get(2).put("earned",false);
        invalid(()->new PlayerProgress(catalog));
        rows.get(2).put("earned",true);
        rows.get(0).put("target",true);
        invalid(()->new PlayerProgress(catalog));
        rows.get(0).put("target",1);
        Collections.swap(rows,0,1);
        invalid(()->new PlayerProgress(catalog));

        var row=new HashMap<String,Object>();
        row.put("scenario_version_id","68aa2354-db2d-4c1a-80c2-9ec8fde5d754");
        row.put("rule_version",1); row.put("completed_runs",2); row.put("substantial_runs",1);
        row.put("opportunities",6); row.put("received",5); row.put("intercepted",1);
        row.put("decision_points",9); row.put("execution_points",10);
        row.put("decision_percent",75); row.put("execution_percent",83); row.put("evidence_status","sufficient");
        var page=samples(List.of(row));
        check(PlayerProgress.history(page).get(0).execution()==83);
        invalid(()->PlayerProgress.history(samples(List.of(row,row))));
        row.put("execution_percent",84);
        invalid(()->PlayerProgress.history(page));
        row.put("completed_runs",1); row.put("evidence_status","insufficient");
        row.put("decision_percent",null); row.put("execution_percent",null);
        check(PlayerProgress.history(page).get(0).decision()==null);
        row.put("decision_percent",75);
        invalid(()->PlayerProgress.history(page));
        System.out.println("PlayerX Java assessment review, awards, confirmations and verified passing history passed");
    }
}

