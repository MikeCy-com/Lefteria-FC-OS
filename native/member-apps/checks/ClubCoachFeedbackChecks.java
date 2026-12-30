package cy.lefteria.member;

import java.time.LocalDate;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import static cy.lefteria.member.ClubCoachFeedback.*;

/** Disposable contract fixtures only. No transport, member account, message delivery or persistence. */
final class ClubCoachFeedbackChecks {
    private static final String ACADEMY=ClubAgenda.ACADEMY, TEAM=ClubAgenda.TEAM;
    private static final String ACTOR="coach-1", ROLE="coach", ID=new UUID(1,1).toString();
    private static final Target PLAYER=new Target(ACADEMY,"p_1","Δοκιμή Άλφα");
    private static final Target OTHER=new Target(TEAM,PLAYER.id(),PLAYER.name());
    private static final String OBSERVATION="Καλή κίνηση στον χώρο", FOCUS="Δούλεψε στην πρώτη επαφή";
    private static final String FINAL="Στην επόμενη προπόνηση δοκίμασε ξανά αυτή την κίνηση.";
    private static final String DRAFTS="/api/mobile/coach/feedback/drafts";
    private static final Map<String,Object> DRAFT=Map.of("id",ID,"organization_id",ACADEMY,
            "player_id",PLAYER.id(),"status","draft","version",1,"requires_coach_approval",true,"language","el");
    private static final Map<String,Object> APPROVAL=Map.of("id",ID,"organization_id",ACADEMY,
            "player_id",PLAYER.id(),"status","approved","version",2,"authorized_by_coach",true,"delivered",false);
    private static final Map<String,Object> RELEASE=Map.of("id",ID,"organization_id",ACADEMY,
            "status","sent","version",3,"inbox_available",true,"read",false);

    private static void check(boolean value) {
        if (!value) throw new AssertionError("Unexpected coach workflow result");
    }
    private static void reject(Runnable op) {
        try { op.run(); } catch (SecurityException | java.time.DateTimeException invalid) { return; }
        throw new AssertionError("Unexpected coach operation permitted");
    }
    private static Map<String,Object> change(Map<String,Object> page,String field,Object value) {
        var next=new HashMap<>(page);
        next.put(field,value);
        return next;
    }
    private static void directory() {
        Map<String,Object> first=Map.of("id",PLAYER.id(),"organization_id",ACADEMY,"name",PLAYER.name());
        var second=change(first,"organization_id",TEAM);
        check(targets(Map.of("items",List.of(first,second))).equals(List.of(PLAYER,OTHER)));
        check(targets(Map.of("items",List.of())).isEmpty());
        check(PLAYER.matches(ACADEMY,"αλφα δοκιμη") && PLAYER.matches(null,"ΑΚΑΔΗΜΙΑ"));
        check(!PLAYER.matches(TEAM,"") && !PLAYER.matches(null,"p_1"));
        reject(()->targets(Map.of("items",List.of(first,first))));
        reject(()->targets(Map.of("items",List.of(change(first,"name"," ")))));
        reject(()->targets(Map.of("items",List.of(change(first,"organization_id","other")))));
        for (String id:List.of("",".","a/b","a?b","../player","p%2F","A".repeat(129)))
            reject(()->targets(Map.of("items",List.of(change(first,"id",id)))));
        var players=new ArrayList<Map<String,Object>>();
        for (int i=0;i<150;i++) players.add(change(first,"id","p"+i));
        check(targets(Map.of("items",players)).size()==150);
        players.add(first);
        reject(()->targets(Map.of("items",players)));
        String path="/api/mobile/coach/players/p_1/development-goals?organization_id="+ACADEMY;
        check(PLAYER.goalsPath().equals(path));
        for (String read:List.of(TARGETS,path,OTHER.goalsPath()))
            check(allowed(read,false) && !allowed(read,true));
        for (String write:List.of(DRAFTS,DRAFTS+"/"+ID+"/approve",DRAFTS+"/"+ID+"/send",
                "/api/mobile/coach/players/p_1/family-reports"))
            check(!allowed(write,false) && allowed(write,true));
        for (String bad:List.of(TARGETS+"?player_id=a",DRAFTS+"/x/approve",DRAFTS+"/"+new UUID(0,0)+"/send",
                DRAFTS+"/"+ID+"/approve?a=b",path+"&organization_id="+TEAM,path.replace("p_1",".."),
                path.replace(ACADEMY,"other"),"/api/mobile/player/coach-feedback","/api/mobile/private/conversations"))
            check(!allowed(bad,true) && !allowed(bad,false));
    }
    private static void development() {
        Map<String,Object> row=Map.of("id",ID,"title","Πρώτη επαφή","status","active","progress",60,
                "category","technical","target_date","2027-01-21");
        Map<String,Object> data=Map.of("organization_id",ACADEMY,"player_id",PLAYER.id(),"total",1,"goals",List.of(row));
        var goal=goals(PLAYER,data).get(0);
        check(goal.due().equals(LocalDate.of(2027,1,21)) && goal.progress()==60 && !goal.completed());
        reject(()->goals(OTHER,data));
        reject(()->goals(PLAYER,change(data,"player_id","other")));
        reject(()->goals(PLAYER,change(data,"total",0)));
        reject(()->goals(PLAYER,change(change(data,"total",2),"goals",List.of(row,row))));
        for (Object wrong:List.of(-10,65,101,"90",true))
            reject(()->goals(PLAYER,change(data,"goals",List.of(change(row,"progress",wrong)))));
        for (String key:List.of("id","status","category","target_date"))
            reject(()->goals(PLAYER,change(data,"goals",List.of(change(row,key,"other")))));
        var complete=change(change(change(row,"status","completed"),"progress",100),"target_date",null);
        check(goals(PLAYER,change(data,"goals",List.of(complete))).get(0).completed());
    }

    private static Action<Draft> createAction() {
        return create(ACTOR,PLAYER,OBSERVATION,FOCUS,"el");
    }
    private static Draft draft() {
        var save=createAction();
        check(save.path.equals(DRAFTS));
        check(save.take(ACTOR,ROLE,List.of(PLAYER)).equals(Map.of("organization_id",ACADEMY,"player_id",PLAYER.id(),
                "observation",OBSERVATION,"focus_point",FOCUS,"language","el")));
        return save.receipt(ACTOR,ROLE,DRAFT);
    }
    private static Approved signed() {
        var draft=draft();
        var action=draft.approve(FINAL,true);
        check(action.path.equals(DRAFTS+"/"+ID+"/approve"));
        check(action.take(ACTOR,ROLE,List.of(PLAYER)).equals(Map.of("version",1,"final_text",FINAL)));
        reject(()->draft.approve("different ".repeat(4).trim(),true));
        var signed=action.receipt(ACTOR,ROLE,APPROVAL);
        check(signed.player().equals(PLAYER) && signed.text.equals(FINAL));
        return signed;
    }
    private static void invalidReceipt(Action<?> command,Map<String,Object> wrong) {
        command.take(ACTOR,ROLE,List.of(PLAYER));
        reject(()->command.receipt(ACTOR,ROLE,wrong));
        reject(()->command.take(ACTOR,ROLE,List.of(PLAYER)));
    }

    private static void workflow() {
        reject(()->create(ACTOR,PLAYER,"tiny",FOCUS,"el"));
        reject(()->create(ACTOR,PLAYER,OBSERVATION,FOCUS,"fr"));
        reject(()->create(ACTOR,PLAYER,OBSERVATION,"text\nmore","en"));
        reject(()->create(ACTOR,PLAYER,"x".repeat(501),FOCUS,"el"));
        var english=create(ACTOR,PLAYER,"a".repeat(500),"b".repeat(5),"en");
        check(english.take(ACTOR,ROLE,List.of(PLAYER)).get("language").equals("en"));
        english.receipt(ACTOR,ROLE,change(DRAFT,"language","en"));
        for (String role:List.of("management","parent","player","fan")) {
            reject(()->createAction().take(ACTOR,role,List.of(PLAYER)));
            reject(()->signed().send(true).take(ACTOR,role,List.of(PLAYER)));
        }
        check(ambiguous(List.of(PLAYER,OTHER)).isEmpty());
        for (String label:List.of(PLAYER.name(),"ΔΟΚΙΜΗ   ΑΛΦΑ")) {
            var roster=List.of(PLAYER,OTHER,new Target(ACADEMY,"p_2",label));
            check(ambiguous(roster).contains(PLAYER.labelKey()) && !ambiguous(roster).contains(OTHER.labelKey()));
            reject(()->createAction().take(ACTOR,ROLE,roster));
            reject(()->draft().approve(FINAL,true).take(ACTOR,ROLE,roster));
            reject(()->signed().send(true).take(ACTOR,ROLE,roster));
            reject(()->new Report(ACTOR,PLAYER,FINAL).publish(true).take(ACTOR,ROLE,roster));
        }
        reject(()->createAction().take("other",ROLE,List.of(PLAYER)));
        reject(()->createAction().take(ACTOR,ROLE,List.of(OTHER)));
        reject(()->draft().approve(FINAL,true).take(ACTOR,ROLE,List.of()));
        reject(()->signed().send(true).take(ACTOR,ROLE,List.of(new Target(ACADEMY,PLAYER.id(),"Άλλο όνομα"))));
        var lost=createAction();
        reject(()->lost.receipt(ACTOR,ROLE,DRAFT));
        lost.take(ACTOR,ROLE,List.of(PLAYER));
        reject(()->lost.take(ACTOR,ROLE,List.of(PLAYER)));
        reject(()->lost.receipt("other",ROLE,DRAFT));
        reject(()->lost.receipt(ACTOR,ROLE,DRAFT));
        for (String key:List.of("language","organization_id","player_id","status","version","id","requires_coach_approval"))
            invalidReceipt(createAction(),change(DRAFT,key,"unexpected"));
        reject(()->draft().approve(FINAL,false));
        reject(()->draft().approve("x".repeat(29),true));
        reject(()->draft().approve("x".repeat(1601),true));
        reject(()->draft().approve(FINAL+"\n"+FINAL,true));
        for (String key:List.of("player_id","status","version","organization_id","authorized_by_coach","delivered"))
            invalidReceipt(draft().approve(FINAL,true),change(APPROVAL,key,"unexpected"));
        invalidReceipt(draft().approve(FINAL,true),change(APPROVAL,"id",new UUID(3,3).toString()));
        invalidReceipt(draft().approve(FINAL,true),change(APPROVAL,"delivered",true));
        invalidReceipt(draft().approve(FINAL,true),change(APPROVAL,"authorized_by_coach",false));
        var approved=signed();
        reject(()->approved.send(false));
        var release=approved.send(true);
        check(release.path.equals(DRAFTS+"/"+ID+"/send"));
        check(release.take(ACTOR,ROLE,List.of(PLAYER)).equals(Map.of("version",2)));
        reject(()->approved.send(true));
        reject(()->release.take(ACTOR,ROLE,List.of(PLAYER)));
        check(release.receipt(ACTOR,ROLE,RELEASE).equals(PLAYER));
        reject(()->release.receipt(ACTOR,ROLE,RELEASE));
        for (String key:List.of("id","status","version","organization_id","inbox_available","read","player_id"))
            invalidReceipt(signed().send(true),change(RELEASE,key,"unexpected"));
        invalidReceipt(signed().send(true),change(RELEASE,"inbox_available",false));
        invalidReceipt(signed().send(true),change(RELEASE,"read",true));
    }

    private static void family() {
        for (String text:List.of("","\t \n","\u00a0","a\u0000b","a".repeat(1601)))
            reject(()->new Report(ACTOR,PLAYER,text));
        String text="Αναφορά για την ομάδα.\nΝέα παράγραφος.";
        for (Target player:List.of(PLAYER,OTHER)) {
            var preview=new Report(ACTOR,player,text);
            reject(()->preview.publish(false));
            var action=preview.publish(true);
            reject(()->preview.publish(true));
            check(action.path.equals("/api/mobile/coach/players/p_1/family-reports"));
            var payload=action.take(ACTOR,ROLE,List.of(player));
            check(payload.size()==3 && text.equals(payload.get("text")) && player.owner().equals(payload.get("organization_id")));
            check(!UUID.fromString((String)payload.get("request_id")).equals(new UUID(0,0)));
            reject(()->action.take(ACTOR,ROLE,List.of(player)));
            var receipt=Map.<String,Object>of("id",ID,"organization_id",player.owner(),"player_id",player.id());
            check(action.receipt(ACTOR,ROLE,receipt).equals(player));
        }
        var ack=Map.<String,Object>of("id",ID,"organization_id",ACADEMY,"player_id",PLAYER.id());
        for (String key:List.of("player_id","organization_id","id"))
            invalidReceipt(new Report(ACTOR,PLAYER,text).publish(true),change(ack,key,"unexpected"));
    }

    public static void main(String[] args) {
        directory();
        development();
        workflow();
        family();
        System.out.println("Coach assignments, development goals, private signoff, consent, delivery and separate family reports passed");
    }
}
