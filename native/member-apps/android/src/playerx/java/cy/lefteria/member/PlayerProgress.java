package cy.lefteria.member;

import java.time.*;
import java.time.format.DateTimeFormatter;
import java.util.*;

/** Strict, ephemeral projections of the learner's school records. No client awards. */
final class PlayerProgress {
    static final String PATH="/api/mobile/hub/training-achievements";
    static final String QUEUE=PATH+"/celebrations";
    static final String HISTORY="/api/mobile/hub/football-iq/passing/history";
    // Only the school's readiness flags may change stage. Times are for the player to read.
    enum Stage { READ, WAIT_TEST, TEST, WAIT_NEXT, CHECK_NEXT }
    record Journey(String title,String objective,String body,String heading,Stage stage,String result,String schedule) {
        int step() { return stage==Stage.READ ? 0 : result.isEmpty() ? 1 : 2; }
        boolean waiting() { return stage==Stage.WAIT_TEST || stage==Stage.WAIT_NEXT; }
        String message() {
            return switch (stage) {
                case READ -> "Στόχος μαθήματος";
                case TEST -> "Το τεστ είναι έτοιμο";
                case CHECK_NEXT -> "Έλεγξε αν υπάρχει νέα ενότητα";
                case WAIT_TEST -> schedule.isEmpty() ? "Το τεστ δεν έχει ανοίξει ακόμη" : "Το τεστ ανοίγει";
                case WAIT_NEXT -> schedule.isEmpty() ? "Περιμένεις την επόμενη ενότητα" : "Έλεγχος για νέα ενότητα από";
            };
        }
    }
    private static String copy(Map<?,?> row,String key,int limit) {
        if (!(row.get(key) instanceof String s) || s.length()>limit || s.trim().isEmpty())
            throw new IllegalArgumentException();
        return s;
    }
    static Journey journey(Map<?,?> unit,Instant now) {
        if (!"released".equals(unit.get("status")) || !(unit.get("lesson") instanceof Map<?,?> lesson) ||
                !(unit.get("clock") instanceof Map<?,?> clock) || !unit.containsKey("lesson_completed_at") ||
                !unit.containsKey("assessment")) return null;
        try {
            copy(unit,"assignment_id",128);
            copy(unit,"unit_version_id",128);
            int index=number(unit,"unit_number",1,520), minutes=number(unit,"estimated_minutes",1,30);
            String heading="ΕΝΟΤΗΤΑ  "+index+"   /   "+minutes+"′";
            Stage stage=Stage.READ;
            String result="",schedule="";
            if (unit.get("lesson_completed_at")!=null) {
                OffsetDateTime.parse(copy(unit,"lesson_completed_at",64));
                boolean graded=unit.get("assessment")!=null;
                if (graded) {
                    if (!(unit.get("assessment") instanceof Map<?,?> grade)) return null;
                    int total=number(grade,"total",3,20);
                    result=number(grade,"score",0,total)+" / "+total+" σωστές απαντήσεις";
                }
                if (!(clock.get(graded ? "next_ready" : "quiz_ready") instanceof Boolean ready)) return null;
                stage=graded ? (ready ? Stage.CHECK_NEXT : Stage.WAIT_NEXT) : (ready ? Stage.TEST : Stage.WAIT_TEST);
                if (!ready) {
                    OffsetDateTime opens=OffsetDateTime.parse(copy(clock,graded ? "next_at" : "quiz_at",64));
                    if (opens.toInstant().isAfter(now)) schedule=opens.atZoneSameInstant(ZoneId.of("Asia/Nicosia"))
                            .format(DateTimeFormatter.ofPattern("dd/MM/yyyy  ·  HH:mm",Locale.ROOT));
                }
            } else if (unit.get("assessment")!=null) return null;
            return new Journey(copy(lesson,"title",180),copy(unit,"objective",500),copy(lesson,"body",20000),
                    heading,stage,result,schedule);
        } catch (IllegalArgumentException | DateTimeException invalid) { return null; }
    }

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
    /** Ephemeral feedback, joined only to the same personal submission. Never an answer key. */
    record Decision(int number,String prompt,String answer,boolean correct,String explanation) {}
    record Assessment(int score,int total,List<Decision> decisions) {
        List<Decision> review(boolean missedOnly) {
            if (!missedOnly) return decisions;
            List<Decision> missed=new ArrayList<>();
            for (Decision item:decisions) if (!item.correct) missed.add(item);
            return Collections.unmodifiableList(missed);
        }
    }

    static Assessment assessment(Map<String,Object> page,Map<String,Object> source,Map<String,Object> submission) {
        int total=number(page,"total",3,20);
        int score=number(page,"score",0,total);
        check("assessed".equals(page.get("status")) && "ready".equals(source.get("status")) &&
                "submit".equals(submission.get("operation")));
        for (String field:new String[]{"assignment_id","unit_version_id"}) {
            check(source.get(field) instanceof String id && !id.trim().isEmpty() &&
                    id.equals(page.get(field)) && id.equals(submission.get(field)));
        }
        check(source.get("questions") instanceof List<?> q && q.size()==total);
        check(submission.get("answers") instanceof List<?> a && a.size()==total);
        Assessment summary=new Assessment(score,total,Collections.emptyList());
        if (!(page.get("feedback") instanceof List<?> rows) || rows.size()!=total) return summary;
        try {
            var questions=(List<?>)source.get("questions");
            var answers=(List<?>)submission.get("answers");
            Set<UUID> seen=new HashSet<>();
            List<Decision> decisions=new ArrayList<>();
            int correct=0;
            for (int i=0;i<total;i++) {
                var question=object(questions.get(i),4);
                var reply=object(answers.get(i),2);
                var row=object(rows.get(i),4);
                number(question,"sequence",i+1,i+1);
                number(row,"sequence",i+1,i+1);
                check(question.get("id") instanceof String);
                String key=(String)question.get("id");
                UUID id=UUID.fromString(key);
                check(id.toString().equalsIgnoreCase(key) && !id.equals(new UUID(0,0)) && seen.add(id));
                check(key.equals(reply.get("question_id")) && key.equals(row.get("question_id")));
                check(question.get("choices") instanceof List<?> values && values.size()==4);
                int selected=number(reply,"selected_index",0,3);
                String prompt=caption(question.get("prompt"));
                String answer=caption(((List<?>)question.get("choices")).get(selected));
                check(row.get("correct") instanceof Boolean);
                check(row.get("explanation") instanceof String s && s.length()<=4000);
                boolean hit=(boolean)row.get("correct");
                if (hit) correct++;
                decisions.add(new Decision(i+1,prompt,answer,hit,((String)row.get("explanation")).trim()));
            }
            if (correct==score) return new Assessment(score,total,Collections.unmodifiableList(decisions));
        } catch (IllegalArgumentException ignored) {
            // Incomplete optional explanations do not invalidate a verified grade.
        }
        return summary;
    }
    private static String caption(Object value) {
        check(value instanceof String s && !s.trim().isEmpty() && s.length()<=500);
        return (String)value;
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

