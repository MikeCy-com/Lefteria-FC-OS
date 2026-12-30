import SwiftUI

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

struct SchoolPanel: View {
    @ObservedObject var model: MemberSession
    @State private var shelf = PlayerProgress.Shelf.all
    @Environment(\.dynamicTypeSize) private var largeType
    private let gold = Color(red:1,green:0.83,blue:0.47)
    private var next: (String,String) {
        guard let page = model.learningPreview, page["status"] == "released",
              let lesson = page.nested("lesson"), let clock = page.nested("clock")
        else { return ("Η διαδρομή μου","Άνοιξε τη διαδρομή") }
        let title = lesson["title"].isEmpty ? "Η ενότητά σου" : lesson["title"]
        if page["lesson_completed_at"].isEmpty { return (title,"Συνέχισε το μάθημα") }
        if page.nested("assessment") != nil {
            return (title,clock.flag("next_ready") ? "Δες την επόμενη ενότητα" : "Δες το αποτέλεσμα")
        }
        return (title,clock.flag("quiz_ready") ? "Πήγαινε στο τεστ" : "Δες πότε ανοίγει το τεστ")
    }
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
            VStack(alignment:.leading,spacing:10) {
                let unit = model.learningPreview?["unit_number"] ?? ""
                Text(unit.isEmpty ? "//  ΣΧΟΛΗ" : "//  ΕΝΟΤΗΤΑ  "+unit).font(.caption.bold()).foregroundStyle(lime)
                Text(next.0).font(.title.bold()).padding(.trailing,46).shadow(radius:4)
                Button(next.1+"   →") { model.schoolLink(.journey) }.buttonStyle(SchoolAction(primary:true))
            }
            .padding(18).frame(maxWidth:.infinity,minHeight:211,alignment:.bottomLeading)
            .background {
                FieldArt(name:"forward").overlay(LinearGradient(colors:[.black.opacity(0.82),.clear],
                                                                startPoint:.leading,endPoint:.trailing))
            }.clipShape(RoundedRectangle(cornerRadius:21))
            if let data = model.collection, let award = data.goal ?? data.items.last {
                Button { model.schoolLink(.awards) } label: { badge(award) }.buttonStyle(.plain)
            } else if model.awardsFinished {
                link("Η συλλογή μου","trophy",.awards)
            } else { ProgressView("Φορτώνουμε τη συλλογή σου…") }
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
            } else if popup.personal && popup.award == nil && model.assessment != nil {
                Button("Δες το αποτέλεσμα") { model.closePopup(popup.id,confirm:false) }
                    .buttonStyle(SchoolAction(primary:true))
            } else if popup.personal {
                Button(popup.award == nil ? "Η συλλογή μου" : "Το είδα") {
                    model.closePopup(popup.id,confirm:true)
                }.buttonStyle(SchoolAction(primary:true))
            }
            if popup.award != nil || model.assessment == nil {
                Button(popup.inspecting ? "Κλείσιμο" : popup.award == nil ? "Συνέχεια" : "Αργότερα") {
                    model.closePopup(popup.id,confirm:false)
                }.buttonStyle(SchoolAction(primary:!popup.personal && !popup.inspecting))
            }
        }.padding(21).frame(maxWidth:430).multilineTextAlignment(.center)
            .background(surface,in:RoundedRectangle(cornerRadius:25))
            .overlay(RoundedRectangle(cornerRadius:25).stroke(Color.yellow.opacity(0.24)))
    }
}

