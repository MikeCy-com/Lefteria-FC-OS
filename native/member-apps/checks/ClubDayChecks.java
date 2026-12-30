package cy.lefteria.member;
import java.time.*;
import java.util.*;

final class ClubDayChecks {
    static void expect(boolean ok) { if (!ok) throw new AssertionError("Unexpected daily club decision"); }
    static void reject(Runnable op) {
        try { op.run(); throw new AssertionError("Expected rejection"); }
        catch (SecurityException | DateTimeException expected) { }
    }
    static Map<String,Object> row(Object... pairs) {
        Map<String,Object> result=new LinkedHashMap<>();
        for(int i=0;i<pairs.length;i+=2) result.put((String)pairs[i],pairs[i+1]);
        return result;
    }
    static Map<String,Object> fee(int n,String child,String status,String payment,String date) {
        return row("id",String.format(Locale.ROOT,"00000000-0000-0000-0000-%012d",n),
                "player_id",child,"fee_month","2027-01-01","amount_cents",6025,"currency","EUR",
                "status",status,"payment_status",payment,"due_date",date);
    }
    static Map<String,Object> alert(int n) {
        return row("announcement_id",String.format(Locale.ROOT,"ann_%032d",n),"organization_id",ClubAgenda.ACADEMY,
            "group_id","u10","group_name","Κ10","title","Προπόνηση","published_at","2026-12-31T22:00:00Z",
            "audience","parents","seen",false);
    }
    static void goals() {
        var goal=row("id","10000000-0000-4000-8000-000000000001","status","active","title","Πάσα",
                "progress",60,"target_date","2027-01-30");
        var page=row("identity_id","actor","player_id","a","organization_id",ClubAgenda.ACADEMY,"goals",List.of(goal));
        var active=ClubDay.goals("actor","a",page).get(0);
        expect(active.progress()==60 && active.target().equals(LocalDate.of(2027,1,30)));
        reject(()->ClubDay.goals("stale","a",page));
        reject(()->ClubDay.goals("actor","b",page));
        page.put("organization_id",ClubAgenda.TEAM);
        reject(()->ClubDay.goals("actor","a",page));
        page.put("organization_id",ClubAgenda.ACADEMY);
        page.put("goals",List.of(goal,goal));
        reject(()->ClubDay.goals("actor","a",page));
        page.put("goals",List.of(goal));
        for (Object invalid:List.of(11,110,"10",100,-10)) {
            goal.put("progress",invalid);
            reject(()->ClubDay.goals("actor","a",page));
        }
        goal.put("progress",100);
        goal.put("status","completed");
        goal.put("target_date",null);
        expect(ClubDay.goals("actor","a",page).get(0).target()==null);
        goal.put("target_date","2027-02-29");
        reject(()->ClubDay.goals("actor","a",page));
        page.put("goals",List.of());
        expect(ClubDay.goals("actor","a",page).isEmpty());
        page.remove("goals");
        reject(()->ClubDay.goals("actor","a",page));
    }
    static void focusedActivity() {
        var before=row("id","s1","organization_id",ClubAgenda.ACADEMY,"kind","training",
            "date","2026-12-30","end_date","2026-12-30","start_time","17:00","is_cancelled",false);
        var fresh=new LinkedHashMap<>(before);
        fresh.put("responses",List.of(row("status","going")));
        expect(ClubDay.sameActivity(before,fresh));
        expect(ClubDay.sameReplyTarget(before,fresh,"p","p","maybe","maybe"));
        expect(!ClubDay.sameReplyTarget(before,fresh,"p","sibling",null,null));
        expect(!ClubDay.sameReplyTarget(before,fresh,"p","p","maybe","going"));
        var untimed=new LinkedHashMap<>(before);
        untimed.put("start_time",null);
        expect(!ClubDay.sameActivity(untimed,untimed));
        expect(ClubDay.sameReplyTarget(untimed,untimed,"p","p",null,null));
        var cancelled=new LinkedHashMap<>(before);
        cancelled.put("status","cancelled");
        expect(!ClubDay.sameReplyTarget(before,cancelled,"p","p",null,null));
        for (String key:before.keySet()) {
            var changed=new LinkedHashMap<>(fresh);
            changed.put(key,key.equals("is_cancelled") ? true : "different");
            expect(!ClubDay.sameActivity(before,changed));
            expect(!ClubDay.sameReplyTarget(before,changed,"p","p",null,null));
            changed.remove(key);
            expect(!ClubDay.sameActivity(before,changed));
            expect(!ClubDay.sameReplyTarget(before,changed,"p","p",null,null));
        }
    }

    public static void main(String[] args) {
        focusedActivity();
        goals();
        LocalDate day=ClubDay.today(Clock.fixed(Instant.parse("2026-12-31T22:00:00Z"),ZoneOffset.UTC));
        expect(day.equals(LocalDate.of(2027,1,1)));
        expect(ClubDay.onDay("2026-12-30","2027-01-01",day));
        expect(!ClubDay.onDay("2027-01-02","2027-01-02",day));
        reject(()->ClubDay.onDay("2027-02-29","2027-03-01",day));
        YearMonth leap=YearMonth.of(2028,2);
        LocalDate firstOfMonth=leap.atDay(1), last=leap.atEndOfMonth();
        var days=ClubDay.days(leap,List.of(
                new ClubDay.Span(firstOfMonth.minusDays(2),firstOfMonth,false),
                new ClubDay.Span(firstOfMonth,firstOfMonth.plusDays(2),true),
                new ClubDay.Span(last,last.plusMonths(2),false),
                new ClubDay.Span(last,firstOfMonth,false)));
        expect(days.size()==29 && days.get(0).total()==2 && days.get(0).cancelled()==1 &&
                days.get(2).cancelled()==1 && days.get(3).total()==0 && days.get(28).total()==1);
        var pin=ClubDay.Filter.day(last,"p","team");
        expect(pin.inScope(leap,"p","team")==pin && pin.inScope(leap,"other","team")==ClubDay.Filter.ALL &&
                pin.inScope(leap,"p","academy")==ClubDay.Filter.ALL && pin.forChild()==ClubDay.Filter.ALL &&
                pin.inScope(leap.plusMonths(1),"p","team")==ClubDay.Filter.ALL);
        expect(pin.date(Clock.systemUTC()).equals(last) && ClubDay.Filter.TODAY.forChild()==ClubDay.Filter.TODAY);
        var query=pin.withSearch(leap,"p","team",ClubDay.Kind.MATCH,"τέρμα");
        expect(query.inScope(leap,"p","team").query().equals("τέρμα") && query.forChild()==ClubDay.Filter.ALL);
        expect(query.inScope(leap.plusMonths(1),"p","team")==ClubDay.Filter.ALL &&
                query.inScope(leap,"p","other")==ClubDay.Filter.ALL &&
                ClubDay.Filter.TODAY.withSearch(leap,"p","team",ClubDay.Kind.MATCH,"x").forChild()==ClubDay.Filter.TODAY);
        var fixture=new ClubDay.ActivityText("match","Τελικός Κ12","Γήπεδο Λευτεριά","18:30",true);
        expect(fixture.matches(ClubDay.Kind.ALL,"λευτερια ΤΕΛΙΚΟΣ 18:30") &&
                fixture.matches(ClubDay.Kind.MATCH,"αγωνας ακυρωθηκε") &&
                !fixture.matches(ClubDay.Kind.TRAINING,"Κ12") && !fixture.matches(ClubDay.Kind.ALL,"μυστικό"));
        expect(ClubDay.finished("match","FT") && !ClubDay.finished("training","ft"));
        Clock at=Clock.fixed(Instant.parse("2026-12-31T22:00:00Z"),ZoneOffset.UTC);
        String first=day.toString();
        expect(ClubDay.upcoming(first,first,"00:01","training","scheduled",false,at)
                .equals(day.atTime(0,1)));
        expect(ClubDay.upcoming(first,first,"00:00:00.25","event","",false,at)
                .equals(day.atTime(0,0,0,250000000)));
        for (String time:List.of("00:00:00.0b","08:00.5","00:00","00:00:00","","TBC","9:45","25:10","17:65","01:00Z"))
            expect(ClubDay.upcoming(first,first,time,"training","",false,at)==null);
        for (String status:List.of("completed","finished","FT","final","cancelled","canceled"))
            expect(ClubDay.upcoming(first,first,"18:00","match",status,false,at)==null);
        expect(ClubDay.upcoming(first,first,"18:00","match","planned",true,at)==null);
        expect(ClubDay.upcoming(first,first,"18:00","training","",null,at)==null);
        expect(ClubDay.upcoming("2027-02-01","2027-02-01","18:00","training","",false,at)==null);
        expect(ClubDay.upcoming(first,"2026-12-31","18:00","training","",false,at)==null);
        expect(ClubDay.upcoming("2027-03-28","2027-03-28","03:15","training","",false,
                Clock.fixed(Instant.parse("2027-03-27T18:00:00Z"),ZoneOffset.UTC))==null);
        expect(ClubDay.upcoming("2027-10-31","2027-10-31","03:15","training","",false,
                Clock.fixed(Instant.parse("2027-10-30T18:00:00Z"),ZoneOffset.UTC))==null);
        Map<String,Object> game=row("organization_id",ClubAgenda.ACADEMY,"match_id","fixture",
            "duration_minutes",40,"approved_score",row("home_score",2,"away_score",1),
            "own_player_ids",Arrays.asList("a","b"),"candidates",Arrays.asList(row("id","a"),row("id","b")),
            "reports",Arrays.asList(row("player_id","a","minutes_played",15,"status","approved","goals",1,"assists",0),
                row("player_id","b","minutes_played",18,"status","pending","goals",2,"assists",1)));
        expect(ClubDay.recap("parent","fixture",ClubAgenda.ACADEMY,"a",game).get(1).contains("15"));
        expect(!ClubDay.recap("player","fixture",ClubAgenda.ACADEMY,"b",game).get(1).contains("15"));
        reject(()->ClubDay.recap("coach","fixture",ClubAgenda.ACADEMY,"a",game));
        reject(()->ClubDay.recap("parent","fixture",ClubAgenda.ACADEMY,"other",game));
        reject(()->ClubDay.recap("parent","fixture",ClubAgenda.TEAM,"a",game));
        reject(()->ClubDay.recap("parent","stale",ClubAgenda.ACADEMY,"a",game));
        Map<String,Object> stats=row("organization_id",ClubAgenda.ACADEMY,"month","2027-01","sessions_with_marks",2,"present",3,"absent",1);
        YearMonth jan=YearMonth.of(2027,1);
        expect(new ClubDay.Report("coach",jan,stats).rate().equals("75% παρουσία"));
        reject(()->new ClubDay.Report("management",jan,stats));
        reject(()->new ClubDay.Report("coach",jan.minusMonths(1),stats));
        stats.put("sessions_with_marks",0);
        reject(()->new ClubDay.Report("coach",jan,stats));
        stats.put("present",0); stats.put("absent",0);
        expect(new ClubDay.Report("coach",jan,stats).rate().equals("Χωρίς καταχωρίσεις"));

        Map<String,Object> family=row("children",Arrays.asList(
            row("id","a","name","Άλεξ","organization_id",ClubAgenda.ACADEMY),
            row("id","b","name","Άλεξ","organization_id",ClubAgenda.ACADEMY)));
        Map<String,String> labels=ClubFinance.family("parent",family);
        expect(labels.get("b").equals("Άλεξ (2)"));
        reject(()->ClubFinance.family("coach",family));
        List<Map<String,Object>> list=new ArrayList<>(Arrays.asList(
            fee(1,"a","issued","ready","2027-01-01"),fee(2,"a","issued","failed","2027-01-02"),
            fee(3,"b","issued","initiating","2026-12-28"),fee(4,"a","issued","paid","2026-12-28"),
            fee(5,"b","paid","paid","2026-12-30")));
        Map<String,Object> raw=row("fees",list);
        ClubFinance wallet=new ClubFinance("parent",labels,raw);
        for (ClubFinance.Bucket group:ClubFinance.Bucket.values()) expect(wallet.items(null,group,day).size()==1);
        expect(wallet.items("b",ClubFinance.Bucket.DUE,day).isEmpty());
        expect(ClubFinance.money(wallet.items("a",ClubFinance.Bucket.DUE,day).get(0).cents).equals("60,25 €"));
        expect(wallet.countFees(null,ClubFinance.Filter.ALL,day)==5);
        expect(wallet.countFees("a",ClubFinance.Filter.DUE,day)==1);
        expect(wallet.countFees("a",ClubFinance.Filter.UPCOMING,day)==1);
        expect(wallet.countFees(null,ClubFinance.Filter.PROCESSING,day)==2);
        expect(wallet.countFees("a",ClubFinance.Filter.RECEIPTS,day)==0);
        expect(wallet.countFees("b",ClubFinance.Filter.RECEIPTS,day)==1);
        expect(wallet.items(null,ClubFinance.Bucket.DUE,day).size()==1);
        ClubFinance.Fee paid=wallet.fees.get(4);
        expect(wallet.verifiedReceipt("b","b",paid.id).receipt().endsWith(paid.id+".pdf"));
        reject(()->wallet.verifiedReceipt("a","b",paid.id));
        reject(()->wallet.fees.get(0).receipt());
        reject(()->new ClubFinance("player",labels,raw));
        list.add(list.get(0)); reject(()->new ClubFinance("parent",labels,raw)); list.remove(5);
        list.add(fee(6,"unknown","paid","paid","2027-01-01")); reject(()->new ClubFinance("parent",labels,raw)); list.remove(5);
        list.get(4).put("amount_cents",true); reject(()->new ClubFinance("parent",labels,raw));
        byte[] pdf=Arrays.copyOf(new byte[]{37,80,68,70,45},500);
        expect(ClubFinance.pdf(pdf) && !ClubFinance.pdf(new byte[500]) && !ClubFinance.pdf(Arrays.copyOf(pdf,2000001)));

        List<Map<String,Object>> alerts=new ArrayList<>();
        for (int i=0;i<30;i++) alerts.add(alert(i));
        Map<String,Object> inbox=row("notifications",alerts,"unread_count",31,"enabled",true,"next_offset",30);
        ClubDay.Inbox page=new ClubDay.Inbox(inbox,0,"parent",null,null);
        expect(page.next==30 && page.unread==31 && page.unseen.size()==30);
        reject(()->new ClubDay.Inbox(inbox,0,"player",null,null));
        reject(()->new ClubDay.Inbox(inbox,0,"management",ClubAgenda.Workspace.TEAM_ONLY,null));
        expect(new ClubDay.Inbox(inbox,0,"management",ClubAgenda.Workspace.BOTH,ClubAgenda.TEAM).unread==0);
        ClubAnnouncements.Notice notice=page.visible.get(0);
        Map<String,Object> detail=new HashMap<>(alerts.get(0));
        detail.put("id",notice.id);detail.put("status","published");detail.put("body","Σήμερα στις 17.00");
        expect(notice.fullText(1,true,detail::get).startsWith("Σήμερα") && notice.seenPath().endsWith(notice.id+"/seen"));
        detail.put("group_id","other");reject(()->notice.fullText(1,true,detail::get));
        alerts.get(0).put("seen",1);reject(()->new ClubDay.Inbox(inbox,0,"parent",null,null));
        alerts.get(0).put("seen",true);inbox.put("enabled",false);
        reject(()->new ClubDay.Inbox(inbox,0,"parent",null,null));
        inbox.put("next_offset",null);inbox.put("unread_count",0);alerts.clear();
        expect(!new ClubDay.Inbox(inbox,0,"parent",null,null).enabled);
        System.out.println("Club OS Cyprus day, coach marks, private alerts, parent balances and receipt checks passed");
    }
}
