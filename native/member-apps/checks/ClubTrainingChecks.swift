import Foundation

@main
struct ClubTrainingChecks {
    static func drill(_ title: String,_ duration: Int) -> Payload {
        ["title":title,"kind":"drill","duration_seconds":duration]
    }
    static func page(_ status: String,_ version: Int,_ step: Int,_ elapsed: Int) -> Payload {
        let steps: [Payload] = [drill("Πάσες",120),["title":"Αποθεραπεία","kind":"recovery","duration_seconds":60]]
        return ["status":status,"version":version,"step":step,"elapsed_seconds":elapsed,"steps":steps]
    }
    static func record(_ raw: Payload) -> Record {
        let bytes = try! JSONSerialization.data(withJSONObject:raw)
        return Record(try! JSONSerialization.jsonObject(with:bytes) as! Payload)
    }
    static func read(_ status: String,_ version: Int,_ step: Int,_ elapsed: Int) -> ClubTraining? {
        ClubTraining(record(page(status,version,step,elapsed)),sampled:1)
    }
    static func training() {
        let ready = read("ready",10002,0,0)!
        precondition(ready.total == 180 && ready.next?.duration == 60 && ready.seconds(9) == 0)
        let start = ready.command("start",fresh:ready)!
        precondition(start.count == 2 && start["action"] as? String == "start" && start["version"] as? Int == 10002)
        precondition(ready.command("finish",fresh:ready) == nil)
        precondition(ready.command("start",fresh:read("ready",10003,0,0)!) == nil)
        let run = read("running",10003,0,0)!
        precondition(ready.accepts(run,action:"start") && !ready.accepts(read("running",10003,0,1)!,action:"start"))
        precondition(run.seconds(0.1) == 0 && run.seconds(12.5) == 11 && run.seconds(130) == 120)
        precondition(ClubTraining.time(731) == "12:11")
        let fresh = read("running",10003,0,40)!
        let pause = run.command("pause",fresh:fresh)!
        precondition(pause.count == 2 && pause["action"] as? String == "pause" && pause["version"] as? Int == 10003)
        precondition(fresh.command("pause",fresh:run) == nil && fresh.command("start",fresh:fresh) == nil)
        precondition(fresh.command("pause",fresh:read("running",10003,1,40)!) == nil)
        let paused = read("paused",10004,0,41)!
        precondition(fresh.accepts(paused,action:"pause") && paused.seconds(40) == 41)
        precondition(!fresh.accepts(paused,action:"finish") && !fresh.accepts(read("paused",10005,0,42)!,action:"pause"))
        precondition(paused.accepts(read("running",10005,0,41)!,action:"resume"))
        precondition(!paused.accepts(read("running",10005,0,42)!,action:"resume"))
        let rest = read("break",10004,0,120)!, next = read("running",10005,1,0)!
        precondition(fresh.command("pause",fresh:rest) == nil)
        precondition(fresh.accepts(rest,action:"next") && !fresh.accepts(rest,action:"pause") && !fresh.accepts(rest,action:"finish"))
        precondition(rest.accepts(next,action:"next") && paused.accepts(next,action:"skip") && !paused.accepts(next,action:"next"))
        precondition(!rest.accepts(read("running",10005,1,1)!,action:"next"))
        let last = read("break",10006,1,60)!, end = read("finished",10007,1,60)!
        precondition(last.next == nil && next.accepts(last,action:"next"))
        precondition(last.accepts(end,action:"next") && last.accepts(end,action:"finish") && !end.allows("resume"))
        precondition(end.command("finish",fresh:end) == nil && fresh.accepts(read("finished",10004,0,40)!,action:"finish"))
        var changed = page("running",10003,0,40)
        changed["steps"] = [drill("Άλλη άσκηση",120)]
        precondition(fresh.command("next",fresh:ClubTraining(record(changed))!) == nil)
        changed["version"] = 10004
        changed["status"] = "paused"
        precondition(!fresh.accepts(ClubTraining(record(changed))!,action:"pause"))
        precondition(read("ready",0,0,0) == nil && read("ready",1,1,0) == nil)
        precondition(read("running",1,0,120) == nil && read("paused",1,2,1) == nil)
        precondition(read("finished",1,1,61) == nil && read("unknown",1,0,0) == nil)
        let invalid: [[Payload]] = [[],Array(repeating:drill("Α",60),count:25),
            Array(repeating:drill("Β",7200),count:3),[drill("Γ",61)],[drill("Δ\n",60)],
            [["title":"Ε","kind":"other","duration_seconds":60]]]
        for bad in invalid {
            changed["steps"] = bad
            precondition(ClubTraining(record(changed)) == nil)
        }
    }
    static func watch() {
        typealias Watch = ClubTraining.Watch
        let compact = String(repeating:"A1b2",count:6), grouped = Array(repeating:"A1b2",count:6).joined(separator:" ")
        let normalized = compact.lowercased()
        precondition(Watch.normalize(grouped) == normalized)
        precondition(Watch.normalize(grouped.replacingOccurrences(of:" ",with:"-")) == normalized)
        for bad in [compact+"0",String(compact.dropFirst()),compact+"\n",compact.replacingOccurrences(of:"A",with:"Α"),
                    grouped.replacingOccurrences(of:" ",with:"\t"),String(repeating:"a",count:64),""] {
            precondition(Watch.normalize(bad) == nil)
        }
        precondition(Watch(record(["paired":false])) == nil && Watch(record(["paired":true,"expires_at":NSNull()])) == nil)
        precondition(Watch(record(["paired":0,"expires_at":NSNull()])) == nil)
        let off = Watch(record(["paired":false,"expires_at":NSNull()]))!
        let now = Date(), format = ISO8601DateFormatter()
        format.formatOptions = [.withInternetDateTime,.withFractionalSeconds]
        func stamp(_ offset: TimeInterval) -> String { format.string(from:now.addingTimeInterval(offset)) }
        let on = Watch(record(["paired":true,"expires_at":stamp(3600)]))!
        let changed = Watch(record(["paired":true,"expires_at":stamp(3800)]))!
        precondition(!on.valid(now.addingTimeInterval(3601)))
        let pair = off.command("pair",code:grouped,fresh:off,canPair:true)!
        precondition(pair.count == 2 && pair["action"] as? String == "pair" && pair["code"] as? String == normalized)
        let revoke = on.command("revoke",code:nil,fresh:on,canPair:false)!
        precondition(revoke.count == 1 && revoke["action"] as? String == "revoke")
        precondition(off.accepts(on,action:"pair") && on.accepts(off,action:"revoke") && on.accepts(on,action:"pair"))
        precondition(!on.accepts(on,action:"revoke") && !off.accepts(off,action:"pair") && !off.accepts(off,action:"revoke"))
        precondition(off.command("pair",code:compact,fresh:off,canPair:false) == nil)
        precondition(off.command("revoke",code:nil,fresh:off,canPair:true) == nil)
        precondition(on.command("revoke",code:compact,fresh:on,canPair:true) == nil)
        precondition(on.command("pair",code:compact,fresh:changed,canPair:true) == nil)
        precondition(on.command("revoke",code:nil,fresh:off,canPair:true) == nil)
        precondition(on.command("status",code:nil,fresh:on,canPair:true) == nil)
        for expired in [stamp(-1),stamp(14401),stamp(3600)+"x","bad"] {
            precondition(Watch(record(["paired":true,"expires_at":expired]),now:now) == nil)
        }
        precondition(Watch(record(["paired":false,"expires_at":stamp(3600)])) == nil)
    }
    static func main() {
        training()
        watch()
    }
}
