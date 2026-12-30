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
        System.out.println("PlayerX Java awards, confirmations and verified passing history passed");
    }
}

