import Foundation

@main
struct ClubMatchChecks {
    static func main() throws {
        let owner = "lefteria_fc_academy", date = "2027-01-01"
        let today = ISO8601DateFormatter().date(from: "2026-12-31T22:00:00Z")!
        let event: Payload = ["kind":"match","organization_id":owner,"id":"game #1","is_cancelled":false]
        func target(_ item: Payload) -> ClubAgenda.ResponseTarget? {
            ClubAgenda.ResponseTarget(Record(item),role:"coach",workspace:nil,filter:nil,offset:0)
        }
        precondition(ClubMatch.path(target(event)!) == "/api/mobile/calendar/match/game%20%231/workspace")
        var changed = event
        changed["kind"] = "training"
        precondition(ClubMatch.path(target(changed)!) == nil)
        changed = event
        changed["is_cancelled"] = true
        precondition(target(changed) == nil)

        func page(_ version: Int, _ present: [String]? = nil) -> Payload {
            let roster: [Payload] = (1...7).map { ["player_id":"p\($0)","name":"Αλέξης","number":$0] }
            let squad: [Payload] = (1...6).map { ["player_id":"p\($0)","assignment":$0 == 6 ? "reserve":"starter"] }
            let timing: Payload = ["settings_version":3,"duration_minutes":40,"players_on_field":5,
                                   "frozen":present != nil,"attendance_ids":present as Any? ?? NSNull()]
            return ["match_id":"fixture","organization_id":owner,"host_id":"group","mode":"grassroots",
                    "completed":false,"roster_stale":false,"state":"selected","version":version,
                    "roster":roster,"squad":squad,"timing":timing]
        }
        func sheet(_ raw: Payload, _ role: String = "coach") -> ClubMatch? {
            let bytes = try! JSONSerialization.data(withJSONObject:raw)
            let data = Record(try! JSONSerialization.jsonObject(with:bytes) as! Payload)
            return ClubMatch(data,id:"fixture",owner:owner,date:date,role:role)
        }
        var current = page(11)
        let m = sheet(current)!
        var marks: Set<String> = ["p1","p6"]
        let review = m.review(marks,actor:"coach-1",request:8,now:today)!
        precondition(m.squad[5].matches("αλεξης 6") && !m.squad[0].matches("6"))
        precondition(review.here.map(\.label) == ["1 · Αλέξης","6 · Αλέξης"])
        precondition(review.away.map(\.id) == ["p2","p3","p4","p5"])
        precondition(m.current(review,checked:marks,actor:"coach-1",request:8,now:today))
        precondition(!m.current(review,checked:marks,actor:"other",request:8,now:today))
        precondition(!m.current(review,checked:marks,actor:"coach-1",request:9,now:today))
        precondition(!sheet(current)!.current(review,checked:marks,actor:"coach-1",request:8,now:today))
        precondition(!m.current(review,checked:marks,actor:"coach-1",request:8,now:today.addingTimeInterval(-1)))
        marks.remove("p6")
        precondition(!m.current(review,checked:marks,actor:"coach-1",request:8,now:today) && review.ids.contains("p6"))
        precondition(m.review([],actor:"coach-1",request:8,now:today) == nil)
        precondition(m.review(["p7"],actor:"coach-1",request:8,now:today) == nil)
        precondition(m.canEdit(today) && !m.canEdit(today.addingTimeInterval(-1)))
        precondition(!m.confirmed && m.present.isEmpty && m.squad.count == 6 && !m.squad[5].starter)
        precondition(sheet(current,"management")?.canEdit(today) == false && sheet(current,"player") == nil)
        for key in ["organization_id","match_id"] {
            var mismatch = current
            mismatch[key] = "other"
            precondition(sheet(mismatch) == nil)
        }
        precondition(m.command([],now:today) == nil && m.command(["p7"],now:today) == nil)
        let ids: Set<String> = ["p1","p6"]
        precondition(m.command(ids,now:today.addingTimeInterval(86400)) == nil)
        let body = m.command(ids,now:today)!
        precondition(body.count == 3 && body["action"] as? String == "confirm_attendance" &&
                     body["expected_version"] as? Int == 11 && body["attendance_ids"] as? [String] == ["p1","p6"])
        let saved = sheet(page(12,["p6","p1"]))!
        precondition(saved.confirmed && m.accepts(saved,ids) && !saved.canEdit(today))
        precondition(saved.command(ids,now:today) == nil && !m.accepts(saved,["p1"]))
        precondition(!m.accepts(sheet(page(13,["p6","p1"]))!,ids))
        var moved = page(12,["p6","p1"])
        moved["host_id"] = "other"
        precondition(!m.accepts(sheet(moved)!,ids))
        for marks in [["p1","p1"],["p7"],[]] { precondition(sheet(page(12,marks)) == nil) }
        precondition(sheet(page(1000000))?.canEdit(today) == false)
        current["completed"] = true
        precondition(sheet(current)?.canEdit(today) == false)
        current["completed"] = false
        current["state"] = "draft"
        precondition(sheet(current)?.canEdit(today) == false)
        current["state"] = "selected"
        let empty: Payload = ["settings_version":NSNull(),"duration_minutes":NSNull(),
                              "players_on_field":NSNull(),"attendance_ids":NSNull(),"frozen":false]
        current["timing"] = empty
        precondition(sheet(current)?.canEdit(today) == false)
        current["roster_stale"] = true
        precondition(sheet(current) == nil)
        current["squad"] = []
        precondition(sheet(current)?.stale == true && sheet(current)?.canEdit(today) == false)
        current["version"] = true
        precondition(sheet(current) == nil)
        print("Club OS match attendance checks passed")
    }
}
