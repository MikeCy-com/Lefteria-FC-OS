package cy.lefteria.member;

import java.time.Instant;
import java.util.*;

final class ClubTrainingChecks {
    static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected training state");
    }
    static void reject(Runnable action) {
        try { action.run(); } catch (SecurityException ok) { return; }
        throw new AssertionError("Accepted invalid training state");
    }
    static Map<String,Object> drill(String title,int duration) {
        return Map.of("title",title,"kind","drill","duration_seconds",duration);
    }
    static Map<String,Object> page(String status,int version,int step,int elapsed) {
        var data=new HashMap<String,Object>();
        data.put("status",status);
        data.put("version",version);
        data.put("step",step);
        data.put("elapsed_seconds",elapsed);
        data.put("steps",List.of(drill("Πάσες",120),
                Map.of("title","Αποθεραπεία","kind","recovery","duration_seconds",60)));
        return data;
    }
    static ClubTraining read(String status,int version,int step,int elapsed) {
        return new ClubTraining(page(status,version,step,elapsed),1000);
    }
    static void training() {
        var ready=read("ready",10002,0,0);
        expect(ready.total==180 && ready.next().duration()==60 && ready.seconds(9000)==0);
        expect(ready.command(ready,"start").equals(Map.of("action","start","version",10002)));
        reject(()->ready.command(ready,"finish"));
        reject(()->ready.command(read("ready",10003,0,0),"start"));
        var run=read("running",10003,0,0);
        expect(ready.accepts(run,"start") && !ready.accepts(read("running",10003,0,1),"start"));
        expect(run.seconds(100)==0 && run.seconds(12500)==11 && run.seconds(130000)==120);
        expect(ClubTraining.time(731).equals("12:11"));
        var fresh=read("running",10003,0,40);
        expect(run.command(fresh,"pause").equals(Map.of("action","pause","version",10003)));
        reject(()->fresh.command(run,"pause"));
        reject(()->fresh.command(fresh,"start"));
        reject(()->fresh.command(read("running",10003,1,40),"pause"));
        var paused=read("paused",10004,0,41);
        expect(fresh.accepts(paused,"pause") && paused.seconds(40000)==41);
        expect(!fresh.accepts(paused,"finish") && !fresh.accepts(read("paused",10005,0,42),"pause"));
        expect(paused.accepts(read("running",10005,0,41),"resume"));
        expect(!paused.accepts(read("running",10005,0,42),"resume"));
        var rest=read("break",10004,0,120);
        var next=read("running",10005,1,0);
        reject(()->fresh.command(rest,"pause"));
        expect(fresh.accepts(rest,"next") && !fresh.accepts(rest,"pause") && !fresh.accepts(rest,"finish"));
        expect(rest.accepts(next,"next") && paused.accepts(next,"skip") && !paused.accepts(next,"next"));
        expect(!rest.accepts(read("running",10005,1,1),"next"));
        var last=read("break",10006,1,60);
        expect(last.next()==null && next.accepts(last,"next"));
        var end=read("finished",10007,1,60);
        expect(last.accepts(end,"next") && last.accepts(end,"finish") && !end.allows("resume"));
        reject(()->end.command(end,"finish"));
        expect(fresh.accepts(read("finished",10004,0,40),"finish"));
        var changed=page("running",10003,0,40);
        changed.put("steps",List.of(drill("Άλλη άσκηση",120)));
        reject(()->fresh.command(new ClubTraining(changed,0),"next"));
        changed.put("version",10004);
        changed.put("status","paused");
        expect(!fresh.accepts(new ClubTraining(changed,0),"pause"));
        reject(()->read("ready",0,0,0));
        reject(()->read("ready",1,1,0));
        reject(()->read("running",1,0,120));
        reject(()->read("paused",1,2,1));
        reject(()->read("finished",1,1,61));
        reject(()->read("unknown",1,0,0));
        for (Object bad:List.of(List.of(),Collections.nCopies(25,drill("Α",60)),
                Collections.nCopies(3,drill("Β",7200)),List.of(drill("Γ",61)),List.of(drill("Δ\n",60)),
                List.of(Map.of("title","Ε","kind","other","duration_seconds",60)))) {
            changed.put("steps",bad);
            reject(()->new ClubTraining(changed,0));
        }
    }
    static void watch() {
        String compact="A1b2".repeat(6),grouped=String.join(" ",Collections.nCopies(6,"A1b2"));
        String normalized=compact.toLowerCase(Locale.ROOT);
        expect(ClubTraining.Watch.normalize(grouped).equals(normalized));
        expect(ClubTraining.Watch.normalize(grouped.replace(' ','-')).equals(normalized));
        for (String bad:List.of(compact+"0",compact.substring(1),compact+"\n",compact.replace('A','Α'),
                grouped.replace(' ','\t'),"a".repeat(64),"")) reject(()->ClubTraining.Watch.normalize(bad));
        var empty=new HashMap<String,Object>();
        empty.put("paired",false);
        reject(()->new ClubTraining.Watch(empty));
        empty.put("expires_at",null);
        var off=new ClubTraining.Watch(empty);
        var now=Instant.now();
        var on=new ClubTraining.Watch(Map.of("paired",true,"expires_at",now.plusSeconds(3600).toString()));
        var changed=new ClubTraining.Watch(Map.of("paired",true,"expires_at",now.plusSeconds(3800).toString()));
        expect(!on.valid(now.plusSeconds(3601)));
        expect(off.command(off,"pair",grouped,true).equals(Map.of("action","pair","code",normalized)));
        expect(on.command(on,"revoke",null,false).equals(Map.of("action","revoke")));
        expect(off.accepts(on,"pair") && on.accepts(off,"revoke") && on.accepts(on,"pair"));
        expect(!on.accepts(on,"revoke") && !off.accepts(off,"pair") && !off.accepts(off,"revoke"));
        reject(()->off.command(off,"pair",compact,false));
        reject(()->off.command(off,"revoke",null,true));
        reject(()->on.command(on,"revoke",compact,true));
        reject(()->on.command(changed,"pair",compact,true));
        reject(()->on.command(off,"revoke",null,true));
        reject(()->on.command(on,"status",null,true));
        for (Object expired:List.of(now.toString(),now.plusSeconds(14401).toString(),on.expires+"x","bad")) {
            reject(()->new ClubTraining.Watch(Map.of("paired",true,"expires_at",expired),now));
        }
        reject(()->new ClubTraining.Watch(Map.of("paired",false,"expires_at",on.expires.toString())));
        empty.put("paired",true);
        reject(()->new ClubTraining.Watch(empty));
        empty.put("paired",0);
        reject(()->new ClubTraining.Watch(empty));
    }
    public static void main(String[] args) {
        training();
        watch();
    }
}
