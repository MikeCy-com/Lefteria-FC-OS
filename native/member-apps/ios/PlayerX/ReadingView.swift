import SwiftUI

@MainActor
struct ReadingView: View {
    @ObservedObject var model: MemberSession
    let step: ReadingPage
    private let green = Color(red:63/255,green:252/255,blue:16/255)

    @ViewBuilder var body: some View {
        switch step {
        case .waiting:
            if !model.busy {
                action("Ενημέρωση μαθημάτων", true) { model.readingList() }
            }
        case .list(let guide): positions(guide)
        case .track(let track): path(track)
        case .tutor(let item): tutor(item)
        case .video(let item):
            ReadingFilmView(film:model.film,step:item)
            action("Επιστροφή στη διαδρομή") { model.readingList(item.position) }
        case .scan(let item,let index): observe(item,index)
        case .decide(let item):
            let lesson = item.lesson
            heading(lesson.title)
            Text(lesson.scene)
            ReadingPitch(lesson:lesson,focus:nil)
            ReadingChoices(lesson:lesson) { model.submitReading($0) }
            action("Παρατήρηση από την αρχή") { model.readingStep(.scan(item,0)) }
            descriptions(lesson)
            action("Ο οδηγός μου") { model.readingStep(.tutor(item)) }
            action("Όλες οι φάσεις") { model.readingList(item.position) }
        case .feedback(let item,let choice,let result): feedback(item,choice,result)
        }
    }

    @ViewBuilder private func positions(_ guide: ReadingGuide) -> some View {
        heading("Διάβασε το παιχνίδι")
        if guide.lessons.isEmpty {
            Text("Η σχολή δεν έχει ανοίξει ακόμη κάποια αγωνιστική φάση.")
        } else {
            Text("Επίλεξε θέση. Η διαδρομή αλλάζει με τις επιλογές σου και τις επαναλήψεις που έφτασε η ώρα να κάνεις.")
            let strengths = guide.lessons.filter { $0.lastCorrect == true }.count
            let practice = guide.lessons.filter { $0.lastCorrect == false }.count
            if strengths + practice > 0 {
                Text("Οι τελευταίες επιλογές μου").foregroundStyle(green)
                Text("Σωστές · \(strengths)   Για εξάσκηση · \(practice)")
            }
            ForEach(guide.tracks,id:\.position) { track in
                Divider()
                Text(track.title).font(.title3.bold()).accessibilityAddTraits(.isHeader)
                Text(track.focus)
                action("Άνοιγμα · " + track.title) { model.readingStep(.track(track)) }
            }
        }
        action("Ανανέωση μαθημάτων") { model.readingList() }
    }

    @ViewBuilder private func path(_ track: ReadingGuide.Track) -> some View {
        heading(track.title)
        Text(track.focus)
        if track.steps.isEmpty { Text("Δεν υπάρχουν διαθέσιμες φάσεις.") }
        ForEach(track.steps.indices,id:\.self) { i in
            let item = track.steps[i]
            let lesson = item.lesson
            Divider()
            Text((i == 0 ? "Πρόταση για σένα" : "Φάση \(i+1)") + " · " + item.tip.priority.label)
                .foregroundStyle(green)
            Text(lesson.title).font(.title3.bold()).accessibilityAddTraits(.isHeader)
            Text((item.tip.core ? "Βασική φάση" : "Εφαρμογή σε άλλη θέση") + " · " + lesson.category.heading)
            Text(lesson.objective)
            if let correct = lesson.lastCorrect, let reminder = lesson.reminder,
               let review = lesson.reviewAt.flatMap(ReadingLesson.date) {
                Text(correct ? "Τελευταία επιλογή · σωστή" : "Τελευταία επιλογή · δοκίμασε ξανά")
                Text("Θυμήσου · " + reminder)
                if !lesson.reviewDue { Text("Επανάληψη · " + review) }
            }
            if i == 0 {
                Text(item.tip.reason)
                action("Ξεκίνα · " + lesson.title,true) { model.readingStep(.tutor(item)) }
                action("Αλλαγή θέσης") { model.readingList() }
            } else {
                action("Άνοιγμα · " + lesson.title) { model.readingStep(.tutor(item)) }
            }
        }
        action("Όλες οι θέσεις") { model.readingList() }
    }

    @ViewBuilder private func tutor(_ item: ReadingGuide.Step) -> some View {
        heading(item.lesson.title)
        Text("Ο οδηγός μου").font(.headline).foregroundStyle(green)
        if let correct = item.lesson.lastCorrect, let reminder = item.lesson.reminder {
            Text((correct ? "Στην τελευταία φάση επέλεξες σωστά. " :
                    "Στην τελευταία προσπάθεια δυσκολεύτηκες. ") + reminder)
        } else { Text(item.lesson.objective) }
        Text("Γιατί αυτή η φάση;").font(.headline)
        Text(item.tip.reason)
        action("Παρατήρηση στο γήπεδο",true) { model.readingStep(.scan(item,0)) }
        action("Ανάλυση δικού μου βίντεο") { model.readingStep(.video(item)) }
        conversation("Τι να προσέξω;",item.tip.observe)
        conversation("Τι να σκεφτώ πριν αποφασίσω;",item.tip.question)
        conversation("Τι δοκιμάζω στον αγώνα;",item.tip.challenge)
        action("Επιστροφή στη διαδρομή") { model.readingList(item.position) }
    }

    private func conversation(_ prompt: String,_ guidance: String) -> some View {
        DisclosureGroup {
            Text(guidance).frame(maxWidth:.infinity,alignment:.leading).padding(.vertical,8)
        } label: { Text(prompt).font(.headline).frame(minHeight:48) }
    }

    private func heading(_ title: String) -> some View {
        Text(title).font(.title.bold()).accessibilityAddTraits(.isHeader)
    }

    private func action(_ label: String, _ main: Bool = false, perform: @escaping () -> Void) -> some View {
        Button(action:perform) { Text(label) }.buttonStyle(MemberButton(primary:main))
    }

    @ViewBuilder private func descriptions(_ lesson: ReadingLesson) -> some View {
        Text("Η φάση σε κείμενο").font(.headline).accessibilityAddTraits(.isHeader)
        ForEach(lesson.markers,id:\.number) { point in
            Text(point.description(ball:lesson.ball) + " · " + point.cue).foregroundStyle(.secondary)
        }
    }

    @ViewBuilder private func observe(_ item: ReadingGuide.Step, _ index: Int) -> some View {
        let lesson = item.lesson
        let marker = lesson.scan[index]
        heading(lesson.title)
        Text("Παρατήρηση \(index+1) από 3 · \(lesson.position)").foregroundStyle(green)
        Text(lesson.scene)
        ReadingPitch(lesson:lesson,focus:marker.number)
        Text(marker.description(ball:lesson.ball)).font(.headline)
        Text(marker.cue)
        if index < 2 {
            action("Επόμενο σημείο",true) { model.readingStep(.scan(item,index+1)) }
        } else {
            action("Πάρε απόφαση",true) { model.readingStep(.decide(item)) }
        }
        if index > 0 {
            action("Προηγούμενο σημείο") { model.readingStep(.scan(item,index-1)) }
        }
        Text(lesson.term).foregroundStyle(green).font(.headline)
        Text(lesson.definition)
        descriptions(lesson)
        action("Ο οδηγός μου") { model.readingStep(.tutor(item)) }
        action("Όλες οι φάσεις") { model.readingList(item.position) }
    }

    @ViewBuilder private func feedback(_ item: ReadingGuide.Step, _ choice: ReadingLesson.Choice,
                                       _ result: ReadingLesson.Feedback) -> some View {
        let lesson = item.lesson
        heading(result.correct ? "Σωστή επιλογή" : "Δες ξανά τη φάση")
        Text("Επέλεξες · " + choice.label)
        Text(result.explanation).font(.headline)
        ReadingPitch(lesson:lesson,focus:result.target)
        if let point = lesson.markers.first(where: { $0.number == result.target }) {
            Text("Σημείο προσοχής · " + point.description(ball:lesson.ball))
        }
        Text("Θυμήσου").font(.headline).foregroundStyle(green)
        Text(result.reminder)
        Text("Στον επόμενο αγώνα").font(.headline)
        Text(result.reflection)
        if let review = ReadingLesson.date(result.reviewAt) {
            Text(result.reviewDue ? "Ώρα για επανάληψη" : "Επανάληψη · " + review).foregroundStyle(green)
        }
        Text(item.tip.challenge)
        action("Ενημέρωση διαδρομής",true) { model.readingList(item.position) }
    }
}

private struct ReadingChoices: View {
    let lesson: ReadingLesson
    let submit: (ReadingLesson.Choice) -> Void
    @State private var selected: ReadingLesson.Choice?

    var body: some View {
        Text(lesson.question).font(.headline).accessibilityAddTraits(.isHeader)
        ForEach(lesson.choices,id:\.id) { choice in
            Button { selected = choice } label: {
                Label(choice.label,systemImage:selected == choice ? "largecircle.fill.circle" : "circle")
                    .frame(maxWidth:.infinity,alignment:.leading)
            }
            .buttonStyle(MemberButton(primary:false))
            .accessibilityAddTraits(selected == choice ? .isSelected : [])
        }
        Button("Έλεγχος επιλογής") { if let selected { submit(selected) } }
            .buttonStyle(MemberButton(primary:true))
            .disabled(selected == nil)
            .opacity(selected == nil ? 0.5 : 1)
    }
}
