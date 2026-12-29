import Foundation

@main
struct ClubAgendaChecks {
    static func main() throws {
        let dates = ISO8601DateFormatter()
        func month(_ instant: String) -> String { ClubAgenda.current(dates.date(from: instant)!) }
        precondition(month("2026-12-31T21:59:59Z") == "2026-12")
        precondition(month("2026-12-31T22:00:00Z") == "2027-01")
        precondition(month("2026-06-30T21:00:00Z") == "2026-07")
        precondition(ClubAgenda.month("2026-12",shift: 1) == "2027-01")
        precondition(ClubAgenda.month("2026-04",shift: -1) == "2026-03")
        precondition(ClubAgenda.month("2026-00") == nil && ClubAgenda.month("2026-13") == nil)
        for role in ["player","parent","coach","management"] {
            precondition(ClubAgenda.path(role,month: "2027-01",child: "",offset: 0) ==
                         "/api/mobile/calendar?month=2027-01&offset=0")
        }
        precondition(ClubAgenda.path("parent",month: "2027-01",child: "a&b",offset: 200) ==
                     "/api/mobile/calendar?month=2027-01&offset=200&player_id=a%26b")
        precondition(ClubAgenda.path("fan",month: "2027-01",child: "",offset: 0) == nil)

        let club = "lefteria_fc", academy = "lefteria_fc_academy"
        let payload: Payload = ["scope_mode":"super_admin","organization_id":NSNull(),
            "available_organizations":[["id":club],["id":academy]],"requires_organization_selection":false]
        func scope(_ values: Payload) -> ClubWorkspace? {
            let bytes = try! JSONSerialization.data(withJSONObject:values)
            return ClubWorkspace(Record(try! JSONSerialization.jsonObject(with:bytes) as! Payload))
        }
        let both = scope(payload)!
        precondition(both.combined && both.allows(club) && both.allows(academy) && !both.allows("other"))
        for key in ["organization_id","requires_organization_selection","scope_mode","available_organizations"] {
            var broken = payload
            broken[key] = nil
            precondition(scope(broken) == nil)
        }
        var invalid = payload
        invalid["requires_organization_selection"] = 0
        precondition(scope(invalid) == nil)
        invalid["requires_organization_selection"] = true
        precondition(scope(invalid)?.allows(academy) == false)
        invalid = payload
        invalid["available_organizations"] = [["id":club],["id":club]]
        precondition(scope(invalid) == nil)
        invalid["available_organizations"] = [["id":club],["id":"other"]]
        precondition(scope(invalid) == nil)
        var location = payload
        location["scope_mode"] = "location_manager"
        precondition(scope(location) == nil)
        location["organization_id"] = academy
        location["available_organizations"] = [["id":academy]]
        let site = scope(location)!
        precondition(!site.combined && site.allows(academy) && !site.allows(club))

        let event: Payload = ["id":"session","kind":"training","organization_id":academy,"is_cancelled":false]
        var page: Payload = ["identity_id":"me","role":"management","month":"2027-01","organization_id":NSNull(),
                             "players":[Payload](),"selected_player_id":NSNull(),"items":[event]]
        func valid(_ workspace: ClubWorkspace?, _ role: String = "management", _ child: String = "") -> Bool {
            ClubAgenda.accepts(Record(page),role:role,identity:"me",workspace:workspace,month:"2027-01",child:child)
        }
        precondition(valid(both) && !valid(nil) && !valid(site))
        page["items"] = [event,["organization_id":"other","is_cancelled":false]]
        precondition(!valid(both))
        page["items"] = [event]
        page["organization_id"] = nil
        precondition(!valid(both))
        page["organization_id"] = NSNull()
        page["role"] = "coach"
        precondition(valid(nil,"coach") && !valid(both))
        page["organization_id"] = academy
        page["role"] = "management"
        precondition(valid(site) && !valid(both))
        page["players"] = [["id":"child","organization_id":academy]]
        page["selected_player_id"] = "child"
        precondition(!valid(site))
        page["role"] = "parent"
        precondition(valid(nil,"parent","child") && !valid(nil,"parent","different"))
        page["month"] = "2026-12"
        precondition(!valid(nil,"parent","child"))
        for role in ["coach","management","parent","player","fan"] {
            precondition(ClubAgenda.canReply(Record(event),role:role,selected:"child") == ["parent","player"].contains(role))
            var cancelled = event
            cancelled["is_cancelled"] = true
            precondition(!ClubAgenda.canReply(Record(cancelled),role:role,selected:"child"))
            cancelled["is_cancelled"] = nil
            precondition(!ClubAgenda.canReply(Record(cancelled),role:role,selected:"child"))
        }
        print("Club OS calendar, management workspace and RSVP checks passed")
    }
}
