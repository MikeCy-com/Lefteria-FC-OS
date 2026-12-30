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
    public static void main(String[] args) {
        List<Map<String,Object>> rows=new ArrayList<>();
        int[] counts={1,1,4,4,1,2,2};
        for (var m:PlayerProgress.Medal.values()) {
            int n=counts[m.ordinal()];
            rows.add(new HashMap<>(Map.of("code",m.code,"target",m.target,"progress",n,"earned",n==m.target)));
        }
        Map<String,Object> catalog=Map.of("items",rows,"status","available","catalog_version",1);
        var album=new PlayerProgress(catalog);
        check(album.earned()==4 && album.goal().medal()==PlayerProgress.Medal.SCHOLAR);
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
        System.out.println("PlayerX Java awards, confirmations and verified passing history passed");
    }
}

