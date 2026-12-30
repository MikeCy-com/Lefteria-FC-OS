package cy.lefteria.member;

import java.time.LocalDate;
import java.util.*;

final class ClubRotationChecks {
    static final LocalDate DATE=LocalDate.of(2026,12,31);
    static final String OWNER=ClubAgenda.ACADEMY;
    static final List<String> IDS=List.of("p1","p2","p3","p4","p5","p6");

    static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected clock result");
    }
    static void reject(Runnable tryChange) {
        try { tryChange.run(); } catch (SecurityException ok) { return; }
        throw new AssertionError("Accepted invalid rotation");
    }
    static ClubMatch sheet(String role,String host,int count) {
        return sheet(role,host,count,null);
    }
    static ClubMatch sheet(String role,String host,int count,Integer duplicateNumber) {
        var roster=new ArrayList<Map<String,Object>>();
        var picks=new ArrayList<Map<String,String>>();
        for (int i=1;i<=6;i++) {
            roster.add(Map.of("player_id","p"+i,"name","Παίκτης "+i,"number",i));
            picks.add(Map.of("player_id","p"+i,"assignment",i==6?"reserve":"starter"));
        }
        if (duplicateNumber!=null) roster.set(1,Map.of("player_id","p2","name","ΠΑΙΚΤΗΣ  1","number",duplicateNumber));
        var timing=new HashMap<String,Object>();
        timing.putAll(Map.of("settings_version",1,"duration_minutes",1,"players_on_field",5,"frozen",count>0));
        timing.put("attendance_ids",count>0?IDS.subList(0,count):null);
        var page=new HashMap<String,Object>();
        page.putAll(Map.of("match_id","fixture","organization_id",OWNER,"host_id",host,"mode","grassroots",
                "completed",false,"roster_stale",false,"state","selected","version",3,"roster",roster,"squad",picks));
        page.put("timing",timing);
        return new ClubMatch(page,"fixture",OWNER,DATE.toString(),role);
    }
    static Map<String,Object> page(String status,int version,int seconds,int step,int count) {
        var players=new ArrayList<Map<String,Object>>();
        for (int i=1;i<=count;i++) players.add(Map.of("id","p"+i,"name","Παίκτης "+i,"number",i));
        List<String> previous=List.of();
        var periods=new ArrayList<Map<String,Object>>();
        int span=count==6?10:60;
        for (int b=0;b*span<60;b++) {
            var field=new ArrayList<String>();
            for (int i=0;i<5;i++) field.add(IDS.get((b*5+i)%count));
            var enter=new ArrayList<>(field);
            var leave=new ArrayList<>(previous);
            enter.removeAll(previous);
            leave.removeAll(field);
            periods.add(Map.of("start_seconds",span*b,"end_seconds",span*(b+1),
                    "on_field",field,"enter",enter,"leave",leave));
            previous=field;
        }
        return new HashMap<>(Map.of("status",status,"version",version,"duration_seconds",60,
                "elapsed_seconds",seconds,"confirmed_step",step,"players",players,"periods",periods,
                "server_time","2026-12-31T12:15:00.122456+00:00"));
    }
    static ClubRotation clock(String state,int version,int seconds,int step) {
        return new ClubRotation(sheet("coach","group",6),page(state,version,seconds,step,6),1000);
    }
    public static void main(String[] args) {
        var day=java.time.Clock.fixed(java.time.Instant.parse("2026-12-31T12:15:00Z"),java.time.ZoneOffset.UTC);
        for (int number:List.of(0,1,-1)) {
            var sheet=sheet("coach","group",0,number);
            expect(sheet.ambiguousSquad && !sheet.canEdit(day) && sheet.review(Set.of("p1"),"actor",1,day)==null);
            reject(()->sheet.command(Set.of("p1"),day));
            expect(!ClubRotation.eligible(sheet("coach","group",6,number)));
        }
        expect(sheet("coach","group",0,2).canEdit(day) && ClubRotation.eligible(sheet("coach","group",6,2)));
        var ready=clock("ready",3,0,0);
        expect(!ClubRotation.eligible(sheet("management","group",6)) && !ClubRotation.eligible(sheet("coach","group",0)));
        expect(ready.command(ready,"start",DATE).equals(Map.of("action","start","version",3)));
        reject(()->ready.command(ready,"start",DATE.plusDays(1)));
        var run=clock("running",4,0,0);
        expect(ready.accepts(run,"start") && !ready.accepts(run,"pause"));
        expect(run.seconds(500)==0 && run.seconds(11100)==10 && run.seconds(90000)==60);
        expect(!run.allows("confirm",9,DATE) && run.allows("confirm",10,DATE));
        reject(()->run.command(run,"confirm",DATE));
        var due=clock("running",4,10,0);
        expect(due.next().in().equals(List.of("p6")) && due.next().out().equals(List.of("p5")));
        expect(run.command(due,"confirm",DATE).equals(Map.of("action","confirm","version",4,"step",1)));
        var watch=clock("running",5,21,1);
        expect(due.accepts(watch,"confirm") && !due.accepts(watch,"pause"));
        reject(()->due.command(watch,"confirm",DATE));
        reject(()->due.command(run,"pause",DATE));
        var paused=clock("paused",6,23,1);
        var resumed=clock("running",7,23,1);
        expect(watch.accepts(paused,"pause") && paused.seconds(99000)==23 && paused.accepts(resumed,"resume"));
        expect(!paused.allows("confirm",23,DATE) && paused.allows("finish",23,DATE));
        var expired=clock("running",7,60,1);
        expect(!expired.allows("pause",60,DATE) && !expired.allows("confirm",60,DATE));
        expect(resumed.command(expired,"finish",DATE).size()==2);
        var finished=clock("finished",8,60,1);
        expect(expired.accepts(finished,"finish") && !finished.allows("finish",60,DATE));
        expect(!expired.accepts(clock("finished",9,60,1),"finish"));
        var shortTeam=new ClubRotation(sheet("coach","group",5),page("running",4,50,0,5),0);
        expect(shortTeam.next()==null && !shortTeam.allows("confirm",50,DATE));
        reject(()->clock("ready",4,0,0));
        reject(()->clock("running",4,9,1));
        reject(()->run.command(new ClubRotation(sheet("coach","other",6),page("running",4,4,0,6),0),"pause",DATE));
        var bad=page("running",4,0,0,6);
        Collections.swap((List<?>)bad.get("players"),0,1);
        reject(()->new ClubRotation(run.sheet,bad,0));
        var plan=page("running",4,0,0,6);
        Collections.swap((List<?>)plan.get("periods"),2,3);
        reject(()->new ClubRotation(run.sheet,plan,0));
        var unknown=page("running",4,0,0,6);
        unknown.put("periods",List.of(Map.of("start_seconds",0,"end_seconds",60,"on_field",List.of("unknown"),
                "enter",List.of("unknown"),"leave",List.of())));
        reject(()->new ClubRotation(run.sheet,unknown,0));
        System.out.println("Android rotation clock checks passed");
    }
}
