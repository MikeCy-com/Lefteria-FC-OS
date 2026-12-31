import Foundation

@main
struct PlayerProgressChecks {
    typealias Fields = PlayerProgress.Fields
    static func journey() {
        let now = ISO8601DateFormatter().date(from:"2026-01-01T10:00:00Z")!
        var unit: Fields = ["assignment_id":"a","unit_version_id":"v","unit_number":3,"estimated_minutes":8,
                            "objective":"Check your shoulder","lesson_completed_at":NSNull(),"assessment":NSNull(),
                            "lesson":["title":String(repeating:"A",count:180),"body":String(repeating:"B",count:20000)],
                            "status":"no_approved_unit"]
        var clock: Fields = ["quiz_ready":true,"next_ready":true]
        func plan(_ at: Date = now) -> PlayerProgress.Journey? {
            unit["clock"] = clock
            return PlayerProgress.journey(unit,now:at)
        }
        precondition(plan() == nil)
        unit["status"] = "released"
        precondition(plan()?.stage == .read)
        unit["lesson_completed_at"] = "2025-12-29T12:00:00.123456+00:00"
        precondition(plan()?.stage == .test)
        clock["quiz_ready"] = "true"
        precondition(plan() == nil)
        clock["quiz_ready"] = false
        precondition(plan() == nil)
        clock["quiz_at"] = "2026-01-01T23:15:00.123456Z"
        precondition(plan()?.stage == .waitTest && plan()?.schedule == "02/01/2026  ·  01:15")
        let late = plan(now.addingTimeInterval(86400))
        precondition(late?.waiting == true && late?.schedule.isEmpty == true)
        unit["assessment"] = ["score":4,"total":3]
        precondition(plan() == nil)
        unit["assessment"] = ["score":0,"total":3]
        precondition(plan()?.stage == .checkNext)
        clock["next_ready"] = 1
        precondition(plan() == nil)
        clock["next_ready"] = false
        clock["next_at"] = "2026-07-01T13:30:00Z"
        precondition(plan()?.stage == .waitNext && plan()?.result.hasPrefix("0 / 3") == true &&
                     plan()?.schedule == "01/07/2026  ·  16:30")
        unit["lesson_completed_at"] = NSNull()
        precondition(plan() == nil)
        unit.removeValue(forKey:"assessment")
        precondition(plan() == nil)
    }
    static func assessment() {
        var questions = [Fields](), answers = [Fields](), feedback = [Fields]()
        for i in 1...4 {
            let id = "00000000-0000-0000-0000-00000000000\(i)"
            questions.append(["id":id,"sequence":i,"prompt":"Q\(i)","choices":["A","B","C","D"]])
            answers.append(["question_id":id,"selected_index":i-1])
            feedback.append(["question_id":id,"sequence":i,"correct":i%2 == 1,"explanation":i == 2 ? "" : "Hint \(i)"])
        }
        let source: Fields = ["status":"ready","assignment_id":"a","unit_version_id":"v","questions":questions]
        let submit: Fields = ["operation":"submit","assignment_id":"a","unit_version_id":"v","answers":answers]
        var page: Fields = ["status":"assessed","assignment_id":"a","unit_version_id":"v","score":2,"total":4,"feedback":feedback]
        func grade() -> PlayerProgress.Assessment? { PlayerProgress.assessment(page,source:source,submission:submit) }
        guard let score = grade() else { fatalError() }
        let review = score.review(true)
        precondition(score.review(false).count == 4 && review.map(\.id) == [2,4])
        precondition(review[0].answer == "B" && review[0].explanation.isEmpty)
        precondition(review[1].prompt == "Q4" && review[1].explanation == "Hint 4")
        let invalid: Fields = ["sequence":1,"question_id":questions[0]["id"]!,"correct":0,
                               "explanation":String(repeating:"a",count:4001)]
        for (key,value) in invalid {
            var bad = feedback
            bad[1][key] = value
            page["feedback"] = bad
            precondition(grade()?.decisions.isEmpty == true)
        }
        page["feedback"] = feedback
        page["score"] = 4
        precondition(grade()?.decisions.isEmpty == true)
        for i in feedback.indices { feedback[i]["correct"] = true }
        page["feedback"] = feedback
        precondition(grade()?.review(true).isEmpty == true && grade()?.decisions.count == 4)
        page["feedback"] = nil
        precondition(grade()?.score == 4 && grade()?.decisions.isEmpty == true)
        page["score"] = false
        precondition(grade() == nil)
        page["score"] = 2
        page["unit_version_id"] = "other"
        precondition(grade() == nil)
    }
    static func main() {
        journey()
        assessment()
        let codes = ["first_lesson","first_assessment","learning_consistency","football_scholar",
                     "first_football_iq","football_iq_explorer","football_iq_scholar"]
        let counts = [1,1,4,4,1,2,2], targets = [1,1,4,10,1,5,10]
        var rows: [Fields] = codes.indices.map { i in
            ["code":codes[i],"target":targets[i],"progress":counts[i],"earned":counts[i] == targets[i]]
        }
        func catalog() -> Fields { ["status":"available","catalog_version":1,"items":rows] }
        func queue(_ values: String...) -> Fields { ["status":"available","catalog_version":1,"pending":values] }
        guard let data = PlayerProgress(catalog()) else { fatalError("Missing collection") }
        precondition(data.earned == 4 && data.goal?.id == codes[3])
        precondition(data.section(.earned,iq:false).count == 3 && data.section(.earned,iq:true).count == 1)
        precondition(data.section(.goals,iq:false).first?.id == codes[3])
        precondition(data.section(.goals,iq:true).first?.id == codes[5])
        precondition(data.items[3].status == "6 ενότητες ακόμα")
        precondition(data.pending(queue(codes[1],codes[2]))?.map(\.id) == [codes[1],codes[2]])
        precondition(data.pending(queue(codes[0],codes[3])) == nil && data.pending(queue(codes[0],"other")) == nil)
        for full in [false,true] {
            let copy: [Fields] = codes.indices.map { i in
                ["code":codes[i],"target":targets[i],"progress":full ? targets[i] : 0,"earned":full]
            }
            guard let state = PlayerProgress(["status":"available","catalog_version":1,"items":copy]) else { fatalError() }
            precondition(state.earned == (full ? 7 : 0))
            if !full {
                precondition(state.items[4].status == "1 άσκηση ακόμα")
                precondition(state.items[5].status == "5 ενότητες ακόμα")
            }
            for iq in [false,true] {
                precondition(state.section(full ? .goals : .earned,iq:iq).isEmpty)
                precondition(state.section(.all,iq:iq).count == (iq ? 3 : 4))
            }
        }
        precondition(data.pending(queue(codes[1],codes[2]))?.first?.id == codes[1])
        precondition(data.pending(queue(),acknowledged:codes[1])?.isEmpty == true)
        precondition(data.pending(queue(codes[3])) == nil)
        precondition(data.pending(queue(codes[0]),acknowledged:codes[0]) == nil)
        precondition(data.pending(queue(codes[1],codes[0])) == nil)
        precondition(data.pending(queue(codes[0],codes[0])) == nil)
        rows[2]["earned"] = false
        precondition(PlayerProgress(catalog()) == nil)
        rows[2]["earned"] = true
        rows[0]["target"] = true
        precondition(PlayerProgress(catalog()) == nil)
        rows[0]["target"] = 1
        rows.swapAt(0,1)
        precondition(PlayerProgress(catalog()) == nil)

        var row: Fields = ["scenario_version_id":"68aa2354-db2d-4c1a-80c2-9ec8fde5d754",
                           "rule_version":1,"completed_runs":2,"substantial_runs":1,"opportunities":6,
                           "received":5,"intercepted":1,"decision_points":9,"execution_points":10,
                           "decision_percent":75,"execution_percent":83,"evidence_status":"sufficient"]
        func history(_ values: Fields...) -> [PlayerProgress.Sample]? {
            PlayerProgress.history(["status":"available","window_days":30,"sample_limit":100,"samples":values])
        }
        precondition(history(row)?.first?.execution == 83)
        precondition(history(row,row) == nil)
        row["execution_percent"] = 84
        precondition(history(row) == nil)
        row["completed_runs"] = 1
        row["evidence_status"] = "insufficient"
        row["decision_percent"] = NSNull()
        row["execution_percent"] = NSNull()
        precondition(history(row)!.first!.decision == nil)
        row["decision_percent"] = 75
        precondition(history(row) == nil)
        print("PlayerX Swift assessment review, awards, confirmations and verified passing history passed")
    }
}

