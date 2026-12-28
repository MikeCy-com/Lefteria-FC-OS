import SwiftUI

@main
struct MemberApp: App {
    var body: some Scene {
        WindowGroup { MemberView() }
    }
}

#if PLAYER_X
private let accent = Color(red:63/255,green:252/255,blue:16/255)
private let ink = Color.black
#else
private let accent = Color(red:246/255,green:187/255,blue:56/255)
private let ink = Color(white:8/255)
#endif
private let raised = Color(white:28/255)
private let muted = Color(white:189/255)

private struct MemberButton: ButtonStyle {
    let primary: Bool
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.font(.headline).multilineTextAlignment(.center)
            .foregroundStyle(primary ? ink : .white).padding(12)
            .frame(maxWidth:.infinity,minHeight:52).background(primary ? accent : raised)
            .clipShape(RoundedRectangle(cornerRadius:2))
            .opacity(configuration.isPressed ? 0.7 : 1)
    }
}

@MainActor
private struct MemberView: View {
    @StateObject private var model = MemberSession()
    #if !PLAYER_X
    @StateObject private var updates = AppStoreUpdates(bundleID: "cy.lefteria.os", key: "ClubOSAppStoreID")
    #endif
    @Environment(\.scenePhase) private var lifecycle
    @State private var leave = false
    @FocusState private var typing: Bool
    private var page: Record { model.result }

    var body: some View {
        ZStack {
            ink.ignoresSafeArea()
            if lifecycle == .active {
                ScrollViewReader { reader in
                    ScrollView {
                        VStack(alignment:.leading,spacing:16) {
                            #if PLAYER_X
                            Image("PlayerXWordmark").resizable().scaledToFit()
                                .frame(height:model.signedIn ? 84 : 144)
                                .frame(maxWidth:.infinity)
                                .accessibilityLabel("PlayerX")
                                .id("header")
                            #else
                            HStack {
                                Image("crest-512").resizable().scaledToFit().frame(width:44,height:54).accessibilityHidden(true)
                                Text("ΛΕΥΤΕΡΙΑ FC OS").font(.title2.bold()).foregroundStyle(accent)
                                Spacer()
                            }.id("header")
                            #endif
                            if model.signedIn && model.screen != .home && model.screen != .checking && model.screen != .blocked {
                                action("Αρχική") {
                                    if model.answers.isEmpty { model.home() } else { leave = true }
                                }
                            }
                            if !model.warning.isEmpty {
                                Text(model.warning).foregroundStyle(accent).accessibilityAddTraits(.isStaticText)
                            }
                            if model.busy { ProgressView("Παρακαλώ περίμενε…").tint(accent) }
                            #if !PLAYER_X
                            if model.clubAppActions && !typing {
                                AppStoreUpdatePanel(updates: updates, name: "ΛΕΥΤΕΡΙΑ FC OS", accent: accent)
                            }
                            #endif
                            content
                        }.frame(maxWidth:620,alignment:.leading).padding(20)
                         .frame(maxWidth:.infinity)
                         .disabled(model.busy)
                    }.scrollDismissesKeyboard(.interactively)
                     .onChange(of:model.screen) { _,_ in reader.scrollTo("header",anchor:.top) }
                     .onChange(of:model.warning) { _,message in
                         if !message.isEmpty { reader.scrollTo("header",anchor:.top) }
                     }
                }
            }
        }
        .preferredColorScheme(.dark).tint(accent)
        .onAppear { model.start() }
        .onChange(of:lifecycle) { _,phase in
            if phase == .background { model.suspend() }
            if phase == .active { model.resume() }
        }
        .onOpenURL { url in model.route(url) }
        .confirmationDialog("Οι απαντήσεις που δεν υπέβαλες θα χαθούν.",isPresented:$leave,titleVisibility:.visible) {
            Button("Έξοδος",role:.destructive) { model.home() }
            Button("Συνέχεια",role:.cancel) {}
        }
    }

    private func action(_ label: String, _ main: Bool = false, perform: @escaping () -> Void) -> some View {
        Button { typing = false; perform() } label: { Text(label) }
            .buttonStyle(MemberButton(primary:main))
    }
    private func heading(_ title: String) -> some View {
        Text(title).font(.title.bold()).accessibilityAddTraits(.isHeader)
    }
    private func note(_ text: String) -> some View {
        Text(text).font(.body).foregroundStyle(muted).lineSpacing(4)
    }
    private func field(_ label: String, _ text: Binding<String>, _ type: UIKeyboardType = .default) -> some View {
        VStack(alignment:.leading,spacing:6) {
            Text(label).font(.subheadline)
            TextField(label,text:text).keyboardType(type).focused($typing).autocorrectionDisabled()
                .textContentType(.none).padding(12).frame(minHeight:52).background(raised)
        }
    }
    @ViewBuilder private var content: some View {
        switch model.screen {
        case .signIn,.register,.sms,.identities,.consent: signIn
        case .home: home
        case .checking: EmptyView()
        case .blocked:
            action("Επανάληψη",true) { model.refresh() }
            action("Αποσύνδεση") { model.logout() }
            action("Διαγραφή σύνδεσης μόνο από αυτή τη συσκευή") { model.clear() }
        case .calendar: calendar
        case .announcements: announcements
        case .subscription: subscription
        case .lesson,.classroom,.weekly: classroom
        case .unit,.enrollment,.questions,.score: journey
        }
    }

    @ViewBuilder private var signIn: some View {
        switch model.screen {
        case .signIn,.register:
            heading(model.screen == .register ? "Δημιουργία λογαριασμού" : "Σύνδεση")
            if Client.school && model.screen == .signIn {
                note("Παίζεις στη ΛΕΥΤΕΡΙΑ; Η σχολή είναι δωρεάν για τους παίκτες μας.")
                action("Συνέχεια με ΛΕΥΤΕΡΙΑ FC OS",true) { model.begin() }
                Text("Σύνδεση με συνδρομή").font(.headline)
            }
            field("Κινητό με κωδικό χώρας",$model.phone,.phonePad)
            if model.screen == .register {
                field("Όνομα",$model.first)
                field("Επώνυμο",$model.last)
                field("Ημερομηνία γέννησης (ΕΕΕΕ-ΜΜ-ΗΗ)",$model.birthday,.numbersAndPunctuation)
            }
            action("Αποστολή κωδικού SMS",true) { model.sms() }
            #if !PLAYER_X
            if model.clubAppActions { FootVersLauncher() }
            #endif
            if Client.school {
                action(model.screen == .register ? "Πίσω στη σύνδεση" : "Δημιουργία λογαριασμού") {
                    model.form(model.screen == .signIn)
                }
            }
            #if PLAYER_X
            HStack(spacing:12) {
                Image("crest-512").resizable().scaledToFit().frame(width:34,height:38).accessibilityHidden(true)
                Text("ΛΕΥΤΕΡΙΑ FC ACADEMY").font(.footnote.bold()).foregroundStyle(muted)
            }.frame(maxWidth:.infinity)
            #endif
        case .sms:
            heading("Έλεγχος κινητού")
            SecureField("Εξαψήφιος κωδικός SMS",text:$model.code)
                .textContentType(.oneTimeCode).keyboardType(.numberPad).focused($typing)
                .padding(12).frame(minHeight:52).background(raised)
            action("Σύνδεση",true) { model.verify() }
            action("Άλλος αριθμός ή νέος κωδικός") { model.form() }
        case .identities:
            heading("Επίλεξε ρόλο")
            rows(page.rows("identities")) { identity in
                if let role = MemberSession.clubRoles[identity["role"]] {
                    action(role+" · "+identity["name"]) { model.verify(identity["role"]) }
                }
            }
            action("Επιστροφή") { model.form() }
        case .consent:
            heading("Σύνδεση στο PlayerX")
            note(model.name+", θέλεις να χρησιμοποιήσεις τον λογαριασμό παίκτη σου για δωρεάν πρόσβαση στη σχολή;")
            action("Έγκριση σύνδεσης",true) { model.approve() }
            action("Ακύρωση") { model.home() }
        default: EmptyView()
        }
    }
    @ViewBuilder private var home: some View {
        if Client.school {
            heading("Η σχολή μου")
            Text("Δωρεάν πρόσβαση παίκτη").foregroundStyle(accent)
            menu
        } else {
            heading(model.name)
            Text(MemberSession.clubRoles[model.role] ?? "").foregroundStyle(accent)
            #if !PLAYER_X
            if model.clubAppActions { FootVersLauncher() }
            #endif
            if model.role == "parent" { action("Μαθήματα για γονείς",true) { model.article(.academy) } }
            if model.role == "player" { action("Άνοιγμα PlayerX",true) { model.launchSchool() } }
            if model.role == "management", let org = model.organization {
                Text(org["organization_name"].isEmpty ? "Επίλεξε οργανισμό" : org["organization_name"]).font(.headline)
                rows(org.rows("available_organizations")) { option in
                    if option["id"] != org["organization_id"] {
                        action(option["name"]) { model.selectOrganization(option["id"]) }
                    }
                }
                if !org["organization_id"].isEmpty {
                    action("Πρόγραμμα") { model.calendar() }
                    action("Ανακοινώσεις") { model.announcements() }
                }
            } else {
                action("Πρόγραμμα") { model.calendar() }
                action("Ανακοινώσεις") { model.announcements() }
            }
            ForEach(model.available,id:\.self) { role in
                action("Αλλαγή ρόλου · " + (MemberSession.clubRoles[role] ?? "")) { model.selectRole(role) }
            }
        }
        action("Αποσύνδεση") { model.logout() }
    }
    private func rows<V:View>(_ data: [Record], @ViewBuilder row: @escaping (Record) -> V) -> some View {
        ForEach(data.indices,id:\.self) { i in row(data[i]) }
    }
    @ViewBuilder private var announcements: some View {
        heading("Ανακοινώσεις")
        if page.rows("announcements").isEmpty { note("Δεν υπάρχουν ανακοινώσεις.") }
        rows(page.rows("announcements")) { item in
            Text(item["group_name"]).foregroundStyle(accent)
            Text(item["title"]).font(.headline)
            note(item["body"])
            Divider()
        }
        if let more = Int(page["next_offset"]) { action("Περισσότερες") { model.announcements(more) } }
    }
    @ViewBuilder private var calendar: some View {
        heading("Πρόγραμμα")
        Text(page["month"]).font(.headline)
        rows(page.rows("players")) { member in
            if member["id"] == page["selected_player_id"] { Text(member["name"]).foregroundStyle(accent) }
            else if model.role == "parent" { action(member["name"]) { model.calendar(page["month"],member["id"]) } }
        }
        HStack {
            action("Προηγούμενος μήνας") { model.changeMonth(-1) }
            action("Επόμενος μήνας") { model.changeMonth(1) }
        }
        if page.rows("items").isEmpty { note("Δεν υπάρχουν δραστηριότητες για αυτόν τον μήνα.") }
        rows(page.rows("items")) { item in
            Text(item["date"]+"  "+item["start_time"]).foregroundStyle(accent)
            Text(item["title"]).font(.title3.bold())
            if !item["location"].isEmpty { note(item["location"]) }
            if item.flag("is_cancelled") { note("Ακυρώθηκε") }
            else if ["parent","player"].contains(model.role) { attendance(item) }
            Divider()
        }
        if let more = Int(page["next_offset"]) {
            action("Συνέχεια") { model.calendar(page["month"],page["selected_player_id"],more) }
        }
    }
    @ViewBuilder private func attendance(_ item: Record) -> some View {
        let reply = item.rows("responses").first { $0["player_id"] == page["selected_player_id"] }
        ForEach(["going","not_going","maybe"],id:\.self) { status in
            let label = status == "going" ? "Πάω" : status == "maybe" ? "Ίσως" : "Δεν πάω"
            if reply?["status"] == status { Text("Η απάντησή μου · "+label).foregroundStyle(accent) }
            else { action(label) { model.reply(item,status) } }
        }
    }
    @ViewBuilder private var menu: some View {
        action("Η διαδρομή μου",true) { model.journey() }
        if model.external {
            action("Επόμενο μάθημα") { model.article(.academy) }
        } else if Client.school && model.role == "player" {
            ForEach(ClassroomOwner.allCases,id:\.self) { owner in
                Text(owner.label).font(.headline).foregroundStyle(accent).accessibilityAddTraits(.isHeader)
                action("Η τάξη μου") { model.classroom(owner) }
                action("Επόμενο μάθημα") { model.article(owner) }
                action("Εβδομαδιαίο κουίζ") { model.weekly(owner) }
            }
        }
    }
    private func localTime(_ raw: String) -> String {
        let parser = ISO8601DateFormatter()
        parser.formatOptions = [.withInternetDateTime,.withFractionalSeconds]
        guard let date = parser.date(from:raw) ?? ISO8601DateFormatter().date(from:raw) else { return "—" }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier:"el_CY")
        formatter.timeZone = TimeZone(identifier:"Asia/Nicosia")
        formatter.dateFormat = "dd/MM/yyyy HH:mm"
        return formatter.string(from:date)
    }
    @ViewBuilder private var subscription: some View {
        heading("Η συνδρομή μου")
        let labels = ["active":"Ενεργή συνδρομή","pending":"Αναμονή επιβεβαίωσης πληρωμής",
                      "age_review_required":"Χρειάζεται έλεγχος ηλικίας",
                      "parent_only":"Η συνδρομή δεν περιλαμβάνει μαθήματα παικτών.",
                      "past_due":"Η συνδρομή δεν είναι πλέον ενεργή."]
        Text(labels[page["status"]] ?? "Χρειάζεσαι συνδρομή για να ξεκινήσεις.").foregroundStyle(accent)
        if !page["expires_at"].isEmpty { note("Λήξη · "+localTime(page["expires_at"])) }
        if let cents = Int(page["monthly_price_cents"]), cents > 0, page["currency"] == "EUR" {
            note(String(format:"%.2f € / μήνα",locale:Locale(identifier:"el_CY"),Double(cents)/100))
        }
        if page["status"] == "active" { menu }
        else { note("Για ενεργοποίηση ή ανανέωση επικοινώνησε με τη σχολή.") }
        action("Ανανέωση κατάστασης") { model.home() }
        action("Αποσύνδεση") { model.logout() }
    }
    @ViewBuilder private var classroom: some View {
        if let owner = model.classroomOwner {
            if model.role == "player" { Text(owner.label).font(.headline).foregroundStyle(accent) }
            classroomPage(owner)
        }
    }
    @ViewBuilder private func classroomPage(_ owner: ClassroomOwner) -> some View {
        switch model.screen {
        case .lesson:
            heading(model.role == "parent" ? "Μαθήματα για γονείς" : "Το μάθημά μου")
            if let item = page.nested("next") {
                Text(item["title"]).font(.title2.bold())
                note(item["body"])
                action("Ολοκλήρωση μαθήματος",true) { model.complete(item) }
            } else { note("Δεν υπάρχει άλλο διαθέσιμο μάθημα.") }
        case .classroom:
            heading("Η τάξη μου")
            if let lessons = page.nested("lessons"), let quizzes = page.nested("quizzes") {
                Text(lessons["completed"]+" / "+lessons["approved"]+" μαθήματα").foregroundStyle(accent)
                note("Εβδομάδες με ολοκληρωμένο κουίζ · "+quizzes["completed_weeks"])
                note(lessons["next_title"])
                action("Επόμενο μάθημα",true) { model.article(owner) }
                action("Εβδομαδιαίο κουίζ") { model.weekly(owner) }
            }
        case .weekly:
            heading("Εβδομαδιαίο κουίζ")
            if !page.flag("started") { action("Έναρξη πρώτης εβδομάδας",true) { model.weekly(owner,start:true) } }
            else if let quiz = page.nested("quiz") {
                Text(quiz["title"]).font(.title2.bold())
                questions(quiz,owner:owner)
            } else { note("Δεν υπάρχει νέο κουίζ αυτή την εβδομάδα.") }
        default: EmptyView()
        }
    }

    @ViewBuilder private func questions(_ quiz: Record, owner: ClassroomOwner? = nil) -> some View {
        rows(quiz.rows("questions")) { question in
            Text(question["prompt"]).font(.headline)
            let options = question.options("choices")
            let key = question["id"]
            ForEach(options.indices,id:\.self) { index in
                let selected = model.answers[key] == index
                Button { model.answers[key] = index } label: {
                    HStack {
                        Image(systemName:selected ? "checkmark.circle.fill" : "circle")
                        Text(options[index]).foregroundStyle(.white).multilineTextAlignment(.leading)
                        Spacer()
                    }.frame(minHeight:48).contentShape(Rectangle())
                }.accessibilityAddTraits(selected ? .isSelected : [])
            }
            Divider()
        }
        action("Υποβολή απαντήσεων",true) { model.submit(quiz,owner:owner) }
    }
    @ViewBuilder private var journey: some View {
        switch model.screen {
        case .enrollment:
            heading("Η διαδρομή μου")
            if page["status"] == "not_started" { action("Εγγραφή στη σχολή",true) { model.journey(true) } }
            else { note("Η σχολή ελέγχει την προηγούμενη πρόοδό σου.") }
        case .unit:
            heading("Η διαδρομή μου")
            switch page["status"] {
            case "not_released","no_approved_unit":
                note("Επίλεξε γλώσσα για την πρώτη διαθέσιμη ενότητα.")
                action("Ελληνικά",true) { model.delivery("release",locale:"el") }
                action("English") { model.delivery("release",locale:"en") }
            case "released": unit
            case "locked": note("Η ενότητα δεν έχει ξεκλειδώσει ακόμη.")
            case "no_approved_next_unit": note("Η επόμενη ενότητα δεν έχει εγκριθεί ακόμη.")
            default: note("Η σχολή ελέγχει τη διαθεσιμότητα της ενότητάς σου.")
            }
            action("Ανανέωση") { model.journey() }
        case .questions:
            heading("Αξιολόγηση")
            questions(page)
        case .score:
            heading("Αποτέλεσμα")
            if let owner = model.classroomOwner { Text(owner.label).font(.headline).foregroundStyle(accent) }
            Text(page["score"]+" / "+page["total"]+" σωστές απαντήσεις").font(.title2.bold()).foregroundStyle(accent)
            rows(page.rows("feedback")) { item in
                Text("Ερώτηση "+item["sequence"]+(item.flag("correct") ? " · Σωστά" : " · Δες ξανά")).font(.headline)
                note(item["explanation"])
            }
            action("Επιστροφή στη σχολή",true) { model.home() }
        default: EmptyView()
        }
    }
    @ViewBuilder private var unit: some View {
        if let lesson = page.nested("lesson"), let clock = page.nested("clock") {
            Text("Ενότητα "+page["unit_number"]+" · "+page["estimated_minutes"]+" λεπτά").foregroundStyle(accent)
            Text(lesson["title"]).font(.title2.bold())
            note(page["objective"]); note(lesson["body"])
            if page["lesson_completed_at"].isEmpty {
                action("Ολοκλήρωση μαθήματος",true) { model.delivery("complete") }
            } else if let grade = page.nested("assessment") {
                Text(grade["score"]+" / "+grade["total"]+" σωστές απαντήσεις").foregroundStyle(accent)
                if clock.flag("next_ready") { action("Επόμενη ενότητα",true) { model.delivery("advance") } }
                else { note("Επόμενη ενότητα στις "+localTime(clock["next_at"])) }
            } else if clock.flag("quiz_ready") {
                action("Έναρξη αξιολόγησης",true) { model.delivery("assessment") }
            } else { note("Η αξιολόγηση ανοίγει στις "+localTime(clock["quiz_at"])) }
        }
    }
}

#if !PLAYER_X
@MainActor
private struct FootVersLauncher: View {
    @Environment(\.scenePhase) private var lifecycle
    @State private var ticket: UUID?
    @State private var failed = false

    private var ready: Bool {
        lifecycle == .active && UIApplication.shared.applicationState == .active &&
            Bundle.main.bundleIdentifier == "cy.lefteria.os" && !Client.school
    }

    private var installedLink: URL? {
        guard let host = Bundle.main.object(forInfoDictionaryKey: "FootVersHost") as? String,
              host.utf8.count <= 248, !host.hasSuffix(".invalid"),
              host != Client.clubHost, host != Client.playerxHost,
              host.range(of: #"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{1,63}\z"#,
                         options: .regularExpression) != nil else { return nil }
        return URL(string: "https://\(host)/app/footvers/open")
    }

    private var store: URL? {
        let bundle = Bundle.main
        guard bundle.object(forInfoDictionaryKey: "FootVersPublished") as? String == "YES",
              let id = AppStoreRelease.storeID(bundle.object(forInfoDictionaryKey: "FootVersAppStoreID") as? String),
              id != AppStoreRelease.storeID(bundle.object(forInfoDictionaryKey: "ClubOSAppStoreID") as? String)
        else { return nil }
        return AppStoreRelease.destination(id)
    }

    private func open() async {
        guard let request = ticket, !Task.isCancelled else { return }
        defer { if ticket == request { ticket = nil } }
        guard ready else { return }
        if let link = installedLink,
           await UIApplication.shared.open(link, options: [.universalLinksOnly: true]) { return }
        guard ready, ticket == request, !Task.isCancelled else { return }
        guard let store else { failed = true; return }
        let opened = await UIApplication.shared.open(store)
        if ready && ticket == request && !Task.isCancelled { failed = !opened }
    }

    var body: some View {
        Button {
            guard ready, ticket == nil else { return }
            failed = false
            ticket = UUID()
        } label: {
            Label(ticket == nil ? "Άνοιγμα FootVers" : "Άνοιγμα…", systemImage: "soccerball")
        }
        .buttonStyle(MemberButton(primary: false))
        .disabled(ticket != nil)
        .accessibilityHint(store == nil ? "Άνοιγμα της εγκατεστημένης εφαρμογής." :
            "Αν το FootVers δεν ανοίξει, θα μεταφερθείς στο App Store.")
        .task(id: ticket) { await open() }
        .onDisappear { ticket = nil }
        if failed {
            Text(store == nil ? "Το FootVers δεν άνοιξε. Η σελίδα εγκατάστασης δεν είναι ακόμη διαθέσιμη." :
                "Το FootVers και η σελίδα του στο App Store δεν άνοιξαν. Δοκίμασε ξανά αργότερα.")
                .font(.footnote).foregroundStyle(accent)
        }
    }
}
#endif
