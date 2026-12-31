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
        announcementChecks(both)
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
        page["players"] = [["id":"child","organization_id":academy],["id":"second","organization_id":club]]
        precondition(valid(nil,"parent","child") && !valid(nil,"parent","second"))
        for owner in [academy,"unknown"] {
            page["players"] = [["id":"child","organization_id":academy],["id":owner == academy ? "child" : "other","organization_id":owner]]
            precondition(!valid(nil,"parent","child"))
        }
        page["players"] = [["id":"child","organization_id":academy]]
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
        try responseChecks()
        print("Club OS calendar, management workspace and RSVP checks passed")
    }
    static func announcementChecks(_ both: ClubWorkspace) {
        let id = "ann_"+String(repeating:"a",count:32)
        let prefix = String(repeating:"🏆",count:239), club = "lefteria_fc", academy = "lefteria_fc_academy"
        let base:Payload = ["id":id,"organization_id":club,"group_id":"u10_a","group_name":"Λίοντες",
            "title":"Αγώνας Κυπέλλου","audience":"both","body":prefix+"…","published_at":"2026-12-31T22:04:59.1234567+00:00"]
        func row(_ changes:Payload) -> Payload { base.merging(changes) { _,new in new } }
        func load(_ rows:[Payload],_ role:String = "coach",_ offset:Int = 0,_ next:Any = NSNull(),
                  _ filter:String? = nil) -> ClubAnnouncements? {
            ClubAnnouncements(Record(["announcements":rows,"next_offset":next]),offset:offset,role:role,scope:both,filter:filter)
        }
        for role in ["coach","management","parent","player"] { precondition(load([base],role)?.visible.count == 1) }
        let first = load([base])!.visible[0]
        precondition(first.dateLabel == "01/01/2027 · 00:04" && first.matches("ΚΥΠΕΛΛΟΥ λιοντεσ"))
        precondition(first.matches(" ομαδα ΑΓΩΝΑΣ ") && !first.matches("αγώνας δοκιμή"))
        precondition(first.path == "/api/mobile/app/announcements/"+club+"/u10_a?notice="+id)
        let summer = row(["published_at":"2026-06-30T21:15:00Z","body":"Προπόνηση αύριο"])
        let second = load([summer])!.visible[0]
        precondition(second.dateLabel == "01/07/2026 · 00:15" && second.matches("αυριο") && !second.expandable)
        precondition(load([base],"fan") == nil && load([base,base]) == nil)
        precondition(load([row(["audience":"players"])],"parent") == nil)
        precondition(load([row(["audience":"parents"])],"player") == nil)
        precondition(load([base],"coach",0,20) == nil)
        let all = (0..<20).map { row(["id":"ann_"+String(format:"%032x",$0)]) }
        let page = load(all,"management",20,40,academy)
        precondition(page?.next == 40 && page?.visible.isEmpty == true)
        for cursor:Any in [20,60,true,"40"] as [Any] { precondition(load(all,"coach",20,cursor) == nil) }
        precondition(load(all,"coach",100000,100020) == nil)
        for key in ["id","group_id","organization_id","audience","published_at"] {
            precondition(load([row([key:"../invalid"])]) == nil)
        }
        func full(_ changes:Payload = [:],_ cursor:Any = NSNull(),_ count:Int = 1) -> String? {
            let detail = row(["body":prefix+" Έγινε αλλαγή ώρας","status":"published"]).merging(changes) { _,new in new }
            return first.fullText(Record(["next_offset":cursor,"announcements":Array(repeating:detail,count:count)]))
        }
        precondition(full()?.hasSuffix("ώρας") == true && full(["body":prefix+"…"]) == prefix+"…")
        for key in ["id","group_id","organization_id","audience","published_at","title","body","status"] {
            precondition(full([key:"wrong"]) == nil)
        }
        precondition(full([:],1) == nil && full([:],NSNull(),2) == nil)
        print("Club OS announcement checks passed")
    }
    static func responseChecks() throws {
        let team = "lefteria_fc", academy = "lefteria_fc_academy"
        let both = ClubWorkspace(Record(["scope_mode":"super_admin","requires_organization_selection":false,
            "organization_id":NSNull(),"available_organizations":[["id":team],["id":academy]]]))!
        let now = ISO8601DateFormatter().date(from:"2026-12-31T22:00:00Z")!
        let base: Payload = ["kind":"match","id":"cup #1?","organization_id":team,"end_date":"2027-01-01",
                             "is_cancelled":false,"responses":[Payload]()]
        func item(_ changes: Payload = [:]) -> Record { Record(base.merging(changes) { _,new in new }) }
        let items = [item(), item(["is_cancelled":true]), item(["end_date":"2026-12-31"]),
            item(["responses":[["player_id":"a","status":"maybe"]]]),
            item(["responses":[["player_id":"b","status":"no_response"]]])]
        for role in ["parent","player","coach","management"] {
            let member = ["parent","player"].contains(role)
            precondition(ClubAgenda.unanswered(items,role:role,selected:"a",now:now).count == (member ? 2 : 0))
            precondition((ClubAgenda.ResponseTarget(item(),role:role,workspace:both,filter:nil,offset:0) != nil) == !member)
        }
        precondition(ClubAgenda.unanswered(items,role:"parent",selected:"b",now:now).count == 2)
        precondition(ClubAgenda.ResponseTarget(item(),role:"management",workspace:nil,filter:nil,offset:0) == nil)
        precondition(ClubAgenda.ResponseTarget(item(),role:"management",workspace:both,filter:academy,offset:0) == nil)
        for invalid in [item(["id":".."]),item(["id":"a/b"]),item(["id":"a\\b"]),item(["kind":"other"]),
                        item(["organization_id":"other"]),item(["is_cancelled":true])] {
            precondition(ClubAgenda.ResponseTarget(invalid,role:"coach",workspace:nil,filter:nil,offset:0) == nil)
        }
        for offset in [-1,1,201,100200] {
            precondition(ClubAgenda.ResponseTarget(item(),role:"coach",workspace:nil,filter:nil,offset:offset) == nil)
        }
        let target = ClubAgenda.ResponseTarget(item(),role:"management",workspace:both,filter:team,offset:200)!
        precondition(target.path == "/api/mobile/calendar/match/cup%20%231%3F/responses?offset=200")
        func row(_ id: String, _ status: Any) -> Payload {
            ["id":id,"name":"A"+id,"number":2,"position":"","status":status]
        }
        let sample: Payload = ["event_id":"cup #1?","event_type":"match","organization_id":team,
            "players":[row("1",NSNull()),row("2","no_response"),row("3","going"),row("4","not_going"),row("5","maybe")],
            "next_offset":NSNull()]
        func page(_ changes: Payload = [:]) throws -> ClubAgenda.Replies? {
            let bytes = try JSONSerialization.data(withJSONObject:sample.merging(changes){ _,new in new })
            let record = Record(try JSONSerialization.jsonObject(with:bytes) as! Payload)
            return ClubAgenda.Replies(record,target:target)
        }
        let result = try page()!
        precondition(ClubAgenda.Answer.allCases.map { $0.rawValue } == ["going","not_going","no_response"])
        precondition(["going","not_going","maybe","no_response","", "going "].filter(ClubAgenda.Answer.writable) == ["going","not_going"])
        precondition(result.names[.pending] == ["A1","A2","A5"] && result.names[.going] == ["A3"] && result.next == nil)
        var noStatus = row("1","going")
        noStatus["status"] = nil
        let all = (1...200).map { row(String($0),"going") }
        let invalidPages: [Payload] = [
            ["event_id":"x"],["organization_id":academy],["event_type":"event"],["players":[noStatus]],
            ["players":[row("p","present")]],["players":[row("p","maybe"),row("p","going")]],
            ["next_offset":400],["players":all,"next_offset":"400"],["players":all,"next_offset":200],
            ["players":all+[row("201","going")]]
        ]
        for changes in invalidPages {
            let invalid = try page(changes)
            precondition(invalid == nil)
        }
        let more = try page(["players":all,"next_offset":400])
        precondition(more?.next == 400 && more?.names[.going]?.count == 200)
    }
}
