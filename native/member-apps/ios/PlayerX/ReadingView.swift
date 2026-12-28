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
        case .list(let lessons):
            heading("Διάβασε το παιχνίδι")
            if lessons.isEmpty {
                Text("Η σχολή δεν έχει ανοίξει ακόμη κάποια αγωνιστική φάση.")
            } else {
                Text("Παρατήρησε τρία σημεία και πάρε μια απόφαση. Η εξάσκηση δεν επηρεάζει τη βαθμολογία σου.")
            }
            ForEach(lessons,id:\.topic) { lesson in
                Divider()
                Text(lesson.category.heading + " · " + lesson.position).foregroundStyle(green)
                Text(lesson.title).font(.title3.bold()).accessibilityAddTraits(.isHeader)
                Text(lesson.objective)
                if let correct = lesson.lastCorrect, let reminder = lesson.reminder,
                   let review = lesson.reviewAt.flatMap(ReadingLesson.date) {
                    Text(correct ? "Τελευταία επιλογή · σωστή" : "Τελευταία επιλογή · δοκίμασε ξανά")
                    Text("Θυμήσου · " + reminder)
                    Text(lesson.reviewDue ? "Ώρα για επανάληψη" : "Επανάληψη · " + review).foregroundStyle(green)
                }
                action((lesson.attempts == 0 ? "Έναρξη · " : "Επανάληψη · ") + lesson.title) {
                    model.readingStep(.scan(lesson,0))
                }
            }
            action("Ανανέωση μαθημάτων") { model.readingList() }
        case .scan(let lesson, let index):
            observe(lesson,index)
        case .decide(let lesson):
            heading(lesson.title)
            Text(lesson.scene)
            ReadingPitch(lesson:lesson,focus:nil)
            ReadingChoices(lesson:lesson) { model.submitReading($0) }
            action("Παρατήρηση από την αρχή") { model.readingStep(.scan(lesson,0)) }
            descriptions(lesson)
            action("Όλες οι φάσεις") { model.readingList() }
        case .feedback(let lesson, let choice, let result):
            feedback(lesson,choice,result)
        }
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

    @ViewBuilder private func observe(_ lesson: ReadingLesson, _ index: Int) -> some View {
        let marker = lesson.scan[index]
        heading(lesson.title)
        Text("Παρατήρηση \(index+1) από 3 · \(lesson.position)").foregroundStyle(green)
        Text(lesson.scene)
        ReadingPitch(lesson:lesson,focus:marker.number)
        Text(marker.description(ball:lesson.ball)).font(.headline)
        Text(marker.cue)
        if index < 2 {
            action("Επόμενο σημείο",true) { model.readingStep(.scan(lesson,index+1)) }
        } else {
            action("Πάρε απόφαση",true) { model.readingStep(.decide(lesson)) }
        }
        if index > 0 {
            action("Προηγούμενο σημείο") { model.readingStep(.scan(lesson,index-1)) }
        }
        Text(lesson.term).foregroundStyle(green).font(.headline)
        Text(lesson.definition)
        descriptions(lesson)
        action("Όλες οι φάσεις") { model.readingList() }
    }

    @ViewBuilder private func feedback(_ lesson: ReadingLesson, _ choice: ReadingLesson.Choice,
                                       _ result: ReadingLesson.Feedback) -> some View {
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
        action("Όλες οι φάσεις",true) { model.readingList() }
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
