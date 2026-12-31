import SwiftUI
import UniformTypeIdentifiers
import UIKit

private let lime = Color(red:0.64,green:1,blue:0.18)
private let surface = Color(red:0.09,green:0.105,blue:0.10)

private struct SchoolAction: ButtonStyle {
    let primary: Bool
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.subheadline.bold()).multilineTextAlignment(.center)
            .frame(maxWidth:.infinity,minHeight:46).padding(.horizontal,10)
            .foregroundStyle(primary ? Color.black : Color.white)
            .background(primary ? lime : Color.white.opacity(0.10),in:RoundedRectangle(cornerRadius:15))
            .opacity(configuration.isPressed ? 0.65 : 1)
    }
}

struct FieldArt: View {
    let name: String
    var body: some View {
        GeometryReader { geo in
            Image("px_"+name+".jpg").resizable().scaledToFill()
                .frame(width:geo.size.width,height:geo.size.height,alignment:.top)
                .clipped()
                .overlay(LinearGradient(colors:[.clear,.black.opacity(0.88)],startPoint:.top,endPoint:.bottom))
        }.accessibilityHidden(true)
    }
}

struct JourneyIntro: View {
    let title, detail: String
    var body: some View {
        VStack(alignment:.leading,spacing:9) {
            Text("//  ΣΧΟΛΗ").font(.caption.bold()).foregroundStyle(lime)
            Text(title).font(.title.bold()).accessibilityAddTraits(.isHeader)
            Text(detail).font(.body.weight(.medium)).fixedSize(horizontal:false,vertical:true)
        }.padding(17).shadow(radius:4).frame(maxWidth:.infinity,minHeight:165,alignment:.leading)
            .background {
                FieldArt(name:"midfielder").overlay(LinearGradient(colors:[.black.opacity(0.86),.black.opacity(0.22)],
                                                                   startPoint:.leading,endPoint:.trailing))
            }.clipShape(RoundedRectangle(cornerRadius:18))
    }
}

private struct JourneyHero: View {
    @ObservedObject var model: MemberSession
    let plan: PlayerProgress.Journey?
    let first, home: Bool
    @Environment(\.dynamicTypeSize) private var type
    private var practice: Bool {
        guard let plan else { return false }
        return plan.waiting && !plan.schedule.isEmpty
    }
    private var action: String {
        guard let plan else { return first ? "Δες τη σχολή" : "Άνοιγμα διαδρομής" }
        switch plan.stage {
        case .read: return "Διάβασε το μάθημα"
        case .test: return "Πήγαινε στο τεστ"
        case .checkNext: return "Άνοιξε τη διαδρομή"
        default: return practice ? "Πάμε για εξάσκηση" : "Έλεγχος διαθεσιμότητας"
        }
    }
    private var photo: String {
        switch plan?.step {
        case 0: return "defender"
        case 2: return "midfielder"
        default: return "forward"
        }
    }
    private func step(_ i: Int, _ current: Int) -> some View {
        let done = i < current, active = i == current
        let label = ["Μάθημα","Τεστ","Συνέχεια"][i]
        return HStack(spacing:5) {
            Text(done ? "✓" : String(i+1)).font(.caption.bold()).padding(4).frame(minWidth:23,minHeight:23)
                .foregroundStyle(done ? Color.black : active ? lime : Color.gray)
                .background(done ? lime : Color.clear,in:Circle())
                .overlay(Circle().stroke(i <= current ? lime : Color.gray))
            Text(label).font(.footnote.weight(active ? .bold : .medium))
                .foregroundStyle(Color.white.opacity(active ? 1 : 0.76))
        }
        .accessibilityElement(children:.ignore)
        .accessibilityLabel(label+(done ? " · ολοκληρώθηκε" : active ? " · τρέχον βήμα" : ""))
    }
    private func steps(_ current: Int) -> some View {
        ViewThatFits(in:.horizontal) {
            HStack(spacing:6) {
                ForEach(0..<3,id:\.self) { i in
                    if i > 0 {
                        Rectangle().fill(i <= current ? lime.opacity(0.65) : Color.gray.opacity(0.5))
                            .frame(minWidth:10,idealWidth:14,maxWidth:.infinity).frame(height:2)
                    }
                    step(i,current).fixedSize()
                }
            }
            VStack(alignment:.leading,spacing:5) {
                ForEach(0..<3,id:\.self) { i in step(i,current) }
            }
        }.padding(13)
    }
    var body: some View {
        VStack(alignment:.leading,spacing:0) {
            VStack(alignment:.leading,spacing:9) {
                Text("//  "+(plan?.heading ?? "ΣΧΟΛΗ")).font(.caption.bold()).foregroundStyle(lime)
                let title = plan?.title ?? (first ? "Το πρώτο σου μάθημα" : "Η διαδρομή μου")
                Text(title).font(.title.bold()).accessibilityAddTraits(.isHeader)
                    .padding(.trailing,type >= .xxLarge || title.count > 42 ? 0 : 55).shadow(radius:4)
                if let plan, plan.step > 0 {
                    Text(plan.result.isEmpty ? "✓  Ολοκλήρωσες το μάθημα" : "✓  "+plan.result)
                        .font(.subheadline.bold()).foregroundStyle(lime).shadow(radius:4)
                    if home { JourneyTiming(plan:plan) }
                }
                if home {
                    Button(action+"   →") { model.schoolLink(practice ? .practice : .journey) }
                        .buttonStyle(SchoolAction(primary:true))
                }
            }
            .padding(17).frame(maxWidth:.infinity,minHeight:165,alignment:.leading)
            .background {
                FieldArt(name:photo).overlay(LinearGradient(colors:[.black.opacity(0.86),.black.opacity(0.12)],
                                                           startPoint:.leading,endPoint:.trailing))
            }.clipShape(RoundedRectangle(cornerRadius:18))
            if home && practice {
                Button("Η διαδρομή μου   ›") { model.schoolLink(.journey) }
                    .buttonStyle(SchoolAction(primary:false)).padding(.top,8)
            }
            if let plan { steps(plan.step) }
        }
        .background(surface,in:RoundedRectangle(cornerRadius:21))
        .overlay(RoundedRectangle(cornerRadius:21).stroke(Color.white.opacity(0.09)))
    }
}

private struct JourneyTiming: View {
    let plan: PlayerProgress.Journey
    var body: some View {
        Text(plan.message).font(.subheadline.bold()).shadow(radius:4)
        if !plan.schedule.isEmpty {
            Text(plan.schedule+"  (ώρα Κύπρου)").font(.subheadline.bold()).monospacedDigit()
                .foregroundStyle(Color(red:1,green:0.83,blue:0.47)).shadow(radius:4)
        }
    }
}

struct SchoolUnit: View {
    @ObservedObject var model: MemberSession
    let plan: PlayerProgress.Journey
    @State private var reread = false
    private var lesson: some View {
        VStack(alignment:.leading,spacing:10) {
            Text("ΣΤΟΧΟΣ").font(.caption.bold()).foregroundStyle(lime)
            Text(plan.objective).font(.headline)
            Divider()
            Text(plan.body).font(.body).lineSpacing(5).fixedSize(horizontal:false,vertical:true)
        }.padding(16).frame(maxWidth:.infinity,alignment:.leading)
            .background(surface,in:RoundedRectangle(cornerRadius:17))
    }
    private var nextStep: some View {
        VStack(alignment:.leading,spacing:10) {
            JourneyTiming(plan:plan)
            if plan.waiting {
                Text(plan.schedule.isEmpty ? "Πάτησε Ανανέωση για νέο έλεγχο." :
                        "Μέχρι τότε, δοκίμασε μια φάση στη θέση σου.").font(.subheadline).foregroundStyle(.secondary)
            }
            if plan.stage == .test {
                Button("Έναρξη αξιολόγησης") { model.delivery("assessment") }.buttonStyle(SchoolAction(primary:true))
            } else if plan.stage == .checkNext {
                Button("Έλεγχος επόμενης ενότητας") { model.delivery("advance") }.buttonStyle(SchoolAction(primary:true))
            }
            Button("Εξάσκηση ανά θέση") { model.schoolLink(.practice) }.buttonStyle(SchoolAction(primary:plan.waiting))
        }.padding(15).background(surface,in:RoundedRectangle(cornerRadius:17))
    }
    var body: some View {
        VStack(alignment:.leading,spacing:12) {
            JourneyHero(model:model,plan:plan,first:false,home:false)
            if plan.step == 1 && model.result.flag("quiz_reminder") {
                Text("Έχεις μια αξιολόγηση σε εκκρεμότητα.").foregroundStyle(lime)
            } else if plan.stage == .test && model.result.flag("quiz_ready_notice") {
                Text("Η αξιολόγησή σου είναι διαθέσιμη.").foregroundStyle(lime)
            } else if plan.stage == .read && model.result.flag("lesson_ready_notice") {
                Text("Το νέο σου μάθημα είναι διαθέσιμο.").foregroundStyle(lime)
            }
            if plan.stage == .read {
                lesson
                Button("Ολοκλήρωση μαθήματος") { model.delivery("complete") }.buttonStyle(SchoolAction(primary:true))
            } else {
                nextStep
                DisclosureGroup("Δες ξανά το μάθημα",isExpanded:$reread) {
                    if reread { lesson }
                }.padding(.vertical,10)
            }
        }
    }
}

struct SchoolPanel: View {
    @ObservedObject var model: MemberSession
    @State private var shelf = PlayerProgress.Shelf.all
    @State private var weeklySource: MemberSession.MenuSource?
    @Environment(\.dynamicTypeSize) private var largeType
    private let gold = Color(red:1,green:0.83,blue:0.47)
    var body: some View {
        switch model.screen {
        case .home, .subscription: home
        case .awards: album
        case .progress: progress
        default: EmptyView()
        }
    }

    private func link(_ title: String, _ symbol: String, _ route: MemberNavigation.Route) -> some View {
        Button { model.schoolLink(route) } label: {
            HStack {
                Image(systemName:symbol).foregroundStyle(lime)
                Text(title).multilineTextAlignment(.leading)
                Spacer()
                Image(systemName:"chevron.right").font(.caption)
            }.font(.subheadline.bold()).padding(.horizontal,15).frame(minHeight:54)
                .background(surface,in:RoundedRectangle(cornerRadius:16))
        }.buttonStyle(.plain)
    }

    private var home: some View {
        VStack(alignment:.leading,spacing:15) {
            let first = String(model.name.split(separator:" ").first ?? "")
                .replacingOccurrences(of:"(?<=[οηα])ς$",with:"",options:.regularExpression)
            (Text(first.isEmpty ? "Πάμε για μπάλα!" : "Πάμε, ")+Text(first.isEmpty ? "" : first+"!").foregroundColor(lime))
                .font(.title.bold()).accessibilityAddTraits(.isHeader)
            let preview = model.learningPreview
            JourneyHero(model:model,plan:preview.flatMap { PlayerProgress.journey($0.values) },
                        first:preview?["status"] == "not_started",home:true)
            if let data = model.collection, let award = data.goal ?? data.items.last {
                Button { model.schoolLink(.awards) } label: { badge(award) }.buttonStyle(.plain)
            } else if model.awardsFinished {
                link("Η συλλογή μου","trophy",.awards)
            } else { ProgressView("Φορτώνουμε τη συλλογή σου…") }
            Button {
                guard let source = model.openMenu(), source.section == .home else { return }
                weeklySource = source
            } label: {
                HStack(spacing:12) {
                    VStack(alignment:.leading,spacing:4) {
                        Text("PLAYERX  /  UNITY").font(.caption.bold()).foregroundStyle(lime)
                        Text("Άσκηση εβδομάδας").font(.headline)
                        Text("Δες την αποστολή σου και παίξε στο γήπεδο.")
                            .font(.subheadline).foregroundStyle(.secondary)
                    }.multilineTextAlignment(.leading)
                    Spacer(minLength:0)
                    Image(systemName:"chevron.right").foregroundStyle(lime)
                }.padding(15).background(surface,in:RoundedRectangle(cornerRadius:17))
            }.buttonStyle(.plain)
            .sheet(item:$weeklySource) { source in
                WeeklyExercise(model:model,source:source)
            }
            if let position = model.lastPosition {
                Text("Συνέχισε την εξάσκηση · "+position.label).font(.headline)
                Button("Προτεινόμενη φάση") { model.resumePractice(.next) }.buttonStyle(SchoolAction(primary:false))
                Button(model.practiceListTitle(position.rawValue)) { model.resumePractice(.track) }
                    .buttonStyle(SchoolAction(primary:false))
            }
            Text("Εξάσκηση ανά θέση").font(.title3.bold()).accessibilityAddTraits(.isHeader)
            LazyVGrid(columns:[GridItem(.adaptive(minimum:143,maximum:400),spacing:10)],spacing:10) {
                ForEach(MemberNavigation.Position.allCases,id:\.self) { position in
                    Button {
                        guard let source = model.openMenu(), source.section == .home else { return }
                        model.openTask(.position(position),from:source)
                    } label: {
                        Text(position.label).font(.subheadline.bold()).shadow(radius:3).padding(10)
                            .frame(maxWidth:.infinity,minHeight:112,alignment:.bottomLeading)
                            .background { FieldArt(name:position.rawValue) }
                            .clipShape(RoundedRectangle(cornerRadius:16))
                    }.buttonStyle(.plain)
                }
            }
            link(model.external ? "Επόμενο μάθημα" : "Τάξεις και εβδομαδιαίο κουίζ","books.vertical",model.external ? .lesson : .classes)
            link("Καθοδήγηση και βίντεο ανά θέση","video",.practice)
        }
    }

    private func badge(_ item: PlayerProgress.Award) -> some View {
        HStack(spacing:12) {
            Image("px_"+item.id).resizable().scaledToFit().frame(width:72)
                .accessibilityHidden(true)
            VStack(alignment:.leading,spacing:4) {
                Text(item.earned ? "ΠΛΗΡΗΣ ΣΥΛΛΟΓΗ" : "ΕΠΟΜΕΝΟ ΒΡΑΒΕΙΟ")
                    .font(.caption2.bold()).foregroundStyle(.yellow)
                Text(item.title).font(.headline)
                if item.earned {
                    Label("7 / 7",systemImage:"checkmark.circle.fill")
                        .font(.caption).foregroundStyle(lime)
                } else {
                    HStack {
                        ProgressView(value:Double(item.progress),total:Double(item.target)).tint(.yellow)
                        Text("\(item.progress) / \(item.target)").font(.caption.bold())
                    }
                }
            }.frame(maxWidth:.infinity,alignment:.leading)
            Image(systemName:"chevron.right")
                .font(.caption).foregroundStyle(.secondary)
        }.multilineTextAlignment(.leading).padding(11)
            .background(Color.yellow.opacity(0.09),in:RoundedRectangle(cornerRadius:17))
    }

    @ViewBuilder private var album: some View {
        Text("Τα βραβεία μου").font(.title.bold()).accessibilityAddTraits(.isHeader)
        if let data = model.collection {
            VStack(alignment:.leading,spacing:9) {
                Text(data.earned == 7 ? "ΠΛΗΡΗΣ ΣΥΛΛΟΓΗ" : "Η ΣΥΛΛΟΓΗ ΜΟΥ")
                    .font(.caption.bold()).foregroundStyle(gold)
                Text("\(data.earned) / 7").font(.largeTitle.bold())
                Text("Μαθήματα  \(data.section(.earned,iq:false).count) / 4    ·    Football IQ  \(data.section(.earned,iq:true).count) / 3")
                    .font(.subheadline.bold()).shadow(color:.black,radius:3)
                HStack(spacing:4) {
                    ForEach(0..<7,id:\.self) { i in
                        Capsule().fill(i < data.earned ? gold : Color.white.opacity(0.35)).frame(height:5)
                    }
                }.accessibilityHidden(true)
            }.padding(17).frame(maxWidth:.infinity,alignment:.leading)
                .background { FieldArt(name:"forward").overlay(LinearGradient(colors:[.black.opacity(0.75),.clear],
                                                                          startPoint:.leading,endPoint:.trailing)) }
                .clipShape(RoundedRectangle(cornerRadius:18))
            celebrations
            ViewThatFits(in:.horizontal) {
                HStack(spacing:6) { filters.fixedSize(horizontal:true,vertical:false) }
                    .frame(maxWidth:.infinity)
                VStack(spacing:6) { filters }
            }
            let lessons = data.section(shelf,iq:false)
            let intelligence = data.section(shelf,iq:true)
            if lessons.isEmpty && intelligence.isEmpty {
                VStack(alignment:.leading,spacing:12) {
                    Text(shelf == .goals ? "Τα κέρδισες όλα!" : "Εδώ θα μπουν τα βραβεία σου.").font(.headline)
                    Button("Δες όλα τα βραβεία") { shelf = .all }.buttonStyle(SchoolAction(primary:true))
                }.padding().background(surface,in:RoundedRectangle(cornerRadius:18))
            } else {
                group(lessons,iq:false,data:data)
                group(intelligence,iq:true,data:data)
            }
        } else if model.awardsFinished { Text("Η συλλογή δεν είναι διαθέσιμη.") }
        else { ProgressView("Φορτώνουμε τη συλλογή σου…") }
        if model.awardsFinished { link("Ανανέωση συλλογής","arrow.clockwise",.awards) }
    }
    @ViewBuilder private var celebrations: some View {
        if let waiting = model.awardInbox {
            if let item = waiting.first {
                Button { model.replayAward(item.id) } label: {
                    HStack(spacing:10) {
                        Image("px_"+item.id).resizable().scaledToFit().frame(width:49).accessibilityHidden(true)
                        VStack(alignment:.leading,spacing:4) {
                            Text(waiting.count == 1 ? "1 νέο βραβείο" : "\(waiting.count) νέα βραβεία")
                                .font(.headline).foregroundStyle(gold)
                            Text(item.title).font(.subheadline)
                        }.frame(maxWidth:.infinity,alignment:.leading)
                        Image(systemName:"chevron.right").foregroundStyle(gold).accessibilityHidden(true)
                    }.padding(12).background(gold.opacity(0.12),in:RoundedRectangle(cornerRadius:16))
                        .overlay(RoundedRectangle(cornerRadius:16).stroke(gold.opacity(0.30)))
                }.buttonStyle(.plain)
            }
        } else if model.inboxFinished {
            Text("Έλεγξε ξανά αν υπάρχουν νέα βραβεία.").font(.subheadline)
            link("Έλεγχος βραβείων","arrow.clockwise",.awards)
        } else { ProgressView("Έλεγχος για νέα βραβεία…") }
    }

    private var filters: some View {
        ForEach(PlayerProgress.Shelf.allCases,id:\.rawValue) { option in
            Button(option.rawValue) { shelf = option }
                .buttonStyle(SchoolAction(primary:option == shelf))
                .accessibilityAddTraits(option == shelf ? .isSelected : [])
        }
    }

    @ViewBuilder private func group(_ items: [PlayerProgress.Award],iq: Bool,data: PlayerProgress) -> some View {
        if !items.isEmpty {
            HStack {
                Text(iq ? "Football IQ" : "Μαθήματα").font(.title3.bold()).accessibilityAddTraits(.isHeader)
                Spacer()
                let score = "\(data.section(.earned,iq:iq).count) / \(data.section(.all,iq:iq).count)"
                Text(score).font(.subheadline.bold()).foregroundStyle(gold).accessibilityLabel("Κερδισμένα · "+score)
            }
            let columns = largeType.isAccessibilitySize || largeType >= .xxLarge ? 1 : min(items.count,2)
            LazyVGrid(columns:Array(repeating:GridItem(.flexible(),spacing:10),count:columns),spacing:10) {
                ForEach(items) { item in
                    Button { model.inspectAward(item.id) } label: {
                        VStack(spacing:6) {
                            Image("px_"+item.id).resizable().scaledToFit().frame(height:82)
                                .saturation(item.earned ? 1 : 0).opacity(item.earned ? 1 : 0.62)
                                .accessibilityHidden(true)
                            Text(item.title).font(.subheadline.bold()).fixedSize(horizontal:false,vertical:true)
                            if item.earned {
                                Label(item.status,systemImage:"checkmark").font(.caption.bold()).foregroundStyle(lime)
                            } else {
                                Text("\(item.progress) / \(item.target) · \(item.status)").font(.caption)
                                    .foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
                                ProgressView(value:Double(item.progress),total:Double(item.target)).tint(gold)
                            }
                        }.multilineTextAlignment(.center).padding(11)
                            .frame(maxWidth:.infinity,maxHeight:.infinity)
                            .background(item.earned ? gold.opacity(0.10) : surface,in:RoundedRectangle(cornerRadius:17))
                            .overlay(RoundedRectangle(cornerRadius:17).stroke(item.earned ? gold.opacity(0.25) : Color.white.opacity(0.10)))
                    }.buttonStyle(.plain)
                        .accessibilityLabel("\(item.title) · \(item.status) · \(item.progress) / \(item.target)")
                }
            }
        }
    }


    private func bar(_ label: String, _ amount: Int) -> some View {
        ProgressView(value:Double(amount),total:100) {
            Text(label+"  ·  \(amount)%").font(.subheadline.bold())
        }.tint(lime)
    }
    private var reviewGrid: some View {
        LazyVGrid(columns:[GridItem(.adaptive(minimum:143),spacing:10)],spacing:10) {
            ForEach(MemberNavigation.Position.allCases,id:\.self) { position in
                if let count = model.reviews[position.rawValue] {
                    Button { model.reviewPractice(position) } label: {
                        VStack(alignment:.leading,spacing:4) {
                            Text(position.label).font(.subheadline.bold())
                            Text(count == 0 ? "Όλες οι φάσεις" : "\(count) για επανάληψη")
                                .font(.caption.bold()).foregroundStyle(count > 0 ? lime : Color.white)
                        }.multilineTextAlignment(.leading).shadow(radius:4).padding(10)
                            .frame(maxWidth:.infinity,minHeight:116,alignment:.bottomLeading)
                            .background { FieldArt(name:position.rawValue) }
                            .clipShape(RoundedRectangle(cornerRadius:16))
                    }.buttonStyle(.plain)
                }
            }
        }
    }

    @ViewBuilder private var progress: some View {
        Text("Η πρόοδός μου").font(.title.bold()).accessibilityAddTraits(.isHeader)
        Text("Εξάσκηση ανά θέση").font(.title3.bold())
        if let stats = model.trainingStats {
            if stats.count > 0 {
                ProgressView(value:Double(stats.tried),total:Double(stats.count)) {
                    Text("Δοκίμασες \(stats.tried) από \(stats.count) φάσεις")
                }.tint(lime)
                if stats.tried > 0 { Text("Τελευταίες επιλογές · \(stats.good) σωστές σε \(stats.tried) φάσεις") }
                if model.reviews.values.contains(where:{ $0 > 0 }) {
                    Text("Επανάληψη ανά θέση").font(.headline).accessibilityAddTraits(.isHeader)
                    Text("Η ίδια φάση μπορεί να εμφανίζεται σε περισσότερες θέσεις.")
                        .font(.subheadline).foregroundStyle(.secondary)
                    reviewGrid
                } else { Text("Δεν έχεις φάσεις για επανάληψη τώρα.").font(.subheadline) }
            } else { Text("Δεν υπάρχουν ακόμη διαθέσιμες φάσεις.") }
        } else if model.guideFinished { Text("Η εξάσκηση δεν είναι διαθέσιμη.") }
        else { ProgressView() }
        link("Πήγαινε στο γήπεδο","soccerball",.practice)
        Text("Football IQ · 30 ημέρες").font(.title3.bold()).accessibilityAddTraits(.isHeader)
        Text("Μόνο επαληθευμένες προσπάθειες πάσας. Κάθε έκδοση της άσκησης εμφανίζεται ξεχωριστά.")
            .font(.subheadline).foregroundStyle(.secondary)
        if let rows = model.history {
            if rows.isEmpty { Text("Δεν υπάρχουν ακόμη καταγεγραμμένες προσπάθειες.") }
            ForEach(Array(rows.enumerated()),id:\.element.id) { index,item in
                VStack(alignment:.leading,spacing:10) {
                    Text("Άσκηση \(index+1) · \(item.runs) προσπάθειες").font(.headline)
                    Text("\(item.received) / \(item.opportunities) πάσες έφτασαν στον συμπαίκτη.")
                    if let decision = item.decision, let execution = item.execution {
                        bar("Απόφαση",decision)
                        bar("Εκτέλεση",execution)
                    } else { Text("Για ποσοστά χρειάζονται 2 προσπάθειες και 5 ευκαιρίες πάσας.") }
                }.padding().frame(maxWidth:.infinity,alignment:.leading)
                    .background(surface,in:RoundedRectangle(cornerRadius:17))
            }
        } else if model.historyFinished { Text("Το ιστορικό δεν είναι διαθέσιμο.") }
        else { ProgressView() }
        link("Η συλλογή μου","trophy",.awards)
        if model.historyFinished && model.guideFinished {
            link("Ανανέωση προόδου","arrow.clockwise",.progress)
        }
    }
}

struct AssessmentResult: View {
    @ObservedObject var model: MemberSession
    let grade: PlayerProgress.Assessment
    @State private var missedOnly = false
    @State private var selection: PlayerProgress.Decision?
    @Environment(\.dynamicTypeSize) private var fontSize
    private let gold = Color(red:1,green:0.83,blue:0.47)
    private var visible: [PlayerProgress.Decision] { grade.review(missedOnly) }
    var body: some View {
        VStack(alignment:.leading,spacing:14) {
            banner
            if grade.decisions.isEmpty {
                Text("Δεν υπάρχουν αναλυτικές εξηγήσεις για αυτή την αξιολόγηση.").foregroundStyle(.secondary)
            } else {
                Text("Οι απαντήσεις μου").font(.title3.bold()).accessibilityAddTraits(.isHeader)
                if grade.score != grade.total {
                    let layout = fontSize.isAccessibilitySize ? AnyLayout(VStackLayout()) : AnyLayout(HStackLayout())
                    layout {
                        filter("Όλες (\(grade.total))",false)
                        filter("Επανάληψη (\(grade.total-grade.score))",true)
                    }
                }
                ForEach(visible) { item in
                    Button { selection = item } label: { row(item) }
                        .buttonStyle(.plain).accessibilityHint("Εξήγηση")
                }
            }
        }
        .sheet(item:$selection) { item in
            if model.assessment?.id == grade.id, let index = visible.firstIndex(where:{ $0.id == item.id }) {
                DecisionReview(items:visible,start:index)
                    .presentationDetents([.medium,.large]).presentationDragIndicator(.visible)
            }
        }
    }

    private var banner: some View {
        VStack(alignment:.leading,spacing:6) {
            Text(grade.score == grade.total ? "ΟΛΑ ΣΩΣΤΑ!" : "ΤΟ ΣΚΟΡ ΣΟΥ").font(.caption.bold()).foregroundStyle(lime)
            Text("\(grade.score) / \(grade.total)").font(.largeTitle.bold())
                .accessibilityLabel("\(grade.score) από \(grade.total)")
            Text("σωστές απαντήσεις").font(.headline)
            Button("Η διαδρομή μου   →") { model.schoolLink(.journey) }
                .buttonStyle(SchoolAction(primary:true)).frame(maxWidth:210).padding(.top,5)
        }.padding(17).frame(maxWidth:.infinity,alignment:.leading)
            .background {
                FieldArt(name:"midfielder").overlay(LinearGradient(colors:[.black.opacity(0.85),.clear],
                                                                   startPoint:.leading,endPoint:.trailing))
            }.clipShape(RoundedRectangle(cornerRadius:20))
    }
    private func filter(_ title: String,_ missed: Bool) -> some View {
        Button(title) { missedOnly = missed }
            .buttonStyle(SchoolAction(primary:missedOnly == missed))
            .accessibilityAddTraits(missedOnly == missed ? .isSelected : [])
    }
    private func row(_ item: PlayerProgress.Decision) -> some View {
        let color = item.correct ? lime : gold
        return HStack(spacing:12) {
            Image(systemName:item.correct ? "checkmark" : "arrow.clockwise")
                .font(.headline).foregroundStyle(color).frame(width:40,height:40)
                .background(color.opacity(0.11),in:Circle()).accessibilityHidden(true)
            VStack(alignment:.leading,spacing:6) {
                Text("Ερώτηση \(item.id)  ·  "+(item.correct ? "Σωστά" : "Δες ξανά"))
                    .font(.subheadline.bold()).foregroundStyle(color)
                Text(item.prompt).font(.headline).fixedSize(horizontal:false,vertical:true)
            }.multilineTextAlignment(.leading)
            Spacer(minLength:0)
            Image(systemName:"chevron.right").foregroundStyle(.secondary).accessibilityHidden(true)
        }.padding(13).background(item.correct ? surface : Color(red:0.13,green:0.12,blue:0.09),
                                 in:RoundedRectangle(cornerRadius:16))
        .overlay(RoundedRectangle(cornerRadius:16).stroke(color.opacity(0.18)))
        .contentShape(Rectangle())
    }
}

private struct DecisionReview: View {
    let items: [PlayerProgress.Decision]
    @State private var index: Int
    @Environment(\.dismiss) private var dismiss
    @Environment(\.dynamicTypeSize) private var fontSize
    @AccessibilityFocusState private var focused: Bool
    init(items: [PlayerProgress.Decision],start: Int) {
        self.items = items
        _index = State(initialValue:start)
    }
    var body: some View {
        let item = items[index]
        let color = item.correct ? lime : Color(red:1,green:0.83,blue:0.47)
        ScrollView {
            VStack(alignment:.leading,spacing:15) {
                Text("Ερώτηση \(item.id)  ·  "+(item.correct ? "Σωστά" : "Δες ξανά"))
                    .font(.headline).foregroundStyle(color).accessibilityFocused($focused)
                Text(item.prompt).font(.title2.bold()).accessibilityAddTraits(.isHeader)
                VStack(alignment:.leading,spacing:7) {
                    Text("Η απάντησή σου").font(.subheadline.bold()).foregroundStyle(color)
                    Text(item.answer).font(.headline)
                }.padding(15).frame(maxWidth:.infinity,alignment:.leading)
                 .background(color.opacity(0.09),in:RoundedRectangle(cornerRadius:15))
                if !item.explanation.isEmpty {
                    Text("Τι να θυμάσαι").font(.subheadline.bold()).foregroundStyle(lime)
                    Text(item.explanation).fixedSize(horizontal:false,vertical:true)
                }
                if items.count > 1 {
                    ProgressView(value:Double(index+1),total:Double(items.count)).tint(lime)
                    Text("\(index+1) / \(items.count)").font(.caption).frame(maxWidth:.infinity)
                }
                let layout = fontSize.isAccessibilitySize ? AnyLayout(VStackLayout()) : AnyLayout(HStackLayout())
                layout {
                    if index > 0 {
                        Button("Προηγούμενη") { if index > 0 { index -= 1 } }.buttonStyle(SchoolAction(primary:false))
                    }
                    Button(index+1 < items.count ? "Επόμενη" : "Τέλος") {
                        if index+1 < items.count { index += 1 } else { dismiss() }
                    }.buttonStyle(SchoolAction(primary:true))
                }
                if index+1 < items.count {
                    Button("Κλείσιμο") { dismiss() }.buttonStyle(SchoolAction(primary:false))
                }
            }.padding(22).padding(.top,8)
        }.id(item.id).onAppear { focused = true }
            .background(surface.ignoresSafeArea())
            .accessibilityAction(.escape) { dismiss() }
    }
}

struct SchoolCelebration: View {
    @ObservedObject var model: MemberSession
    let popup: PlayerProgress.Popup
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @AccessibilityFocusState private var focused: Bool
    var body: some View {
        ZStack {
            Color.black.opacity(0.75).ignoresSafeArea()
            ViewThatFits(in:.vertical) {
                card.fixedSize(horizontal:false,vertical:true)
                ScrollView { card }
            }.padding(20)
        }
        .accessibilityAction(.escape) { model.closePopup(popup.id,confirm:false) }
        .onAppear { focused = true }
        .transition(reduceMotion ? .identity : .opacity.combined(with:.scale(scale:0.95)))
    }
    private var card: some View {
        VStack(spacing:14) {
            if let award = popup.award {
                Text(popup.inspecting ? (award.iq ? "FOOTBALL IQ" : "ΜΑΘΗΜΑΤΑ") : "✦   ΝΕΟ ΒΡΑΒΕΙΟ   ✦")
                    .font(.caption.bold()).foregroundStyle(.yellow)
                Image("px_"+award.id).resizable().scaledToFit().frame(height:150)
                    .background { RadialGradient(colors:[.yellow.opacity(0.52),.clear],center:.center,startRadius:12,endRadius:75) }
                    .accessibilityHidden(true)
            } else {
                Image(systemName:popup.retry ? "arrow.counterclockwise.circle" : "checkmark.circle.fill")
                    .font(.system(size:56)).foregroundStyle(popup.retry ? .yellow : lime)
            }
            Text(popup.title).font(.title.bold()).accessibilityFocused($focused)
            if let award = popup.award {
                if popup.inspecting {
                    Text(award.status).font(.headline).foregroundStyle(award.earned ? lime : Color.yellow)
                    if !award.earned {
                        ProgressView(value:Double(award.progress),total:Double(award.target)).tint(.yellow)
                        Text("\(award.progress) / \(award.target)").font(.subheadline)
                    }
                } else { Text(award.title).font(.title3.bold()).foregroundStyle(.yellow) }
            }
            Text(popup.detail).foregroundStyle(.secondary)
            if popup.inspecting, let award = popup.award {
                Button(award.iq ? "Η πρόοδός μου" : "Η διαδρομή μου") {
                    model.closePopup(popup.id,confirm:true)
                }.buttonStyle(SchoolAction(primary:true))
            } else if popup.personal && popup.award == nil {
                Button(model.screen == .unit ? "Πίσω στη διαδρομή" : "Δες το αποτέλεσμα") { model.closePopup(popup.id,confirm:false) }
                    .buttonStyle(SchoolAction(primary:true))
            } else if popup.personal {
                Button("Το είδα") {
                    model.closePopup(popup.id,confirm:true)
                }.buttonStyle(SchoolAction(primary:true))
            }
            if popup.award != nil || !popup.personal {
                Button(popup.inspecting ? "Κλείσιμο" : popup.award == nil ? "Συνέχεια" : "Αργότερα") {
                    model.closePopup(popup.id,confirm:false)
                }.buttonStyle(SchoolAction(primary:!popup.personal && !popup.inspecting))
            }
        }.padding(21).frame(maxWidth:430).multilineTextAlignment(.center)
            .background(surface,in:RoundedRectangle(cornerRadius:25))
            .overlay(RoundedRectangle(cornerRadius:25).stroke(Color.yellow.opacity(0.24)))
    }
}


/// Only this sheet receives the single-use transfer. Every issue requires
/// a fresh button press on the exact exercise the learner just previewed.
@MainActor private struct WeeklyExercise: View {
    private struct Request {
        let id = UUID()
        var position: WeeklyAssignment.Position? = nil
        var issue: WeeklyAssignment? = nil
    }
    @ObservedObject var model: MemberSession
    let source: MemberSession.MenuSource
    @Environment(\.scenePhase) private var lifecycle
    @Environment(\.dismiss) private var dismiss
    @Environment(\.dynamicTypeSize) private var textSize
    @State private var request: Request? = Request()
    @State private var begun: UUID?
    @State private var preview: WeeklyAssignment?
    @State private var pass: WeeklyAssignment.Pass?
    @State private var message = ""
    @State private var seconds = 0
    @State private var copied = false

    private var active: Bool {
        lifecycle == .active && model.acceptsMenu(source) && model.schoolPopup == nil
    }

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment:.leading,spacing:16) {
                    if active {
                        if let request {
                            ProgressView(request.issue == nil ? "Ελέγχουμε την άσκηση της σχολής…" : "Ετοιμάζουμε τον κωδικό μιας χρήσης…")
                                .padding(.vertical,24)
                        } else {
                            if !message.isEmpty { Text(message).foregroundStyle(.secondary) }
                            if let pass {
                                transfer(pass)
                            } else {
                                if let preview { details(preview) }
                                Button("Ανανέωση άσκησης") { start(Request()) }
                                    .buttonStyle(SchoolAction(primary:false))
                            }
                        }
                    }
                }.frame(maxWidth:.infinity,alignment:.leading).padding(20)
            }
            .navigationTitle("Άσκηση εβδομάδας").navigationBarTitleDisplayMode(.inline)
            .toolbar { ToolbarItem(placement:.cancellationAction) { Button("Κλείσιμο") { close() } } }
        }
        .preferredColorScheme(.dark).tint(lime)
        .task(id:request?.id) { await perform() }
        .task(id:pass?.expires) { await countdown() }
        .onChange(of:active) { _,ready in if !ready { close() } }
        .onDisappear { invalidate() }
    }

    private func start(_ next: Request) {
        guard active, request == nil, pass == nil, next.issue == nil || next.issue == preview else { return }
        preview = nil
        message = ""
        request = next
    }

    @MainActor private func perform() async {
        guard let item = request, begun != item.id, active else { return }
        begun = item.id
        defer { if request?.id == item.id { request = nil } }
        do {
            let reply = try await model.weeklyExercise(from:source,position:item.position,version:item.issue?.version)
            guard !Task.isCancelled, active, request?.id == item.id else { return }
            if let expected = item.issue {
                guard let verified = expected.verify(reply.values) else { throw ApiError.changed }
                copied = false
                seconds = verified.remaining
                pass = verified
            } else {
                guard let verified = WeeklyAssignment.preview(reply.values,selected:item.position) else { throw ApiError.changed }
                preview = verified
            }
        } catch {
            guard !Task.isCancelled, active, request?.id == item.id else { return }
            message = (error as? ApiError) == .throttled ? ApiError.throttled.explanation :
                "Δεν επιβεβαιώθηκε η άσκηση. Ανανέωσε τα στοιχεία πριν συνεχίσεις."
        }
    }

    @ViewBuilder private func details(_ item: WeeklyAssignment) -> some View {
        Text("PLAYERX  /  UNITY     ·     "+item.date).font(.caption.bold()).foregroundStyle(lime)
        if let position = item.position {
            VStack(alignment:.leading,spacing:8) {
                Text(position.label + (item.size.map { "   ·   \($0)v\($0)" } ?? ""))
                    .font(.subheadline.bold()).foregroundStyle(lime)
                Text(verbatim:item.title ?? "Χωρίς άσκηση αυτή την εβδομάδα")
                    .font(.title2.bold()).accessibilityAddTraits(.isHeader)
            }.shadow(radius:4).padding(16).frame(maxWidth:.infinity,minHeight:155,alignment:.bottomLeading)
                .background { FieldArt(name:position.art) }.clipShape(RoundedRectangle(cornerRadius:18))
            if let goal = item.objective, item.version != nil {
                Text("Ο στόχος σου").font(.headline)
                Text(verbatim:goal).fixedSize(horizontal:false,vertical:true)
                Button("Δημιουργία κωδικού") { start(Request(position:position,issue:item)) }
                    .buttonStyle(SchoolAction(primary:true))
                Text("Μία χρήση, έως 5 λεπτά. Ο νέος κωδικός αντικαθιστά τον προηγούμενο.")
                    .font(.subheadline).foregroundStyle(.secondary)
            } else {
                Text("Η σχολή δεν έχει προγραμματίσει άσκηση για αυτή τη θέση.").foregroundStyle(.secondary)
            }
        }
        if !item.fixed {
            Text(item.position == nil ? "Διάλεξε θέση" : "Άλλη θέση")
                .font(.headline).accessibilityAddTraits(.isHeader)
            let columns = textSize.isAccessibilitySize ? [GridItem(.flexible())] : [GridItem(.adaptive(minimum:142),spacing:8)]
            LazyVGrid(columns:columns,spacing:8) {
                ForEach(WeeklyAssignment.Position.allCases,id:\.self) { position in
                    let selected = position == item.position
                    Button((selected ? "✓ " : "") + position.label) { start(Request(position:position)) }
                        .buttonStyle(SchoolAction(primary:selected))
                        .accessibilityAddTraits(selected ? .isSelected : [])
                        .disabled(selected)
                }
            }
        }
    }

    private func transfer(_ current: WeeklyAssignment.Pass) -> some View {
        VStack(spacing:15) {
            Image(systemName:"gamecontroller.fill").font(.largeTitle).foregroundStyle(lime)
            Text("Κωδικός μιας χρήσης").font(.title3.bold()).accessibilityAddTraits(.isHeader)
            Text(verbatim:current.grouped).font(.title3.monospaced().bold()).privacySensitive()
                .multilineTextAlignment(.center).fixedSize(horizontal:false,vertical:true)
            Text(String(format:"Λήγει σε %d:%02d",seconds / 60,seconds % 60))
                .font(.headline.monospacedDigit()).foregroundStyle(lime)
            Button(copied ? "Αντιγράφηκε ✓" : "Αντιγραφή κωδικού") {
                guard active, pass?.expires == current.expires, !copied, current.remaining > 0 else { return }
                UIPasteboard.general.setItems([[UTType.utf8PlainText.identifier:current.code]],
                    options:[.localOnly:true,.expirationDate:current.expires])
                copied = true
            }.buttonStyle(SchoolAction(primary:true)).disabled(copied || seconds == 0)
            Text("Άνοιξε το PlayerX Unity, πάτησε «Άσκηση εβδομάδας» και βάλε τον κωδικό. Μην τον μοιραστείς.")
                .font(.subheadline).multilineTextAlignment(.center).foregroundStyle(.secondary)
        }.padding(18).background(surface,in:RoundedRectangle(cornerRadius:19))
    }

    @MainActor private func countdown() async {
        while let current = pass, active, !Task.isCancelled {
            seconds = current.remaining
            if seconds == 0 {
                pass = nil
                message = "Ο κωδικός έληξε. Ανανέωσε την άσκηση για να δημιουργήσεις νέο."
                return
            }
            do { try await Task.sleep(nanoseconds:500_000_000) } catch { return }
        }
    }
    private func invalidate() {
        request = nil
        preview = nil
        pass = nil
        copied = false
        seconds = 0
    }
    private func close() { invalidate(); dismiss() }
}
