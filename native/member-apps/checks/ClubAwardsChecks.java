package cy.lefteria.member;

import java.time.*;
import java.util.*;

final class ClubAwardsChecks {
    static final String owner="lefteria_fc_academy",key="a".repeat(64),date="2026-09-10";
    static void check(boolean ok) { if (!ok) throw new AssertionError(); }
    static void reject(Runnable test) {
        try { test.run(); } catch (RuntimeException expected) { return; }
        throw new AssertionError("Unexpected award access");
    }
    static ClubAwards read(String actor,String role,Map<String,Object> page) {
        return new ClubAwards(actor,role,"p",owner,0,page);
    }
    static void window() {
        var day=LocalDate.parse(date);
        var now=Instant.parse("2026-09-10T16:30:00Z");
        var game=new ClubReports.Game("match",owner,"Αγώνας",day);
        var chosen=ClubReports.Window.propose(day,"19:30",now);
        check(chosen!=null && chosen.finished().equals(now));
        check(ClubReports.Window.propose(day,"19:31",now)==null);
        check(ClubReports.Window.propose(day,"9:30",now)==null);
        check(ClubReports.Window.propose(day,"19:30",now.plusSeconds(172800))==null);
        for (String date:List.of("2026-03-29","2026-10-25")) {
            var today=LocalDate.parse(date);
            check(ClubReports.Window.propose(today,"03:30",Instant.parse(date+"T12:00:00Z"))==null);
        }
        var values=new HashMap<String,Object>();
        check(ClubReports.Window.read(values)==null);
        values.put("finished_at",null);values.put("closes_at",null);
        check(ClubReports.Window.read(values).finished()==null);
        values.put("match_id","match");values.put("finished_at",date+"T19:30:00+03:00");
        check(ClubReports.Window.read(values)==null);
        values.put("closes_at","2026-09-12T16:30:00Z");
        check(chosen.accepts(game,values));
        values.put("match_id","other");check(!chosen.accepts(game,values));
    }
    public static void main(String[] args) {
        window();
        var page=new HashMap<String,Object>();
        page.put("offset",0);page.put("has_more",false);
        var win=Map.of("match_id","match","player_id","p","player_name","N","organization_id",owner,
                "match_date",date,"title","Τελικός","votes",3,"shared_award",true);
        var foreign=Map.of("player_id","p","organization_id","lefteria_fc","title","Other");
        var sibling=Map.of("player_id","brother","organization_id",owner,"title","Sibling");
        page.put("items",List.of(foreign,win,sibling));
        page.put("attendance_achievements",List.of(Map.of("player_id","p","organization_id",owner,
                "player_name","N","activity","training","period","week","start_date",date,"end_date","2026-09-16",
                "attended",3,"threshold",2,"period_closed",true)));
        page.put("collection",List.of(sibling,Map.of("player_id","p","player_name","N","organization_id",owner,
                "code","mvp","target",1,"progress",2,"earned",true)));
        page.put("celebrations",List.of());
        var parent=read("a","parent",page);
        check(parent.history.size()==2 && parent.collection.size()==1 && parent.notices.isEmpty());
        reject(()->parent.acknowledge(parent));
        reject(()->read("a","management",page));
        reject(()->read("a","coach",page));
        Map<String,Object> notice=new HashMap<>(Map.of("key",key,"code","mvp","player_name","N","player_id","p",
                "event_date",date,"context","Τελικός"));
        page.put("celebrations",List.of(notice));
        reject(()->read("a","parent",page));
        var player=read("a","player",page);
        check(player.acknowledge(read("a","player",page)).equals(List.of(key)));
        reject(()->player.acknowledge(read("b","player",page)));
        check(player.accepts(Map.of("acknowledged",List.of(key))) && !player.accepts(Map.of("acknowledged",List.of())));
        notice.put("context","Other");reject(()->read("a","player",page));
        notice.put("context","Τελικός");notice.put("player_id","brother");reject(()->read("a","player",page));
        page.put("celebrations",List.of());reject(()->player.acknowledge(read("a","player",page)));
        page.put("has_more",true);reject(()->read("a","player",page));
        page.put("offset",50);page.put("has_more",false);
        page.put("attendance_achievements",List.of());page.put("collection",List.of());
        reject(()->read("a","player",page));
        check(new ClubAwards("a","parent","p",owner,50,page).history.size()==1);
        reject(()->ClubAwards.path(51));
        System.out.println("Android awards and matchday window checks passed");
    }
}
