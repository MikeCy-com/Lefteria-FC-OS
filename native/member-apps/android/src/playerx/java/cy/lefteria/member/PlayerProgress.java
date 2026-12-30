package cy.lefteria.member;

import java.util.*;

/** Strict, ephemeral projections of the learner's school records. No client awards. */
final class PlayerProgress {
    static final String PATH="/api/mobile/hub/training-achievements";
    static final String QUEUE=PATH+"/celebrations";
    static final String HISTORY="/api/mobile/hub/football-iq/passing/history";
    enum Medal {
        LESSON("first_lesson",1,"Πρώτο μάθημα","Ολοκλήρωσε το πρώτο σου μάθημα."),
        TEST("first_assessment",1,"Πρώτη αξιολόγηση","Ολοκλήρωσε την πρώτη σου αξιολόγηση."),
        STEADY("learning_consistency",4,"Συνέπεια στη μάθηση","Ολοκλήρωσε την αξιολόγηση σε 4 διαφορετικές ενότητες."),
        SCHOLAR("football_scholar",10,"Football Scholar","Ολοκλήρωσε την αξιολόγηση σε 10 διαφορετικές ενότητες."),
        IQ("first_football_iq",1,"Πρώτο Football IQ","Ολοκλήρωσε μία επαληθευμένη άσκηση Football IQ."),
        EXPLORER("football_iq_explorer",5,"Football IQ Explorer","Ολοκλήρωσε επαληθευμένες ασκήσεις Football IQ σε 5 διαφορετικές ενότητες."),
        MASTER("football_iq_scholar",10,"Football IQ Scholar","Ολοκλήρωσε επαληθευμένες ασκήσεις Football IQ σε 10 διαφορετικές ενότητες.");

        final int target;
        final String code,title,goal;
        Medal(String code,int target,String title,String goal) {
            this.code=code; this.target=target; this.title=title; this.goal=goal;
        }
    }
    enum Shelf {
        ALL("Όλα"), EARNED("Δικά μου"), GOALS("Στόχοι");
        final String label;
        Shelf(String label) { this.label=label; }
    }
    record Award(Medal medal,int progress,boolean earned) {
        boolean iq() { return switch (medal) {
            case IQ,EXPLORER,MASTER -> true;
            default -> false;
        }; }
        String status() {
            if (earned) return "Το κέρδισες";
            if (medal==Medal.LESSON) return "1 μάθημα ακόμα";
            if (medal==Medal.TEST) return "1 αξιολόγηση ακόμα";
            if (medal==Medal.IQ) return "1 άσκηση ακόμα";
            int left=medal.target-progress;
            return left==1 ? "1 ενότητα ακόμα" : left+" ενότητες ακόμα";
        }
    }
    record Sample(int runs,int received,int opportunities,Integer decision,Integer execution) {}
    private static void check(boolean value) {
        if (!value) throw new IllegalArgumentException("Invalid PlayerX projection");
    }
    private static int number(Map<?,?> row,String key,int min,int max) {
        Object value=row.get(key);
        if (!(value instanceof Integer n) || n<min || n>max) throw new IllegalArgumentException();
        return n;
    }
    private static List<?> list(Map<?,?> page,String key) {
        check("available".equals(page.get("status")));
        if (!"samples".equals(key)) {
            check(page.size()==3);
            number(page,"catalog_version",1,1);
        }
        if (!(page.get(key) instanceof List<?> rows)) throw new IllegalArgumentException();
        return rows;
    }
    private static Map<?,?> object(Object value,int keys) {
        if (!(value instanceof Map<?,?> row) || row.size()!=keys) throw new IllegalArgumentException();
        return row;
    }
    final List<Award> items;
    PlayerProgress(Map<String,Object> page) {
        List<?> data=list(page,"items");
        check(data.size()==Medal.values().length);
        List<Award> all=new ArrayList<>();
        for (Medal m:Medal.values()) {
            var row=object(data.get(m.ordinal()),4);
            check(m.code.equals(row.get("code")));
            number(row,"target",m.target,m.target);
            int progress=number(row,"progress",0,m.target);
            check(Boolean.valueOf(progress==m.target).equals(row.get("earned")));
            all.add(new Award(m,progress,progress==m.target));
        }
        items=Collections.unmodifiableList(all);
    }
    int earned() { return (int)items.stream().filter(Award::earned).count(); }
    Award goal() { return items.stream().filter(a->!a.earned()).findFirst().orElse(null); }

    List<Award> section(Shelf filter,boolean iq) {
        List<Award> visible=new ArrayList<>();
        for (Award item:items)
            if (item.iq()==iq && (filter==Shelf.ALL || item.earned()==(filter==Shelf.EARNED))) visible.add(item);
        return Collections.unmodifiableList(visible);
    }

    /** The pending list never authorizes a medal by itself. */
    Award pending(Map<String,Object> page,String acknowledged) {
        List<Award> values=celebrations(page,acknowledged);
        return values.isEmpty() ? null : values.get(0);
    }
    List<Award> celebrations(Map<String,Object> page,String acknowledged) {
        var pending=list(page,"pending");
        check(pending.size()<=items.size());
        int previous=-1;
        List<Award> ordered=new ArrayList<>();
        for (Object code:pending) {
            Award a=items.stream().filter(x->x.medal().code.equals(code)).findFirst().orElseThrow(IllegalArgumentException::new);
            check(a.earned() && a.medal().ordinal()>previous && !a.medal().code.equals(acknowledged));
            previous=a.medal().ordinal();
            ordered.add(a);
        }
        return Collections.unmodifiableList(ordered);
    }
    private static Integer percent(Map<?,?> row,String key,int runs,int n,int points) {
        if (runs<2 || n<5) {
            check(row.containsKey(key) && row.get(key)==null);
            return null;
        }
        int expected=(100*points+n)/(2*n);
        return number(row,key,expected,expected);
    }
    static List<Sample> history(Map<String,Object> page) {
        check(page.size()==4);
        number(page,"window_days",30,30);
        number(page,"sample_limit",100,100);
        Set<UUID> versions=new HashSet<>();
        List<Sample> result=new ArrayList<>();
        int count=0;
        for (Object value:list(page,"samples")) {
            Map<?,?> row=object(value,12);
            String key=String.valueOf(row.get("scenario_version_id"));
            UUID id=UUID.fromString(key);
            check(id.toString().equalsIgnoreCase(key) && !id.equals(new UUID(0,0)) && versions.add(id));
            number(row,"rule_version",1,1);
            int runs=number(row,"completed_runs",1,100);
            count+=runs;
            check(count<=100);
            int substantial=number(row,"substantial_runs",0,runs);
            int n=number(row,"opportunities",5*substantial,1200*runs);
            int received=number(row,"received",0,n);
            check(number(row,"intercepted",0,runs)==n-received);
            int decisions=number(row,"decision_points",0,2*n);
            int execution=number(row,"execution_points",received*2,received*2);
            check((runs>=2 && n>=5 ? "sufficient" : "insufficient").equals(row.get("evidence_status")));
            result.add(new Sample(runs,received,n,percent(row,"decision_percent",runs,n,decisions),
                    percent(row,"execution_percent",runs,n,execution)));
        }
        return result;
    }
}

