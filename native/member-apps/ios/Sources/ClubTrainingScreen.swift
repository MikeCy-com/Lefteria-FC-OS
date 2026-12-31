#if !PLAYER_X
import SwiftUI

private let trainingGold = Color(red:246/255,green:187/255,blue:56/255)
private let trainingSurface = Color(white:0.105)
private func trainingTitle(_ size: CGFloat) -> Font {
    .custom("FiraSansExtraCondensed-Bold",size:size,relativeTo:.title)
}

@MainActor
struct ClubTrainingScreen: View {
    let title: String
    let clock: ClubTraining
    let refresh,watch: () -> Void
    let command: (String) -> Void
    @Environment(\.scenePhase) private var phase
    @Environment(\.dynamicTypeSize) private var size
    @State private var requested = ""
    @State private var confirming = false
    @State private var syncing = false

    private var resting: Bool { clock.status == "break" }
    private var paused: Bool { clock.status == "paused" }
    private var last: Bool { clock.next == nil }
    private var advance: String {
        if resting { return last ? "Ολοκλήρωση προπόνησης" : "Επόμενη ενότητα" }
        return clock.current.kind == "recovery" ? "Τέλος αποθεραπείας" : "Τέλος άσκησης"
    }

    var body: some View {
        VStack(alignment:.leading,spacing:16) {
            Text(verbatim:title).font(.subheadline).foregroundStyle(.secondary)
            if clock.status == "ready" || clock.status == "finished" {
                plan
            } else {
                Text(verbatim:clock.current.title).font(trainingTitle(36)).accessibilityAddTraits(.isHeader)
                if resting {
                    Label("Διάλειμμα · \(clock.step+1) / \(clock.steps.count)",systemImage:"pause.circle")
                        .font(.headline).foregroundStyle(trainingGold)
                } else {
                    TimelineView(.periodic(from:.now,by:1)) { _ in
                        let remaining = clock.current.duration-clock.seconds()
                        face(remaining)
                            .onChange(of:remaining,initial:true) { _,seconds in
                                if seconds == 0 { syncIfDue() }
                            }
                    }
                }
                if let next = clock.next {
                    VStack(alignment:.leading,spacing:6) {
                        Text("ΣΤΗ ΣΥΝΕΧΕΙΑ").font(.caption.bold()).foregroundStyle(trainingGold)
                        detail(next)
                    }
                    .frame(maxWidth:.infinity,alignment:.leading).padding(16)
                    .background(trainingSurface,in:RoundedRectangle(cornerRadius:18))
                    .accessibilityElement(children:.combine)
                } else { Text("Τελευταία ενότητα του πλάνου.").foregroundStyle(.secondary) }
                if clock.allows("next") { controls }
            }
            Button(action:watch) {
                Label("Ρολόι προπονητή",systemImage:"applewatch")
            }.buttonStyle(MemberButton(primary:false))
            Button("Συγχρονισμός",action:refresh)
                .frame(maxWidth:.infinity,minHeight:44).foregroundStyle(trainingGold)
        }
        .confirmationDialog(prompt,isPresented:$confirming,titleVisibility:.visible) {
            Button(requested == "finish" ? "Οριστική λήξη" : "Επιβεβαίωση",
                   role:requested == "finish" ? .destructive : nil) { run(requested) }
            Button("Ακύρωση",role:.cancel) { requested = "" }
        } message: { Text(verbatim:title+"\n\n"+explanation) }
        .onChange(of:phase) { _,new in
            if new != .active { reset() }
        }
        .onChange(of:confirming) { _,showing in
            if !showing { syncIfDue() }
        }
        .onDisappear { reset() }
    }

    private var plan: some View {
        VStack(alignment:.leading,spacing:14) {
            Text(clock.status == "ready" ? "Πλάνο προπόνησης" : "Η προπόνηση ολοκληρώθηκε")
                .font(trainingTitle(36)).accessibilityAddTraits(.isHeader)
            Text("\(clock.steps.count) ενότητες · \(clock.total/60) λεπτά")
                .font(.headline).foregroundStyle(trainingGold)
            ForEach(clock.steps.indices,id:\.self) { i in
                HStack(spacing:18) {
                    Text(String(format:"%02d",i+1)).font(trainingTitle(25)).foregroundStyle(trainingGold)
                    VStack(alignment:.leading,spacing:5) { detail(clock.steps[i]) }
                }.accessibilityElement(children:.combine)
                Divider()
            }
            if clock.allows("start") {
                Button("Έναρξη προπόνησης") { ask("start") }.buttonStyle(MemberButton(primary:true))
            }
        }
    }
    @ViewBuilder private func detail(_ step: ClubTraining.Step) -> some View {
        Text(verbatim:step.title).font(.headline)
        Text("\(step.label) · \(step.duration/60) λεπτά").font(.subheadline).foregroundStyle(.secondary)
    }
    private func face(_ remaining: Int) -> some View {
        let label = paused ? "Παύση" : "\(clock.current.label) \(clock.step+1) / \(clock.steps.count)"
        return ZStack {
            Circle().stroke(Color(white:0.16),lineWidth:11)
            Circle().trim(from:0,to:CGFloat(remaining)/CGFloat(clock.current.duration))
                .stroke(trainingGold,style:StrokeStyle(lineWidth:11,lineCap:.round))
                .rotationEffect(.degrees(-90))
            VStack(spacing:5) {
                Text(label).font(.subheadline.bold()).foregroundStyle(trainingGold)
                Text(ClubTraining.time(remaining)).font(trainingTitle(56)).monospacedDigit()
                Text("Απομένουν").font(.subheadline).foregroundStyle(.secondary)
            }.lineLimit(1).minimumScaleFactor(0.5).padding(32)
        }
        .aspectRatio(1,contentMode:.fit).frame(maxWidth:244).padding(10).frame(maxWidth:.infinity)
        .dynamicTypeSize(...DynamicTypeSize.xxLarge)
        .accessibilityElement(children:.ignore).accessibilityLabel(label+" · Απομένουν "+ClubTraining.time(remaining))
    }
    @ViewBuilder private var controls: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:10)) : AnyLayout(HStackLayout(spacing:10))
        layout {
            if !resting {
                Button(paused ? "Συνέχεια" : "Παύση") { run(paused ? "resume" : "pause") }
                    .buttonStyle(MemberButton(primary:false))
            }
            Button(advance) {
                if resting && !last { run("next") } else { ask("next") }
            }.buttonStyle(MemberButton(primary:true))
        }
        if !last && !resting {
            Button("Παράλειψη") { ask("skip") }.buttonStyle(MemberButton(primary:false))
        }
        if !resting || !last {
            Button("Λήξη προπόνησης",role:.destructive) { ask("finish") }.frame(maxWidth:.infinity,minHeight:44)
        }
    }
    private var prompt: String {
        switch requested {
        case "start": return "Έναρξη προπόνησης;"
        case "skip": return "Παράλειψη ενότητας;"
        case "next": return advance+";"
        default: return "Λήξη προπόνησης;"
        }
    }
    private var explanation: String {
        switch requested {
        case "start": return "Πρώτη ενότητα · "+clock.current.title
        case "skip": return "Η ενότητα «\(clock.current.title)» θα σταματήσει και θα ξεκινήσει η «\(clock.next?.title ?? "")»."
        case "next" where !resting: return "Θα ξεκινήσει διάλειμμα μετά την ενότητα «\(clock.current.title)»."
        default: return "Η προπόνηση θα ολοκληρωθεί οριστικά."
        }
    }
    private func reset() { confirming = false; requested = "" }
    private func ask(_ action: String) {
        guard phase == .active, clock.allows(action), !syncing else { return }
        requested = action
        confirming = true
    }
    private func run(_ action: String) {
        guard phase == .active, clock.allows(action), !syncing else { return }
        reset()
        if !syncIfDue() { command(action) }
    }
    @discardableResult private func syncIfDue() -> Bool {
        guard phase == .active, !syncing, !confirming, clock.status == "running",
              clock.seconds() == clock.current.duration else { return false }
        syncing = true
        refresh()
        return true
    }
}

@MainActor
struct ClubWatchScreen: View {
    let title: String
    let training: Bool
    let state: ClubTraining.Watch
    let canPair: Bool
    let refresh: () -> Void
    let command: (String,String?) -> Void
    @Environment(\.scenePhase) private var phase
    @State private var code = ""
    @State private var invalid = false
    @State private var requested = ""
    @State private var confirming = false
    @FocusState private var entering: Bool

    private var caption: String { state.paired ? "Αντικατάσταση ρολογιού" : "Σύνδεση ρολογιού" }
    private var revoking: Bool { requested == "revoke" }
    private var status: String {
        guard let expires = state.expires else { return "Δεν υπάρχει ενεργή σύνδεση." }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier:"el_GR")
        formatter.timeZone = TimeZone(identifier:"Asia/Nicosia")
        formatter.dateFormat = "d MMM · HH:mm"
        return "Συνδεδεμένο έως "+formatter.string(from:expires)+" · Κύπρος"
    }
    var body: some View {
        VStack(alignment:.leading,spacing:16) {
            Text(verbatim:title).font(.subheadline).foregroundStyle(.secondary)
            Text("Ρολόι προπονητή").font(trainingTitle(36)).accessibilityAddTraits(.isHeader)
            VStack(alignment:.leading,spacing:8) {
                Label(training ? "Σύνδεση για την προπόνηση" : "Σύνδεση για τον αγώνα",systemImage:"applewatch")
                    .font(.headline)
                TimelineView(.explicit([Date.now,state.expires ?? .now])) { tick in
                    Text(state.valid(tick.date) ? status : "Η σύνδεση έληξε. Ανανέωσε την κατάσταση.")
                        .font(.subheadline.bold()).foregroundStyle(trainingGold)
                }
                Text(training ? "Το ρολόι ελέγχει το χρονόμετρο αυτής της προπόνησης." :
                        "Το ρολόι εμφανίζει και επιβεβαιώνει τις αλλαγές αυτού του αγώνα.")
                    .font(.subheadline).foregroundStyle(.secondary)
            }.frame(maxWidth:.infinity,alignment:.leading).padding(16)
                .background(trainingSurface,in:RoundedRectangle(cornerRadius:18))
            if canPair {
                Text("Κωδικός από το ρολόι").font(.headline)
                SecureField("•••• •••• •••• •••• •••• ••••",text:$code)
                    .font(.system(.subheadline,design:.monospaced)).multilineTextAlignment(.center)
                    .textInputAutocapitalization(.never).autocorrectionDisabled().keyboardType(.asciiCapable)
                    .padding(14).frame(minHeight:56).background(trainingSurface,in:RoundedRectangle(cornerRadius:14))
                    .focused($entering).accessibilityLabel("Κωδικός από το ρολόι").privacySensitive()
                    .onChange(of:code) { _,_ in invalid = false }
                if invalid { Text("Χρειάζονται 24 χαρακτήρες από 0 έως 9 ή A έως F.").foregroundStyle(trainingGold) }
                Text("Γράψε τις έξι ομάδες των τεσσάρων χαρακτήρων που εμφανίζονται στο ρολόι.")
                    .foregroundStyle(.secondary)
                Button(caption) { ask("pair") }.buttonStyle(MemberButton(primary:true))
            }
            if state.paired {
                Button("Αποσύνδεση ρολογιού") { ask("revoke") }.buttonStyle(MemberButton(primary:false))
            }
            Button("Ανανέωση κατάστασης") { clear(); refresh() }
                .frame(maxWidth:.infinity,minHeight:44).foregroundStyle(trainingGold)
        }
        .confirmationDialog(revoking ? "Αποσύνδεση ρολογιού;" : caption+";",isPresented:$confirming,titleVisibility:.visible) {
            Button(revoking ? "Αποσύνδεση" : "Σύνδεση",role:revoking ? .destructive : nil) { confirm() }
            Button("Ακύρωση",role:.cancel) { clear() }
        } message: {
            Text(verbatim:title+"\n\n"+(revoking ? "Το ρολόι θα χάσει την πρόσβαση σε αυτή τη δραστηριότητα." :
                "Η σύνδεση ισχύει έως τέσσερις ώρες και αντικαθιστά τυχόν προηγούμενο ρολόι για αυτή τη δραστηριότητα."))
        }
        .onChange(of:phase) { _,new in if new != .active { clear() } }
        .onDisappear { clear() }
    }
    private func clear() {
        entering = false
        code = ""
        invalid = false
        confirming = false
        requested = ""
    }
    private func ask(_ action: String) {
        guard phase == .active else { clear(); return }
        guard state.valid() else { clear(); refresh(); return }
        if action == "pair" && ClubTraining.Watch.normalize(code) == nil {
            invalid = true
            entering = true
            return
        }
        entering = false
        if action == "revoke" { code = "" }
        requested = action
        confirming = true
    }
    private func confirm() {
        let action = requested
        let normalized = action == "pair" ? ClubTraining.Watch.normalize(code) : nil
        clear()
        guard phase == .active, (action == "pair" && canPair && normalized != nil) ||
                (action == "revoke" && state.paired) else { return }
        guard state.valid() else { refresh(); return }
        command(action,normalized)
    }
}
#endif
