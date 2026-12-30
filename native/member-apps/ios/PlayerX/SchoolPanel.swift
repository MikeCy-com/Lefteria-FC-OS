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
    @State private var selected: String?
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
                Button { model.schoolLink(.awards) } label: { badge(award,hero:true) }.buttonStyle(.plain)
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

    private func badge(_ item: PlayerProgress.Award, hero: Bool = false) -> some View {
        HStack(spacing:12) {
            Image("px_"+item.id).resizable().scaledToFit().frame(width:hero ? 72 : 54)
                .saturation(item.earned || hero ? 1 : 0).opacity(item.earned || hero ? 1 : 0.6)
                .accessibilityHidden(true)
            VStack(alignment:.leading,spacing:4) {
                if hero {
                    Text(item.earned ? "ΠΛΗΡΗΣ ΣΥΛΛΟΓΗ" : "ΕΠΟΜΕΝΟ ΒΡΑΒΕΙΟ")
                        .font(.caption2.bold()).foregroundStyle(.yellow)
                }
                Text(item.title).font(hero ? .headline : .subheadline.bold())
                if item.earned {
                    Label(hero ? "7 / 7" : "Το κέρδισες",systemImage:"checkmark.circle.fill")
                        .font(.caption).foregroundStyle(lime)
                } else {
                    HStack {
                        ProgressView(value:Double(item.progress),total:Double(item.target)).tint(hero ? .yellow : lime)
                        Text("\(item.progress) / \(item.target)").font(.caption.bold())
                    }
                }
            }.frame(maxWidth:.infinity,alignment:.leading)
            Image(systemName:hero ? "chevron.right" : selected == item.id ? "chevron.up" : "chevron.down")
                .font(.caption).foregroundStyle(.secondary)
        }.multilineTextAlignment(.leading).padding(11)
            .background(hero ? Color.yellow.opacity(0.09) : surface,in:RoundedRectangle(cornerRadius:17))
    }

    @ViewBuilder private var album: some View {
        Text("Βραβεία").font(.title.bold()).accessibilityAddTraits(.isHeader)
        if let data = model.collection {
            Text("\(data.earned) / 7  κερδισμένα βραβεία").foregroundStyle(.yellow)
            ForEach(data.items) { item in
                if item.id == "first_lesson" || item.id == "first_football_iq" {
                    Text(item.id == "first_lesson" ? "Μαθήματα" : "Football IQ")
                        .font(.title3.bold()).accessibilityAddTraits(.isHeader)
                }
                Button { selected = selected == item.id ? nil : item.id } label: { badge(item) }.buttonStyle(.plain)
                if selected == item.id {
                    Text(item.goal)
                    if item.id.contains("football_iq") { link("Η πρόοδός μου","chart.bar",.progress) }
                    else { link("Η διαδρομή μου","books.vertical",.journey) }
                }
            }
        } else if model.awardsFinished { Text("Η συλλογή δεν είναι διαθέσιμη.") }
        else { ProgressView("Φορτώνουμε τη συλλογή σου…") }
        if model.awardsFinished { link("Ανανέωση συλλογής","arrow.clockwise",.awards) }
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
                Text("✦   ΝΕΟ ΒΡΑΒΕΙΟ   ✦").font(.caption.bold()).foregroundStyle(.yellow)
                Image("px_"+award.id).resizable().scaledToFit().frame(height:150)
                    .background { RadialGradient(colors:[.yellow.opacity(0.52),.clear],center:.center,startRadius:12,endRadius:75) }
                    .accessibilityHidden(true)
            } else {
                Image(systemName:popup.retry ? "arrow.counterclockwise.circle" : "checkmark.circle.fill")
                    .font(.system(size:56)).foregroundStyle(popup.retry ? .yellow : lime)
            }
            Text(popup.title).font(.title.bold()).accessibilityFocused($focused)
            if let award = popup.award { Text(award.title).font(.title3.bold()).foregroundStyle(.yellow) }
            Text(popup.detail).foregroundStyle(.secondary)
            if popup.personal {
                Button(popup.award == nil ? "Η συλλογή μου" : "Το είδα") {
                    model.closePopup(popup.id,confirm:true)
                }.buttonStyle(SchoolAction(primary:true))
            }
            Button(popup.award == nil ? "Συνέχεια" : "Αργότερα") {
                model.closePopup(popup.id,confirm:false)
            }.buttonStyle(SchoolAction(primary:!popup.personal))
        }.padding(21).frame(maxWidth:430).multilineTextAlignment(.center)
            .background(surface,in:RoundedRectangle(cornerRadius:25))
            .overlay(RoundedRectangle(cornerRadius:25).stroke(Color.yellow.opacity(0.24)))
    }
}

