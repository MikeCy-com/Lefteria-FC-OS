import Foundation

@main
struct ClubRotationChecks {
    static let day = "2026-12-31", owner = "lefteria_fc_academy"
    static let ids = (1...6).map { "p\($0)" }

    static func sheet(_ role: String = "coach",_ host: String = "group",_ count: Int = 6,duplicate: Int? = nil) -> ClubMatch {
        var roster = [Payload](), picks = [Payload]()
        for i in 1...6 {
            roster.append(["player_id":"p\(i)","name":"Παίκτης \(i)","number":i])
            picks.append(["player_id":"p\(i)","assignment":i == 6 ? "reserve" : "starter"])
        }
        if let duplicate { roster[1] = ["player_id":"p2","name":"ΠΑΙΚΤΗΣ  1","number":duplicate] }
        let timing: Payload = ["settings_version":1,"duration_minutes":1,"players_on_field":5,"frozen":count>0,
                               "attendance_ids":count>0 ? Array(ids.prefix(count)) as Any : NSNull()]
        let page: Payload = ["match_id":"fixture","organization_id":owner,"host_id":host,"mode":"grassroots",
                             "completed":false,"roster_stale":false,"state":"selected","version":3,
                             "timing":timing,"roster":roster,"squad":picks]
        return ClubMatch(Record(page),id:"fixture",owner:owner,date:day,role:role)!
    }

    static func page(_ status: String,_ version: Int,_ seconds: Int,_ step: Int,_ count: Int = 6) -> Payload {
        var players = [Payload](), periods = [Payload](), previous = [String]()
        for i in 1...count { players.append(["id":"p\(i)","name":"Παίκτης \(i)","number":i]) }
        let span = count == 6 ? 10 : 60
        for b in 0..<(60/span) {
            var field = [String]()
            for i in 0..<5 { field.append(ids[(b*5+i)%count]) }
            periods.append(["start_seconds":b*span,"end_seconds":(b+1)*span,"on_field":field,
                            "enter":field.filter { !previous.contains($0) },"leave":previous.filter { !field.contains($0) }])
            previous = field
        }
        return ["status":status,"version":version,"duration_seconds":60,"elapsed_seconds":seconds,
                "confirmed_step":step,"players":players,"periods":periods,"server_time":"2026-12-31T12:15:00.122456+00:00"]
    }

    static func read(_ raw: Payload,_ match: ClubMatch = sheet()) -> ClubRotation? {
        let bytes = try! JSONSerialization.data(withJSONObject:raw)
        return ClubRotation(Record(try! JSONSerialization.jsonObject(with:bytes) as! Payload),sheet:match,sampled:1)
    }
    static func main() {
        let today = ISO8601DateFormatter().date(from:"2026-12-31T12:15:00Z")!
        for number in [0,1,-1] {
            let match = sheet("coach","group",0,duplicate:number)
            precondition(match.ambiguousSquad && !match.canEdit(today))
            precondition(match.review(["p1"],actor:"actor",request:1,now:today) == nil)
            precondition(match.command(["p1"],now:today) == nil && !ClubRotation.eligible(sheet(duplicate:number)))
        }
        precondition(sheet("coach","group",0,duplicate:2).canEdit(today) && ClubRotation.eligible(sheet(duplicate:2)))
        let ready = read(page("ready",3,0,0))!
        precondition(!ClubRotation.eligible(sheet("management")) && !ClubRotation.eligible(sheet("coach","group",0)))
        let start = ready.command("start",fresh:ready,today:day)!
        precondition(start.count == 2 && start["version"] as? Int == 3 && start["action"] as? String == "start")
        precondition(ready.command("start",fresh:ready,today:"2027-01-01") == nil)
        let run = read(page("running",4,0,0))!
        precondition(ready.accepts(run,action:"start") && !ready.accepts(run,action:"pause"))
        precondition(run.seconds(0.5) == 0 && run.seconds(11.1) == 10 && run.seconds(90) == 60)
        precondition(!run.allows("confirm",at:9) && run.allows("confirm",at:10))
        precondition(run.command("confirm",fresh:run) == nil)
        let due = read(page("running",4,10,0))!
        precondition(due.next?.enter == ["p6"] && due.next?.leave == ["p5"])
        let change = run.command("confirm",fresh:due)!
        precondition(change.count == 3 && change["step"] as? Int == 1 && change["version"] as? Int == 4)
        let watch = read(page("running",5,21,1))!
        precondition(due.accepts(watch,action:"confirm") && !due.accepts(watch,action:"pause"))
        precondition(due.command("confirm",fresh:watch) == nil && due.command("pause",fresh:run) == nil)
        let paused = read(page("paused",6,23,1))!, resumed = read(page("running",7,23,1))!
        precondition(watch.accepts(paused,action:"pause") && paused.seconds(99) == 23 && paused.accepts(resumed,action:"resume"))
        precondition(!paused.allows("confirm",at:23) && paused.allows("finish",at:23))
        let expired = read(page("running",7,60,1))!, finished = read(page("finished",8,60,1))!
        precondition(!expired.allows("pause",at:60) && !expired.allows("confirm",at:60))
        precondition(resumed.command("finish",fresh:expired)?.count == 2)
        precondition(expired.accepts(finished,action:"finish") && !finished.allows("finish",at:60))
        precondition(!expired.accepts(read(page("finished",9,60,1))!,action:"finish"))
        let short = read(page("running",4,50,0,5),sheet("coach","group",5))!
        precondition(short.next == nil && !short.allows("confirm",at:50))
        precondition(read(page("ready",4,0,0)) == nil && read(page("running",4,9,1)) == nil)
        let other = read(page("running",4,4,0),sheet("coach","other"))!
        precondition(run.command("pause",fresh:other) == nil)
        var bad = page("running",4,0,0), people = bad["players"] as! [Payload]
        people.swapAt(0,1)
        bad["players"] = people
        precondition(read(bad) == nil)
        var invalid = page("running",4,0,0), periods = invalid["periods"] as! [Payload]
        periods.swapAt(2,3)
        invalid["periods"] = periods
        precondition(read(invalid) == nil)
        periods.swapAt(2,3)
        periods[2]["on_field"] = ["p1","p2","p3","p4","unknown"]
        invalid["periods"] = periods
        precondition(read(invalid) == nil)
        print("iOS rotation clock checks passed")
    }
}
