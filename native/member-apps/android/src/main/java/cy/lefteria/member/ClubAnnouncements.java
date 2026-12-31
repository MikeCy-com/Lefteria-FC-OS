package cy.lefteria.member;

import java.text.Normalizer;
import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.time.format.DateTimeParseException;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.function.Function;

/** An in-memory view of one page of published club notices. */
final class ClubAnnouncements {
    static final int SIZE=20;
    private static final DateTimeFormatter LOCAL=DateTimeFormatter.ofPattern("dd/MM/yyyy · HH:mm",Locale.ROOT)
            .withZone(ZoneId.of("Asia/Nicosia"));
    final List<Notice> visible=new ArrayList<>();
    final int offset, next;

    static boolean validOffset(int offset) {
        return offset>=0 && offset<=100000 && offset%SIZE==0;
    }

    ClubAnnouncements(List<Notice> rows,int offset,Object cursor,String role,ClubAgenda.Workspace scope,String filter) {
        if (!validOffset(offset) || rows.size()>SIZE) throw new SecurityException();
        this.offset=offset;
        if (cursor==null) next=-1;
        else if (cursor instanceof Integer && rows.size()==SIZE && (int)cursor==offset+SIZE &&
                validOffset((int)cursor)) next=(int)cursor;
        else throw new SecurityException();
        visible.addAll(scoped(rows,role,scope,filter));
    }

    static List<Notice> scoped(List<Notice> rows,String role,ClubAgenda.Workspace scope,String filter) {
        boolean staff="management".equals(role);
        if (!(staff || "coach".equals(role) || ClubAgenda.member(role)) ||
                staff && (scope==null || scope==ClubAgenda.Workspace.CHOOSE) ||
                filter!=null && (!staff || !scope.allows(filter))) throw new SecurityException();
        List<Notice> visible=new ArrayList<>();
        Set<String> seen=new HashSet<>();
        for (Notice item : rows) {
            if (!seen.add(item.id) || staff && !scope.allows(item.owner) ||
                    "parent".equals(role) && item.audience.equals("players") ||
                    "player".equals(role) && item.audience.equals("parents")) throw new SecurityException();
            if (filter==null || filter.equals(item.owner)) visible.add(item);
        }
        return visible;
    }

    private static String folded(String text) {
        return Normalizer.normalize(text,Normalizer.Form.NFD).toLowerCase(Locale.ROOT)
                .replaceAll("\\p{M}+","").replace('ς','σ').trim();
    }

    static final class Notice {
        final String id, owner, group, name, title, preview, audience, stamp, dateLabel;
        final boolean expandable, alert;
        private final String search;

        private static String field(Object raw,int limit) {
            if (!(raw instanceof String)) throw new SecurityException();
            String text=(String)raw;
            if (text.trim().isEmpty() || text.codePointCount(0,text.length())>limit) throw new SecurityException();
            return text;
        }

        Notice(Function<String,Object> data) { this(data,false); }
        Notice(Function<String,Object> data,boolean alert) {
            this.alert=alert;
            id=field(data.apply(alert ? "announcement_id" : "id"),36);
            owner=field(data.apply("organization_id"),32);
            group=field(data.apply("group_id"),128);
            name=field(data.apply("group_name"),200);
            title=field(data.apply("title"),140);
            preview=alert ? "" : field(data.apply("body"),240);
            audience=field(data.apply("audience"),7);
            stamp=field(data.apply("published_at"),64);
            if (!id.matches("ann_[0-9a-f]{32}") || !ClubAgenda.known(owner) ||
                    !group.matches("[A-Za-z0-9_-]+") || !audience.matches("players|parents|both") ||
                    !stamp.matches("[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})"))
                throw new SecurityException();
            try { dateLabel=LOCAL.format(OffsetDateTime.parse(stamp)); }
            catch (DateTimeParseException invalid) { throw new SecurityException(); }
            expandable=preview.endsWith("…") && preview.codePointCount(0,preview.length())==240;
            search=folded(ClubAgenda.label(owner)+" "+name+" "+title+" "+preview);
        }

        boolean matches(String query) {
            for (String word : folded(query).split("\\s+")) if (!search.contains(word)) return false;
            return true;
        }

        String path() {
            if (!expandable && !alert) throw new SecurityException();
            return "/api/mobile/app/announcements/"+owner+"/"+group+"?notice="+id;
        }

        String seenPath() {
            if (!alert) throw new SecurityException();
            return "/api/mobile/app/announcements/"+owner+"/"+group+"/"+id+"/seen";
        }

        // Match the database preview by Unicode code point, including non-BMP characters.
        String fullText(int count,boolean nullCursor,Function<String,Object> item) {
            if ((!expandable && !alert) || count!=1 || !nullCursor || !"published".equals(item.apply("status")) ||
                    !id.equals(item.apply("id")) || !owner.equals(item.apply("organization_id")) ||
                    !group.equals(item.apply("group_id")) || !audience.equals(item.apply("audience")) ||
                    !title.equals(item.apply("title")) || !stamp.equals(item.apply("published_at")))
                throw new SecurityException();
            String body=field(item.apply("body"),4000);
            String summary=body.codePointCount(0,body.length())>240 ?
                    body.substring(0,body.offsetByCodePoints(0,239))+"…" : body;
            if (!alert && !preview.equals(summary)) throw new SecurityException();
            return body;
        }
    }
}
