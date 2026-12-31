import Foundation

@main
struct ClubAwardsChecks {
    static let owner = "lefteria_fc_academy",key = String(repeating:"a",count:64),date = "2026-09-10"
    static func reject<T>(_ action: () throws -> T) {
        do { _ = try action() } catch { return }
        fatalError("Unexpected award access")
    }
    static func window() {
        let now = ISO8601DateFormatter().date(from:"2026-09-10T16:30:00Z")!
        let game = ClubReports.Game(id:"match",owner:owner,title:"Αγώνας",day:date,path:"")
        let chosen = ClubReports.Window.propose(day:date,time:"19:30",now:now)!
        precondition(chosen.finished == now)
        precondition(ClubReports.Window.propose(day:date,time:"19:31",now:now) == nil)
        precondition(ClubReports.Window.propose(day:date,time:"9:30",now:now) == nil)
        precondition(ClubReports.Window.propose(day:date,time:"19:30",now:now.addingTimeInterval(172800)) == nil)
        for day in ["2026-03-29","2026-10-25"] {
            let noon = ISO8601DateFormatter().date(from:day+"T12:00:00Z")!
            precondition(ClubReports.Window.propose(day:day,time:"03:30",now:noon) == nil)
        }
        precondition(ClubReports.Window.read(Record([:])) == nil)
        var values: Payload = ["finished_at":NSNull(),"closes_at":NSNull(),"match_id":"match"]
        precondition(ClubReports.Window.read(Record(values)) == ClubReports.Window(finished:nil,closes:nil))
        values["finished_at"] = date+"T19:30:00+03:00"
        precondition(ClubReports.Window.read(Record(values)) == nil)
        values["closes_at"] = "2026-09-12T16:30:00Z"
        precondition(chosen.accepts(Record(values),game:game))
        values["match_id"] = "other"
        precondition(!chosen.accepts(Record(values),game:game))
    }
    static func main() throws {
        window()
        let win: Payload = ["match_id":"match","player_id":"p","player_name":"N","organization_id":owner,
                            "match_date":date,"title":"Τελικός","votes":3,"shared_award":true]
        let foreign: Payload = ["player_id":"p","organization_id":"lefteria_fc","title":"Other"]
        let sibling: Payload = ["player_id":"brother","organization_id":owner,"title":"Sibling"]
        let week: Payload = ["player_id":"p","organization_id":owner,"player_name":"N","activity":"training",
                             "period":"week","start_date":date,"end_date":"2026-09-16",
                             "attended":3,"threshold":2,"period_closed":true]
        let badge: Payload = ["player_id":"p","organization_id":owner,"player_name":"N","code":"mvp",
                              "target":1,"progress":2,"earned":true]
        var page: Payload = ["offset":0,"has_more":false,"items":[foreign,win,sibling],"attendance_achievements":[week],
                             "collection":[sibling,badge],"celebrations":[Payload]()]
        func read(_ actor: String,_ role: String,_ offset: Int = 0) throws -> ClubAwards {
            try ClubAwards(actor:actor,role:role,player:"p",owner:owner,offset:offset,page:Record(page))
        }
        let parent = try read("a","parent")
        precondition(parent.history.count == 2 && parent.collection.count == 1 && parent.notices.isEmpty)
        reject { try parent.acknowledge(parent) }
        reject { try read("a","management") }
        reject { try read("a","coach") }
        var notice: Payload = ["key":key,"code":"mvp","player_name":"N","player_id":"p","event_date":date,"context":"Τελικός"]
        page["celebrations"] = [notice]
        reject { try read("a","parent") }
        let player = try read("a","player")
        let request = try player.acknowledge(read("a","player"))
        precondition(request["keys"] as? [String] == [key])
        reject { try player.acknowledge(read("b","player")) }
        precondition(player.accepts(Record(["acknowledged":[key]])) && !player.accepts(Record(["acknowledged":[]])))
        notice["context"] = "Other"; page["celebrations"] = [notice]
        reject { try read("a","player") }
        notice["context"] = "Τελικός"; notice["player_id"] = "brother"; page["celebrations"] = [notice]
        reject { try read("a","player") }
        page["celebrations"] = [Payload]()
        reject { try player.acknowledge(read("a","player")) }
        page["has_more"] = true
        reject { try read("a","player") }
        page["offset"] = 50; page["has_more"] = false
        page["attendance_achievements"] = [Payload](); page["collection"] = [Payload]()
        reject { try read("a","player") }
        let second = try read("a","parent",50)
        precondition(second.history.count == 1 && ClubAwards.path(51) == nil)
        print("iOS awards and matchday window checks passed")
    }
}
