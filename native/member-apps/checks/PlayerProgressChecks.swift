import Foundation

@main
struct PlayerProgressChecks {
    typealias Fields = PlayerProgress.Fields
    static func main() {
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
        print("PlayerX Swift awards, confirmations and verified passing history passed")
    }
}

