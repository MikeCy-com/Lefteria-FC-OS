package cy.lefteria.member;

import java.time.Clock;
import java.time.Instant;
import java.time.YearMonth;
import java.time.ZoneOffset;
import java.util.Arrays;
import java.util.List;
import static cy.lefteria.member.ClubAgenda.*;

final class ClubAgendaChecks {
    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError("Unexpected Club OS calendar decision");
    }
    private static YearMonth at(String instant) {
        return current(Clock.fixed(Instant.parse(instant),ZoneOffset.ofHours(-8)));
    }
    public static void main(String[] args) {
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
        System.out.println("Club OS calendar, management workspace and RSVP checks passed");
    }
}
