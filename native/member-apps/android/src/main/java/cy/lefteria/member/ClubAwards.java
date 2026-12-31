package cy.lefteria.member;

import java.time.LocalDate;
import java.util.*;
import static cy.lefteria.member.ClubDay.*;

/** The server pages across the whole family. Only retain the active profile's rows. */
final class ClubAwards {
    static final String BASE="/api/mobile/profile/matchday-awards";
    static String label(String code) {
        return switch (code) {
            case "mvp" -> "Παίκτης του αγώνα";
            case "first_goal" -> "Πρώτο γκολ";
            case "brace" -> "Δύο γκολ σε αγώνα";
            case "hat_trick" -> "Χατ τρικ";
            case "four_goals" -> "Τέσσερα γκολ σε αγώνα";
            case "first_assist" -> "Πρώτη ασίστ";
            case "playmaker" -> "Τρεις ασίστ σε αγώνα";
            case "training_week" -> "Προπονήσεις εβδομάδας";
            case "training_month" -> "Προπονήσεις μήνα";
            case "training_season" -> "Προπονήσεις σεζόν";
            case "match_month" -> "Αγώνες μήνα";
            case "match_season" -> "Αγώνες σεζόν";
            default -> "";
        };
    }
    record Badge(String code,int progress,int target,String detail) {
        boolean earned() { return progress>=target; }
    }
    record Entry(String day,String title,String detail) {}
    record Notice(String key,String code,String day,String context) {}
    final String actor,role,player,owner;
    final int offset;
    final boolean more;
    final List<Badge> collection;
    final List<Entry> history;
    final List<Notice> notices;

    private static void check(boolean valid) { if (!valid) throw new SecurityException(); }
    private static String day(Map<?,?> row,String key) {
        String raw=text(row.get(key),10);
        check(raw.length()==10 && LocalDate.parse(raw).toString().equals(raw));
        return raw;
    }
    private static String stats(Map<?,?> row) {
        if (row.get("statistics")==null) return "";
        Map<?,?> m=(Map<?,?>)row.get("statistics");
        return "\n"+count(m.get("minutes_played"))+"′ · "+count(m.get("goals"))+" γκολ · "+count(m.get("assists"))+" ασίστ";
    }
    private boolean own(Map<?,?> row) {
        return player.equals(text(row.get("player_id"),128)) && owner.equals(text(row.get("organization_id"),128));
    }
    static String path(int offset) {
        check(offset>=0 && offset<=100000 && offset%50==0);
        return BASE+"?offset="+offset;
    }
    ClubAwards(String actor,String role,String player,String owner,int offset,Map<String,Object> page) {
        this.actor=text(actor,128);
        this.player=text(player,128);
        this.owner=owner;
        this.role=role;
        this.offset=offset;
        path(offset);
        check(ClubAgenda.member(role) && ClubAgenda.known(owner) && count(page.get("offset"))==offset &&
                page.get("has_more") instanceof Boolean);
        more=(Boolean)page.get("has_more");
        var wins=rows(page,"items",50);
        check(!more || wins.size()==50);
        var history=new ArrayList<Entry>();
        var badges=new ArrayList<Badge>();
        var alerts=new ArrayList<Notice>();
        var seen=new HashSet<String>();
        var evidence=new HashSet<List<String>>();
        for (var win:wins) {
            if (!own(win)) continue;
            String name=text(win.get("player_name"),200),title=text(win.get("title"),200),date=day(win,"match_date");
            int votes=count(win.get("votes"));
            check(votes>0 && seen.add(text(win.get("match_id"),128)) && win.get("shared_award") instanceof Boolean);
            String summary=Boolean.TRUE.equals(win.get("shared_award"))?"Ισοψηφία · ":"";
            history.add(new Entry(date,title,summary+(votes==1?"1 ψήφος":votes+" ψήφοι")+stats(win)));
            evidence.add(Arrays.asList(name,"mvp",date,title));
        }
        seen.clear();
        for (var row:rows(page,"attendance_achievements",offset==0?1000:0)) {
            if (!own(row)) continue;
            String code=text(row.get("activity"),16)+"_"+text(row.get("period"),16);
            String start=day(row,"start_date"),end=day(row,"end_date");
            int attended=count(row.get("attended")),target=count(row.get("threshold"));
            check(!label(code).isEmpty() && start.compareTo(end)<=0 && attended>=target && target>0 &&
                    row.get("period_closed") instanceof Boolean && seen.add(code+" "+start));
            String range=start+" – "+end;
            history.add(new Entry(start,label(code),range+"\n"+attended+" παρουσίες · στόχος "+target+
                    (Boolean.TRUE.equals(row.get("period_closed"))?"":" · σε εξέλιξη")));
            evidence.add(Arrays.asList(text(row.get("player_name"),200),code,start,range));
        }
        history.sort(Comparator.comparing(Entry::day).reversed());
        seen.clear();
        for (var row:rows(page,"collection",offset==0?1000:0)) {
            if (!own(row)) continue;
            String code=text(row.get("code"),64),name=text(row.get("player_name"),200);
            if (label(code).isEmpty()) continue;
            int progress=count(row.get("progress")),target=count(row.get("target"));
            check(seen.add(code) && target>0 && Boolean.valueOf(progress>=target).equals(row.get("earned")));
            String detail="";
            if (row.get("match_evidence")!=null) {
                Map<?,?> match=(Map<?,?>)row.get("match_evidence");
                text(match.get("match_id"),128);
                String date=day(match,"match_date"),title=text(match.get("title"),200);
                detail=title+" · "+date+stats(match);
                if (progress>=target) evidence.add(Arrays.asList(name,code,date,title));
            }
            badges.add(new Badge(code,progress,target,detail));
        }
        badges.sort(Comparator.comparing(Badge::earned).reversed());
        seen.clear();
        for (var row:rows(page,"celebrations",offset==0 && "player".equals(role)?20:0)) {
            String key=text(row.get("key"),64),code=text(row.get("code"),64),date=day(row,"event_date");
            String name=text(row.get("player_name"),200),context=text(row.get("context"),200);
            check(player.equals(row.get("player_id")) && key.matches("[0-9a-f]{64}") && seen.add(key) &&
                    evidence.contains(Arrays.asList(name,code,date,context)));
            alerts.add(new Notice(key,code,date,context));
        }
        this.history=Collections.unmodifiableList(history);
        collection=Collections.unmodifiableList(badges);
        notices=Collections.unmodifiableList(alerts);
    }
    private List<String> keys() {
        var ids=new ArrayList<String>();
        for (var item:notices) ids.add(item.key);
        return ids;
    }
    List<String> acknowledge(ClubAwards fresh) {
        check("player".equals(role) && role.equals(fresh.role) && actor.equals(fresh.actor) && player.equals(fresh.player) &&
                owner.equals(fresh.owner) && !notices.isEmpty() && notices.equals(fresh.notices));
        return keys();
    }
    boolean accepts(Map<String,Object> reply) {
        return !notices.isEmpty() && keys().equals(reply.get("acknowledged"));
    }
}
