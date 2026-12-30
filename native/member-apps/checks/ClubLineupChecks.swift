import Foundation

@main
struct ClubLineupChecks {
    static let actor = "coach-1", office = "office-1"
    static let academy = "lefteria_fc_academy", team = "lefteria_fc"
    static let note = "Προσαρμογή μετά την απουσία."
    static let present = ["p4","p3","p2","p1","p5"]

    static func fixture(_ state: String = "selected",version: Int = 4,completed: Bool = false,
                        first: Bool = false,confirmed: Bool = false) -> Payload {
        let n = first ? 11 : 6, null = NSNull()
        var roster = [Payload](), slots = [Payload](), stats = [Payload]()
        for i in 1...n {
            var player: Payload = ["player_id":"p\(i)","name":"Μάριος","number":i,"starts":0,"reserves":0,
                                   "position":null,"rotation_rank":null,"last_assignment":null]
            var slot: Payload = ["player_id":"p\(i)","assignment":!first && i == n ? "reserve" : "starter","position":null]
            if first {
                player["position"] = "Μέσος"
                slot["position"] = "Μέσος"
            } else {
                player["rotation_rank"] = n-i+1
                if i == 1 { player["last_assignment"] = "starter"; player["starts"] = 1 }
                if i == n { player["last_assignment"] = "reserve"; player["reserves"] = 1 }
            }
            roster.append(player)
            slots.append(slot)
            if ["submitted","approved","rejected"].contains(state) {
                stats.append(["player_id":"p\(i)","minutes_played":i == 1 ? 25 : 0,"goals":i == 1 ? 1 : 0,"assists":0])
            }
        }
        let timing: Payload = ["settings_version":3,"duration_minutes":40,"players_on_field":first ? 11 : 5,
                               "frozen":completed || confirmed || (first && state != "draft"),
                               "attendance_ids":confirmed ? present as Any : null]
        return ["match_id":"m1","host_id":"group","organization_id":first ? team : academy,
                "mode":first ? "first_team" : "grassroots","roster_stale":false,"version":version,"state":state,
                "completed":completed,"timing":timing,"roster":roster,"squad":slots,"statistics":stats,
                "rotation_note":first ? "" : note,"review_reason":state == "rejected" ? "Λάθος λεπτά" : ""]
    }
    static func read(_ raw: Payload,role: String = "coach",date: String = "2026-12-30") -> ClubLineup? {
        let bytes = try! JSONSerialization.data(withJSONObject:raw)
        let page = Record(try! JSONSerialization.jsonObject(with:bytes) as! Payload)
        guard let sheet = ClubMatch(page,id:"m1",owner:page["organization_id"],date:date,role:role) else { return nil }
        return ClubLineup(sheet:sheet,page:page)
    }
    static func change(_ page: Payload,_ key: String,_ index: Int,_ field: String,_ value: Any?) -> Payload {
        var copy = page, list = page[key] as! [Payload]
        list[index][field] = value
        copy[key] = list
        return copy
    }
    static func denied(_ action: () throws -> Payload) {
        do { _ = try action() } catch { return }
        fatalError("Stale team sheet was accepted")
    }

    static func selection() throws {
        let raw = fixture()
        let data = read(raw)!
        precondition(data.canSelect && !data.canSubmit && !data.canReview && data.roster.first!.matches("μαριος 1"))
        precondition(read(raw,role:"management")!.canSelect == false && read(raw,role:"parent") == nil)
        precondition(read(fixture(confirmed:true))!.canSelect == false)
        precondition(read(fixture(completed:true))!.canSelect == false)
        precondition(read(fixture(version:1_000_000))!.canSelect == false)
        let duplicate = read(change(raw,"roster",0,"number",2))!
        precondition(duplicate.ambiguous.contains("p2") && !duplicate.canSelect)
        precondition(read(change(raw,"roster",0,"position","Τέρμα")) == nil)
        precondition(read(change(raw,"roster",0,"rotation_rank",1)) == nil)
        precondition(read(change(raw,"roster",2,"rotation_rank",nil)) == nil)
        precondition(read(change(raw,"squad",0,"position","Επίθεση")) == nil)
        precondition(read(change(raw,"squad",0,"position",nil)) == nil)
        var legacy = raw
        legacy.removeValue(forKey:"statistics")
        precondition(read(legacy) == nil)
        precondition(ClubMatch(Record(legacy),id:"m1",owner:academy,date:"2026-12-30",role:"coach") != nil)
        let rows = data.squad, fair = data.fair(rows)
        precondition(data.requiresNote(rows) && !data.requiresNote(fair))
        precondition(!fair[0].starter && fair[5].starter)
        func select(_ rows: [ClubLineup.Slot],_ text: String = note) -> ClubLineup.Edit? {
            data.select(actor:actor,squad:rows,note:text,draft:false)
        }
        precondition(select(rows,"  ") == nil && select(rows,"\tλόγος") == nil)
        precondition(select(rows,String(repeating:"😃",count:251)) == nil)
        precondition(select(fair,"") != nil && select([]) == nil && select(rows + [rows[0]]) == nil)
        var invalid = rows
        invalid[0].starter = false
        precondition(select(invalid) == nil)
        invalid[0] = .init(id:"foreign",starter:true)
        precondition(select(invalid) == nil)
        invalid[0] = .init(id:"p1",starter:true,position:"Τέρμα")
        precondition(select(invalid) == nil)
        precondition(data.select(actor:"",squad:rows,note:note,draft:false) == nil)
        let edit = select(rows," "+note+" ")!
        precondition(edit.begin(actor:actor,shown:data))
        let body = try edit.claim(actor:actor,fresh:read(raw)!)
        precondition(body["expected_version"] as? Int == 4 && body["action"] as? String == "select_squad")
        precondition((body["squad"] as? [Payload])?.first?["position"] is NSNull && body["rotation_note"] as? String == note)
        let saved = read(fixture(version:5))!
        precondition(edit.accept(actor:actor,saved:saved) && !edit.accept(actor:actor,saved:saved))
        let draft = data.select(actor:actor,squad:[],note:"",draft:true)!
        precondition(draft.begin(actor:actor,shown:data))
        let draftBody = try draft.claim(actor:actor,fresh:data)
        precondition(draftBody["action"] as? String == "save_squad")
        var blank = fixture("draft",version:5)
        blank["squad"] = [Payload]()
        blank["rotation_note"] = ""
        precondition(draft.accept(actor:actor,saved:read(blank)!))
        for hint in ["", "  ", String(repeating:"x",count:41)] {
            let team = read(change(fixture(first:true),"roster",0,"position",hint))!
            precondition(team.members["p1"]?.position == nil && team.squad.first?.position == "Μέσος")
            precondition(read(change(fixture(first:true),"squad",0,"position",hint)) == nil)
        }
        let first = read(fixture("draft",first:true))!
        var teamRows = first.squad
        teamRows[0].position = nil
        precondition(first.select(actor:actor,squad:teamRows,note:"",draft:false) == nil)
        teamRows[0].position = String(repeating:"x",count:41)
        precondition(first.select(actor:actor,squad:teamRows,note:"",draft:true) == nil)
        precondition(first.select(actor:actor,squad:Array(first.squad.dropLast()),note:"",draft:false) == nil)
        let starter = first.select(actor:actor,squad:first.squad,note:"",draft:false)!
        precondition(starter.begin(actor:actor,shown:first))
        let teamBody = try starter.claim(actor:actor,fresh:first)
        precondition(teamBody["rotation_note"] == nil)
        precondition(starter.accept(actor:actor,saved:read(fixture(version:5,first:true))!))
    }

    static func stats() throws {
        let completed = fixture(completed:true,confirmed:true)
        let data = read(completed)!
        var rows = data.statLines
        rows[0] = .init(id:"p1",minutes:25,goals:1)
        precondition(data.canSubmit && !data.canReview && !data.canSelect)
        precondition(!read(completed,role:"management")!.canSubmit)
        precondition(data.submit(actor:actor,statistics:Array(rows.dropLast())) == nil)
        for bad in [ClubLineup.Stat(id:"p6",minutes:1),.init(id:"p1"),.init(id:"other")] {
            var invalid = rows
            invalid[5] = bad
            precondition(data.submit(actor:actor,statistics:invalid) == nil)
        }
        for bad in [ClubLineup.Stat(id:"p1",minutes:41),.init(id:"p1",goals:1),
                    .init(id:"p1",minutes:1,assists:51),.init(id:"p1",minutes:-1)] {
            var invalid = rows
            invalid[0] = bad
            precondition(data.submit(actor:actor,statistics:invalid) == nil)
        }
        func stats(_ state: String,_ version: Int) -> Payload {
            fixture(state,version:version,completed:true,confirmed:true)
        }
        let submitted = stats("submitted",5)
        let send = data.submit(actor:actor,statistics:rows)!
        precondition(send.begin(actor:actor,shown:data))
        let body = try send.claim(actor:actor,fresh:data)
        precondition(body.count == 3 && body["action"] as? String == "submit_statistics")
        precondition((body["statistics"] as? [Payload])?.count == 6)
        precondition(send.accept(actor:actor,saved:read(submitted)!))
        precondition(!read(submitted)!.canReview && !read(submitted)!.canSubmit)
        precondition(read(change(submitted,"statistics",0,"player_id","p6")) == nil)
        precondition(read(change(submitted,"statistics",0,"goals",true)) == nil)
        precondition(read(change(submitted,"statistics",5,"minutes_played",12)) == nil)
        let pending = read(submitted,role:"management")!
        precondition(pending.canReview && !pending.canSubmit)
        func review(_ approve: Bool,_ reason: String = "",checked: Bool = true) -> ClubLineup.Edit? {
            pending.review(actor:office,approve:approve,checked:checked,reason:reason)
        }
        precondition(review(true,checked:false) == nil && review(false,"Αλλαγή",checked:false) == nil)
        precondition(review(false,"  ") == nil && review(false,"\nΛάθος") == nil && review(true,"Όχι") == nil)
        let approve = review(true)!
        precondition(approve.begin(actor:office,shown:pending))
        let yes = try approve.claim(actor:office,fresh:pending)
        precondition(yes["action"] as? String == "approve" && yes.count == 2 && yes["review_reason"] == nil)
        let approved = read(stats("approved",6),role:"management")!
        precondition(approve.accept(actor:office,saved:approved) && !approved.canReview)
        let reject = review(false," Λάθος λεπτά ")!
        precondition(reject.begin(actor:office,shown:pending))
        let no = try reject.claim(actor:office,fresh:pending)
        precondition(no["action"] as? String == "reject" && no["review_reason"] as? String == "Λάθος λεπτά")
        let rejected = stats("rejected",6)
        precondition(reject.accept(actor:office,saved:read(rejected,role:"management")!))
        let corrected = read(rejected)!
        let again = corrected.submit(actor:actor,statistics:corrected.statLines)!
        precondition(again.begin(actor:actor,shown:corrected))
        _ = try again.claim(actor:actor,fresh:corrected)
        precondition(again.accept(actor:actor,saved:read(stats("submitted",7))!))
        let changed = change(submitted,"statistics",0,"minutes_played",24)
        let stale = review(true)!
        precondition(stale.begin(actor:office,shown:pending))
        denied { try stale.claim(actor:office,fresh:read(changed,role:"management")!) }
    }

    static func boundaries() throws {
        let raw = fixture(completed:true,confirmed:true)
        let data = read(raw)!
        func make() -> ClubLineup.Edit { data.submit(actor:actor,statistics:data.statLines)! }
        func start() -> ClubLineup.Edit {
            let edit = make()
            precondition(edit.begin(actor:actor,shown:data))
            return edit
        }
        precondition(!make().begin(actor:actor,shown:read(raw)!) && !make().begin(actor:office,shown:data))
        let skipped = make()
        denied { try skipped.claim(actor:actor,fresh:data) }
        precondition(!skipped.begin(actor:actor,shown:data))
        let double = start()
        precondition(!double.begin(actor:actor,shown:data))
        denied { try double.claim(actor:actor,fresh:data) }
        let wrong = start()
        denied { try wrong.claim(actor:office,fresh:data) }
        let replay = start()
        _ = try replay.claim(actor:actor,fresh:data)
        denied { try replay.claim(actor:actor,fresh:data) }
        var timing = raw["timing"] as! Payload
        timing["attendance_ids"] = Array(present.reversed())
        let changes: [Payload] = [["version":5],["host_id":"elsewhere"],["rotation_note":"Άλλο"],["timing":timing]]
        var stale = changes.map { replacement in read(raw.merging(replacement) { _,v in v })! }
        stale.append(read(change(raw,"roster",0,"name","Νέο όνομα"))!)
        stale.append(read(change(raw,"roster",0,"starts",3))!)
        stale.append(read(raw,date:"2026-12-31")!)
        stale.append(read(raw,role:"management")!)
        for fresh in stale {
            let decision = start()
            denied { try decision.claim(actor:actor,fresh:fresh) }
            denied { try decision.claim(actor:actor,fresh:data) }
        }
        let different = read(fixture("submitted",version:5,completed:true,confirmed:true))!
        let invalid = start()
        _ = try invalid.claim(actor:actor,fresh:data)
        precondition(!invalid.accept(actor:actor,saved:different))
        let offByOne = start()
        _ = try offByOne.claim(actor:actor,fresh:data)
        precondition(!offByOne.accept(actor:actor,saved:data))
    }

    static func main() throws {
        try selection()
        try stats()
        try boundaries()
        print("Club OS Swift selection, positioned first team, rotation and team statistics checks passed")
    }
}
