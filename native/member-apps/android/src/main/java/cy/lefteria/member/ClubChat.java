package cy.lefteria.member;

import java.time.OffsetDateTime;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.UUID;
import java.util.function.Predicate;

/** Member group chat only. A room comes from the current server directory, never a saved URL. */
final class ClubChat {
    static final String GROUPS="/api/mobile/chat/groups";
    static boolean players(String role) {
        return "player".equals(role) || "coach".equals(role) || "management".equals(role);
    }
    static boolean validBody(String body) {
        return body!=null && body.length()<=10000 && !body.trim().isEmpty() && body.trim().equals(body)
                && body.codePoints().noneMatch(Character::isISOControl);
    }
    record Room(String owner, String group, String name) {
        Room {
            if (!(ClubAgenda.TEAM.equals(owner) || ClubAgenda.ACADEMY.equals(owner))
                    || !group.matches("[a-zA-Z0-9_-]{1,128}")) throw new SecurityException();
            ClubDay.text(name,200);
        }
        String path(String role,boolean teamOnly) {
            if (!(players(role) || !teamOnly && "parent".equals(role))) throw new SecurityException();
            return GROUPS+"/"+owner+"/"+group+"/messages?channel="+(teamOnly?"players":"shared");
        }
    }
    static List<Room> rooms(Map<String,Object> page,Predicate<String> allowed) {
        if (!Boolean.TRUE.equals(page.get("ready"))) throw new SecurityException();
        List<Room> result=new ArrayList<>();
        HashSet<String> seen=new HashSet<>();
        for (var item:ClubDay.rows(page,"groups",150)) {
            Room room=new Room(ClubDay.text(item.get("organization_id"),32),
                    ClubDay.text(item.get("id"),128),ClubDay.text(item.get("name"),200));
            if (!(room.owner.equals(ClubAgenda.TEAM)?"team":"academy_group").equals(item.get("kind")) ||
                    !seen.add(room.owner+"/"+room.group)) throw new SecurityException();
            if (allowed.test(room.owner)) result.add(room);
        }
        return Collections.unmodifiableList(result);
    }

    private static final DateTimeFormatter STAMP=DateTimeFormatter.ofPattern("dd/MM · HH:mm",Locale.ROOT)
            .withZone(ClubDay.CYPRUS);
    record Message(UUID id,String author,String time,String body,boolean deleted) {}
    static Message message(Map<String,Object> item,Room room,boolean teamOnly) {
        if (!room.owner.equals(item.get("organization_id")) || !room.group.equals(item.get("group_id"))
                || !(teamOnly?"players":"shared").equals(item.get("channel"))
                || !(item.get("is_deleted") instanceof Boolean deleted)) throw new SecurityException();
        String id=ClubDay.text(item.get("id"),36);
        UUID key=UUID.fromString(id);
        if (!key.toString().equalsIgnoreCase(id)) throw new SecurityException();
        String body=deleted?"":ClubDay.text(item.get("content"),10000);
        if (deleted && !"".equals(item.get("content"))) throw new SecurityException();
        String stamp=STAMP.format(OffsetDateTime.parse(ClubDay.text(item.get("created_at"),64)));
        return new Message(key,ClubDay.text(item.get("sender_name"),200),stamp,body,deleted);
    }
    record Page(List<Message> items,Integer next) {}
    static Page page(Map<String,Object> page,Room room,boolean teamOnly,int offset) {
        if (!(teamOnly?"players":"shared").equals(page.get("channel")) || offset<0 || offset>100000)
            throw new SecurityException();
        List<Message> items=new ArrayList<>();
        HashSet<UUID> seen=new HashSet<>();
        for (var item:ClubDay.rows(page,"messages",50)) {
            Message m=message(item,room,teamOnly);
            if (!seen.add(m.id)) throw new SecurityException();
            items.add(m);
        }
        Integer next=page.get("next_offset")==null?null:ClubDay.count(page.get("next_offset"));
        if (next!=null && (next<=offset || next!=offset+items.size() || next>100050))
            throw new SecurityException();
        return new Page(Collections.unmodifiableList(items),next!=null && next<=100000?next:null);
    }
}
