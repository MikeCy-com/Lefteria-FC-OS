import Foundation

@main
struct ClubParticipationChecks {
    typealias Page = ClubParticipation
    static let actor = "parent-1", owner = "lefteria_fc_academy", day = "2026-12-30"
    static let end = ISO8601DateFormatter().string(from:Date().addingTimeInterval(3600))
    static func person(_ id: String,_ name: String,_ number: Int) -> Payload {
        ["id":id,"name":name,"number":number]
    }
    static let people = [person("one","Νίκος",9),person("two","Ανδρέας",7),person("three","Αλέξανδρος",16)]
    static func read(_ changes: Payload = [:],as who: String = actor,role: String = "parent",
                     player: String = "one",date: String = day) -> Page? {
        let defaults: Payload = ["match_id":"fixture","organization_id":owner,"open":true,"closes_at":end,
                                 "own_player_ids":["one","two"],"duration_minutes":40,"candidates":people,
                                 "approved_score":NSNull(),"reports":[Payload](),"winners":[Payload](),"my_vote_player_id":NSNull()]
        let page = defaults.merging(changes) { _,v in v }
        let bytes = try! JSONSerialization.data(withJSONObject:page)
        let parsed = Record(try! JSONSerialization.jsonObject(with:bytes) as! Payload)
        return Page(actor:who,role:role,match:"fixture",owner:owner,player:player,date:date,page:parsed)
    }
    static func report(_ player: String,_ request: String = UUID().uuidString,_ status: String = "pending") -> Payload {
        ["id":UUID().uuidString,"request_id":request,"status":status,"player_id":player,
         "minutes_played":25,"goals":1,"assists":0,"home_score":0,"away_score":0]
    }
    static func deny(_ action: () throws -> Payload) {
        do { _ = try action() } catch { return }
        fatalError("Stale matchday confirmation accepted")
    }
    static func members() {
        let selected = read(["reports":[report("two")]])!
        precondition(selected.canSubmit && selected.selected.number == 9 && selected.reports.isEmpty)
        precondition(read(role:"coach") == nil && read(role:"management") == nil && read(role:"player") == nil)
        let player = read(["own_player_ids":["one"]],as:"player-1",role:"player")!
        precondition(player.canSubmit && player.vote("two") != nil)
        let wrong: [Payload] = [["match_id":"other"],["organization_id":"lefteria_fc"],["duration_minutes":true],
                                ["closes_at":"tomorrow"],["open":1],["own_player_ids":["two"]],
                                ["own_player_ids":["one","one"]],["candidates":[people[0],people[0]]],
                                ["my_vote_player_id":"foreign"],["reports":[report("three")]],
                                ["approved_score":["home_score":0]],["winners":[["player_id":"one","votes":4]]]]
        for raw in wrong { precondition(read(raw) == nil) }
        var pending = report("one")
        precondition(read(["reports":[pending,pending]]) == nil)
        precondition(!read(["reports":[pending]])!.canSubmit)
        pending["status"] = "approved"
        precondition(!read(["reports":[pending]])!.canSubmit)
        pending["status"] = "rejected"
        precondition(read(["reports":[pending]])!.canSubmit)
        pending["home_score"] = NSNull()
        precondition(read(["reports":[pending]]) == nil)
        let both = read(["candidates":[people[0],person("two","ΝΙΚΟΣ",9)]])!
        precondition(!both.canSubmit && both.vote("two") == nil)
        let distinct = read(["candidates":[people[0],person("two","ΝΙΚΟΣ",10)]])!
        precondition(distinct.canSubmit && distinct.vote("two") != nil)
        for seconds in [-1.0,175000] {
            let time = ISO8601DateFormatter().string(from:Date().addingTimeInterval(seconds))
            precondition(read(["closes_at":time])!.vote("one") == nil)
        }
    }

    static func submissions() throws {
        let data = read()!
        precondition(data.submit(41,0,0,nil,nil) == nil && data.submit(0,1,0,nil,nil) == nil)
        precondition(data.submit(10,51,0,nil,nil) == nil && data.submit(10,1,-1,nil,nil) == nil)
        precondition(data.submit(10,1,0,0,nil) == nil && data.submit(10,1,0,1,100) == nil)
        let final = read(["approved_score":["home_score":1,"away_score":0]])!
        precondition(final.submit(10,1,0,0,0) == nil && final.submit(10,1,0,nil,nil) != nil)
        for include in [true,false] {
            let edit = data.submit(25,1,0,include ? 0 : nil,include ? 0 : nil)!
            precondition(edit.begin(actor:actor,shown:data))
            let body = try edit.claim(actor:actor,fresh:read()!)
            precondition(body.count == (include ? 8 : 6) && body["action"] as? String == "submit")
            precondition(body["player_id"] as? String == "one" && (body["home_score"] != nil) == include)
            var row = report("one",body["request_id"] as! String)
            if !include { row["home_score"] = NSNull(); row["away_score"] = NSNull() }
            let saved = read(["reports":[row]])!
            precondition(edit.accept(actor:actor,saved:saved) && !edit.accept(actor:actor,saved:saved))
            deny { try edit.claim(actor:actor,fresh:data) }
        }
        let changes: Payload = ["minutes_played":24,"goals":2,"assists":1,"home_score":1,"away_score":1,
                                "status":"approved","player_id":"two","request_id":UUID().uuidString]
        for (key,value) in changes {
            let edit = data.submit(25,1,0,0,0)!
            precondition(edit.begin(actor:actor,shown:data))
            let body = try edit.claim(actor:actor,fresh:data)
            var row = report("one",body["request_id"] as! String)
            row[key] = value
            precondition(!edit.accept(actor:actor,saved:read(["reports":[row]])!))
        }
    }

    static func ballots() throws {
        let current = read(["my_vote_player_id":"one"])!
        precondition(current.vote("one") == nil && current.vote("foreign") == nil)
        let change = current.vote("two")!
        precondition(change.begin(actor:actor,shown:current))
        let body = try change.claim(actor:actor,fresh:current)
        precondition(body as? [String:String] == ["action":"vote","player_id":"two"])
        let voted = read(["my_vote_player_id":"two"])!
        precondition(change.accept(actor:actor,saved:voted))
        let wrong = current.vote("two")!
        precondition(wrong.begin(actor:actor,shown:current))
        _ = try wrong.claim(actor:actor,fresh:current)
        precondition(!wrong.accept(actor:actor,saved:current) && !wrong.accept(actor:actor,saved:voted))
        let winners: [Payload] = [["player_id":"one","votes":3],["player_id":"three","votes":3]]
        precondition(read(["winners":winners]) == nil)
        let closed = read(["winners":winners,"open":false])!
        precondition(closed.winners.count == 2 && !closed.canSubmit && closed.vote("two") == nil)
        precondition(read(["open":false,"winners":[winners[0],["player_id":"two","votes":1]]]) == nil)
        precondition(read(["open":false,"winners":[winners[0],winners[0]]]) == nil)
    }

    static func stale() throws {
        let data = read()!
        precondition(!data.vote("two")!.begin(actor:"other",shown:data))
        precondition(!data.vote("two")!.begin(actor:actor,shown:read()!))
        let skip = data.vote("two")!
        deny { try skip.claim(actor:actor,fresh:data) }
        precondition(!skip.begin(actor:actor,shown:data))
        let changed = [read(["open":false]),read(["my_vote_player_id":"one"]),read(["duration_minutes":45]),
                       read(["own_player_ids":["one"]]),read(["candidates":[people[0],person("two","Άλλος",7)]]),
                       read(as:"other"),read(player:"two"),read(date:"2026-12-31")]
        for fresh in changed {
            let edit = data.vote("two")!
            precondition(edit.begin(actor:actor,shown:data))
            deny { try edit.claim(actor:actor,fresh:fresh!) }
            deny { try edit.claim(actor:actor,fresh:data) }
        }
        let once = data.vote("two")!
        precondition(once.begin(actor:actor,shown:data))
        _ = try once.claim(actor:actor,fresh:data)
        deny { try once.claim(actor:actor,fresh:data) }
    }
    static func main() throws {
        members()
        try submissions()
        try ballots()
        try stale()
        print("Club OS Swift member matchday reports and account ballots passed")
    }
}
