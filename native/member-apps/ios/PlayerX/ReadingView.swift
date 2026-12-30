import SwiftUI

@MainActor
struct ReadingView: View {
    @ObservedObject var model: MemberSession
    let step: ReadingPage
    private var filter: ReadingGuide.Filter { model.practiceFilter }
    private let green = Color(red:63/255,green:252/255,blue:16/255)

    @ViewBuilder var body: some View {
        switch step {
        case .waiting:
            if !model.busy {
                action("Ενημέρωση μαθημάτων", true) { model.retryPractice() }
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
            stage(lesson,"Απόφαση",index:lesson.scan.count + 1)
            Text(lesson.scene)
            PitchExplorer(lesson:lesson,guide:nil).id("\(lesson.topic)-\(lesson.revision)-decision")
            ReadingChoices(lesson:lesson) { model.submitReading($0) }
            if let previous = step.previousObservation {
                action("Τελευταίο σημείο") { model.readingStep(previous) }
            }
            action("Παρατήρηση από την αρχή") { model.readingStep(.scan(item,0)) }
            descriptions(lesson)
            action("Ο οδηγός μου") { model.readingStep(.tutor(item)) }
            action(model.practiceListTitle(item.position)) { model.readingList(item.position) }
        case .feedback(let item,let choice,let result): feedback(item,choice,result)
        }
    }

    @ViewBuilder private func positions(_ guide: ReadingGuide) -> some View {
        heading("Διάβασε το παιχνίδι")
        if guide.lessons.isEmpty {
            Text("Η σχολή δεν έχει ανοίξει ακόμη κάποια αγωνιστική φάση.")
        } else {
            let correct = guide.lessons.filter { $0.lastCorrect == true }.count
            let practice = guide.lessons.filter { $0.lastCorrect == false }.count
            let tried = correct + practice
            ProgressView(value:Double(tried),total:Double(guide.lessons.count)) {
                Text("Φάσεις που δοκίμασες · \(tried) από \(guide.lessons.count)").font(.headline)
            }.tint(green)
            if tried > 0 {
                Text("Τελευταίες επιλογές · \(correct) σωστές · \(practice) για εξάσκηση").foregroundStyle(.secondary)
            }
            Text("Προτάσεις ανά θέση").font(.title3.bold()).accessibilityAddTraits(.isHeader)
            ForEach(guide.tracks,id:\.position) { track in
                if let first = track.recommendation {
                    panel {
                        HStack(spacing:12) {
                            Image("px_"+track.position+".jpg").resizable().scaledToFill()
                                .frame(width:72,height:66,alignment:.top).clipShape(RoundedRectangle(cornerRadius:12))
                                .accessibilityHidden(true)
                            Text(track.title).font(.title3.bold()).accessibilityAddTraits(.isHeader)
                        }
                        Text(first.tip.priority.label).font(.subheadline.bold()).foregroundStyle(green)
                        Text(first.lesson.title)
                        ViewThatFits(in:.horizontal) {
                            HStack(spacing:8) { shortcuts(track,first).fixedSize(horizontal:true,vertical:false) }
                                .frame(maxWidth:.infinity)
                            VStack(spacing:8) { shortcuts(track,first) }
                        }
                    }
                }
            }
        }
        action("Ανανέωση μαθημάτων") { model.readingList() }
    }

    private func panel<V:View>(@ViewBuilder _ content: () -> V) -> some View {
        VStack(alignment:.leading,spacing:10,content:content)
            .frame(maxWidth:.infinity,alignment:.leading).padding(14)
            .background(Color(white:0.065),in:RoundedRectangle(cornerRadius:18))
            .overlay(RoundedRectangle(cornerRadius:18).stroke(Color(white:0.17)))
    }

    @ViewBuilder private func shortcuts(_ track: ReadingGuide.Track,_ first: ReadingGuide.Step) -> some View {
        action("Ξεκίνα",true) { model.startRecommended(track) }
            .accessibilityLabel("Ξεκίνα · "+track.title+" · "+first.lesson.title)
        let list = model.practiceListTitle(track.position)
        action(list) { model.readingStep(.track(track)) }
            .accessibilityLabel(list+" · "+track.title)
    }

    private var filters: some View {
        ForEach(ReadingGuide.Filter.allCases,id:\.self) { option in
            action(option.rawValue,filter == option) { model.choosePracticeFilter(option) }
                .accessibilityAddTraits(filter == option ? .isSelected : [])
        }
    }

    @ViewBuilder private func path(_ track: ReadingGuide.Track) -> some View {
        VStack(alignment:.leading,spacing:8) {
            Text("//  ΔΙΑΔΡΟΜΗ").font(.caption.bold()).foregroundStyle(green)
            heading(track.title)
            Text(track.focus).font(.subheadline)
        }.padding(.trailing,56).padding(16).frame(maxWidth:.infinity,minHeight:138,alignment:.leading)
            .background { FieldArt(name:track.position).overlay(Color.black.opacity(0.35)) }
            .clipShape(RoundedRectangle(cornerRadius:18))
        if track.steps.isEmpty {
            Text("Δεν υπάρχουν διαθέσιμες φάσεις.")
        } else {
            ViewThatFits(in:.horizontal) {
                HStack(spacing:6) { filters.fixedSize(horizontal:true,vertical:false) }.frame(maxWidth:.infinity)
                VStack(spacing:6) { filters }
            }
            let shown = track.steps.filter(filter.includes)
            if shown.isEmpty {
                Text(filter == .review ? "Δεν έχεις φάσεις για επανάληψη τώρα." :
                        "Δεν υπάρχουν βασικές φάσεις για αυτή τη θέση.")
            }
            ForEach(shown,id:\.lesson.topic) { item in
                if item == shown.first {
                    MemberFeature(overline:(item == track.recommendation ? "Πρόταση για σένα · " : "Πρώτη στη λίστα · ")+item.tip.priority.label,
                                  title:item.lesson.title,tint:green) { detail(item,first:true) }
                } else {
                    panel {
                        Text(item.tip.priority.label).font(.subheadline.bold()).foregroundStyle(green)
                        Text(item.lesson.title).font(.title3.bold()).accessibilityAddTraits(.isHeader)
                        detail(item,first:false)
                    }
                }
            }
        }
        action("Άλλη θέση") { model.readingList() }
    }

    @ViewBuilder private func detail(_ item: ReadingGuide.Step,first: Bool) -> some View {
        let lesson = item.lesson
        Text((item.tip.core ? "Βασική φάση" : "Εφαρμογή σε άλλη θέση") + " · " + lesson.category.heading)
            .foregroundStyle(.secondary)
        Text(lesson.objective)
        if let correct = lesson.lastCorrect, let reminder = lesson.reminder,
           let review = lesson.reviewAt.flatMap(ReadingLesson.date) {
            Text(correct ? "Τελευταία επιλογή · σωστή" : "Τελευταία επιλογή · δοκίμασε ξανά")
            Text("Θυμήσου · " + reminder)
            if !lesson.reviewDue { Text("Επανάληψη · " + review) }
        }
        if first { Text(item.tip.reason) }
        action(first ? "Ξεκίνα" : "Άνοιγμα",first) { model.readingStep(.tutor(item)) }
            .accessibilityLabel("Άνοιγμα · "+lesson.title)
    }

    @ViewBuilder private func tutor(_ item: ReadingGuide.Step) -> some View {
        VStack(alignment:.leading,spacing:10) {
            Text("//  "+item.tip.priority.label).font(.subheadline.bold()).foregroundStyle(green)
            Text(item.lesson.title).font(.title.bold()).accessibilityAddTraits(.isHeader).padding(.trailing,56)
            Text(item.lesson.objective).font(.callout).padding(.trailing,56)
            action("Παρατήρηση στο γήπεδο",true) { model.readingStep(.scan(item,0)) }
        }.padding(16).frame(maxWidth:.infinity,alignment:.leading)
            .background {
                FieldArt(name:item.position).overlay(LinearGradient(colors:[.black.opacity(0.8),.clear],
                                                                   startPoint:.leading,endPoint:.trailing))
            }.clipShape(RoundedRectangle(cornerRadius:18))
        Text("Ο οδηγός μου · "+item.lesson.position).font(.headline).foregroundStyle(green)
        ProgressView(value:1,total:Double(item.lesson.scan.count+3)).tint(green)
            .accessibilityLabel("Πορεία εξάσκησης")
        if let correct = item.lesson.lastCorrect, let reminder = item.lesson.reminder {
            panel {
                Text(correct ? "Το βρήκες την προηγούμενη φορά" : "Πριν δοκιμάσεις ξανά").foregroundStyle(green)
                Text(reminder)
            }
        }
        action("Ανάλυση δικού μου βίντεο") { model.readingStep(.video(item)) }
        conversation(item.lesson.term,item.lesson.definition)
        conversation("Γιατί αυτή η φάση;",item.tip.reason)
        conversation("Τι να προσέξω;",item.tip.observe)
        conversation("Τι να σκεφτώ πριν αποφασίσω;",item.tip.question)
        conversation("Τι δοκιμάζω στον αγώνα;",item.tip.challenge)
        action("Επιστροφή στη διαδρομή") { model.readingList(item.position) }
    }

    private func stage(_ lesson: ReadingLesson,_ title: String,index: Int) -> some View {
        let total = lesson.scan.count + 3
        return VStack(alignment:.leading,spacing:8) {
            Text(lesson.title).font(.title2.bold()).accessibilityAddTraits(.isHeader)
            Text(title+" · "+lesson.position).font(.headline).foregroundStyle(green)
            ProgressView(value:Double(index+1),total:Double(total)).tint(green)
                .accessibilityLabel("Πορεία εξάσκησης").accessibilityValue("Βήμα \(index+1) από \(total)")
        }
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

    private func descriptions(_ lesson: ReadingLesson) -> some View {
        DisclosureGroup {
            VStack(alignment:.leading,spacing:12) {
                ForEach(lesson.markers,id:\.number) { point in
                    Text(point.description(ball:lesson.ball) + " · " + point.cue).foregroundStyle(.secondary)
                }
            }.frame(maxWidth:.infinity,alignment:.leading)
        } label: { Label("Η φάση σε κείμενο",systemImage:"text.alignleft").font(.headline).frame(minHeight:48) }
    }

    @ViewBuilder private func fieldActions(_ index: Int, _ count: Int) -> some View {
        if let previous = step.previousObservation, let next = step.nextObservation {
            action(index == 0 ? "Ο οδηγός μου" : "Πίσω") { model.readingStep(previous) }
                .accessibilityLabel(index == 0 ? "Ο οδηγός μου" : "Προηγούμενο σημείο")
            action(index+1 == count ? "Πάρε απόφαση" : "Επόμενο σημείο",true) { model.readingStep(next) }
        }
    }

    @ViewBuilder private func observe(_ item: ReadingGuide.Step, _ index: Int) -> some View {
        let lesson = item.lesson
        let route = lesson.scan
        stage(lesson,"Παρατήρηση \(index+1) από \(route.count)",index:index+1)
        Text(lesson.scene)
        PitchExplorer(lesson:lesson,guide:route[index].number).id("\(lesson.topic)-\(lesson.revision)-\(index)")
        ViewThatFits(in:.horizontal) {
            HStack(spacing:8) { fieldActions(index,route.count).fixedSize(horizontal:true,vertical:false) }
                .frame(maxWidth:.infinity)
            VStack(spacing:8) { fieldActions(index,route.count) }
        }
        conversation(lesson.term,lesson.definition)
        descriptions(lesson)
        if index > 0 { action("Ο οδηγός μου") { model.readingStep(.tutor(item)) } }
        action(model.practiceListTitle(item.position)) { model.readingList(item.position) }
    }

    @ViewBuilder private func feedback(_ item: ReadingGuide.Step, _ choice: ReadingLesson.Choice,
                                       _ result: ReadingLesson.Feedback) -> some View {
        let lesson = item.lesson
        stage(lesson,result.correct ? "Σωστή επιλογή" : "Δες ξανά τη φάση",index:lesson.scan.count+2)
        Text("Επέλεξες · " + choice.label)
        Text(result.explanation).font(.headline)
        ReadingPitch(lesson:lesson,focus:result.target)
        if let point = lesson.markers.first(where: { $0.number == result.target }) {
            Text("Σημείο προσοχής · " + point.description(ball:lesson.ball))
        }
        ViewThatFits(in:.horizontal) {
            HStack(spacing:8) { followActions(item,correct:result.correct).fixedSize(horizontal:true,vertical:false) }
                .frame(maxWidth:.infinity)
            VStack(spacing:8) { followActions(item,correct:result.correct) }
        }
        panel {
            Text("Θυμήσου").font(.headline).foregroundStyle(green)
            Text(result.reminder)
            Text("Στον επόμενο αγώνα").font(.headline).foregroundStyle(green)
            Text(result.reflection)
            if let review = ReadingLesson.date(result.reviewAt) {
                Text(result.reviewDue ? "Ώρα για επανάληψη" : "Επανάληψη · " + review).foregroundStyle(.secondary)
            }
        }
        action("Η πρόοδός μου") { model.schoolLink(.progress) }
        action("Ενημέρωση διαδρομής") { model.readingList(item.position) }
    }
    @ViewBuilder private func followActions(_ item: ReadingGuide.Step,correct: Bool) -> some View {
        action("Άλλη φάση",correct) { model.afterPractice(item,again:false) }
        action("Δοκίμασε ξανά",!correct) { model.afterPractice(item,again:true) }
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
