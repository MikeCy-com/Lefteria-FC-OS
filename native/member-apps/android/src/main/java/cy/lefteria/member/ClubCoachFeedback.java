package cy.lefteria.member;

import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.function.Function;
import java.util.regex.Pattern;

/** Only verified coach assignments. A draft, an approval, a delivery and a family report are distinct writes. */
final class ClubCoachFeedback {
    static final String TARGETS=ClubRoster.ASSIGNED;
    private static final String BASE="/api/mobile/coach/", DRAFTS=BASE+"feedback/drafts";
    private static final String PLAYER="[A-Za-z0-9_-]{1,128}";
    private static final Pattern GOALS=Pattern.compile(BASE+"players/"+PLAYER+
            "/development-goals\\?organization_id=(?:"+ClubAgenda.TEAM+"|"+ClubAgenda.ACADEMY+")");
    private static final Pattern FAMILY=Pattern.compile(BASE+"players/"+PLAYER+"/family-reports");
    private static final Pattern UPDATE=Pattern.compile(DRAFTS+"/([0-9a-fA-F-]{36})/(?:approve|send)");

    static boolean allowed(String path,boolean write) {
        if (path==null) return false;
        if (!write) return TARGETS.equals(path) || GOALS.matcher(path).matches();
        if (DRAFTS.equals(path) || FAMILY.matcher(path).matches()) return true;
        var match=UPDATE.matcher(path);
        if (!match.matches()) return false;
        try { uuid(match.group(1)); return true; }
        catch (SecurityException invalid) { return false; }
    }

    private static UUID uuid(Object value) {
        String raw=ClubDay.text(value,36);
        try {
            UUID id=UUID.fromString(raw);
            if (!id.toString().equalsIgnoreCase(raw) || id.equals(new UUID(0,0))) throw new SecurityException();
            return id;
        } catch (IllegalArgumentException invalid) { throw new SecurityException(); }
    }

    record Target(String owner,String id,String name) {
        Target {
            if (!ClubAgenda.known(owner) || id==null || !id.matches(PLAYER) || !valid(name,1,200))
                throw new SecurityException();
        }
        String labelKey() {
            return owner+"/"+ClubAnnouncements.folded(name).replaceAll("[\\p{Z}\\s]+"," ");
        }
        String goalsPath() { return BASE+"players/"+id+"/development-goals?organization_id="+owner; }
        boolean matches(String filter,String query) {
            if (filter!=null && !owner.equals(filter)) return false;
            String value=ClubAnnouncements.folded(name+" "+ClubAgenda.label(owner));
            for (String term:ClubAnnouncements.folded(query).split("\\s+")) if (!value.contains(term)) return false;
            return true;
        }
        void verify(Map<String,Object> page) {
            if (!owner.equals(page.get("organization_id")) || !id.equals(page.get("player_id")))
                throw new SecurityException();
        }
    }

    // The directory has no squad number or portrait to tell same-named teammates apart.
    // Always check the full assignment list, before applying search or pagination.
    static Set<String> ambiguous(List<Target> roster) {
        var seen=new HashSet<String>();
        var multiple=new HashSet<String>();
        for (var player:roster) {
            String key=player.labelKey();
            if (!seen.add(key)) multiple.add(key);
        }
        return multiple;
    }

    static List<Target> targets(Map<String,Object> page) {
        var result=new ArrayList<Target>();
        var keys=new HashSet<String>();
        for (var item:ClubDay.rows(page,"items",150)) {
            var target=new Target(ClubDay.text(item.get("organization_id"),32),
                    ClubDay.text(item.get("id"),128),ClubDay.text(item.get("name"),200));
            if (!keys.add(target.owner+"/"+target.id)) throw new SecurityException();
            result.add(target);
        }
        return Collections.unmodifiableList(result);
    }

    record Goal(String title,String category,int progress,boolean completed,LocalDate due) {}
    static List<Goal> goals(Target selected,Map<String,Object> page) {
        selected.verify(page);
        var rows=ClubDay.rows(page,"goals",50);
        if (ClubDay.count(page.get("total"))!=rows.size()) throw new SecurityException();
        var result=new ArrayList<Goal>();
        var keys=new HashSet<UUID>();
        for (var row:rows) {
            String title=ClubDay.text(row.get("title"),200);
            String category=ClubDay.text(row.get("category"),20);
            String status=ClubDay.text(row.get("status"),16);
            int progress=ClubDay.count(row.get("progress"));
            if (title.length()>200 || !keys.add(uuid(row.get("id"))) || progress>100 || progress%10!=0 ||
                    !Arrays.asList("active","completed").contains(status) ||
                    !Arrays.asList("general","physical","technical","tactical","mental","social").contains(category))
                throw new SecurityException();
            LocalDate due=row.get("target_date")==null ? null : LocalDate.parse(ClubDay.text(row.get("target_date"),10));
            result.add(new Goal(title,category,progress,status.equals("completed"),due));
        }
        return Collections.unmodifiableList(result);
    }

    // These limits are UTF-16 lengths on the API. Only a separate guardian report permits line breaks.
    private static boolean edgeSpace(int point) {
        return Character.isWhitespace(point) || Character.isSpaceChar(point);
    }
    static boolean valid(String text,int min,int max) {
        return text!=null && !text.isEmpty() && text.length()>=min && text.length()<=max &&
                !edgeSpace(text.codePointAt(0)) && !edgeSpace(text.codePointBefore(text.length())) &&
                text.codePoints().noneMatch(Character::isISOControl);
    }
    static boolean validReport(String text) {
        return text!=null && text.length()<=1600 && text.codePoints().anyMatch(c->!edgeSpace(c)) &&
                text.chars().noneMatch(c->Character.isISOControl(c) && c!='\n' && c!='\r' && c!='\t');
    }

    private static Map<String,Object> body(Object... pairs) {
        Map<String,Object> result=new LinkedHashMap<>();
        for (int i=0;i<pairs.length;i+=2) result.put((String)pairs[i],pairs[i+1]);
        return Collections.unmodifiableMap(result);
    }

    /** Consume the command even when revalidation fails. A missing reply cannot unlock another write. */
    static final class Action<T> {
        final String path;
        private final String actor;
        private final Target selected;
        private final Map<String,Object> command;
        private final Function<Map<String,Object>,T> verify;
        private boolean used,waiting;

        private Action(String actor,Target selected,String path,Map<String,Object> command,
                       Function<Map<String,Object>,T> verify) {
            this.actor=ClubDay.text(actor,128);
            this.selected=selected;
            this.path=path;
            this.command=command;
            this.verify=verify;
            if (!allowed(path,true)) throw new SecurityException();
        }
        Map<String,Object> take(String current,String role,List<Target> fresh) {
            if (used) throw new SecurityException();
            used=true;
            if (!actor.equals(current) || !"coach".equals(role) || !fresh.contains(selected) ||
                    ambiguous(fresh).contains(selected.labelKey())) throw new SecurityException();
            waiting=true;
            return command;
        }
        T receipt(String current,String role,Map<String,Object> response) {
            if (!waiting) throw new SecurityException();
            waiting=false;
            if (!actor.equals(current) || !"coach".equals(role)) throw new SecurityException();
            return verify.apply(response);
        }
    }

    static Action<Draft> create(String actor,Target player,String observation,String focus,String language) {
        if (!valid(observation,5,500) || !valid(focus,5,500) || !Arrays.asList("el","en").contains(language))
            throw new SecurityException();
        return new Action<>(actor,player,DRAFTS,body("organization_id",player.owner,"player_id",player.id,
                "observation",observation,"focus_point",focus,"language",language),reply->{
            player.verify(reply);
            if (!"draft".equals(reply.get("status")) || ClubDay.count(reply.get("version"))!=1 ||
                    !language.equals(reply.get("language")) || !Boolean.TRUE.equals(reply.get("requires_coach_approval")))
                throw new SecurityException();
            return new Draft(actor,player,uuid(reply.get("id")));
        });
    }

    static final class Draft {
        private final String actor;
        final Target player;
        private final UUID id;
        private boolean used;
        private Draft(String actor,Target player,UUID id) { this.actor=actor; this.player=player; this.id=id; }

        Action<Approved> approve(String finalText,boolean confirmed) {
            if (used || !confirmed || !valid(finalText,30,1600)) throw new SecurityException();
            used=true;
            return new Action<>(actor,player,DRAFTS+"/"+id+"/approve",body("version",1,"final_text",finalText),reply->{
                player.verify(reply);
                if (!id.equals(uuid(reply.get("id"))) || !"approved".equals(reply.get("status")) ||
                        ClubDay.count(reply.get("version"))!=2 || !Boolean.TRUE.equals(reply.get("authorized_by_coach")) ||
                        !Boolean.FALSE.equals(reply.get("delivered"))) throw new SecurityException();
                return new Approved(this,finalText);
            });
        }
    }

    static final class Approved {
        private final Draft draft;
        final String text;
        private boolean used;
        private Approved(Draft draft,String text) { this.draft=draft; this.text=text; }
        Target player() { return draft.player; }

        Action<Target> send(boolean confirmed) {
            if (used || !confirmed) throw new SecurityException();
            used=true;
            return new Action<>(draft.actor,draft.player,DRAFTS+"/"+draft.id+"/send",body("version",2),reply->{
                // Delivery returns only the approved draft ID and owner, never a new recipient or body.
                if (!draft.id.equals(uuid(reply.get("id"))) || !draft.player.owner.equals(reply.get("organization_id")) ||
                        !"sent".equals(reply.get("status")) || ClubDay.count(reply.get("version"))!=3 ||
                        !Boolean.TRUE.equals(reply.get("inbox_available")) || !Boolean.FALSE.equals(reply.get("read")) ||
                        reply.containsKey("player_id") && !draft.player.id.equals(reply.get("player_id")))
                    throw new SecurityException();
                return draft.player;
            });
        }
    }

    /** A guardian publication has its own text and immutable request ID. Never reuse a private draft. */
    static final class Report {
        private final String actor;
        final Target player;
        final String text;
        private final UUID requestId=UUID.randomUUID();
        private boolean used;
        Report(String actor,Target player,String text) {
            this.actor=ClubDay.text(actor,128);
            this.player=player;
            if (!validReport(text)) throw new SecurityException();
            this.text=text;
        }

        Action<Target> publish(boolean confirmed) {
            if (used || !confirmed) throw new SecurityException();
            used=true;
            return new Action<>(actor,player,BASE+"players/"+player.id+"/family-reports",
                    body("organization_id",player.owner,"request_id",requestId.toString(),"text",text),reply->{
                player.verify(reply);
                uuid(reply.get("id"));
                return player;
            });
        }
    }
}
