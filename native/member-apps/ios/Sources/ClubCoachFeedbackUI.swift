#if !PLAYER_X
import SwiftUI

private typealias Feedback = ClubCoachFeedback
private let gold = Color(red:246/255,green:187/255,blue:56/255)
private let surface = Color(white:26/255)
private let muted = Color(white:0.74)
private let ink = Color(white:8/255)

private func heading(_ text: String,_ size: CGFloat = 36) -> some View {
    Text(verbatim:text).font(.custom("FiraSansExtraCondensed-Bold",size:size,relativeTo:.title))
        .fixedSize(horizontal:false,vertical:true).accessibilityAddTraits(.isHeader)
}

private func labelFont(_ size: CGFloat = 17) -> Font {
    .custom("FiraSans-SemiBold",size:size,relativeTo:.body)
}

private struct CoachPills: View {
    let choices: [String]
    let selected: String
    let choose: (String) -> Void
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:4)) : AnyLayout(HStackLayout(spacing:4))
        layout {
            ForEach(choices,id:\.self) { key in
                let current = selected == key
                let languages = ["el":"Ελληνικά","en":"English"]
                Button { choose(key) } label: {
                    Text(ClubAgenda.owners[key] ?? languages[key] ?? "Όλα").font(labelFont(14))
                        .minimumScaleFactor(0.82).frame(maxWidth:.infinity,minHeight:44)
                        .foregroundStyle(current ? ink : Color.white)
                        .background(current ? gold : Color.clear,in:RoundedRectangle(cornerRadius:13))
                }.buttonStyle(.plain).accessibilityAddTraits(current ? .isSelected : [])
            }
        }.padding(4).background(surface,in:RoundedRectangle(cornerRadius:17))
    }
}

private struct PlayerLabel: View {
    let target: Feedback.Target
    var body: some View {
        HStack(spacing:12) {
            Image(systemName:"tshirt.fill").resizable().scaledToFit()
                .frame(width:38,height:38).foregroundStyle(Color(red:1,green:0.88,blue:0.12))
                .overlay {
                    Image("crest-512").resizable().scaledToFit().frame(width:9,height:9).offset(x:5,y:-4)
                }.accessibilityHidden(true)
            VStack(alignment:.leading,spacing:3) {
                Text(verbatim:target.name).font(labelFont())
                Text(target.ownerName).font(.subheadline).foregroundStyle(muted)
            }
        }.multilineTextAlignment(.leading).fixedSize(horizontal:false,vertical:true)
         .frame(maxWidth:.infinity,minHeight:62,alignment:.leading).accessibilityElement(children:.combine)
    }
}

private func topBar(_ title: String,back: @escaping () -> Void) -> some View {
    HStack(spacing:12) {
        Button(action:back) {
            Image(systemName:"arrow.left").frame(width:44,height:44)
        }.buttonStyle(.plain).accessibilityLabel("Πίσω")
        Text(title).font(labelFont(15)).foregroundStyle(muted)
        Spacer(minLength:0)
    }
}

@MainActor
struct ClubCoachFeedbackUI: View {
    @ObservedObject var model: MemberSession

    var body: some View {
        if let actor = model.coachActor, model.role == "coach" {
            CoachTargets(model:model,actor:actor).id(actor)
        } else {
            Text("Χρειάζεται ενεργή σύνδεση προπονητή.").foregroundStyle(muted)
        }
    }
}

@MainActor
private struct CoachTargets: View {
    @ObservedObject var model: MemberSession
    let actor: String
    @State private var targets: [Feedback.Target]?
    @State private var selected: Feedback.Target?
    @State private var query = ""
    @State private var owner = ""
    @State private var loaded = false

    private var matches: [Feedback.Target] {
        let terms = query.split(whereSeparator:{ $0.isWhitespace }).map(String.init)
        return (targets ?? []).filter { target in
            let label = target.name+" "+target.ownerName
            return (owner.isEmpty || target.owner == owner) && terms.allSatisfy {
                label.range(of:$0,options:[.diacriticInsensitive,.caseInsensitive],locale:Locale(identifier:"el_GR")) != nil
            }
        }
    }

    private func refresh() {
        guard model.coachActor == actor, !model.busy else { return }
        targets = nil
        model.coachRequest(Feedback.directory) { response in
            guard model.coachActor == actor else { return }
            targets = try Feedback.targets(response)
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:16) {
            HStack {
                heading("Οι παίκτες μου")
                Spacer(minLength:4)
                Button(action:refresh) {
                    Image(systemName:"arrow.clockwise").frame(width:44,height:44)
                }.accessibilityLabel("Ανανέωση παικτών")
            }
            HStack(spacing:12) {
                Image(systemName:"magnifyingglass").foregroundStyle(muted)
                TextField("Αναζήτηση ονόματος",text:$query).autocorrectionDisabled()
                if !query.isEmpty {
                    Button { query = "" } label: {
                        Image(systemName:"xmark.circle.fill").frame(width:44,height:44)
                    }.accessibilityLabel("Καθαρισμός αναζήτησης")
                }
            }.padding(.horizontal,14).frame(minHeight:52).background(surface,in:RoundedRectangle(cornerRadius:16))
            CoachPills(choices:["","lefteria_fc_academy","lefteria_fc"],selected:owner) { owner = $0 }
            if let targets {
                let rows = matches
                let blocked = Feedback.ambiguous(targets)
                if rows.isEmpty {
                    Text(targets.isEmpty ? "Δεν υπάρχουν παίκτες στις τρέχουσες αναθέσεις σου." :
                            "Δεν βρέθηκε παίκτης με αυτά τα κριτήρια.").foregroundStyle(muted)
                }
                LazyVStack(spacing:0) {
                    ForEach(rows) { player in
                        if blocked.contains(player.id) {
                            VStack(alignment:.leading,spacing:4) {
                                PlayerLabel(target:player)
                                Text("Συνωνυμία. Ζήτησε από τη Διοίκηση να ξεχωρίσει τα ονόματα.")
                                    .font(.footnote).foregroundStyle(muted)
                            }.padding(.bottom,10)
                        } else {
                            Button {
                                guard !model.busy, model.coachActor == actor, let current = self.targets,
                                      current.contains(player), !Feedback.ambiguous(current).contains(player.id) else { return }
                                selected = player
                            } label: {
                                HStack {
                                    PlayerLabel(target:player)
                                    Image(systemName:"chevron.right").foregroundStyle(muted).font(.footnote)
                                }.contentShape(Rectangle())
                            }.buttonStyle(.plain)
                        }
                        Divider()
                    }
                }
            } else if !model.busy {
                Button("Δοκίμασε ξανά",action:refresh).buttonStyle(MemberButton(primary:false))
            }
        }
        .font(.custom("FiraSans-Regular",size:16,relativeTo:.body))
        .onAppear { if !loaded { loaded = true; refresh() } }
        .fullScreenCover(item:$selected,onDismiss:refresh) { player in
            if model.coachActor == actor && targets?.contains(player) == true {
                CoachPlayer(model:model,actor:actor,target:player)
            }
        }
    }
}

@MainActor
private struct CoachPlayer: View {
    private enum TaskKind: String,Identifiable {
        case guidance,family
        var id: String { rawValue }
    }
    @ObservedObject var model: MemberSession
    let actor: String
    let target: Feedback.Target
    @Environment(\.dismiss) private var dismiss
    @State private var goals: [Feedback.Goal]?
    @State private var expanded = false
    @State private var task: TaskKind?
    @State private var returnToRoster = false

    private func readGoals() {
        guard model.coachActor == actor, !model.busy else { return }
        goals = nil
        model.coachRequest(target.goalsPath) { response in
            guard model.coachActor == actor else { return }
            goals = try Feedback.goals(response,for:target)
        }
    }

    private var banner: some View {
        VStack(alignment:.leading,spacing:5) {
            Text(target.ownerName.uppercased(with:Locale(identifier:"el_GR"))).font(labelFont(13))
                .tracking(1).foregroundStyle(gold)
            heading(target.name,40)
        }.padding(18).frame(maxWidth:.infinity,minHeight:195,alignment:.bottomLeading)
         .background {
            GeometryReader { geo in
                // The roster has no portrait field. Crop to the official shirt detail.
                let width = max(geo.size.width,geo.size.height*2.9)
                Image("club_home_player").resizable().frame(width:width,height:width*0.575)
                    .frame(width:geo.size.width,height:geo.size.height,alignment:.bottomTrailing).clipped()
                LinearGradient(colors:[ink.opacity(0.92),ink.opacity(0.12)],startPoint:.leading,endPoint:.trailing)
                LinearGradient(colors:[.clear,ink.opacity(0.9)],startPoint:.center,endPoint:.bottom)
            }.accessibilityHidden(true)
         }.clipShape(RoundedRectangle(cornerRadius:22))
    }

    private func row(_ title: String,_ subtitle: String,_ icon: String,action: @escaping () -> Void) -> some View {
        Button(action:action) {
            HStack(spacing:12) {
                Image(systemName:icon).foregroundStyle(gold).frame(width:44,height:44)
                    .background(surface,in:RoundedRectangle(cornerRadius:14))
                VStack(alignment:.leading,spacing:4) {
                    Text(title).font(labelFont())
                    Text(subtitle).font(.subheadline).foregroundStyle(muted)
                }
                Spacer(minLength:4)
                Image(systemName:icon == "target" && expanded ? "chevron.down" : "chevron.right")
                    .foregroundStyle(muted).font(.footnote)
            }.frame(minHeight:72).contentShape(Rectangle()).multilineTextAlignment(.leading)
        }.buttonStyle(.plain)
    }

    @ViewBuilder private var development: some View {
        if let goals {
            let count = goals.filter(\.completed).count
            row("Στόχοι ανάπτυξης",goals.isEmpty ? "Δεν έχουν οριστεί στόχοι" :
                    "\(count) από \(goals.count) ολοκληρωμένοι","target") { expanded.toggle() }
            if expanded {
                ForEach(goals) { goal in
                    VStack(alignment:.leading,spacing:8) {
                        Text(goal.category).font(labelFont(13)).foregroundStyle(gold)
                        Text(verbatim:goal.title).font(labelFont())
                        ProgressView(value:Double(goal.progress),total:100).tint(gold)
                            .accessibilityLabel("Πρόοδος στόχου")
                        Text("\(goal.progress)% · "+(goal.completed ? "Ολοκληρωμένος" : "Σε εξέλιξη"))
                        if let deadline = goal.deadline {
                            Text(deadline,format:.dateTime.day().month(.wide).year())
                                .environment(\.timeZone,TimeZone(identifier:"Asia/Nicosia")!)
                                .font(.footnote).foregroundStyle(muted)
                        }
                    }.padding(14).frame(maxWidth:.infinity,alignment:.leading)
                     .background(surface,in:RoundedRectangle(cornerRadius:16)).padding(.bottom,10)
                }
                Button("Ανανέωση στόχων",action:readGoals).frame(minHeight:44)
            }
        } else if model.busy {
            ProgressView("Έλεγχος στόχων…").tint(gold)
        } else {
            row("Στόχοι ανάπτυξης","Δεν επιβεβαιώθηκαν. Δοκίμασε ξανά.","arrow.clockwise",action:readGoals)
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:10) {
            topBar("Καθοδήγηση · "+target.ownerName) { dismiss() }
            ScrollView {
                VStack(alignment:.leading,spacing:0) {
                    banner.padding(.bottom,14)
                    development
                    Divider()
                    row("Ιδιωτική καθοδήγηση","Μήνυμα μόνο στον παίκτη","message") { task = .guidance }
                    Divider()
                    row("Αναφορά στην οικογένεια","Μόνο για τους συνδεδεμένους κηδεμόνες","doc.text") { task = .family }
                }
            }
        }.padding(.horizontal,20)
         .font(.custom("FiraSans-Regular",size:16,relativeTo:.body))
         .background(ink.ignoresSafeArea()).preferredColorScheme(.dark)
         .disabled(model.busy)
         .onAppear { if goals == nil && !returnToRoster { readGoals() } }
         .fullScreenCover(item:$task,onDismiss:{ if returnToRoster { dismiss() } }) { kind in
            if model.coachActor == actor {
                CoachCompose(model:model,actor:actor,target:target,family:kind == .family) { returnToRoster = true }
            }
         }
    }
}

@MainActor
private struct CoachCompose: View {
    @ObservedObject var model: MemberSession
    @Environment(\.dismiss) private var dismiss
    @State private var flow: Feedback.Flow
    private let invalidate: () -> Void
    @State private var leaving = false
    @State private var editingFinal = false
    @State private var revised = ""
    @FocusState private var editing: String?

    init(model: MemberSession,actor: String,target: Feedback.Target,family: Bool,invalidate: @escaping () -> Void) {
        self.model = model
        self.invalidate = invalidate
        _flow = State(initialValue:Feedback.Flow(actor:actor,target:target,family:family))
    }

    private var title: String {
        switch flow.step {
        case .compose: return "Προσωπική καθοδήγηση"
        case .review: return editingFinal ? "Επεξεργασία" : "Έλεγχος μηνύματος"
        case .release: return "Αποστολή στον παίκτη"
        case .sent: return "Το μήνυμα στάλθηκε"
        case .family: return "Αναφορά στην οικογένεια"
        case .preview: return "Προεπισκόπηση"
        case .published: return "Η αναφορά κοινοποιήθηκε"
        }
    }

    private var progress: Int? {
        switch flow.step {
        case .compose: return 1
        case .review: return 2
        case .release: return 3
        default: return nil
        }
    }

    private var completed: Bool { flow.step == .sent || flow.step == .published }
    private var dirty: Bool {
        !completed && !flow.locked && (!flow.observation.isEmpty || !flow.focus.isEmpty ||
            !flow.familyText.isEmpty || flow.step == .review || flow.step == .release)
    }

    private func back() {
        guard !model.busy else { return }
        editing = nil
        if flow.locked { invalidate(); dismiss() }
        else if editingFinal { editingFinal = false; revised = "" }
        else if flow.step == .preview { flow.editReport() }
        else if dirty { leaving = true }
        else { dismiss() }
    }

    private var ready: Bool {
        if flow.step == .review { return !flow.locked && Feedback.validSignoff(editingFinal ? revised : flow.finalText) }
        return flow.canContinue
    }

    private func proceed() {
        guard model.coachActor == flow.actor, model.role == "coach", !model.busy, ready else { return }
        editing = nil
        if editingFinal {
            flow.finalText = revised.trimmingCharacters(in:.whitespacesAndNewlines)
            editingFinal = false
            revised = ""
            return
        }
        if flow.step == .review { flow.approve = true }
        if flow.step == .family { flow.preview(); return }
        guard let key = flow.begin(as:model.coachActor) else { return }
        model.coachRequest(Feedback.directory) { roster in
            let write = try flow.claim(key,roster:roster,as:model.coachActor)
            model.coachRequest(write.path,body:write.body) { response in
                try flow.accept(response,for:key,as:model.coachActor)
            }
        }
    }

    private func field(_ label: String,_ value: Binding<String>,limit: Int,minimum: Int,
                       multiline: Bool = false) -> some View {
        let text = multiline ? value.wrappedValue : value.wrappedValue.trimmingCharacters(in:.whitespacesAndNewlines)
        let count = text.utf16.count
        let single = value.wrappedValue.trimmingCharacters(in:.whitespacesAndNewlines)
            .rangeOfCharacter(from:.controlCharacters) == nil
        return VStack(alignment:.leading,spacing:9) {
            Text(label).font(labelFont(16))
            TextField("Γράψε εδώ…",text:value,axis:.vertical)
                .lineLimit(multiline ? 6...12 : 4...9).autocorrectionDisabled()
                .textInputAutocapitalization(.sentences).focused($editing,equals:label)
                .padding(16).background(surface,in:RoundedRectangle(cornerRadius:18))
                .accessibilityLabel(label)
            HStack {
                if !multiline && !single { Text("Χρησιμοποίησε μία παράγραφο.") }
                else if count < minimum { Text("Τουλάχιστον \(minimum) χαρακτήρες") }
                Spacer(minLength:4)
                Text("\(count) / \(limit)").monospacedDigit()
            }.font(.footnote).foregroundStyle(count > limit || (!multiline && !single) ? gold : muted)
        }
    }

    private func check(_ label: String,_ value: Binding<Bool>) -> some View {
        Button { value.wrappedValue.toggle() } label: {
            HStack(spacing:12) {
                Image(systemName:value.wrappedValue ? "checkmark.square.fill" : "square")
                    .font(.title2).foregroundStyle(gold)
                Text(label).font(labelFont())
                Spacer(minLength:0)
            }.frame(minHeight:48).contentShape(Rectangle()).multilineTextAlignment(.leading)
        }.buttonStyle(.plain)
         .accessibilityValue(value.wrappedValue ? "Επιλεγμένο" : "Μη επιλεγμένο")
         .accessibilityAddTraits(value.wrappedValue ? .isSelected : [])
    }

    @ViewBuilder private var editor: some View {
        switch flow.step {
        case .compose:
            CoachPills(choices:["el","en"],selected:flow.language) { flow.language = $0 }
            field("Τι παρατήρησες",$flow.observation,limit:500,minimum:5)
            field("Σε τι να επικεντρωθεί",$flow.focus,limit:500,minimum:5)
        case .review:
            if editingFinal {
                field("Τελικό κείμενο",$revised,limit:1600,minimum:30)
            } else {
                Text(verbatim:flow.finalText).lineSpacing(4).fixedSize(horizontal:false,vertical:true)
                    .padding(18).frame(maxWidth:.infinity,alignment:.leading)
                    .background(surface,in:RoundedRectangle(cornerRadius:18))
                Button {
                    revised = flow.finalText
                    editingFinal = true
                } label: {
                    Label("Επεξεργασία",systemImage:"pencil").frame(minHeight:44)
                }.foregroundStyle(gold)
                if !ready { Text("Χρειάζονται 30 έως 1.600 χαρακτήρες.").foregroundStyle(gold) }
                Text("Η έγκριση αποθηκεύει το τελικό κείμενο. Η αποστολή είναι ξεχωριστό βήμα.")
                    .font(.subheadline).foregroundStyle(muted)
            }
        case .release:
            Text(verbatim:flow.signedText).lineSpacing(4).fixedSize(horizontal:false,vertical:true)
                .padding(18).frame(maxWidth:.infinity,alignment:.leading)
                .background(surface,in:RoundedRectangle(cornerRadius:18))
            check("Μόνο στον παραλήπτη · "+flow.target.name,$flow.deliver)
            Divider()
        case .family:
            Text("Γράψε ξεχωριστή αναφορά για τους συνδεδεμένους κηδεμόνες.").foregroundStyle(muted)
            field("Κείμενο αναφοράς",$flow.familyText,limit:1600,minimum:1,multiline:true)
        case .preview:
            Text(verbatim:flow.previewText).lineSpacing(4).fixedSize(horizontal:false,vertical:true)
            Text("Η αναφορά θα είναι ορατή στους συνδεδεμένους κηδεμόνες του παίκτη.")
                .font(.subheadline).foregroundStyle(muted)
            Button { flow.editReport() } label: {
                Label("Επεξεργασία",systemImage:"pencil").frame(minHeight:44)
            }.foregroundStyle(gold)
        case .sent,.published:
            Image(systemName:"checkmark.circle.fill").font(.largeTitle).foregroundStyle(gold)
            Text(flow.step == .sent ? "Η καθοδήγηση είναι διαθέσιμη στα προσωπικά μηνύματα του παίκτη." :
                    "Η αναφορά είναι διαθέσιμη στους συνδεδεμένους κηδεμόνες.")
        }
    }

    private var nextAction: (String,String) {
        switch flow.step {
        case .compose: return ("Αποθήκευση προσχεδίου","square.and.pencil")
        case .review: return editingFinal ? ("Έλεγχος μηνύματος","doc.text") : ("Έγκριση κειμένου","checkmark")
        case .release: return ("Αποστολή στον παίκτη","paperplane")
        case .family: return ("Προεπισκόπηση","doc.text.magnifyingglass")
        case .preview: return ("Κοινοποίηση στους κηδεμόνες","paperplane")
        case .sent,.published: return ("Επιστροφή στον παίκτη","arrow.left")
        }
    }

    @ViewBuilder private var footer: some View {
        if model.busy {
            ProgressView(flow.submitted ? "Αναμονή επιβεβαίωσης…" : "Έλεγχος ανάθεσης…")
                .tint(gold).frame(maxWidth:.infinity,minHeight:52)
        } else if flow.locked {
            Button("Επιστροφή στους παίκτες",action:back).buttonStyle(MemberButton(primary:false))
        } else {
            Button {
                if completed { dismiss() } else { proceed() }
            } label: {
                Label(nextAction.0,systemImage:nextAction.1)
            }.buttonStyle(MemberButton(primary:ready || completed))
             .disabled(!completed && !ready)
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:12) {
            topBar(progress.map { "Καθοδήγηση · \($0) από 3" } ?? "Καθοδήγηση",back:back)
            ScrollView {
                VStack(alignment:.leading,spacing:18) {
                    heading(title)
                    if let progress {
                        ProgressView(value:Double(progress),total:3).tint(gold)
                            .accessibilityLabel("Βήμα \(progress) από 3")
                    }
                    PlayerLabel(target:flow.target)
                    Divider()
                    if flow.locked && !model.busy {
                        Label(flow.submitted ? "Δεν επιβεβαιώθηκε το αποτέλεσμα." : "Δεν επιβεβαιώθηκε η ανάθεση.",
                              systemImage:"exclamationmark.triangle").font(labelFont()).foregroundStyle(gold)
                        Text(flow.submitted ?
                            "Η ενέργεια μπορεί να έχει ολοκληρωθεί. Έλεγξε το αποτέλεσμα πριν ξεκινήσεις ξανά." :
                            "Δεν έγινε υποβολή. Επίλεξε ξανά τον παίκτη από την ενημερωμένη λίστα.").foregroundStyle(muted)
                    } else { editor }
                }.frame(maxWidth:.infinity,alignment:.leading).padding(.bottom,16)
            }.id(flow.step).id(editingFinal).scrollDismissesKeyboard(.interactively)
            footer
        }.padding(.horizontal,20).padding(.bottom,12)
         .font(.custom("FiraSans-Regular",size:16,relativeTo:.body))
         .background(ink.ignoresSafeArea()).preferredColorScheme(.dark)
         .disabled(model.busy || model.coachActor != flow.actor)
         .interactiveDismissDisabled(dirty || model.busy)
         .confirmationDialog("Έξοδος από την καθοδήγηση;",isPresented:$leaving,titleVisibility:.visible) {
             Button("Έξοδος",role:.destructive) { dismiss() }
             Button("Συνέχεια",role:.cancel) {}
         } message: {
             Text("Δεν θα γίνει αποστολή. Δεν θα μπορείς να συνεχίσεις αυτό το κείμενο από την εφαρμογή.")
         }
    }
}
#endif
