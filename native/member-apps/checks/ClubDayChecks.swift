import Foundation

@main
struct ClubDayChecks {
    static func goals() {
        let academy = "lefteria_fc_academy", id = "a+b"
        func target(_ role: String = "parent",_ player: String = "a+b",_ owner: String = "lefteria_fc_academy",
                    _ actor: String = "actor",_ count: Int = 1) -> ClubDay.GoalTarget? {
            let profile = ["id":player,"organization_id":owner,"name":"Νίκος"]
            let page = Record(["identity_id":actor,"organization_id":owner,"role":role,
                               "selected_player_id":player,"players":Array(repeating:profile,count:count)])
            return ClubDay.GoalTarget(page,role:role,actor:"actor")
        }
        let parent = target()!
        precondition(parent.path == "/api/mobile/family/children/a%2Bb/athletic-goals")
        precondition(target("player")?.path == "/api/mobile/player/athletic-goals")
        precondition(target("player",id,academy,"actor",2) == nil && target("coach") == nil && target("management") == nil)
        precondition(target("parent","../x") == nil && target("parent",id,"lefteria_fc") == nil)
        precondition(target("parent",id,academy,"other") == nil && target("parent",id,academy,"actor",0) == nil)
        let goal: Payload = ["id":"01ae4000-0611-4100-a000-000000000001","title":"Πρώτη επαφή",
                             "status":"active","progress":40,"target_date":"2028-02-29"]
        func read(_ rows: [Payload],_ changes: Payload = [:]) -> [ClubDay.Goal]? {
            let page: Payload = ["identity_id":"actor","organization_id":academy,"player_id":id,"goals":rows]
            return parent.goals(Record(page.merging(changes) { _,value in value }))
        }
        precondition(read([])?.isEmpty == true && read([goal])?.first?.progress == 40)
        let completion: Payload = ["status":"completed","progress":100,"target_date":NSNull()]
        precondition(read([goal.merging(completion) { _,value in value }])?.first?.progress == 100)
        precondition(read([goal,goal]) == nil)
        for change: Payload in [["identity_id":"other"],["player_id":"other"],["organization_id":"lefteria_fc"],
                                ["extra":true],["goals":"[]"]] {
            precondition(read([goal],change) == nil)
        }
        for change: Payload in [["progress":true],["progress":11],["progress":100],["progress":-10],
                                ["status":"completed"],["target_date":"2027-02-29"],["target_date":0],
                                ["id":"00000000-0000-0000-0000-000000000000"],["id":"bad"],
                                ["title":" "],["title":"A\nB"],["hidden":true]] {
            let invalid = goal.merging(change) { _,value in value }
            precondition(read([invalid]) == nil)
        }
    }

    static func nextActivity(_ now: Date) {
        let home = Record(["id":"training-1","kind":"training","organization_id":"lefteria_fc_academy",
                           "date":"2027-01-01","end_date":"2027-01-01","start_time":"18:00",
                           "status":"scheduled","is_cancelled":false,"title":"Προπόνηση"])
        func changed(_ data: Payload) -> Record { Record(home.values.merging(data) { _,value in value }) }
        let fresh = changed(["location":"Γήπεδο 2","responses":[["status":"going","player_id":"a"]]])
        let focus = ClubDay.Focus(home,rows:[fresh],now:now)!
        precondition(focus.item["location"] == "Γήπεδο 2")
        precondition(ClubDay.ownReply(focus.item,selected:"a") == .going)
        precondition(ClubDay.ownReply(focus.item,selected:"b") == nil)
        precondition(ClubDay.ownReply(home,selected:"a") == nil)
        precondition(ClubDay.ownReply(changed(["responses":[Payload]()]),selected:"a") == .pending)
        let legacy = changed(["responses":[["status":"maybe","player_id":"a"]]])
        precondition(ClubDay.ownReply(legacy,selected:"a") == .pending)
        precondition(ClubDay.ownReply(legacy,selected:"b") == nil)
        func verified(_ source: Record,_ rows: [Record],focused: Bool = false) -> Bool {
            ClubDay.confirmedReply(source,rows:rows,role:"parent",selected:"a",focused:focused,now:now) != nil
        }
        let untimed = changed(["start_time":NSNull(),"responses":[Payload]()])
        precondition(verified(fresh,[fresh],focused:true) && verified(untimed,[untimed]))
        precondition(!verified(untimed,[untimed],focused:true) && !verified(fresh,[fresh,fresh]))
        precondition(!verified(fresh,[legacy]) && !verified(legacy,[fresh]) && !verified(legacy,[untimed]))
        precondition(!verified(legacy,[changed(["is_cancelled":true,"responses":[Payload]()])]))
        let reply: Payload = ["player_id":"a","status":"unknown"]
        precondition(ClubDay.ownReply(changed(["responses":[reply]]),selected:"a") == nil)
        precondition(ClubDay.ownReply(changed(["responses":[reply,reply]]),selected:"a") == nil)
        precondition(ClubDay.Focus(home,rows:[fresh],now:focus.start) == nil)
        precondition(ClubDay.Focus(home,rows:[],now:now) == nil)
        precondition(ClubDay.Focus(home,rows:[fresh,fresh],now:now) == nil)
        let earlier = changed(["id":"training-2","start_time":"16:00"])
        precondition(ClubDay.Focus(home,rows:[fresh,earlier],now:now) == nil)
        for changes: Payload in [["is_cancelled":true],["status":"completed"],["start_time":"18:01"],
                                 ["id":"other"],["kind":"event"],["organization_id":"lefteria_fc"],
                                 ["date":"2027-01-02","end_date":"2027-01-02"],["end_date":"2027-01-02"]] {
            precondition(ClubDay.Focus(home,rows:[changed(changes)],now:now) == nil)
        }
    }

    static func main() {
        goals()
        let start = ISO8601DateFormatter().date(from:"2026-12-31T22:00:00Z")!
        nextActivity(start)
        let day = ClubDay.today(start)
        precondition(day == "2027-01-01")
        precondition(ClubDay.onDay(Record(["date":"2026-12-30","end_date":day]),day))
        precondition(!ClubDay.onDay(Record(["date":"2027-01-02","end_date":"2027-01-02"]),day))
        precondition(!ClubDay.date("2027-02-29"))
        let days = ClubDay.days("2028-02",items:[
            Record(["date":"2028-01-30","end_date":"2028-02-01","is_cancelled":false]),
            Record(["date":"2028-02-01","end_date":"2028-02-03","is_cancelled":true]),
            Record(["date":"2028-02-29","end_date":"2028-04-04","is_cancelled":false]),
            Record(["date":"2028-02-29","end_date":"2028-02-01","is_cancelled":false]),
            Record(["date":"2028-02-01","end_date":"2028-02-30","is_cancelled":true])])
        precondition(days.count == 29 && days[0].weekday == "Τρί" && days.last?.date == "2028-02-29")
        precondition(days[0].total == 2 && days[0].cancelled == 1 && days[2].cancelled == 1 &&
                     days[3].total == 0 && days[28].total == 1)
        precondition(ClubDay.days("2026-03",items:[]).last?.weekday == "Τρί")
        precondition(ClubDay.days("2027-13",items:[]).isEmpty)
        let fixture = Record(["title":"Τελικός Κ12","location":"Γήπεδο Λευτεριά","kind":"match",
                              "start_time":"18:30","is_cancelled":true,"id":"μυστικό"])
        precondition(ClubDay.matches(fixture,kind:.all,query:"λευτερια ΤΕΛΙΚΟΣ 18:30"))
        precondition(ClubDay.matches(fixture,kind:.match,query:"αγωνας ακυρωθηκε"))
        precondition(!ClubDay.matches(fixture,kind:.training,query:"Κ12"))
        precondition(!ClubDay.matches(fixture,kind:.all,query:"μυστικο"))
        func activity(_ time: String,_ status: String = "scheduled",_ cancelled: Bool = false,
                      _ startDay: String = "2027-01-01") -> Record {
            Record(["date":startDay,"end_date":startDay,"start_time":time,"kind":"training",
                    "status":status,"is_cancelled":cancelled])
        }
        let unavailable = ["00:00","00:00:00","","TBC","9:45","25:10","17:65","01:00Z"].map { activity($0) }
            + ["completed","finished","FT","final","cancelled","canceled"].map { activity("18:00",$0) }
            + [activity("18:00","scheduled",true),activity("18:00","scheduled",false,"2027-02-01")]
        precondition(ClubDay.upcoming(unavailable,now:start) == nil)
        precondition(ClubDay.upcoming([activity("00:00:00.25")],now:start)?.start == start.addingTimeInterval(0.25))
        precondition(ClubDay.upcoming([activity("08:00:00.0b"),activity("08:00.5")],now:start) == nil)
        let available = unavailable + [activity("18:30"),activity("00:01"),activity("09:00:00")]
        precondition(ClubDay.upcoming(available,now:start)?.item["start_time"] == "00:01")
        precondition(ClubDay.upcoming(available,now:start.addingTimeInterval(60))?.item["start_time"] == "09:00:00")
        for (date,previous) in [("2027-03-28","2027-03-27"),("2027-10-31","2027-10-30")] {
            let at = ISO8601DateFormatter().date(from:previous+"T18:00:00Z")!
            precondition(ClubDay.upcoming([activity("03:15","scheduled",false,date)],now:at) == nil)
        }
        let academy = "lefteria_fc_academy", team = "lefteria_fc", jan = "2027-01"
        let item = Record(["organization_id":academy,"id":"game","kind":"match","is_cancelled":false,
                           "status":"FT","responses":[Payload](),"end_date":day])
        let game = Record(["organization_id":academy,"match_id":"game","duration_minutes":40,
                           "approved_score":["home_score":2,"away_score":1],
                           "own_player_ids":["a","b"],"candidates":[["id":"a"],["id":"b"]],
                           "reports":[["player_id":"a","minutes_played":15,"status":"approved","goals":1,"assists":0],
                                      ["player_id":"b","minutes_played":18,"status":"pending","goals":2,"assists":1]]])
        precondition(ClubDay.recapPath(item,role:"parent",player:"a") == "/api/mobile/calendar/match/game/matchday")
        precondition(!ClubAgenda.canReply(item,role:"parent",selected:"a"))
        precondition(ClubAgenda.unanswered([item],role:"player",selected:"a",now:start).isEmpty)
        precondition(ClubDay.recap(game,item:item,role:"parent",player:"a")![1].contains("15"))
        precondition(!ClubDay.recap(game,item:item,role:"player",player:"b")![1].contains("15"))
        precondition(ClubDay.recap(game,item:item,role:"management",player:"a") == nil)
        precondition(ClubDay.recap(game,item:item,role:"parent",player:"other") == nil)
        var cancelled = item.values
        cancelled["is_cancelled"] = true
        precondition(ClubDay.recapPath(Record(cancelled),role:"parent",player:"a") == nil)
        var stats:Payload = ["organization_id":academy,"month":jan,"sessions_with_marks":2,"present":3,"absent":1]
        precondition(ClubDay.Report(Record(stats),role:"coach",month:jan)?.rate == "75% παρουσία")
        precondition(ClubDay.Report(Record(stats),role:"management",month:jan) == nil)
        precondition(ClubDay.Report(Record(stats),role:"coach",month:"2026-12") == nil)
        stats["sessions_with_marks"] = 0
        precondition(ClubDay.Report(Record(stats),role:"coach",month:jan) == nil)
        stats["present"] = 0
        stats["absent"] = 0
        precondition(ClubDay.Report(Record(stats),role:"coach",month:jan)?.rate == "Χωρίς καταχωρίσεις")

        let family = Record(["children":["a","b"].map{ ["id":$0,"name":"Άλεξ","organization_id":academy] }])
        let children = ClubFinance.family(family,role:"parent")!
        precondition(children[1].label == "Άλεξ (2)" && ClubFinance.family(family,role:"player") == nil)
        func fee(_ n:Int,_ child:String,_ status:String,_ pay:String,_ due:String) -> Payload {
            ["id":"00000000-0000-0000-0000-00000000000\(n)","player_id":child,"fee_month":day,"amount_cents":6025,
             "currency":"EUR","status":status,"payment_status":pay,"due_date":due]
        }
        var rows = [fee(1,"a","issued","ready",day),fee(2,"a","issued","failed","2027-01-02"),
                    fee(3,"b","issued","awaiting_settlement",day),fee(4,"a","issued","paid","2026-12-28"),
                    fee(5,"b","paid","paid","2026-12-30")]
        func read(_ role:String = "parent") -> ClubFinance? {
            ClubFinance(Record(["fees":rows]),role:role,family:children)
        }
        let wallet = read()!
        for group in ClubFinance.Bucket.allCases { precondition(wallet.items(nil,group,day).count == 1) }
        precondition(wallet.items("b",.due,day).isEmpty)
        precondition(ClubFinance.money(wallet.items("a",.due,day)[0].cents) == "60,25 €")
        precondition(wallet.count(nil,.all,day) == 5 && wallet.count("a",.due,day) == 1)
        precondition(wallet.count("a",.upcoming,day) == 1 && wallet.count(nil,.processing,day) == 2)
        precondition(wallet.count("a",.receipts,day) == 0 && wallet.count("b",.receipts,day) == 1)
        precondition(wallet.items(nil,.due,day).count == 1)
        let paid = wallet.fees[4]
        precondition(wallet.allows(paid,"b") && !wallet.allows(paid,"a") && !wallet.allows(wallet.fees[0],"a"))
        precondition(paid.receipt == "/api/mobile/finance/invoices/"+paid.id+".pdf" && read("coach") == nil)
        rows.append(rows[0]); precondition(read() == nil); rows.removeLast()
        rows[0]["player_id"] = "stranger"; precondition(read() == nil)
        rows[0]["player_id"] = "a"; rows[0]["amount_cents"] = true; precondition(read() == nil)
        let pdf = Data("%PDF-".utf8) + Data(count:495)
        precondition(ClubFinance.pdf(pdf) && !ClubFinance.pdf(Data(count:500)) && !ClubFinance.pdf(pdf+Data(count:2000000)))

        var notices:[Payload] = (1...30).map { i in
            ["announcement_id":"ann_"+String(format:"%032d",i),"organization_id":academy,"group_id":"u10",
             "group_name":"Κ10","title":"Προπόνηση","published_at":"2026-12-31T22:00:00Z","audience":"parents","seen":false]
        }
        let both = ClubWorkspace(Record(["requires_organization_selection":false,
          "available_organizations":[["id":academy],["id":team]],"organization_id":NSNull(),"scope_mode":"super_admin"]))!
        func readPage(_ role:String = "parent",_ scope:ClubWorkspace? = nil,_ filter:String? = nil,
                      enabled:Bool = true) -> ClubDay.Inbox? {
            let payload:Payload = ["notifications":notices,"enabled":enabled,"unread_count":31,"next_offset":30]
            return ClubDay.Inbox(Record(payload),offset:0,role:role,scope:scope,filter:filter)
        }
        let page = readPage()!
        precondition(page.next == 30 && page.unread == 31 && page.unseen.count == 30)
        precondition(readPage("player") == nil && readPage("management") == nil)
        precondition(readPage("management",both,team)?.unread == 0)
        let notice = page.visible[0]
        var detail = notices[0]
        detail["id"] = notice.id; detail["status"] = "published"; detail["body"] = "Σήμερα στις 17.00"
        func body() -> String? { notice.fullText(Record(["announcements":[detail],"next_offset":NSNull()])) }
        precondition(body() == "Σήμερα στις 17.00" && notice.seenPath.hasSuffix(notice.id+"/seen"))
        detail["group_id"] = "other"; precondition(body() == nil)
        notices[0]["seen"] = 1; precondition(readPage() == nil)
        notices[0]["seen"] = true; precondition(readPage(enabled:false) == nil)
        let off = Record(["notifications":[Payload](),"enabled":false,"unread_count":0,"next_offset":NSNull()])
        precondition(ClubDay.Inbox(off,offset:0,role:"parent",scope:nil,filter:nil)?.enabled == false)
        print("Club OS Cyprus day, coach marks, private alerts, parent balances and receipt checks passed")
    }
}
