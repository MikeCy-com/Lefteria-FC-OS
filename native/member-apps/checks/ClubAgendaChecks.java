package cy.lefteria.member;

import java.time.Clock;
import java.time.Instant;
import java.time.YearMonth;
import java.time.ZoneOffset;
import java.util.Arrays;
import java.util.List;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.Map;
import static cy.lefteria.member.ClubAgenda.*;

final class ClubAgendaChecks {
    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected Club OS calendar decision");
    }
    private static void reject(Runnable check) {
        try { check.run(); } catch (SecurityException expected) { return; }
        throw new AssertionError("Unexpected staff response page");
    }
    private static YearMonth at(String instant) {
        return current(Clock.fixed(Instant.parse(instant),ZoneOffset.ofHours(-8)));
    }
    public static void main(String[] args) {
        announcements();
        YearMonth december = at("2026-12-31T21:59:59Z");
        YearMonth january = at("2026-12-31T22:00:00Z");
        expect(december.equals(YearMonth.of(2026,12)) && january.equals(december.plusMonths(1)));
        expect(at("2026-06-30T21:00:00Z").equals(YearMonth.of(2026,7)));
        expect(path(january,0).equals("/api/mobile/calendar?month=2027-01&offset=0"));
        expect(path(december,200).equals("/api/mobile/calendar?month=2026-12&offset=200"));
        expect(monthLabel(january).contains("2027") && dateLabel("2027-01-03").contains("3"));

        List<String> options = Arrays.asList(TEAM,ACADEMY);
        Workspace both = workspace("super_admin",false,null,options);
        Workspace site = workspace("location_manager",false,ACADEMY,List.of(ACADEMY));
        expect(both==Workspace.BOTH && site==Workspace.ACADEMY_ONLY);
        expect(workspace("super_admin",true,null,options)==Workspace.CHOOSE);
        expect(workspace("location_manager",false,null,options)==null);
        expect(workspace("super_admin",null,null,options)==null);
        expect(workspace("super_admin","false",null,options)==null);
        expect(workspace("super_admin",false,"",options)==null);
        expect(workspace("super_admin",false,null,List.of(TEAM,TEAM))==null);
        expect(workspace("super_admin",false,null,List.of(TEAM,"other"))==null);
        expect(workspace("location_manager",false,TEAM,List.of(ACADEMY))==null);
        for (String id : options) {
            expect(accepts("management",both,null,id));
            expect(!accepts("management",both,TEAM,id));
            expect(!accepts("management",null,null,id));
            expect(!accepts("management",Workspace.CHOOSE,null,id));
            expect(accepts("management",site,ACADEMY,id)==ACADEMY.equals(id));
            expect(accepts("coach",null,null,id));
            expect(!accepts("coach",null,TEAM,id));
            for (String role : List.of("player","parent")) {
                expect(accepts(role,null,id,id));
                expect(!accepts(role,null,null,id));
            }
        }
        expect(!accepts("management",both,null,"other"));
        for (String role : List.of("player","parent","coach","management")) {
            expect(!schedule(role).isEmpty());
            expect(canReply(role,"child",false,"match")==List.of("parent","player").contains(role));
            expect(!canReply(role,"child",true,"match") && !canReply(role,"child",null,"match"));
            expect(!canReply(role,"child","false","training") && !canReply(role,null,false,"event"));
        }
        expect(!canReply("fan","child",false,"training"));
        Clock midnight=Clock.fixed(Instant.parse("2026-12-31T22:00:00Z"),ZoneOffset.UTC);
        for (String role : List.of("player","parent","coach","management")) {
            expect(outstanding(role,"p",false,"match","2027-01-01",null,midnight)==member(role));
            expect(!outstanding(role,"p",true,"match","2027-01-02",null,midnight));
            expect(!outstanding(role,"p",false,"training","2026-12-31",null,midnight));
            expect(outstanding(role,"p",false,"training","2027-01-01","maybe",midnight)==member(role));
            expect(CHOICES.equals(List.of("going","not_going")));
            for (String value:CHOICES) {
                expect(maySubmit(role,"p",false,"training","maybe",value)==member(role));
                expect(!maySubmit(role,"p",false,"training",value,value));
                expect(!maySubmit(role,"p",false,"training","invalid",value));
                expect(!maySubmit(role,"p",false,"training",value,"maybe"));
                expect(!maySubmit(role,"p",true,"training",null,value));
            }
            expect((responsePath(role,both,null,TEAM,"match","x",false,0)!=null)==!member(role));
        }
        expect(outstanding("parent","p",false,"event","2027-01-02","no_response",midnight));
        expect(responsePath("management",site,null,TEAM,"match","x",false,0)==null);
        expect(responsePath("management",both,TEAM,ACADEMY,"match","x",false,0)==null);
        expect(responsePath("management",Workspace.CHOOSE,null,TEAM,"match","x",false,0)==null);
        expect(responsePath("coach",null,null,TEAM,"match","x",true,0)==null);
        expect(responsePath("coach",null,null,TEAM,"event","cup #1?",false,200)
            .equals("/api/mobile/calendar/event/cup%20%231%3F/responses?offset=200"));
        for (String id : List.of("","a/b","..","a\\b","a\n"," 1","x".repeat(129)))
            expect(responsePath("coach",null,null,TEAM,"event",id,false,0)==null);
        for (int offset : List.of(-1,1,199,100200))
            expect(responsePath("management",both,TEAM,TEAM,"match","f",false,offset)==null);
        Replies page=new Replies("e","match",TEAM,"e","match",TEAM,5,0,null);
        page.add("a","A",4,"",null);
        page.add("b","B",5,"","going");
        page.add("c","C",6,"","maybe");
        page.add("d","D",7,"","not_going");
        page.add("e","E",8,"","no_response");
        expect(page.next==-1 && page.names.get(Answer.PENDING).equals(List.of("A","C","E")));
        expect(page.names.get(Answer.GOING).equals(List.of("B")));
        reject(()->page.add("a","Duplicate",2,"",null));
        reject(()->page.add("f","F",1,"","present"));
        reject(()->page.add("g","G",false,"","maybe"));
        reject(()->new Replies("e","match",TEAM,"e","event",TEAM,0,0,null));
        reject(()->new Replies("e","match",TEAM,"other","match",TEAM,0,0,null));
        reject(()->new Replies("e","match",TEAM,"e","match",ACADEMY,0,0,null));
        reject(()->new Replies("e","match",TEAM,"e","match",TEAM,201,0,null));
        for (Object cursor : List.of(100,400,"200",true))
            reject(()->new Replies("e","match",TEAM,"e","match",TEAM,200,0,cursor));
        expect(new Replies("e","match",TEAM,"e","match",TEAM,200,200,400).next==400);
        reject(()->new Replies("e","match",TEAM,"e","match",TEAM,2,0,200));
        reject(()->new Replies("e","match",TEAM,"e","match",TEAM,200,100000,100200));
        System.out.println("Club OS calendar, management workspace and RSVP checks passed");
    }
    private static void announcements() {
        String id="ann_"+"a".repeat(32), prefix="🏆".repeat(239);
        Map<String,Object> row=new HashMap<>(Map.of("id",id,"organization_id",TEAM,"group_id","u10_a",
                "group_name","Λίοντες","title","Αγώνας Κυπέλλου","audience","both","body",prefix+"…",
                "published_at","2026-12-31T22:04:59.1234567+00:00"));
        ClubAnnouncements.Notice first=new ClubAnnouncements.Notice(row::get);
        expect(first.dateLabel.equals("01/01/2027 · 00:04") && first.matches("ΚΥΠΕΛΛΟΥ λιοντεσ"));
        expect(first.matches(" ομαδα  ΑΓΩΝΑΣ ") && !first.matches("αγώνας δοκιμή"));
        expect(first.expandable && first.path().equals("/api/mobile/app/announcements/"+TEAM+"/u10_a?notice="+id));
        for (String role:List.of("parent","player","coach","management"))
            expect(new ClubAnnouncements(List.of(first),0,null,role,Workspace.TEAM_ONLY,null).visible.size()==1);
        reject(()->new ClubAnnouncements(List.of(first),0,null,"fan",null,null));
        reject(()->new ClubAnnouncements(List.of(first),0,null,"management",Workspace.ACADEMY_ONLY,ACADEMY));
        reject(()->new ClubAnnouncements(List.of(first,first),0,null,"parent",null,null));
        reject(()->new ClubAnnouncements(List.of(first),0,20,"coach",null,null));
        Map<String,Object> detail=new HashMap<>(row);
        detail.put("status","published");
        expect(first.fullText(1,true,detail::get).equals(prefix+"…"));
        detail.put("body",prefix+" Έγινε αλλαγή ώρας");
        expect(first.fullText(1,true,detail::get).endsWith("ώρας"));
        for (String key:List.of("id","organization_id","group_id","title","published_at","status","audience","body")) {
            reject(()->first.fullText(1,true,k->k.equals(key) ? "wrong":detail.get(k)));
        }
        reject(()->first.fullText(2,true,detail::get));
        reject(()->first.fullText(1,false,detail::get));
        row.put("published_at","2026-06-30T21:15:00Z");
        row.put("body","Προπόνηση αύριο");
        row.put("audience","parents");
        ClubAnnouncements.Notice second=new ClubAnnouncements.Notice(row::get);
        expect(!second.expandable && second.dateLabel.equals("01/07/2026 · 00:15") && second.matches("αυριο"));
        reject(()->new ClubAnnouncements(List.of(second),0,null,"player",null,null));
        row.put("audience","players");
        reject(()->new ClubAnnouncements(List.of(new ClubAnnouncements.Notice(row::get)),0,null,"parent",null,null));
        List<ClubAnnouncements.Notice> rows=new ArrayList<>();
        for(int i=0;i<20;i++) {
            row.put("id","ann_"+String.format(java.util.Locale.ROOT,"%032x",i));
            rows.add(new ClubAnnouncements.Notice(row::get));
        }
        ClubAnnouncements page=new ClubAnnouncements(rows,20,40,"management",Workspace.BOTH,ACADEMY);
        expect(page.next==40 && page.visible.isEmpty());
        for (Object cursor:List.of(20,60,true,"40")) reject(()->new ClubAnnouncements(rows,20,cursor,"coach",null,null));
        reject(()->new ClubAnnouncements(rows,100000,100020,"coach",null,null));
        for (String key:List.of("group_id","organization_id","published_at","audience","id"))
            reject(()->new ClubAnnouncements.Notice(k->k.equals(key) ? "../invalid":row.get(k)));
        System.out.println("Club OS announcement checks passed");
    }
}
