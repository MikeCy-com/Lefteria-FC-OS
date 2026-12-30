package cy.lefteria.member;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;

final class SchoolNoticeChecks {
    private static final String CODE="PX-A1B2C3D4E5F6";
    private static final String DATE="2026-12-25T22:30:01.123456Z";

    private static Map<String,Object> row(Object id, Object seen, String kind, String date) {
        return Map.of("id",id,"kind",kind,"seen",seen,"occurred_at",date);
    }
    private static Map<String,Object> row(Object id) { return row(id,false,"active",DATE); }

    private static SchoolNotices parse(List<?> rows, String owner, long through) {
        return new SchoolNotices(Map.of("notices",rows,"school_code",owner),CODE,through);
    }
    private static void reject(List<?> rows, String owner, long through) {
        try { parse(rows,owner,through); throw new AssertionError("Invalid notice accepted"); }
        catch (IllegalArgumentException | java.time.DateTimeException expected) { }
    }
    public static void main(String[] args) {
        if (parse(List.of(),CODE,0).unread!=0) throw new AssertionError();
        SchoolNotices page=parse(List.of(row(12L),row(10,true,"welcome","2026-12-25T20:00:00+00:00")),CODE,10);
        if (page.unread!=1 || !"26/12/2026 00:30".equals(page.items.get(0).date)) throw new AssertionError();
        if (!page.items.get(0).matches("ΣΥΝΔΡΟΜΗ 26/12") || page.items.get(0).matches("πληρωμή") ||
                page.unread!=1 || page.items.get(0).id!=12) throw new AssertionError();
        SchoolNotices.Review review=page.review("actor",CODE,SchoolNotices.Topic.ALL,"");
        if (review==null || review.count!=1 || review.through!=12 ||
            !review.matches(page,"actor",CODE,SchoolNotices.Topic.ALL,"") ||
            review.matches(page,"other",CODE,SchoolNotices.Topic.ALL,"") ||
            review.matches(page,"actor","PX-000000000000",SchoolNotices.Topic.ALL,"") ||
            review.matches(page,"actor",CODE,SchoolNotices.Topic.ALL,"search") ||
            page.review("actor",CODE,SchoolNotices.Topic.MEMBERSHIP,"")!=null ||
            page.review("",CODE,SchoolNotices.Topic.ALL,"")!=null) throw new AssertionError();
        SchoolNotices after=parse(List.of(row(13L),row(12,true,"active","2026-12-25T22:30:01Z")),CODE,review.through);
        if (after.unread!=1 || review.matches(after,"actor",CODE,SchoolNotices.Topic.ALL,"")) throw new AssertionError();
        List<Object> events=new ArrayList<>();
        for (String kind:List.of("welcome","age_review","available","submitted","reviewing","declined","closed",
                "withdrawn","pending","active","expires_soon","inactive"))
            events.add(row(12-events.size(),events.size()==3,kind,DATE));
        SchoolNotices grouped=parse(events,CODE,0);
        if (grouped.filtered(SchoolNotices.Topic.ACCOUNT,false).size()!=3 ||
            grouped.filtered(SchoolNotices.Topic.REQUEST,true).size()!=4 ||
            grouped.filtered(SchoolNotices.Topic.MEMBERSHIP,true).size()!=4 ||
            !grouped.filtered(SchoolNotices.Topic.MEMBERSHIP,true).get(2).matches("ληγει") ||
            grouped.readThrough(SchoolNotices.Topic.MEMBERSHIP,"")!=0 ||
            grouped.readThrough(SchoolNotices.Topic.ALL," ")!=0 || grouped.unread!=11 ||
            grouped.readThrough(SchoolNotices.Topic.ALL,"")!=12) throw new AssertionError();
        reject(List.of(row(10)),CODE,10);
        reject(List.of(row(10)),"PX-111111111111",0);
        reject(List.of(row(10),row(10)),CODE,0);
        reject(List.of(row(2),row(3)),CODE,0);
        for (Object bad:List.of("1",true,0)) reject(List.of(row(bad)),CODE,0);
        reject(List.of(row(1,false,"unexpected",DATE)),CODE,0);
        reject(List.of(row(1,"true","welcome",DATE)),CODE,0);
        reject(List.of(row(1,false,"welcome","invalid")),CODE,0);
        List<Object> oversized=new ArrayList<>();
        for (int i=31;i>0;i--) oversized.add(row(i));
        reject(oversized,CODE,0);
        System.out.println("PlayerX notice checks passed on Java");
    }
}
