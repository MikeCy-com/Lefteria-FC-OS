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
    }
    static func main() throws {
        try notes()
        try reports()
        print("Club OS Swift private feedback, linked family and staff report checks passed")
    }
}
