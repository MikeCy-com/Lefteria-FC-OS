package cy.lefteria.member;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Map;

/** Club directories use the member session, never a caller-provided player selector. */
final class ClubRoster {
    static final String TEAMS="/api/mobile/player/teams";
    static final String ASSIGNED="/api/mobile/coach/feedback/targets";

    record Team(String kind,String id,String name) {
        Team {
            if (!(kind.equals("team") || kind.equals("academy_group")) || id.length()>128 ||
                    id.isEmpty() || !id.equals(id.trim()) || id.equals(".") || id.contains("..") ||
                    id.contains("/") || id.contains("\\") || id.chars().anyMatch(Character::isISOControl))
                throw new SecurityException();
        }
        static Team from(Map<String,Object> row) {
            return new Team(ClubDay.text(row.get("kind"),20),ClubDay.text(row.get("id"),128),
                    ClubDay.text(row.get("name"),256));
        }
    }

    private static void requireSelf(Map<String,Object> page,String actor,MemberNavigation.Child self) {
        if (actor.isEmpty() || !actor.equals(page.get("identity_id")) ||
                !self.id().equals(page.get("player_id")) || !self.organization().equals(page.get("organization_id")))
            throw new SecurityException();
    }

    static List<Team> teams(Map<String,Object> page,String actor,MemberNavigation.Child self) {
        requireSelf(page,actor,self);
        var teams=new ArrayList<Team>();
        var seen=new HashSet<String>();
        for (var row:ClubDay.rows(page,"teams",5000)) {
            var team=Team.from(row);
            if (!(self.academy()?"academy_group":"team").equals(team.kind) ||
                    !seen.add(team.id)) throw new SecurityException();
            teams.add(team);
        }
        return Collections.unmodifiableList(teams);
    }

    static List<String> roster(Map<String,Object> page,String actor,MemberNavigation.Child self,Team selected) {
        requireSelf(page,actor,self);
        if (!(page.get("team") instanceof Map<?,?> team) || !selected.id.equals(team.get("id")) ||
                !selected.kind.equals(team.get("kind")) ||
                !(self.academy()?"academy_group":"team").equals(selected.kind)) throw new SecurityException();
        return people(page,false);
    }

    static List<String> assigned(Map<String,Object> page) { return people(page,true); }

    private static List<String> people(Map<String,Object> page,boolean coach) {
        var seen=new HashSet<String>();
        var labels=new ArrayList<String>();
        for (var row:ClubDay.rows(page,coach?"items":"roster",5000)) {
            String id=ClubDay.text(row.get("id"),256), name=ClubDay.text(row.get("name"),256);
            String owner=coach?ClubDay.text(row.get("organization_id"),32):"";
            if ((coach && !ClubAgenda.known(owner)) || !seen.add(owner+"/"+id)) throw new SecurityException();
            String number=String.valueOf(row.get("number"));
            labels.add(coach ? name+" · "+ClubAgenda.label(owner) :
                    number.matches("[0-9]{1,3}") ? name+" · "+number : name);
        }
        return Collections.unmodifiableList(labels);
    }
}
