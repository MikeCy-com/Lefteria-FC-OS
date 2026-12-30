package cy.lefteria.member;

import java.util.List;
import java.util.Map;

final class ClubDirectoryChecks {
    private static void require(boolean value) {
        if (!value) throw new AssertionError();
    }
    private static void rejected(Runnable read) {
        try { read.run(); } catch (SecurityException expected) { return; }
        throw new AssertionError("Invalid group chat data accepted");
    }
    public static void main(String[] args) {
        String academy=ClubAgenda.ACADEMY, team=ClubAgenda.TEAM;
        var youth=Map.of("organization_id",academy,"id","u12","name","Κ12","kind","academy_group");
        var first=Map.of("organization_id",team,"id","senior","name","Πρώτη ομάδα","kind","team");
        Map<String,Object> page=Map.of("ready",true,"groups",List.of(youth,first));
        var all=ClubChat.rooms(page,owner->true);
        require(all.size()==2 && ClubChat.rooms(page,academy::equals).size()==1);
        require(ClubChat.rooms(page,owner->false).isEmpty());
        rejected(()->ClubChat.rooms(Map.of("ready",false,"groups",List.of(youth)),owner->true));
        rejected(()->ClubChat.rooms(Map.of("ready",true,"groups",List.of(youth,youth)),owner->true));
        rejected(()->new ClubChat.Room(academy,"../senior","Κ12"));
        var room=all.get(0);
        require(room.path("parent",false).equals("/api/mobile/chat/groups/"+academy+"/u12/messages?channel=shared"));
        for (String role:List.of("player","coach","management")) require(room.path(role,true).endsWith("channel=players"));
        rejected(()->room.path("parent",true));
        rejected(()->room.path("fan",false));
        Map<String,Object> msg=Map.of("organization_id",academy,"group_id","u12","channel","shared",
                "id","01ae4000-0611-4100-a000-000000000001","is_deleted",false,
                "sender_name","Νίκος","content","Στις έξι","created_at","2027-01-04T16:00:00.000Z");
        Map<String,Object> messages=Map.of("channel","shared","messages",List.of(msg),"next_offset",1);
        var batch=ClubChat.page(messages,room,false,0);
        require(batch.next()==1 && batch.items().get(0).time().equals("04/01 · 18:00"));
        rejected(()->ClubChat.page(messages,all.get(1),false,0));
        rejected(()->ClubChat.page(messages,room,true,0));
        rejected(()->ClubChat.page(messages,room,false,1));
        var deleted=new java.util.HashMap<>(msg);
        deleted.put("is_deleted",true);
        rejected(()->ClubChat.message(deleted,room,false));
        deleted.put("content","");
        require(ClubChat.message(deleted,room,false).deleted());
        require(ClubChat.validBody("Καλημέρα!") && !ClubChat.validBody(" ") && !ClubChat.validBody("a\nb"));
        require(!ClubChat.validBody("a".repeat(10001)));
        System.out.println("Club OS group access, channels and pages passed");
    }
}
