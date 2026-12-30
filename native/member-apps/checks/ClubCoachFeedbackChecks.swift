import Foundation

@main
struct ClubCoachFeedbackChecks {
    typealias Coach = ClubCoachFeedback
    typealias Flow = Coach.Flow
    static let actor = "test-coach"
    static let academy = "lefteria_fc_academy", first = "lefteria_fc"
    static let player = "player_15-a"
    static let draft = "938a23da-a080-4af3-bdad-a76af8600267"
    static let another = "938a23da-a080-4af3-bdad-a76af8600268"
    static let note = "Δοκιμή παρατήρησης προπόνησης."
    static let focus = "Δοκιμή επόμενου στόχου."
    static let signed = "Κοίταξε τον διαθέσιμο χώρο πριν υποδεχτείς την μπάλα."
    static let member: Payload = ["organization_id":academy,"id":player,"name":"Δοκιμή"]
    static let roster = Record(["items":[member]])
    static let collision = Record(["items":[member,changed(member,["id":"second","name":"ΔΟΚΙΜΗ"])]])
    static let draftReply: Payload = ["id":draft,"organization_id":academy,"player_id":player,
                                      "status":"draft","version":1,"language":"el","requires_coach_approval":true]
    static let approved: Payload = ["id":draft,"organization_id":academy,"player_id":player,
                                    "status":"approved","version":2,"authorized_by_coach":true,"delivered":false]
    static let sent: Payload = ["id":draft,"organization_id":academy,"status":"sent","version":3,
                               "inbox_available":true,"read":false]

    static func rejects<T>(_ action: () throws -> T) {
        do { _ = try action(); preconditionFailure("Accepted an invalid coach operation") }
        catch { }
    }

    static func changed(_ original: Payload,_ edits: Payload) -> Payload {
        original.merging(edits) { _,right in right }
    }

    static func routes(_ target: Coach.Target) {
        let base = "/api/mobile/coach/"
        let path = base+"players/"+player
        let goals = path+"/development-goals?organization_id="+academy
        precondition(target.goalsPath == goals && target.familyPath == path+"/family-reports")
        for value in [Coach.directory,goals,goals.replacingOccurrences(of:academy,with:first)] {
            precondition(Coach.allowed(value,write:false) && !Coach.allowed(value,write:true))
        }
        let release = Coach.drafts+"/"+draft
        for value in [Coach.drafts,release+"/approve",release+"/send",target.familyPath] {
            precondition(Coach.allowed(value,write:true) && !Coach.allowed(value,write:false))
        }
        for value in [goals+"&organization_id="+first,goals+"#fragment",Coach.directory+"/",
                      path+"/family-reports?owner="+first,release+"/approve/extra",release+"/send?version=2",
                      release+"/messages",Coach.drafts+"/invalid/send",
                      Coach.drafts+"/00000000-0000-0000-0000-000000000000/approve",
                      "/api/mobile/player/coach-feedback","/api/mobile/coach/attendance/stats",
                      base+"players/../family-reports",base+"players/a%2Fb/family-reports",
                      base+"players//family-reports",base+"players/x/../family-reports",
                      base+"players/"+String(repeating:"x",count:129)+"/family-reports"] {
            precondition(!Coach.allowed(value,write:true) && !Coach.allowed(value,write:false))
        }
    }

    static func directory(_ target: Coach.Target) throws {
        let team = changed(member,["organization_id":first])
        let both = try Coach.targets(Record(["items":[member,team]]))
        precondition(Coach.ambiguous(both).isEmpty)
        let twins = try Coach.targets(collision)
        precondition(Coach.ambiguous(twins).count == 2)
        precondition(both.count == 2 && both[0].id != both[1].id && both[0] == target)
        for change: Payload in [["organization_id":"other"],["id":"group/id"],["id":" "],["name":"\n"],["phone":"invalid"]] {
            rejects { try Coach.targets(Record(["items":[changed(member,change)]])) }
        }
        rejects { try Coach.targets(Record(["items":[member,member]])) }
        let row: Payload = ["id":draft,"title":"Δοκιμή","category":"technical","progress":40,
                            "status":"active","target_date":"2028-02-29"]
        let data: Payload = ["organization_id":academy,"player_id":player,"total":1,"goals":[row]]
        let list = try Coach.goals(Record(data),for:target)
        precondition(list.count == 1 && list[0].progress == 40 && list[0].deadline != nil && !list[0].completed)
        for changes: Payload in [["organization_id":first],["player_id":"other"],["total":true],["total":2],
                                 ["total":2,"goals":[row,row]]] {
            rejects { try Coach.goals(Record(changed(data,changes)),for:target) }
        }
        for changes: Payload in [["target_date":"2027-02-29"],["category":"private"],["progress":51],
                                 ["id":"bad"],["status":"draft"],["observation":note]] {
            let item = changed(row,changes)
            rejects { try Coach.goals(Record(changed(data,["goals":[item]])),for:target) }
        }
    }

    static func lock(_ source: Flow,reply: Payload,bad: [Payload]) throws {
        for edit in bad {
            var flow = source
            let key = flow.begin(as:actor)!
            _ = try flow.claim(key,roster:roster,as:actor)
            rejects { try flow.accept(Record(changed(reply,edit)),for:key,as:actor) }
            precondition(flow.locked && flow.submitted && flow.begin(as:actor) == nil)
            rejects { try flow.accept(Record(reply),for:key,as:actor) }
            rejects { try flow.claim(key,roster:roster,as:actor) }
        }
    }

    static func guidance(_ target: Coach.Target) throws {
        var flow = Flow(actor:actor,target:target,family:false)
        precondition(flow.step == .compose && !flow.canContinue)
        flow.focus = focus
        for value in ["abc","abc\ndef",String(repeating:"⚽",count:501)] {
            flow.observation = value
            precondition(!flow.canContinue)
        }
        flow.observation = note
        flow.language = "unknown"
        precondition(!flow.canContinue)
        flow.language = "en"
        var english = flow
        let key = english.begin(as:actor)!
        let englishWrite = try english.claim(key,roster:roster,as:actor)
        precondition(englishWrite.body["language"] as? String == "en")
        try english.accept(Record(changed(draftReply,["language":"en"])),for:key,as:actor)
        precondition(english.step == .review)
        precondition(Coach.validSignoff(String(repeating:"α",count:30)))
        precondition(!Coach.validSignoff(String(repeating:"α",count:29)))
        precondition(!Coach.validSignoff(String(repeating:"α",count:1601)))
        precondition(!Coach.validSignoff(note+"\n"+focus))
        flow.language = "el"
        precondition(flow.begin(as:"other") == nil && flow.begin(as:nil) == nil)

        for data in [collision,Record(["items":[Payload]()]),Record(["items":[changed(member,["organization_id":first])]]),
                     Record(["items":[changed(member,["name":"Άλλος παίκτης"])]])] {
            var stale = flow
            let key = stale.begin(as:actor)!
            rejects { try stale.claim(key,roster:data,as:actor) }
            rejects { try stale.claim(key,roster:roster,as:actor) }
            precondition(stale.locked && !stale.submitted && stale.begin(as:actor) == nil)
        }
        var switched = flow
        let old = switched.begin(as:actor)!
        rejects { try switched.claim(old,roster:roster,as:"other") }
        var late = flow
        let delayed = late.begin(as:actor)!
        _ = try late.claim(delayed,roster:roster,as:actor)
        rejects { try late.accept(Record(draftReply),for:delayed,as:nil) }
        precondition(late.locked && late.begin(as:actor) == nil)

        try lock(flow,reply:draftReply,bad:[["organization_id":first],["player_id":"x"],["status":"approved"],
              ["language":"en"],["requires_coach_approval":false],["version":true],["id":"bad"]])
        let create = flow.begin(as:actor)!
        precondition(flow.begin(as:actor) == nil)
        let request = try flow.claim(create,roster:roster,as:actor)
        precondition(request.path == Coach.drafts && request.body["organization_id"] as? String == academy)
        precondition(request.body["player_id"] as? String == player && request.body["focus_point"] as? String == focus)
        rejects { try flow.claim(create,roster:roster,as:actor) }
        try flow.accept(Record(draftReply),for:create,as:actor)
        precondition(flow.step == .review && !flow.canContinue && flow.finalText == note+" "+focus)
        flow.approve = true
        flow.finalText = signed
        precondition(!flow.approve && !flow.canContinue)
        flow.approve = true
        try lock(flow,reply:approved,bad:[["organization_id":first],["player_id":"x"],["version":3],
            ["id":another],["delivered":true],["authorized_by_coach":false],["status":"sent"]])
        if flow.target.owner == academy {
            var changedRoster = flow
            let check = changedRoster.begin(as:actor)!
            rejects { try changedRoster.claim(check,roster:collision,as:actor) }
            precondition(!changedRoster.submitted)
        }
        let approve = flow.begin(as:actor)!
        let action = try flow.claim(approve,roster:roster,as:actor)
        precondition(action.path == Coach.drafts+"/"+draft+"/approve")
        precondition(action.body["version"] as? Int == 1 && action.body["final_text"] as? String == signed)
        flow.finalText = "Μεταβολή μετά την υποβολή"
        try flow.accept(Record(approved),for:approve,as:actor)
        precondition(flow.step == .release && flow.signedText == signed && flow.begin(as:actor) == nil)
        flow.deliver = true
        try lock(flow,reply:sent,bad:[["id":another],["organization_id":first],["version":2],["status":"draft"],
            ["inbox_available":false],["read":true],["player_id":"wrong"]])
        if flow.target.owner == academy {
            var changedRoster = flow
            let check = changedRoster.begin(as:actor)!
            rejects { try changedRoster.claim(check,roster:collision,as:actor) }
            precondition(!changedRoster.submitted)
        }
        let release = flow.begin(as:actor)!
        let send = try flow.claim(release,roster:roster,as:actor)
        precondition(send.path == Coach.drafts+"/"+draft+"/send")
        precondition(send.body.count == 1 && send.body["version"] as? Int == 2 && flow.signedText == signed)
        rejects { try flow.accept(Record(sent),for:approve,as:actor) }
        try flow.accept(Record(sent),for:release,as:actor)
        precondition(flow.step == .sent && flow.begin(as:actor) == nil)
        rejects { try flow.accept(Record(sent),for:release,as:actor) }
    }

    static func family(_ target: Coach.Target) throws {
        precondition(Coach.validReport("  Αναφορά\r\n\tΕπόμενο βήμα  "))
        precondition(Coach.validReport(String(repeating:"👍",count:800)))
        precondition(!Coach.validReport(String(repeating:"👍",count:801)))
        precondition(!Coach.validReport("\n\r\t  ") && !Coach.validReport("α\u{7f}β"))
        var flow = Flow(actor:actor,target:target,family:true)
        precondition(flow.step == .family && flow.familyText.isEmpty && flow.signedText.isEmpty)
        for invalid in ["  ","α\u{7}β",String(repeating:"α",count:1601)] {
            flow.familyText = invalid
            precondition(!flow.canContinue)
        }
        flow.familyText = "Αναφορά\nγια την οικογένεια"
        precondition(flow.begin(as:actor) == nil)
        flow.preview()
        precondition(flow.step == .preview && flow.previewText == flow.familyText)
        flow.editReport()
        precondition(flow.step == .family && flow.previewText.isEmpty)
        flow.preview()
        let receipt: Payload = ["id":another,"organization_id":target.owner,"player_id":player]
        if target.owner == academy {
            try lock(flow,reply:receipt,bad:[["organization_id":first],["player_id":"other"],["id":"invalid"]])
        }
        if flow.target.owner == academy {
            var changedRoster = flow
            let check = changedRoster.begin(as:actor)!
            rejects { try changedRoster.claim(check,roster:collision,as:actor) }
            precondition(!changedRoster.submitted)
        }
        let send = flow.begin(as:actor)!
        let currentRoster = Record(["items":[changed(member,["organization_id":target.owner])]])
        let action = try flow.claim(send,roster:currentRoster,as:actor)
        precondition(action.path == target.familyPath && action.body["text"] as? String == flow.previewText)
        precondition(Set(action.body.keys) == ["organization_id","request_id","text"])
        precondition(UUID(uuidString:action.body["request_id"] as! String) != nil)
        flow.editReport()
        precondition(flow.step == .preview && flow.locked)
        try flow.accept(Record(receipt),for:send,as:actor)
        precondition(flow.step == .published && flow.begin(as:actor) == nil)
    }

    static func main() throws {
        let target = try Coach.targets(roster)[0]
        routes(target)
        try directory(target)
        try guidance(target)
        try family(target)
        let senior = try Coach.targets(Record(["items":[changed(member,["organization_id":first])]]))[0]
        try family(senior)
        print("Club OS coach assignments, goals, sign-off, explicit delivery and separate family reports passed")
    }
}
