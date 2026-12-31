import Foundation

@main
struct ClubReportChecks {
    static let id = "10000000-0000-4040-8250-000000000001"
    static let stamp = "2026-09-10T12:15:00.0000000+03:00"
    static let academy = "lefteria_fc_academy", team = "lefteria_fc"
    static func reject<T>(_ action: () throws -> T) {
        do { _ = try action() } catch { return }
        fatalError("Unexpected report access")
    }
    static func notes() throws {
        let note: Payload = ["id":id,"published_at":stamp,"text":"Παρατήρηση.\nΣτόχος για το σπίτι.\tΔεύτερη γραμμή."]
        let page = Record(["player_id":"p2","organization_id":team,"training_hub_eligible":false,"coach_reports":[note]])
        precondition(ClubReports.notesPath("parent",player:"p2",owner:team,offset:0) == "/api/mobile/family/children/p2/training-progress")
        let family = try ClubReports.notes(page,role:"parent",player:"p2",owner:team,offset:0)
        precondition(family.first?.body == note["text"] as? String)
        reject { try ClubReports.notes(page,role:"parent",player:"p1",owner:team,offset:0) }
        reject { try ClubReports.notes(page,role:"parent",player:"p2",owner:academy,offset:0) }
        reject { try ClubReports.notes(page,role:"parent",player:"p2",owner:team,offset:20) }
        reject { try ClubReports.notes(page,role:"player",player:"p2",owner:team,offset:0) }
        precondition(ClubReports.notesPath("parent",player:"../p1",owner:team,offset:0) == nil)
        precondition(ClubReports.notesPath("management",player:"p2",owner:team,offset:0) == nil)
        let message: Payload = ["id":id,"sent_at":stamp,"organization_id":team,"coach_name":"Προπονητής",
                                "message":"Κράτησε το κεφάλι ψηλά και κοίτα μπροστά πριν δώσεις πάσα."]
        let inbox = Record(["items":[message]])
        precondition(ClubReports.notesPath("player",player:"p2",owner:team,offset:20) == "/api/mobile/player/coach-feedback?offset=20")
        let own = try ClubReports.notes(inbox,role:"player",player:"p2",owner:team,offset:20)
        precondition(own.first?.author == "Προπονητής")
        reject { try ClubReports.notes(inbox,role:"player",player:"p2",owner:team,offset:3) }
        reject { try ClubReports.notes(inbox,role:"player",player:"p2",owner:academy,offset:0) }
        reject { try ClubReports.notes(Record(["items":[message,message]]),role:"player",player:"p2",owner:team,offset:0) }
        reject { try ClubReports.notes(inbox,role:"parent",player:"p2",owner:team,offset:0) }
    }
    static func reports() throws {
        let match: Payload = ["id":"m1","organization_id":team,"kind":"match","title":"Φιλικός",
                              "date":"2026-09-10","status":"completed","is_cancelled":false]
        func event(_ changes: Payload) -> Record { Record(match.merging(changes) { _,v in v }) }
        let rows = [event([:]),event(["id":"m2","organization_id":academy]),
                    event(["is_cancelled":true]),event(["status":"scheduled"])]
        let scope = ClubWorkspace(Record(["scope_mode":"super_admin","available_organizations":[["id":academy],["id":team]],
                                          "requires_organization_selection":false,"organization_id":NSNull()]))!
        let narrow = ClubWorkspace(Record(["available_organizations":[["id":academy]],"requires_organization_selection":false,
                                           "organization_id":academy]))!
        let coach = try ClubReports.games(rows,month:"2026-09",role:"coach",scope:nil,filter:nil)
        precondition(coach.count == 2)
        let office = try ClubReports.games(rows,month:"2026-09",role:"management",scope:scope,filter:team)
        precondition(office.count == 1 && office[0].path == "/api/mobile/calendar/match/m1/matchday/staff")
        reject { try ClubReports.games(rows,month:"2026-09",role:"player",scope:nil,filter:nil) }
        reject { try ClubReports.games(rows,month:"2026-09",role:"management",scope:narrow,filter:nil) }
        reject { try ClubReports.games(rows,month:"2026-09",role:"management",scope:nil,filter:nil) }
        reject { try ClubReports.games([rows[0],rows[0]],month:"2026-09",role:"coach",scope:nil,filter:nil) }
        reject { try ClubReports.games([event(["id":"../bad"])],month:"2026-09",role:"coach",scope:nil,filter:nil) }
        reject { try ClubReports.next(Record(["next_offset":200,"items":[match]]),offset:0) }
        let cursor = try ClubReports.next(Record(["next_offset":200,"items":Array(repeating:match,count:200)]),offset:0)
        precondition(cursor == 200)
        let game = office[0]
        let line: Payload = ["id":id,"player_id":"p2","name":"Α","status":"pending","minutes_played":25,
                             "goals":1,"assists":0,"home_score":2,"away_score":0]
        func read(_ changes: Payload) throws -> ClubReports.Review {
            let page: Payload = ["match_id":"m1","organization_id":team,"reports":[line]]
            return try ClubReports.read(Record(page.merging(changes) { _,v in v }),game:game)
        }
        let review = try read([:])
        precondition(review.pending == 1 && review.approved.isEmpty && review.lines[0].proposed == "2 – 0")
        let result = try read(["approved_score":["home_score":1,"away_score":1]])
        precondition(result.approved == "1 – 1")
        reject { try read(["organization_id":academy]) }
        reject { try read(["match_id":"m2"]) }
        reject { try read(["reports":[line,line]]) }
        reject { try read(["reports":[line.merging(["minutes_played":0]) { _,v in v }]]) }
        reject { try read(["reports":[line.merging(["goals":51]) { _,v in v }]]) }
        reject { try read(["approved_score":["home_score":2]]) }
        try decisions(game)
    }

    static func decisions(_ game: ClubReports.Game) throws {
        typealias Review = ClubReports.Review
        typealias Decision = ClubReports.Decision
        let actor = "office-01", empty = NSNull()
        let zero = ["home_score":0,"away_score":0], result = ["home_score":2,"away_score":1]
        let unscored: Payload = ["home_score":empty,"away_score":empty]
        let pending: Payload = ["id":id,"player_id":"p1","name":"Νίκος Α","status":"pending","minutes_played":25,
                                "goals":0,"assists":0,"home_score":0,"away_score":0,"review_reason":""]
        func read(_ changes: Payload = [:],page: Payload = [:],extra: [Payload] = [],omit: String? = nil,
                  selected: ClubReports.Game? = nil) throws -> Review {
            let match = selected ?? game
            var row = pending.merging(changes) { _,v in v }
            if let omit { row.removeValue(forKey:omit) }
            if omit == "home_score" { row.removeValue(forKey:"away_score") }
            var data: Payload = ["host_id":"staff-01","match_id":match.id,"organization_id":match.owner,
                                 "approved_score":empty,"reports":[row]+extra]
            if let omit { data.removeValue(forKey:omit) }
            return try ClubReports.read(Record(data.merging(page) { _,v in v }),game:match)
        }
        let source = try read()
        func make(_ page: Review,approve: Bool = true,reason: String = "",as who: String? = "office-01",
                  filter: String? = nil) -> Decision? {
            Decision(actor:who,filter:filter,review:page,line:page.lines[0],approve:approve,reason:reason)
        }
        func start(_ page: Review,approve: Bool = true,reason: String = "") -> Decision {
            let d = make(page,approve:approve,reason:reason)!
            precondition(d.begin(as:actor,filter:nil,game:game))
            return d
        }
        precondition(make(source,as:nil) == nil && make(source,filter:academy) == nil)
        for bad in [""," person","person ","per\nson",String(repeating:"x",count:129)] {
            precondition(make(source,as:bad) == nil)
        }
        for bad in ["","  ","\tΛάθος","Λάθος\n","Α\u{007f}Β",String(repeating:"😀",count:251)] {
            precondition(make(source,approve:false,reason:bad) == nil)
        }
        precondition(make(source,approve:false,reason:String(repeating:"😀",count:250)) != nil)
        precondition(make(source,reason:"Διαφωνώ") == nil)
        for key in ["host_id","approved_score","home_score","review_reason"] {
            let legacy = try read(omit:key)
            precondition(legacy.pending == 1 && make(legacy) == nil && make(legacy,approve:false,reason:"Λάθος") == nil)
        }
        let old = try read(["review_reason":empty],page:["host_id":empty])
        precondition(make(old) == nil)
        reject { try read(["away_score":empty]) }
        reject { try read(["home_score":empty],omit:"away_score") }
        reject { try read(["home_score":true]) }
        reject { try read(["away_score":100]) }
        reject { try read(page:["host_id":" host "]) }
        var other = pending
        other["id"] = "20000000-0000-4040-8250-000000000002"
        other["player_id"] = "p2"
        other["name"] = "ΝΙΚΟΣ  Α"
        let ambiguous = try read(extra:[other])
        precondition(make(ambiguous) == nil && make(ambiguous,approve:false,reason:"Λάθος") == nil)
        other["player_id"] = "p1"
        other["status"] = "approved"
        let approvedBefore = try read(extra:[other])
        reject { try read(["status":"approved"],extra:[other]) }
        let conflict = try read(page:["approved_score":result])
        for page in [approvedBefore,conflict] {
            precondition(make(page) == nil && make(page,approve:false,reason:"Λάθος") != nil)
        }

        let success = try read(["status":"approved"],page:["approved_score":zero])
        let approve = start(source)
        let payload = try approve.claim(as:actor,filter:nil,fresh:read())
        precondition(payload as? [String:String] == ["action":"approve","reason":"","report_id":id])
        precondition(approve.accept(as:actor,filter:nil,receipt:success))
        precondition(!approve.accept(as:actor,filter:nil,receipt:success))
        reject { try approve.claim(as:actor,filter:nil,fresh:source) }
        precondition(make(success) == nil && success.approved == "0 – 0")
        let reason = "Λάθος λεπτά συμμετοχής"
        let no = make(conflict,approve:false,reason:"  "+reason+"  ",filter:team)!
        precondition(no.begin(as:actor,filter:team,game:game))
        let denial = try no.claim(as:actor,filter:team,fresh:conflict)
        precondition(denial as? [String:String] == ["action":"reject","reason":reason,"report_id":id])
        let denied = try read(["status":"rejected","review_reason":reason],page:["approved_score":result])
        precondition(no.accept(as:actor,filter:team,receipt:denied))
        precondition(make(denied) == nil)
        let plain = try read(unscored,page:["approved_score":result])
        let keep = start(plain)
        _ = try keep.claim(as:actor,filter:nil,fresh:plain)
        let kept = try read(unscored.merging(["status":"approved"]) { _,v in v },page:["approved_score":result])
        precondition(keep.accept(as:actor,filter:nil,receipt:kept))
        let invalid = start(conflict,approve:false,reason:"Διαφωνώ")
        _ = try invalid.claim(as:actor,filter:nil,fresh:conflict)
        precondition(!invalid.accept(as:actor,filter:nil,receipt:denied))

        let moved = ClubReports.Game(id:game.id,owner:team,title:game.title,day:"2026-09-11",path:game.path)
        let cancelled = make(source)!
        precondition(!cancelled.begin(as:actor,filter:nil,game:moved))
        precondition(!cancelled.begin(as:actor,filter:nil,game:game))
        let once = start(source)
        precondition(!once.begin(as:actor,filter:nil,game:game))
        reject { try once.claim(as:actor,filter:nil,fresh:source) }
        let skip = make(source)!
        reject { try skip.claim(as:actor,filter:nil,fresh:source) }
        let replay = start(source)
        _ = try replay.claim(as:actor,filter:nil,fresh:source)
        reject { try replay.claim(as:actor,filter:nil,fresh:source) }
        for (person,filter) in [(nil,nil),("office-02",nil),(actor,team)] as [(String?,String?)] {
            precondition(!make(source)!.begin(as:person,filter:filter,game:game))
            let changed = start(source)
            reject { try changed.claim(as:person,filter:filter,fresh:source) }
            let sent = start(source)
            _ = try sent.claim(as:actor,filter:nil,fresh:source)
            precondition(!sent.accept(as:person,filter:filter,receipt:success))
        }
        let changed = try [read(page:["host_id":"staff-02"]),read(selected:moved),read(omit:"approved_score"),
                           read(["player_id":"p2"]),read(["name":"Άλλος"]),read(["goals":1]),read(["assists":1]),
                           read(["id":other["id"]!]),read(["minutes_played":24]),read(["home_score":1]),
                           read(["review_reason":"αιτία"]),read(omit:"review_reason"),read(unscored),
                           read(page:["approved_score":zero]),success,denied,approvedBefore,ambiguous]
        for fresh in changed {
            let d = start(source)
            reject { try d.claim(as:actor,filter:nil,fresh:fresh) }
            reject { try d.claim(as:actor,filter:nil,fresh:source) }
        }
        let bad = try [source,denied,read(["status":"approved"]),read(["status":"approved"],page:["approved_score":result]),
                       read(["status":"approved"],page:["host_id":"staff-02","approved_score":zero]),
                       read(["status":"approved","player_id":"p2"],page:["approved_score":zero]),
                       read(["status":"approved","goals":1],page:["approved_score":zero]),
                       read(["status":"approved","away_score":1],page:["approved_score":zero]),
                       read(["status":"approved","review_reason":reason],page:["approved_score":zero]),
                       read(["status":"approved"],page:["approved_score":zero],omit:"review_reason")]
        for receipt in bad {
            let d = start(source)
            _ = try d.claim(as:actor,filter:nil,fresh:source)
            precondition(!d.accept(as:actor,filter:nil,receipt:receipt))
            precondition(!d.accept(as:actor,filter:nil,receipt:success))
        }
    }
    static func main() throws {
        try notes()
        try reports()
        print("Club OS Swift private feedback, linked family and staff report checks passed")
    }
}
