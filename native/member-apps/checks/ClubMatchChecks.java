package cy.lefteria.member;

import java.time.Clock;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

final class ClubMatchChecks {
    private static final String OWNER=ClubAgenda.ACADEMY, DATE="2027-01-01";
    private static final Clock TODAY=Clock.fixed(Instant.parse("2026-12-31T22:00:00Z"),ZoneOffset.ofHours(-8));
    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected match attendance decision");
    }
    private static void reject(Runnable test) {
        try { test.run(); } catch (SecurityException expected) { return; }
        throw new AssertionError("Unexpectedly accepted a match workspace or command");
    }
    private static Map<String,Object> page(int version,List<String> present) {
        List<Map<String,Object>> roster=new ArrayList<>(),squad=new ArrayList<>();
        for (int i=1;i<=7;i++) {
            roster.add(Map.of("player_id","p"+i,"name","Αλέξης","number",i));
            if (i<=6) squad.add(Map.of("player_id","p"+i,"assignment",i==6?"reserve":"starter"));
        }
        Map<String,Object> timing=new HashMap<>(Map.of("settings_version",3,"duration_minutes",40,
                "players_on_field",5,"frozen",present!=null));
        timing.put("attendance_ids",present);
        Map<String,Object> data=new HashMap<>(Map.of("match_id","fixture","organization_id",OWNER,
                "host_id","group","mode","grassroots","completed",false,"roster_stale",false,
                "state","selected","version",version,"roster",roster,"squad",squad));
        data.put("timing",timing);
        return data;
    }
    private static ClubMatch sheet(Map<String,Object> page) {
        return new ClubMatch(page,"fixture",OWNER,DATE,"coach");
    }
    public static void main(String[] args) {
        String source=ClubAgenda.responsePath("coach",null,null,OWNER,"match","game #1",false,0);
        expect("/api/mobile/calendar/match/game%20%231/workspace".equals(ClubMatch.path(source)));
        expect(ClubMatch.path(ClubAgenda.responsePath("coach",null,null,OWNER,"match","m",true,0))==null);
        expect(ClubMatch.path(ClubAgenda.responsePath("management",ClubAgenda.Workspace.TEAM_ONLY,null,OWNER,"match","m",false,0))==null);
        expect(ClubMatch.path(source.replace("/match/","/training/"))==null);
        Map<String,Object> current=page(11,null);
        ClubMatch m=sheet(current);
        Set<String> marks=new java.util.HashSet<>(Set.of("p1","p6"));
        ClubMatch.Review review=m.review(marks,"coach-1",8,TODAY);
        expect(m.squad.get(5).matches("αλεξης 6") && !m.squad.get(0).matches("6"));
        expect(review.summary.equals("Παρόντες · 2\n1 · Αλέξης\n6 · Αλέξης\n\nΑπόντες · 4"+
                "\n2 · Αλέξης\n3 · Αλέξης\n4 · Αλέξης\n5 · Αλέξης"));
        expect(review.current(m,marks,"coach-1",8,TODAY));
        expect(!review.current(m,marks,"other",8,TODAY) && !review.current(m,marks,"coach-1",9,TODAY));
        expect(!review.current(sheet(current),marks,"coach-1",8,TODAY));
        expect(!review.current(m,marks,"coach-1",8,Clock.offset(TODAY,java.time.Duration.ofDays(1))));
        marks.remove("p6");
        expect(!review.current(m,marks,"coach-1",8,TODAY) && review.ids.contains("p6"));
        expect(m.review(Set.of(),"coach-1",8,TODAY)==null && m.review(Set.of("p7"),"coach-1",8,TODAY)==null);
        expect(m.canEdit(TODAY) && !m.canEdit(Clock.offset(TODAY,java.time.Duration.ofSeconds(-1))));
        expect(!m.confirmed && m.present.isEmpty() && m.squad.size()==6 && !m.squad.get(5).starter);
        expect(!new ClubMatch(current,"fixture",OWNER,DATE,"management").canEdit(TODAY));
        reject(()->new ClubMatch(current,"fixture",OWNER,DATE,"parent"));
        reject(()->new ClubMatch(current,"other",OWNER,DATE,"coach"));
        reject(()->new ClubMatch(current,"fixture",ClubAgenda.TEAM,DATE,"coach"));
        reject(()->m.command(Set.of(),TODAY));
        reject(()->m.command(Set.of("p7"),TODAY)); // Eligible but outside the selected squad.
        reject(()->m.command(Set.of("p1"),Clock.offset(TODAY,java.time.Duration.ofDays(1))));
        Set<String> ids=Set.of("p1","p6");
        expect(m.command(ids,TODAY).equals(Map.of("action","confirm_attendance","expected_version",11,
                "attendance_ids",List.of("p1","p6"))));
        ClubMatch saved=sheet(page(12,List.of("p6","p1")));
        expect(saved.confirmed && m.accepts(saved,ids) && !saved.canEdit(TODAY));
        reject(()->saved.command(ids,TODAY));
        expect(!m.accepts(saved,Set.of("p1")) && !m.accepts(sheet(page(13,List.of("p6","p1"))),ids));
        Map<String,Object> wrongHost=page(12,List.of("p6","p1"));
        wrongHost.put("host_id","other");
        expect(!m.accepts(sheet(wrongHost),ids));
        reject(()->sheet(page(12,List.of("p1","p1"))));
        reject(()->sheet(page(12,List.of("p7"))));
        reject(()->sheet(page(12,List.of())));
        expect(!sheet(page(1000000,null)).canEdit(TODAY));
        current.put("completed",true);
        expect(!sheet(current).canEdit(TODAY));
        current.put("completed",false);
        current.put("state","draft");
        expect(!sheet(current).canEdit(TODAY));
        current.put("state","selected");
        Map<String,Object> empty=new HashMap<>();
        empty.put("frozen",false);
        for (String key:List.of("settings_version","duration_minutes","players_on_field","attendance_ids")) empty.put(key,null);
        current.put("timing",empty);
        expect(!sheet(current).canEdit(TODAY));
        current.put("roster_stale",true);
        reject(()->sheet(current));
        current.put("squad",List.of());
        expect(sheet(current).stale && !sheet(current).canEdit(TODAY));
        current.put("version",true);
        reject(()->sheet(current));
        System.out.println("Club OS match attendance checks passed");
    }
}
