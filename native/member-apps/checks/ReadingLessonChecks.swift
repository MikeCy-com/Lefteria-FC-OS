import Foundation

@main
struct ReadingLessonChecks {
    static func main() throws {
        let markerData: [Payload] = [(8,"self"),(22,"teammate"),(11,"opponent"),(3,"space"),(17,"teammate")].map {
            ["number":$0.0,"kind":$0.1,"x":$0.0*4,"y":50,"label":"Σημείο","cue":"Κοίτα γύρω σου"]
        }
        let choices = ["a","b","c"].map { ["id":$0, "label":"Επιλογή " + $0] }
        let initial: Payload = [
            "topic":"example","category":"scan","title":"Φάση","position":"Μέσος","objective":"Αναγνώριση",
            "scene":"Υποδοχή","question":"Πού κοιτάς;","term":"Πίεση","definition":"Πλησιάζει αντίπαλος",
            "ball":22,"markers":markerData,"choices":choices,"revision":7,"version":1,"attempts":0,
            "last_correct":NSNull(),"reminder":NSNull(),"review_at":NSNull(),"review_due":false
        ]
        let observed = "2026-12-28T15:00:00.123456+00:00"
        var due = initial
        due["topic"] = "due"
        due["attempts"] = 1
        due["last_correct"] = false
        due["review_at"] = observed
        due["review_due"] = true
        due["reminder"] = "Δες την πίεση"
        let list = try ReadingLesson.catalogue(["lessons":[initial,due]])
        precondition(list.count == 2 && list[0].topic == "due" && list[0].lastCorrect == false)
        let item = list[1]
        precondition(item.scan.count == 3 && Set(item.scan.map(\.number)).count == 3)
        precondition(item.scan.contains(where: { $0.number == 22 && $0.description(ball:item.ball).contains("με την μπάλα") }))
        let body = try item.submission(item.choices[1])
        precondition(body.count == 5 && body["choice_id"] as? String == "b" &&
            body["expected_attempts"] as? Int == 0 && body["revision"] as? Int == 7)
        var result: Payload = [
            "topic":"example","attempts":1,"correct":false,"target":17,"review_at":observed,
            "review_due":false,"explanation":"Κοίτα ξανά","reminder":"Θυμήσου","reflection":"Τι είδες;"
        ]
        let feedback = try item.feedback(result)
        precondition(feedback.target == 17 && !feedback.correct)
        for (key,value) in ["target":1,"attempts":2] {
            var invalid = result
            invalid[key] = value
            precondition((try? item.feedback(invalid)) == nil)
        }
        result["topic"] = "other"
        precondition((try? item.feedback(result)) == nil)
        precondition((try? ReadingLesson.catalogue(["lessons":[initial,initial]])) == nil)
        for (key,value) in ["ball":3,"revision":0,"attempts":1] {
            var invalid = initial
            invalid[key] = value
            precondition((try? ReadingLesson.catalogue(["lessons":[invalid]])) == nil)
        }
        print("PlayerX reading, review order, sparse marker IDs, submission and stale feedback checks passed")
    }
}
