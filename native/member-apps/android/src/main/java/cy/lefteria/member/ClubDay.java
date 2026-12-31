package cy.lefteria.member;

import java.time.Clock;
import java.time.LocalDate;
import java.time.LocalTime;
import java.time.LocalDateTime;
import java.time.ZoneId;
import java.time.YearMonth;
import java.util.*;

/** In-memory projections only. All dates in the club calendar are Cyprus dates. */
final class ClubDay {
    static final ZoneId CYPRUS=ZoneId.of("Asia/Nicosia");
    static LocalDate today(Clock clock) { return LocalDate.now(clock.withZone(CYPRUS)); }
    static String text(Object value,int limit) {
        if (!(value instanceof String s) || s.trim().isEmpty() || s.codePointCount(0,s.length())>limit ||
                s.chars().anyMatch(Character::isISOControl)) throw new SecurityException();
        return s;
    }
    static int count(Object value) {
        if (!(value instanceof Integer n) || n<0) throw new SecurityException();
        return n;
    }
    static List<Map<String,Object>> rows(Map<String,Object> page,String key,int limit) {
        if (!(page.get(key) instanceof List<?> list) || list.size()>limit ||
                list.stream().anyMatch(v -> !(v instanceof Map))) throw new SecurityException();
        @SuppressWarnings("unchecked") List<Map<String,Object>> typed=(List<Map<String,Object>>)(List<?>)list;
        return typed;
    }

    static boolean onDay(String start,String end,LocalDate day) {
        LocalDate first=LocalDate.parse(start),last=LocalDate.parse(end);
        if (last.isBefore(first)) throw new SecurityException();
        return !day.isBefore(first) && !day.isAfter(last);
    }

    enum Kind {
        ALL("","Όλες οι δραστηριότητες",""), TRAINING("training","Προπονήσεις","Προπόνηση"),
        MATCH("match","Αγώνες","Αγώνας"), EVENT("event","Εκδηλώσεις","Εκδήλωση");
        final String key,label,title;
        Kind(String key,String label,String title) { this.key=key; this.label=label; this.title=title; }
        static String title(String key) {
            for (Kind kind:values()) if (kind!=ALL && kind.key.equals(key)) return kind.title;
            return "Δραστηριότητα";
        }
    }

    /** Only displayed card fields are indexed. No IDs, response records or private notes. */
    record ActivityText(String kind,String text) {
        ActivityText(String kind,String title,String location,String start,boolean cancelled) {
            this(kind,ClubAnnouncements.folded(Kind.title(kind)+" "+title+" "+location+" "+start+
                    (cancelled ? " Ακυρώθηκε" : "")));
        }
        boolean matches(Kind selected,String term) {
            if (selected!=Kind.ALL && !selected.key.equals(kind)) return false;
            for (String word:ClubAnnouncements.folded(term).split("\\s+")) if (!text.contains(word)) return false;
            return true;
        }
    }

    /** A pinned date stays fixed at midnight. Today always follows the Cyprus clock. */
    record Filter(boolean pendingOnly,boolean daily,LocalDate pinned,String player,String owner,
                  YearMonth month,Kind kind,String query) {
        static final Filter ALL=new Filter(false,false,null,null,null,null,Kind.ALL,""),
                TODAY=new Filter(false,true,null,null,null,null,Kind.ALL,""),
                PENDING=new Filter(true,false,null,null,null,null,Kind.ALL,"");
        static Filter day(LocalDate date,String player,String owner) {
            return new Filter(false,false,date,player,owner,YearMonth.from(date),Kind.ALL,"");
        }
        Filter withSearch(YearMonth page,String selected,String organization,Kind type,String term) {
            return new Filter(pendingOnly,daily,pinned,selected,organization,page,type,term);
        }
        Filter inScope(YearMonth page,String selected,String organization) {
            if (month==null || (page.equals(month) && Objects.equals(player,selected) &&
                    Objects.equals(owner,organization))) return this;
            return forChild();
        }
        Filter forChild() { return daily ? TODAY : pendingOnly ? PENDING : ALL; }
        LocalDate date(Clock clock) { return daily ? today(clock) : pinned; }
    }

    record Span(LocalDate start,LocalDate end,boolean cancelled) {}
    record DayCount(LocalDate date,int total,int cancelled) {}

    /** Only the authorized, visible page contributes to the strip. Clamp spans to this month. */
    static List<DayCount> days(YearMonth month,List<Span> visible) {
        int length=month.lengthOfMonth();
        int[] totals=new int[length], cancelled=new int[length];
        LocalDate first=month.atDay(1), last=month.atEndOfMonth();
        for (Span span:visible) {
            if (span.end.isBefore(span.start) || span.end.isBefore(first) || span.start.isAfter(last)) continue;
            int from=span.start.isBefore(first) ? 1 : span.start.getDayOfMonth();
            int to=span.end.isAfter(last) ? length : span.end.getDayOfMonth();
            for (int i=from-1;i<to;i++) {
                totals[i]++;
                if (span.cancelled) cancelled[i]++;
            }
        }
        List<DayCount> days=new ArrayList<>(length);
        for (int i=0;i<length;i++) days.add(new DayCount(first.plusDays(i),totals[i],cancelled[i]));
        return days;
    }

    static boolean finished(String kind,String status) {
        return "match".equals(kind) && Arrays.asList("completed","finished","ft","final")
                .contains(status.toLowerCase(Locale.ROOT));
    }

    /** Only the already eligible next row can be focused. Reschedules go back to the full calendar. */
    static boolean sameActivity(Map<String,Object> shown,Map<String,Object> fresh) {
        return sameEvent(shown,fresh) && shown.get("start_time") instanceof String time && !time.trim().isEmpty();
    }

    private static boolean sameEvent(Map<String,Object> shown,Map<String,Object> fresh) {
        if (!Boolean.FALSE.equals(shown.get("is_cancelled")) || !Boolean.FALSE.equals(fresh.get("is_cancelled"))) return false;
        for (String key : Arrays.asList("id","organization_id","kind","date","end_date")) {
            if (!(shown.get(key) instanceof String value) || value.trim().isEmpty() || !value.equals(fresh.get(key))) return false;
        }
        // An all-day event can have no start time. It can still receive a calendar reply.
        Object start=shown.get("start_time");
        return (start==null || start instanceof String) && Objects.equals(start,fresh.get("start_time"));
    }

    static boolean sameReplyTarget(Map<String,Object> shown,Map<String,Object> fresh,String selected,
                                   String actual,String previous,String current) {
        String status=Objects.toString(fresh.get("status"),"");
        return selected!=null && selected.equals(actual) && Objects.equals(previous,current)
                && sameEvent(shown,fresh) && !finished((String)fresh.get("kind"),status)
                && !"cancelled".equalsIgnoreCase(status) && !"canceled".equalsIgnoreCase(status);
    }

    /** Compare confirmed starts within the visible page, never the order of the response. */
    static LocalDateTime upcoming(String date,String end,String time,String kind,String status,
                                  Object cancelled,Clock clock) {
        if (!Boolean.FALSE.equals(cancelled) || time==null || !time.matches("[0-9]{2}:[0-9]{2}(:[0-9]{2}([.][0-9]{1,7})?)?") ||
                !Arrays.asList("match","event","training").contains(kind) ||
                Arrays.asList("completed","finished","ft","final","cancelled","canceled")
                        .contains(status.toLowerCase(Locale.ROOT))) return null;
        try {
            LocalDate day=LocalDate.parse(date);
            LocalDateTime start=day.atTime(LocalTime.parse(time));
            if (!YearMonth.from(day).equals(ClubAgenda.current(clock)) || LocalDate.parse(end).isBefore(day) ||
                    CYPRUS.getRules().getValidOffsets(start).size()!=1 ||
                    !start.atZone(CYPRUS).toInstant().isAfter(clock.instant())) return null;
            return start;
        } catch (java.time.DateTimeException invalid) { return null; }
    }

    /** Project only the selected player's approved values. Other candidates and drafts never reach the view. */
    static List<String> recap(String role,String match,String owner,String player,Map<String,Object> page) {
        if (!ClubAgenda.member(role) || !ClubAgenda.known(owner) || !owner.equals(page.get("organization_id")) ||
                !match.equals(page.get("match_id")) || !(page.get("own_player_ids") instanceof List<?> own) ||
                own.size()>60 || !own.contains(player)) throw new SecurityException();
        int duration=count(page.get("duration_minutes"));
        if (duration<1 || duration>180) throw new SecurityException();
        Set<String> candidates=new HashSet<>();
        for (Map<String,Object> row:rows(page,"candidates",60))
            if (!candidates.add(text(row.get("id"),128))) throw new SecurityException();
        if (own.size()!=new HashSet<>(own).size() || !candidates.containsAll(own)) throw new SecurityException();
        List<String> lines=new ArrayList<>();
        if (page.get("approved_score") instanceof Map<?,?> score) {
            int home=count(score.get("home_score")),away=count(score.get("away_score"));
            if (home>99 || away>99) throw new SecurityException();
            lines.add("Εγκεκριμένο σκορ · "+home+" – "+away);
        } else if (page.get("approved_score")!=null) throw new SecurityException();
        boolean found=false;
        for (Map<String,Object> row:rows(page,"reports",500)) {
            String id=text(row.get("player_id"),128);
            if (!own.contains(id)) throw new SecurityException();
            if (!player.equals(id) || !"approved".equals(row.get("status"))) continue;
            int minutes=count(row.get("minutes_played")),goals=count(row.get("goals")),assists=count(row.get("assists"));
            if (found || minutes>duration || goals>50 || assists>50 || minutes==0 && (goals>0 || assists>0))
                throw new SecurityException();
            found=true;
            lines.add("Λεπτά · "+minutes+"   Γκολ · "+goals+"   Ασίστ · "+assists);
        }
        if (!found) lines.add("Δεν υπάρχουν ακόμη εγκεκριμένα ατομικά στοιχεία.");
        return lines;
    }

    record Goal(String title,int progress,LocalDate target) {}

    /** A family response may only describe the exact academy member visible on the originating page. */
    static List<Goal> goals(String actor,String player,Map<String,Object> page) {
        if (actor==null || actor.isEmpty() || player==null || player.isEmpty() ||
                !actor.equals(page.get("identity_id")) || !player.equals(page.get("player_id")) ||
                !ClubAgenda.ACADEMY.equals(page.get("organization_id")) || page.size()!=4)
            throw new SecurityException();
        List<Goal> result=new ArrayList<>();
        Set<UUID> seen=new HashSet<>();
        for (Map<String,Object> row:rows(page,"goals",100)) {
            String key=text(row.get("id"),36), title=text(row.get("title"),200);
            UUID id;
            try { id=UUID.fromString(key); }
            catch (IllegalArgumentException invalid) { throw new SecurityException(); }
            int progress=count(row.get("progress"));
            Object status=row.get("status");
            if (row.size()!=5 || !row.containsKey("target_date") || !key.equalsIgnoreCase(id.toString()) ||
                    id.equals(new UUID(0,0)) || !seen.add(id) || !title.equals(title.trim()) ||
                    progress>100 || progress%10!=0 || !(progress==100 ? "completed" : "active").equals(status))
                throw new SecurityException();
            Object rawDate=row.get("target_date");
            LocalDate target=rawDate==null ? null : LocalDate.parse(text(rawDate,10));
            if (target!=null && target.getYear()<1) throw new SecurityException();
            result.add(new Goal(title,progress,target));
        }
        return result;
    }

    static final class Report {
        final int sessions,present,absent;
        Report(String role,YearMonth month,Map<String,Object> data) {
            if (!"coach".equals(role) || !month.toString().equals(data.get("month")) ||
                    !ClubAgenda.ACADEMY.equals(data.get("organization_id"))) throw new SecurityException();
            sessions=count(data.get("sessions_with_marks"));
            present=count(data.get("present"));
            absent=count(data.get("absent"));
            long marks=(long)present+absent;
            if (sessions>marks || sessions==0 && marks>0) throw new SecurityException();
        }
        String rate() {
            return sessions==0 ? "Χωρίς καταχωρίσεις" :
                    Math.round(100.0*present/((long)present+absent))+"% παρουσία";
        }
    }

    /** At most one page of alerts. A filtered workspace never shows a combined unread total. */
    static final class Inbox {
        final List<ClubAnnouncements.Notice> visible=new ArrayList<>();
        final Set<String> unseen=new HashSet<>();
        final int unread,offset,next;
        final boolean enabled;
        Inbox(Map<String,Object> page,int offset,String role,ClubAgenda.Workspace scope,String filter) {
            if (offset<0 || offset>100000 || offset%30!=0 || !(page.get("enabled") instanceof Boolean) ||
                    !page.containsKey("next_offset")) throw new SecurityException();
            this.offset=offset;
            enabled=(boolean)page.get("enabled");
            int total=count(page.get("unread_count"));
            List<Map<String,Object>> items=rows(page,"notifications",30);
            Object cursor=page.get("next_offset");
            if (total>999 || !enabled && (total!=0 || !items.isEmpty() || cursor!=null) ||
                    cursor!=null && (items.size()!=30 || count(cursor)!=offset+30)) throw new SecurityException();
            next=cursor!=null && offset+30<=100000 ? offset+30 : -1;
            List<ClubAnnouncements.Notice> alerts=new ArrayList<>();
            for (Map<String,Object> row:items) {
                ClubAnnouncements.Notice notice=new ClubAnnouncements.Notice(row::get,true);
                if (!(row.get("seen") instanceof Boolean seen)) throw new SecurityException();
                if (!seen) unseen.add(notice.id);
                alerts.add(notice);
            }
            visible.addAll(ClubAnnouncements.scoped(alerts,role,scope,filter));
            unseen.retainAll(visible.stream().map(n->n.id).collect(java.util.stream.Collectors.toSet()));
            unread=filter==null ? total : unseen.size();
        }
    }
}
