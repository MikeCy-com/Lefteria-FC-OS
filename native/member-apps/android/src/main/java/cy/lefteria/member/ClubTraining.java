package cy.lefteria.member;

import java.time.*;
import java.util.*;

/** A server-owned Academy training sequence. Only the displayed countdown advances on the phone. */
final class ClubTraining {
    record Step(String title,String kind,int duration) {
        String label() { return "recovery".equals(kind)?"Αποθεραπεία":"Άσκηση"; }
    }
    final List<Step> steps;
    final String status;
    final int version,step,elapsed,total;
    final long sampled;

    ClubTraining(Map<String,Object> page,long sampled) {
        if (sampled<0) throw new SecurityException();
        this.sampled=sampled;
        status=ClubDay.text(page.get("status"),8);
        version=ClubDay.count(page.get("version"));
        elapsed=ClubDay.count(page.get("elapsed_seconds"));
        step=ClubDay.count(page.get("step"));
        var saved=new ArrayList<Step>();
        int seconds=0;
        for (var item:ClubDay.rows(page,"steps",24)) {
            String title=ClubDay.text(item.get("title"),180),kind=ClubDay.text(item.get("kind"),8);
            int duration=ClubDay.count(item.get("duration_seconds"));
            if (Character.isSpaceChar(title.codePointAt(0)) || Character.isSpaceChar(title.codePointBefore(title.length()))
                    || title.codePoints().anyMatch(c->c==0x2028 || c==0x2029 || Character.getType(c)==Character.FORMAT)
                    || !("recovery".equals(kind) || "drill".equals(kind))
                    || duration<60 || duration>7200 || duration%60!=0) throw new SecurityException();
            seconds+=duration;
            saved.add(new Step(title,kind,duration));
        }
        total=seconds;
        steps=Collections.unmodifiableList(saved);
        if (version<1 || step>=steps.size() || total>14400 || elapsed>current().duration ||
                !Arrays.asList("ready","running","paused","break","finished").contains(status)
                || "ready".equals(status) && (step!=0 || elapsed!=0)
                || ("running".equals(status) || "paused".equals(status)) && elapsed==current().duration)
            throw new SecurityException();
    }

    Step current() { return steps.get(step); }
    Step next() { return step+1<steps.size()?steps.get(step+1):null; }
    int seconds(long now) {
        return "running".equals(status) ? elapsed+(int)Math.min(current().duration-elapsed,
                Math.max(0,now-sampled)/1000) : elapsed;
    }
    static String time(int remaining) {
        return String.format(Locale.ROOT,"%02d:%02d",remaining/60,remaining%60);
    }
    boolean allows(String action) {
        if (version==Integer.MAX_VALUE || "finished".equals(status) || action==null) return false;
        return switch(action) {
            case "start" -> "ready".equals(status);
            case "pause" -> "running".equals(status);
            case "resume" -> "paused".equals(status);
            case "next","skip","finish" -> !"ready".equals(status);
            default -> false;
        };
    }
    private boolean advanced(int value) {
        return "running".equals(status) ? value>=elapsed : value==elapsed;
    }
    // A read can move the clock to break, and a watch can move it to the next drill.
    // Never reinterpret a command after either transition.
    Map<String,Object> command(ClubTraining fresh,String action) {
        if (fresh==null || !allows(action) || version!=fresh.version || step!=fresh.step ||
                !status.equals(fresh.status) || !steps.equals(fresh.steps) || !advanced(fresh.elapsed))
            throw new SecurityException();
        Map<String,Object> result=new LinkedHashMap<>();
        result.put("action",action);
        result.put("version",version);
        return Collections.unmodifiableMap(result);
    }
    boolean accepts(ClubTraining saved,String action) {
        if (saved==null || !allows(action) || saved.version!=version+1 || !steps.equals(saved.steps)) return false;
        if ("skip".equals(action) || "next".equals(action) && "break".equals(status)) {
            if (next()!=null) return saved.step==step+1 && "running".equals(saved.status) && saved.elapsed==0;
            return saved.step==step && "finished".equals(saved.status) && advanced(saved.elapsed);
        }
        String expected=switch(action) {
            case "start","resume" -> "running";
            case "pause" -> "paused";
            case "next" -> "break";
            case "finish" -> "finished";
            default -> throw new SecurityException();
        };
        return saved.step==step && expected.equals(saved.status) && advanced(saved.elapsed);
    }

    /** The phone reads only a pairing flag and expiry. It never needs a watch credential. */
    static final class Watch {
        final boolean paired;
        final Instant expires;
        Watch(Map<String,Object> page) { this(page,Instant.now()); }
        Watch(Map<String,Object> page,Instant now) {
            if (!(page.get("paired") instanceof Boolean value) || !page.containsKey("expires_at"))
                throw new SecurityException();
            paired=value;
            try {
                if (page.get("expires_at")==null) expires=null;
                else {
                    String stamp=ClubDay.text(page.get("expires_at"),64);
                    if (!stamp.matches("[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}"+
                            "(\\.[0-9]{1,9})?(Z|[+-][0-9]{2}:[0-9]{2})")) throw new SecurityException();
                    expires=OffsetDateTime.parse(stamp).toInstant();
                }
            } catch (DateTimeException invalid) { throw new SecurityException(); }
            if (paired!=(expires!=null) || !valid(now)) throw new SecurityException();
        }
        boolean valid(Instant now) {
            return !paired || expires.isAfter(now) && !expires.isAfter(now.plusSeconds(4*3600));
        }
        static String normalize(String raw) {
            if (raw==null || raw.length()>29 || !raw.matches("[0-9A-Fa-f]{24}|[0-9A-Fa-f]{4}([ -][0-9A-Fa-f]{4}){5}"))
                throw new SecurityException();
            return raw.replace(" ","").replace("-","").toLowerCase(Locale.ROOT);
        }
        Map<String,Object> command(Watch fresh,String action,String code,boolean canPair) {
            if (fresh==null || paired!=fresh.paired || !Objects.equals(expires,fresh.expires) ||
                    !valid(Instant.now())) throw new SecurityException();
            Map<String,Object> result=new LinkedHashMap<>();
            result.put("action",action);
            if ("pair".equals(action) && canPair) result.put("code",normalize(code));
            else if (!"revoke".equals(action) || !paired || code!=null) throw new SecurityException();
            return Collections.unmodifiableMap(result);
        }
        boolean accepts(Watch saved,String action) {
            return saved!=null && saved.valid(Instant.now()) && ("pair".equals(action) ? saved.paired :
                    "revoke".equals(action) && paired && !saved.paired);
        }
    }
}
