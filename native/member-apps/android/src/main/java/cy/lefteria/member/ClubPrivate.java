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

/** Private chat is an actor's own inbox. Its membership never comes from a roster or a display name. */
final class ClubPrivate {
    static final String BASE="/api/mobile/private", INBOX=BASE+"/conversations", INVITE=BASE+"/invitations";
    private static final DateTimeFormatter STAMP=DateTimeFormatter.ofPattern("dd/MM · HH:mm",Locale.ROOT)
            .withZone(ClubDay.CYPRUS);
    private final UUID actor;
    private final String role;

    ClubPrivate(String actor,String role) {
        this.actor=key(actor);
        if (!member(role)) throw new SecurityException();
        this.role=role;
    }
    boolean current(String id,String activeRole) {
        return role.equals(activeRole) && actor.toString().equalsIgnoreCase(id);
    }
    private static UUID key(Object raw) {
        String text=ClubDay.text(raw,36);
        try {
            UUID id=UUID.fromString(text);
            if (!id.toString().equalsIgnoreCase(text) ||
                    id.getLeastSignificantBits()==0 && id.getMostSignificantBits()==0) throw new SecurityException();
            return id;
        } catch (IllegalArgumentException invalid) { throw new SecurityException(); }
    }
    private static boolean staff(String role) { return "coach".equals(role) || "management".equals(role); }
    private static boolean member(String role) { return staff(role) || ClubAgenda.member(role); }
    // A group reaction summary is optional. Unknown metadata cannot hide a valid message.
    static String groupReactions(Map<String,Object> row) {
        if (!Boolean.FALSE.equals(row.get("is_deleted")) || !(row.get("reactions") instanceof List<?> entries)
                || entries.size()>8) return "";
        var seen=new HashSet<String>();
        var labels=new ArrayList<String>();
        for (Object value:entries) {
            if (!(value instanceof Map<?,?> reaction) || !(reaction.get("emoji") instanceof String emoji)
                    || !java.util.Arrays.asList("👍","❤️","😂","⚽","👏","🎉","🙏","🔥").contains(emoji)
                    || !seen.add(emoji) || !(reaction.get("count") instanceof Integer count) || count<=0
                    || !(reaction.get("mine") instanceof Boolean)) return "";
            labels.add(emoji+" "+count);
        }
        return String.join("   ",labels);
    }

    boolean mayInvite() { return staff(role) || "parent".equals(role); }

    record Contact(UUID id,String name,String role) {}
    private Contact contact(Map<String,Object> item,boolean directory) {
        String prefix=directory ? "" : "partner_";
        UUID id=key(item.get(prefix+"id"));
        String other=ClubDay.text(item.get(prefix+"role"),16);
        // Existing family-linked conversations can connect parents. The contacts API cannot initiate them.
        if (actor.equals(id) || !member(other) || "player".equals(other) && !staff(role) ||
                "player".equals(role) && !staff(other) ||
                directory && (!mayInvite() || "parent".equals(role) && "parent".equals(other)))
            throw new SecurityException();
        return new Contact(id,ClubDay.text(item.get(prefix+"name"),200),other);
    }
    String contactsPath(ClubChat.Room room) {
        if (!mayInvite()) throw new SecurityException();
        // Room restricts both parameter values to URL-safe server keys.
        return BASE+"/contacts?organization="+room.owner()+"&group="+room.group();
    }
    List<Contact> contacts(Map<String,Object> page) {
        if (!mayInvite()) throw new SecurityException();
        List<Contact> people=new ArrayList<>();
        HashSet<UUID> seen=new HashSet<>();
        for (var item:ClubDay.rows(page,"contacts",100)) {
            Contact person=contact(item,true);
            if (!seen.add(person.id)) throw new SecurityException();
            people.add(person);
        }
        return Collections.unmodifiableList(people);
    }

    List<Contact> available(Map<String,Object> page,ClubChat.Room room,List<Conversation> open) {
        HashSet<UUID> connected=new HashSet<>();
        for (Conversation item:open) if (item.matches(room)) connected.add(item.peer.id);
        List<Contact> people=new ArrayList<>(contacts(page));
        people.removeIf(person->connected.contains(person.id));
        return Collections.unmodifiableList(people);
    }

    record Conversation(UUID id,String owner,String group,Contact peer,String status,boolean initiator) {
        boolean pending() { return "pending".equals(status); }
        boolean incoming() { return pending() && !initiator; }
        boolean active() { return "accepted".equals(status); }
        boolean matches(ClubChat.Room room) {
            return owner.equals(room.owner()) && group.equals(room.group());
        }
        String respond() {
            if (!incoming()) throw new SecurityException();
            return INBOX+"/"+id+"/respond";
        }
        String messages() {
            if (!active()) throw new SecurityException();
            return INBOX+"/"+id+"/messages";
        }
    }

    private Conversation conversation(Map<String,Object> item) {
        String owner=ClubDay.text(item.get("organization_id"),32);
        String group=ClubDay.text(item.get("group_id"),128);
        String status=ClubDay.text(item.get("status"),16);
        Contact peer=contact(item,false);
        if (!ClubAgenda.known(owner) || !group.matches("[a-zA-Z0-9_-]{1,128}") ||
                !(item.get("is_initiator") instanceof Boolean initiated) ||
                "player".equals(role) && initiated || "player".equals(peer.role) && !initiated)
            throw new SecurityException();
        return new Conversation(key(item.get("id")),owner,group,peer,status,initiated);
    }

    List<Conversation> inbox(Map<String,Object> page,Predicate<String> allowed) {
        List<Conversation> result=new ArrayList<>();
        HashSet<UUID> seen=new HashSet<>();
        HashSet<String> pairs=new HashSet<>();
        for (var item:ClubDay.rows(page,"conversations",100)) {
            Conversation thread=conversation(item);
            if (!seen.add(thread.id) || !thread.active() && !thread.pending() ||
                    !pairs.add(thread.owner+"/"+thread.group+"/"+thread.peer.id)) throw new SecurityException();
            if (allowed.test(thread.owner)) result.add(thread);
        }
        return Collections.unmodifiableList(result);
    }

    void invited(Map<String,Object> echo,ClubChat.Room room,Contact recipient) {
        Conversation ack=conversation(echo);
        if (!mayInvite() || !ack.pending() || !ack.initiator || !ack.matches(room) || !recipient.equals(ack.peer)
                || "parent".equals(role) && "parent".equals(recipient.role)) throw new SecurityException();
    }

    void answered(Map<String,Object> echo,Conversation previous,boolean accept) {
        Conversation ack=conversation(echo);
        if (!previous.incoming() || ack.initiator || !previous.id.equals(ack.id) ||
                !previous.owner.equals(ack.owner) || !previous.group.equals(ack.group) ||
                !previous.peer.equals(ack.peer) || !(accept ? "accepted" : "declined").equals(ack.status))
            throw new SecurityException();
    }

    boolean mine(Object sender) { return actor.equals(key(sender)); }

    record Message(UUID id,boolean mine,String author,String time,String body,boolean deleted,long version) {}
    record Page(List<Message> items,Integer next) {}
    private Message message(Map<String,Object> row,Conversation thread) {
        UUID sender=key(row.get("sender_id"));
        Object value=row.get("version");
        if (!thread.active() || !key(row.get("conversation_id")).equals(thread.id) ||
                !sender.equals(actor) && !sender.equals(thread.peer.id) ||
                !(value instanceof Integer || value instanceof Long) || ((Number)value).longValue()<1 ||
                !(row.get("is_deleted") instanceof Boolean deleted)) throw new SecurityException();
        String body=deleted ? "" : ClubDay.text(row.get("content"),10000);
        if (deleted ? !"".equals(row.get("content")) : !ClubChat.validBody(body)) throw new SecurityException();
        String time=STAMP.format(OffsetDateTime.parse(ClubDay.text(row.get("created_at"),64)));
        return new Message(key(row.get("id")),actor.equals(sender),ClubDay.text(row.get("sender_name"),200),
                time,body,deleted,((Number)value).longValue());
    }
    void sent(Map<String,Object> echo,Conversation thread,String content) {
        Message ack=message(echo,thread);
        if (!ack.mine || ack.deleted || ack.version!=1 || !ack.body.equals(content)) throw new SecurityException();
    }
    Page messages(Map<String,Object> page,Conversation thread,int offset) {
        if (!thread.active() || offset<0 || offset>100000 || offset%50!=0) throw new SecurityException();
        List<Message> items=new ArrayList<>();
        HashSet<UUID> seen=new HashSet<>();
        for (var item:ClubDay.rows(page,"messages",50)) {
            Message row=message(item,thread);
            if (!seen.add(row.id)) throw new SecurityException();
            items.add(row);
        }
        Integer next=page.get("next_offset")==null ? null : ClubDay.count(page.get("next_offset"));
        if (next!=null && (items.size()!=50 || next!=offset+50)) throw new SecurityException();
        return new Page(Collections.unmodifiableList(items),next!=null && next<=100000 ? next : null);
    }
}
