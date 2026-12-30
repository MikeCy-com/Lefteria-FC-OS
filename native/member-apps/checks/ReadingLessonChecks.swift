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
        let route = item.scan
        for width: CGFloat in [240,390,900] {
            let layout = ReadingLesson.PitchLayout(size:CGSize(width:width,height:width*2/3))
            for marker in item.markers {
                precondition(layout.hit(layout.center(marker),in:item) == marker)
            }
            let holder = item.markers.first(where:{ $0.number == item.ball })!
            precondition(layout.hit(layout.ballCenter(holder),in:item) == holder)
            precondition(layout.hit(.zero,in:item) == nil && layout.hit(CGPoint(x:-1,y:0),in:item) == nil)
            precondition(layout.hit(CGPoint(x:CGFloat.nan,y:0),in:item) == nil && item.scan == route)
        }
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
        let tip: Payload = ["topic":"example","version":1,"revision":7,"attempts":0,
            "priority":"new","core":true,"reason":"Στόχος","observe":"Κοίτα",
            "question":"Πού;","challenge":"Δοκίμασε","video_prompt":"Πάγωσε τη φάση"]
        func page(_ items: [Payload], _ steps: [Payload]) -> Payload {
            let tracks: [Payload] = ["goalkeeper","defender","midfielder","forward"].map {
                ["position":$0,"title":"Ακαδημία","focus":"Στόχος","steps":steps]
            }
            return ["lessons":items,"plan":["tracks":tracks]]
        }
        let plans = try ReadingGuide(page([initial],[tip]))
        let empty = try ReadingGuide(page([],[]))
        precondition(plans.tracks.count == 4 && empty.tracks.allSatisfy({ $0.steps.isEmpty }))
        let step = plans.tracks[0].steps[0]
        precondition(plans.contains(step))
        let first = ReadingPage.scan(step,0), middle = ReadingPage.scan(step,1), last = ReadingPage.scan(step,2)
        precondition(first.previousObservation == .tutor(step) && first.nextObservation == middle)
        precondition(middle.previousObservation == first && middle.nextObservation == last)
        precondition(last.previousObservation == middle && last.nextObservation == .decide(step))
        precondition(ReadingPage.decide(step).previousObservation == last)
        precondition(ReadingPage.decide(step).nextObservation == nil)
        precondition(ReadingPage.scan(step,-1).nextObservation == nil)
        precondition(ReadingPage.scan(step,3).previousObservation == nil)
        precondition(ReadingPage.waiting.previousObservation == nil && ReadingPage.waiting.nextObservation == nil)
        let answered = ReadingPage.feedback(step,item.choices[1],feedback)
        precondition(answered.previousObservation == nil && answered.nextObservation == nil)
        precondition(empty.tracks.allSatisfy { $0.recommendation == nil })
        var review = tip
        review["topic"] = "due"
        review["attempts"] = 1
        review["core"] = false
        review["priority"] = "due"
        // The catalogue is due-first. The server may choose a different order for each position.
        let mixed = try ReadingGuide(page([initial,due],[tip,review]))
        let savedFilter = ReadingGuide.Filter.review
        precondition(savedFilter.forPosition("forward",previous:"forward").listTitle == "Φάσεις για επανάληψη")
        precondition(savedFilter.forPosition("defender",previous:"forward") == .all)
        precondition(savedFilter.forPosition("forward",previous:nil).listTitle == "Όλες οι φάσεις")
        for track in mixed.tracks {
            precondition(track.recommendation?.lesson.topic == "example")
            precondition(track.recommendation?.position == track.position)
            precondition(track.steps.filter(ReadingGuide.Filter.all.includes) == track.steps)
            precondition(track.steps.filter(ReadingGuide.Filter.core.includes).map(\.lesson.topic) == ["example"])
            precondition(track.steps.filter(ReadingGuide.Filter.review.includes).map(\.lesson.topic) == ["due"])
        }
        var correctDue = due
        correctDue["last_correct"] = true
        let recalled = try ReadingGuide(page([correctDue],[review]))
        precondition(recalled.tracks.allSatisfy { $0.reviewCount == 1 && $0.steps.first?.lesson.lastCorrect == true })
        let follow = ReadingGuide.Follow(topic:"example",revision:7,version:1,again:false)
        let same = ReadingGuide.Follow(topic:"example",revision:7,version:1,again:true)
        let stale = ReadingGuide.Follow(topic:"example",revision:8,version:1,again:true)
        precondition(empty.tracks.allSatisfy { $0.reviewCount == 0 && $0.resolve(follow,filter:.all) == nil })
        precondition(plans.tracks.allSatisfy { $0.resolve(follow,filter:.all) == nil })
        for track in mixed.tracks {
            precondition(track.reviewCount == 1)
            precondition(track.resolve(follow,filter:.review)?.lesson.topic == "due")
            precondition(track.resolve(follow,filter:.core) == nil)
            precondition(track.resolve(same,filter:.all)?.lesson.topic == "example")
            precondition(track.resolve(stale,filter:.all) == nil)
        }
        review["priority"] = "retry"
        let retry = try ReadingGuide(page([initial,due],[review,tip]))
        precondition(retry.tracks[0].recommendation?.lesson.topic == "due")
        precondition(retry.tracks[0].steps.filter(ReadingGuide.Filter.review.includes).count == 1)
        precondition((try? ReadingGuide(page([initial],[]))) == nil)
        precondition((try? ReadingGuide(page([],[tip]))) == nil)
        for key in ["attempts","revision","version"] {
            var stale = tip
            stale[key] = 9
            precondition((try? ReadingGuide(page([initial],[stale]))) == nil)
        }
        var clip = FilmPoints(180)!
        precondition(clip.stops == [45,90,135] && FilmPoints(180.01) == nil && FilmPoints(0) == nil)
        precondition(!clip.mark(0,at:90) && !clip.mark(1,at:135) && !clip.mark(2,at:181))
        precondition(clip.mark(1,at:123.45) && clip.stops[1] == 123.45)
        let mp4 = Data([0,0,0,24,102,116,121,112,105,115,111,109])
        precondition(FilmPoints.mp4(bytes:FilmPoints.maxBytes,lead:mp4))
        precondition(!FilmPoints.mp4(bytes:FilmPoints.maxBytes+1,lead:mp4))
        precondition(!FilmPoints.mp4(bytes:512,lead:Data(repeating:0,count:12)))
        print("PlayerX reading, guided positions, stale feedback, MP4 limits and pause points passed")
    }
}
