package cy.lefteria.member;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

/** Synthetic mobile contract fixtures. No phone numbers, member records or bearer data. */
final class ClubPrivateChecks {
    private static final String A=ClubAgenda.ACADEMY, T=ClubAgenda.TEAM;
    private static final String ME=uuid(1), PARTNER=uuid(2), THREAD=uuid(3);
    private static final ClubChat.Room ROOM=new ClubChat.Room(A,"u12","K12");
    private static String uuid(int index) { return new UUID(0,index).toString(); }
    private static void check(boolean value) {
        if (!value) throw new AssertionError("Unexpected private chat decision");
    }
    private static void reject(Runnable op) {
        try { op.run(); } catch (SecurityException | java.time.DateTimeException denied) { return; }
        throw new AssertionError("Invalid private operation accepted");
    }
    private static Map<String,Object> change(Map<String,Object> row,String key,Object value) {
        var changed=new HashMap<>(row);
        changed.put(key,value);
        return changed;
    }
    private static Map<String,Object> person(String role) {
        return Map.of("id",PARTNER,"name","Δοκιμή","role",role);
    }
    private static Map<String,Object> thread(String role,String state,boolean sent) {
        return Map.of("id",THREAD,"organization_id",A,"group_id","u12",
                "partner_id",PARTNER,"partner_name","Δοκιμή","partner_role",role,
                "status",state,"is_initiator",sent);
    }
    private static ClubPrivate.Conversation one(ClubPrivate model,Map<String,Object> row) {
        return model.inbox(Map.of("conversations",List.of(row)),A::equals).get(0);
    }
    private static Map<String,Object> message(int id,String author) {
        return Map.of("id",uuid(id),"conversation_id",THREAD,"sender_id",author,
                "sender_name","Δοκιμή","content","Καλημέρα","created_at","2026-12-31T22:04:59Z",
                "version",1,"is_deleted",false);
    }
    private static Map<String,Object> page(Map<String,Object> item) { return Map.of("messages",List.of(item)); }

    private static void roles() {
        reject(()->new ClubPrivate(ME,"fan"));
        reject(()->new ClubPrivate("1-2-3-4-5","player"));
        reject(()->new ClubPrivate(uuid(0),"player"));
        var roles=List.of("player","parent","coach","management");
        for (String actor:roles) {
            var model=new ClubPrivate(ME,actor);
            check(model.current(ME,actor) && !model.current(PARTNER,actor) && !model.current(null,actor));
            check(model.mayInvite()==!actor.equals("player"));
            if (model.mayInvite()) check(model.contactsPath(ROOM).equals(
                    "/api/mobile/private/contacts?organization="+A+"&group=u12"));
            else {
                reject(()->model.contactsPath(ROOM));
                reject(()->model.contacts(Map.of("contacts",List.of())));
            }
            boolean staff=actor.equals("coach") || actor.equals("management");
            for (String other:roles) {
                boolean otherStaff=other.equals("coach") || other.equals("management");
                boolean invite=staff || actor.equals("parent") && otherStaff;
                var directory=Map.<String,Object>of("contacts",List.of(person(other)));
                if (invite) {
                    var person=model.contacts(directory).get(0);
                    var sent=thread(other,"pending",true);
                    model.invited(sent,ROOM,person);
                    reject(()->model.invited(change(sent,"group_id","u10"),ROOM,person));
                    reject(()->model.invited(change(sent,"partner_id",uuid(9)),ROOM,person));
                    reject(()->model.invited(change(sent,"status","accepted"),ROOM,person));
                    reject(()->model.contacts(Map.of("contacts",List.of(person(other),person(other)))));
                } else reject(()->model.contacts(directory));
                for (boolean outbound:List.of(false,true)) {
                    var chat=thread(other,"accepted",outbound);
                    boolean family=actor.equals("parent") && other.equals("parent");
                    if (family || (outbound ? invite : otherStaff || staff && other.equals("parent"))) {
                        var active=one(model,chat);
                        check(active.active() && !active.incoming() && !active.pending());
                        check(active.messages().equals("/api/mobile/private/conversations/"+THREAD+"/messages"));
                        reject(active::respond);
                    } else reject(()->one(model,chat));
                }
            }
        }
        var parent=new ClubPrivate(ME,"parent");
        reject(()->parent.contacts(Map.of("contacts",List.of(change(person("coach"),"id",ME)))));
        reject(()->parent.contacts(Map.of("contacts",List.of(person("fan")))));
    }

    private static void invitations() {
        var model=new ClubPrivate(ME,"player");
        var request=thread("coach","pending",false);
        var incoming=one(model,request);
        check(incoming.matches(ROOM) && incoming.incoming() && !incoming.active());
        check(incoming.respond().equals(ClubPrivate.INBOX+"/"+THREAD+"/respond"));
        reject(incoming::messages);
        reject(()->model.messages(Map.of("messages",List.of()),incoming,0));
        var accepted=change(request,"status","accepted");
        var declined=change(request,"status","declined");
        model.answered(accepted,incoming,true);
        model.answered(declined,incoming,false);
        reject(()->model.answered(accepted,incoming,false));
        reject(()->model.answered(declined,incoming,true));
        reject(()->model.answered(change(accepted,"organization_id",T),incoming,true));
        reject(()->model.answered(change(accepted,"partner_id",uuid(5)),incoming,true));
        reject(()->model.answered(change(accepted,"id",uuid(5)),incoming,true));
        reject(()->one(model,declined));
        for (String malformed:List.of("partner_id","partner_role","is_initiator","id","group_id","organization_id"))
            reject(()->one(model,change(request,malformed,"../invalid")));
        reject(()->one(model,change(request,"partner_id",ME)));
        reject(()->model.inbox(Map.of("conversations",List.of(request,request)),x->true));
        reject(()->model.inbox(Map.of("conversations",List.of(request,change(accepted,"id",uuid(123)))),x->true));
        check(!model.inbox(Map.of("conversations",List.of(accepted)),x->true).contains(incoming));
        var manager=new ClubPrivate(ME,"management");
        var second=change(change(request,"id",uuid(10)),"organization_id",T);
        Map<String,Object> mixed=Map.of("conversations",List.of(second,request));
        check(manager.inbox(mixed,ClubAgenda.Workspace.BOTH::allows).size()==2);
        check(manager.inbox(mixed,ClubAgenda.Workspace.CHOOSE::allows).isEmpty());
        check(manager.inbox(mixed,A::equals).equals(List.of(incoming)));
        Map<String,Object> directory=Map.of("contacts",List.of(person("coach")));
        check(manager.available(directory,ROOM,manager.inbox(mixed,A::equals)).isEmpty());
        check(manager.available(directory,ROOM,manager.inbox(mixed,T::equals)).size()==1);
        check(manager.available(Map.of("contacts",List.of()),ROOM,List.of()).isEmpty());
        var sent=one(manager,thread("parent","pending",true));
        reject(sent::respond);
        reject(()->manager.answered(accepted,sent,true));
        reject(()->manager.inbox(Map.of("conversations",java.util.Collections.nCopies(101,request)),x->true));
    }

    private static void history() {
        var model=new ClubPrivate(ME,"coach");
        var item=one(model,thread("player","accepted",true));
        var first=message(7,ME);
        var reply=message(8,PARTNER);
        model.sent(first,item,"Καλημέρα");
        reject(()->model.sent(reply,item,"Καλημέρα"));
        reject(()->model.sent(first,item,"άλλο"));
        reject(()->model.sent(change(first,"version",2),item,"Καλημέρα"));
        var page=model.messages(Map.of("messages",List.of(first,reply)),item,0);
        check(page.items().get(0).mine() && !page.items().get(1).mine() && page.next()==null);
        check(page.items().get(0).time().equals("01/01 · 00:04"));
        check(model.mine(ME) && !model.mine(PARTNER));
        reject(()->model.mine("short"));
        for (String field:List.of("sender_id","conversation_id"))
            reject(()->model.messages(page(change(first,field,uuid(1000))),item,0));
        reject(()->model.messages(page(change(first,"is_deleted",true)),item,0));
        var deleted=change(change(first,"is_deleted",true),"content","");
        check(model.messages(page(deleted),item,0).items().get(0).deleted());
        reject(()->model.sent(deleted,item,""));
        for (Object value:List.of(0,-1,"1",1.3,true))
            reject(()->model.messages(page(change(first,"version",value)),item,0));
        reject(()->model.messages(page(change(first,"content","a\nb")),item,0));
        reject(()->model.messages(page(change(first,"created_at","unknown")),item,0));
        reject(()->model.messages(Map.of("messages",List.of(first,first)),item,0));
        reject(()->model.messages(Map.of("messages",List.of(first),"next_offset",1),item,0));
        List<Map<String,Object>> rows=new ArrayList<>();
        for (int i=0;i<50;i++) rows.add(message(10+i,PARTNER));
        check(model.messages(Map.of("messages",rows,"next_offset",100),item,50).next()==100);
        check(model.messages(Map.of("messages",rows,"next_offset",100050),item,100000).next()==null);
        reject(()->model.messages(Map.of("messages",rows,"next_offset",49),item,0));
        reject(()->model.messages(page(first),item,100050));
        reject(()->model.messages(page(first),item,1));
        rows.add(message(999,PARTNER));
        reject(()->model.messages(Map.of("messages",rows),item,0));
    }
    private static void groupReactions() {
        var like=Map.of("emoji","👍","count",3,"mine",true);
        var goal=Map.of("emoji","⚽","count",1,"mine",false);
        var row=new HashMap<String,Object>();
        row.put("is_deleted",false);
        row.put("reactions",List.of(like,goal));
        check(ClubPrivate.groupReactions(row).equals("👍 3   ⚽ 1"));
        row.put("is_deleted",true);
        check(ClubPrivate.groupReactions(row).isEmpty());
        row.put("is_deleted",false);
        row.put("reactions",List.of(like,like));
        check(ClubPrivate.groupReactions(row).isEmpty());
        row.put("reactions",List.of(Map.of("emoji","unknown","count",2,"mine",true)));
        check(ClubPrivate.groupReactions(row).isEmpty());
        row.put("reactions",List.of(Map.of("emoji","👍","count",-1,"mine",false)));
        check(ClubPrivate.groupReactions(row).isEmpty());
    }

    public static void main(String[] args) {
        groupReactions();
        roles();
        invitations();
        history();
        System.out.println("Private chat role pairs, owner filters, consent, participant checks, acknowledgements and cursors passed");
    }
}
