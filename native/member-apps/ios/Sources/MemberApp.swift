import SwiftUI
import UniformTypeIdentifiers

private struct ParentReceipt: FileDocument {
    static var readableContentTypes: [UTType] { [.pdf] }
    let bytes: Data
    init(_ bytes: Data) { self.bytes = bytes }
    init(configuration: ReadConfiguration) throws { throw CocoaError(.fileReadUnsupportedScheme) }
    func fileWrapper(configuration: WriteConfiguration) throws -> FileWrapper {
        guard ClubFinance.pdf(bytes) else { throw CocoaError(.fileWriteUnknown) }
        return FileWrapper(regularFileWithContents:bytes)
    }
}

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

struct MemberButton: ButtonStyle {
    let primary: Bool
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.font(.headline).multilineTextAlignment(.center)
            .foregroundStyle(primary ? ink : .white).padding(12)
            .frame(maxWidth:.infinity,minHeight:52).background(primary ? accent : raised)
            .clipShape(RoundedRectangle(cornerRadius:14))
            .opacity(configuration.isPressed ? 0.7 : 1)
    }
}

@MainActor
private struct MemberView: View {
    @StateObject private var model = MemberSession()
    #if !PLAYER_X
    @StateObject private var updates = AppStoreUpdates(bundleID: "cy.lefteria.os", key: "ClubOSAppStoreID")
    @State private var visit = FootVersVisit.initial
    private var readyForUpdates: Bool { lifecycle == .active && model.clubAppActions && !typing }
    #endif
    @Environment(\.scenePhase) private var lifecycle
    @Environment(\.dynamicTypeSize) private var textSize
    @State private var leave = false
    @State private var directory: MemberSession.MenuSource?
    @FocusState private var typing: Bool
    #if PLAYER_X
    @StateObject private var intro = PlayerXIntro()
    #endif
    private var page: Record { model.result }

    var body: some View {
        ZStack {
            ink.ignoresSafeArea()
            if lifecycle == .active {
                ScrollViewReader { reader in
                    ScrollView {
                        VStack(alignment:.leading,spacing:16) {
                            Color.clear.frame(height:0).id("header").accessibilityHidden(true)
                            if !model.hasHeader { signInBrand }
                            if !model.warning.isEmpty {
                                Text(model.warning).foregroundStyle(accent).accessibilityAddTraits(.isStaticText)
                            }
                            if model.busy { ProgressView("Παρακαλώ περίμενε…").tint(accent) }
                            #if !PLAYER_X
                            if readyForUpdates && updates.hasNotice {
                                AppStoreUpdatePanel(updates: updates, name: "ΛΕΥΤΕΡΙΑ FC OS", accent: accent)
                            }
                            #endif
                            content
                        }.frame(maxWidth:620,alignment:.leading).padding(20)
                         .frame(maxWidth:.infinity)
                         .disabled(model.busy)
                    }.scrollDismissesKeyboard(.interactively)
                     .safeAreaInset(edge:.top,spacing:0) {
                         if model.hasHeader {
                             MemberHeader(model:model,tint:accent,menu:{
                                 guard model.canNavigate else { return }
                                 typing = false
                                 directory = model.openMenu()
                             },back:{
                                 typing = false
                                 if model.answers.isEmpty { model.back() } else { leave = true }
                             },choose:{ choose($0,reader:reader) })
                         }
                     }
                     .safeAreaInset(edge:.bottom,spacing:0) {
                         if let current = model.section, !typing {
                             MemberDock(navigation:model.navigation,current:current,tint:accent) {
                                 choose($0,reader:reader)
                             }.disabled(!model.canNavigate)
                         }
                     }
                     .sheet(item:$directory) { source in
                         if model.acceptsMenu(source), lifecycle == .active {
                             MemberDirectory(navigation:model.navigation,current:source.section,tint:accent,
                                 close:{ directory = nil },
                                 choose:{ route in
                                     guard directory?.id == source.id, model.acceptsMenu(source) else { return }
                                     choose(route,reader:reader)
                                 },
                                 launch:{ task in
                                     guard directory?.id == source.id, lifecycle == .active else { return }
                                     directory = nil
                                     typing = false
                                     model.openTask(task,from:source)
                                 })
                         }
                     }
                     .onChange(of:model.screen) { _,screen in
                         if screen != .calendar { reader.scrollTo("header",anchor:.top) }
                     }
                     .onChange(of:model.quiz?.position) { _,_ in reader.scrollTo("header",anchor:.top) }
                     .onChange(of:model.matchReview?.id) { _,_ in reader.scrollTo("header",anchor:.top) }
                     .onChange(of:model.agendaRevision) { _,_ in reader.scrollTo("header",anchor:.top) }
                     .onChange(of:model.warning) { _,message in
                         if !message.isEmpty { reader.scrollTo("header",anchor:.top) }
                     }
                }
                #if PLAYER_X
                .allowsHitTesting(model.schoolPopup == nil)
                .accessibilityHidden(model.schoolPopup != nil)
                #endif
                #if PLAYER_X
                if let popup = model.schoolPopup {
                    SchoolCelebration(model:model,popup:popup).id(popup.id)
                }
                #endif
            }
        }
        #if PLAYER_X
        .modifier(PlayerXIntroLayer(intro: intro))
        .modifier(ReadingFilmPicker(model:model,film:model.film))
        #endif
        .preferredColorScheme(.dark).tint(accent)
        #if !PLAYER_X
        .modifier(AppStoreUpdateLifecycle(updates: updates, name: "ΛΕΥΤΕΡΙΑ FC OS", enabled: readyForUpdates))
        .onChange(of: model.signedIn) { _, _ in visit = .initial }
        .onChange(of: model.screen) { _, screen in
            if ![.home, .signIn, .checking].contains(screen) { visit = .initial }
        }
        #endif
        .fileExporter(isPresented:Binding(get:{ model.receiptData != nil },set:{ if !$0 { model.dismissPDF() } }),
                      document:model.receiptData.map(ParentReceipt.init),contentType:.pdf,defaultFilename:"Receipt") { outcome in
            model.dismissPDF()
            if case .failure = outcome, model.screen == .finance { model.warning = "Η αποθήκευση δεν ολοκληρώθηκε." }
        }
        .onChange(of:model.screen) { _,_ in directory = nil; leave = false }
        .onChange(of:model.busy) { _,busy in if busy { directory = nil } }
        .onChange(of:model.familyChoice) { _,_ in directory = nil }
        .onAppear { model.start() }
        .onChange(of:lifecycle) { _,phase in
            if phase != .active { directory = nil; leave = false }
            if phase == .background { model.suspend() }
            if phase == .active { model.resume() }
        }
        .onOpenURL { url in
            #if PLAYER_X
            intro.dismiss()
            #endif
            model.route(url)
        }
        .confirmationDialog("Οι απαντήσεις που δεν υπέβαλες θα χαθούν.",isPresented:$leave,titleVisibility:.visible) {
            Button("Έξοδος",role:.destructive) { model.back(discard:true) }
            Button("Συνέχεια",role:.cancel) {}
        }
    }

    private func choose(_ route: MemberNavigation.Route, reader: ScrollViewProxy? = nil) {
        directory = nil
        typing = false
        guard lifecycle == .active, model.canNavigate else { return }
        if route == .calendar, model.calendarFocus != nil { model.fullCalendar(revision:model.agendaRevision) }
        else if route == model.section { reader?.scrollTo("header",anchor:.top) }
        else { model.navigate(route) }
    }
    @ViewBuilder private var signInBrand: some View {
        #if PLAYER_X
        Image("PlayerXWordmark").resizable().scaledToFit()
            .frame(height:model.signedIn ? 84 : 144)
            .frame(maxWidth:.infinity)
            .accessibilityLabel("PlayerX")
        #else
        HStack {
            Image("crest-512").resizable().scaledToFit().frame(width:44,height:54).accessibilityHidden(true)
            Text("ΛΕΥΤΕΡΙΑ FC OS").font(.title2.bold()).foregroundStyle(accent)
            Spacer(minLength: 0)
            if readyForUpdates {
                Menu {
                    AppStoreUpdateAction(updates: updates, name: "ΛΕΥΤΕΡΙΑ FC OS")
                    if let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String {
                        Text("Έκδοση \(version)")
                    }
                } label: {
                    Image(systemName: "ellipsis.circle").font(.title2)
                        .frame(minWidth: 44, minHeight: 44)
                }
                .accessibilityLabel("Μενού εφαρμογής")
                .accessibilityHint("Έλεγχος για ενημέρωση του ΛΕΥΤΕΡΙΑ FC OS")
            }
        }
        #endif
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
                .textContentType(.none).padding(12).frame(minHeight:52).background(raised,in:RoundedRectangle(cornerRadius:12))
        }
    }
    @ViewBuilder private var content: some View {
        switch model.screen {
        case .signIn,.register,.sms,.identities,.consent: signIn
        case .home: home
        case .account: account
        case .classes: classes
        case .checking: EmptyView()
        case .blocked:
            action("Επανάληψη",true) { model.refresh() }
            action("Αποσύνδεση") { model.logout() }
            action("Διαγραφή σύνδεσης μόνο από αυτή τη συσκευή") { model.clear() }
        case .calendar:
            if let target = model.matchTarget { squad(target) }
            else if let target = model.activeReplies { participation(target) }
            else if let focus = model.calendarFocus { activity(focus.item) }
            else { calendar }
        case .alerts: alerts
        case .report: coachReport
        case .goals: athleticGoals
        case .finance: finance
        case .announcements: announcements
        case .subscription: subscription
        case .schoolNotices: schoolNotices
        #if PLAYER_X
        case .awards,.progress: SchoolPanel(model:model)
        case .checkingUnit:
            if !model.busy {
                action("Έλεγχος κατάστασης",true) { model.journey() }
                otherCourse
            }
        case .learned,.checkingLesson:
            if let owner = model.classroomOwner, !model.busy {
                heading(owner.label)
                if model.screen == .learned {
                    Text("✓  Ολοκλήρωσες το μάθημα").foregroundStyle(accent)
                    note(page["title"])
                    action("Επόμενο μάθημα",true) { model.classContinuation(owner) }
                    if !model.external {
                        action("Εβδομαδιαίο κουίζ") { model.classContinuation(owner,weeklyQuiz:true) }
                    }
                } else { action("Έλεγχος κατάστασης",true) { model.classContinuation(owner) } }
                action("Η διαδρομή μου") { model.schoolLink(.journey) }
            }
        case .reading(let step): ReadingView(model:model,step:step)
        #endif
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
            if let hint = model.signInHint { note(hint) }
            action("Αποστολή κωδικού SMS",true) { model.sms() }
                .disabled(model.signInHint != nil)
            #if !PLAYER_X
            if model.clubAppActions { FootVersLauncher(model: model, visit: $visit) }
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
                .padding(12).frame(minHeight:52).background(raised,in:RoundedRectangle(cornerRadius:12))
            note(MemberForm.codeHint(model.code))
            action("Σύνδεση",true) { model.verify() }
                .disabled(!MemberForm.codeReady(model.code))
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
    @ViewBuilder private func shortcut(_ route: MemberNavigation.Route) -> some View {
        if model.navigation.menu.contains(route) {
            Button { choose(route) } label: {
                HStack(spacing:14) {
                    Image(systemName:route.symbol).font(.title3).foregroundStyle(accent).frame(width:24)
                    Text(route == .calendar ? model.scheduleTitle : route.title)
                        .font(.headline).multilineTextAlignment(.leading)
                    Spacer(minLength:2)
                    Image(systemName:"arrow.right").foregroundStyle(muted)
                }.padding(.horizontal,16).padding(.vertical,12).frame(minHeight:58)
                    .background(raised,in:RoundedRectangle(cornerRadius:14))
                    .contentShape(Rectangle())
            }.buttonStyle(.plain)
        }
    }
    private var homeColumns: [GridItem] {
        textSize > .xLarge ? [GridItem(.flexible())] : [GridItem(.adaptive(minimum:145),spacing:10)]
    }

    private func tile(_ title: String, _ symbol: String, detail: String? = nil,
                      selected: Bool = false, perform: @escaping () -> Void) -> some View {
        Button(action:perform) {
            VStack(alignment:.leading,spacing:6) {
                HStack {
                    Image(systemName:symbol).font(.title3).foregroundStyle(accent)
                    Spacer(minLength:4)
                    Image(systemName:selected ? "checkmark.circle.fill" : "arrow.up.right")
                        .foregroundStyle(selected ? accent : muted)
                }.accessibilityHidden(true)
                Text(title).font(.headline)
                if let detail { Text(detail).font(.subheadline).foregroundStyle(selected ? accent : muted) }
            }
            .fixedSize(horizontal:false,vertical:true).multilineTextAlignment(.leading)
            .padding(12).frame(maxWidth:.infinity,minHeight:84,alignment:.leading)
            .background(selected ? accent.opacity(0.13) : raised,in:RoundedRectangle(cornerRadius:16))
            .overlay { RoundedRectangle(cornerRadius:16).stroke(selected ? accent : Color.white.opacity(0.08)) }
            .contentShape(Rectangle())
        }.buttonStyle(.plain)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    @ViewBuilder private func childCards(_ family: MemberNavigation.Family, home: Bool,
                                         choose: @escaping (String) -> Void) -> some View {
        if family.profiles.isEmpty {
            Label("Δεν υπάρχει συνδεδεμένο παιδί.",systemImage:"person.2").foregroundStyle(muted)
            if home { action("Ανανέωση") { model.glance() } }
        } else {
            LazyVGrid(columns:family.profiles.count == 1 ? [GridItem(.flexible())] : homeColumns,spacing:10) {
                ForEach(family.profiles) { profile in
                    let current = profile.id == family.current?.id
                    tile(profile.label,"person.crop.circle",detail:ClubAgenda.owners[profile.child.organization],
                         selected:current) { choose(profile.id) }
                        .disabled(current && !home)
                        .accessibilityHint(current ? (home ? "Άνοιγμα προγράμματος" : "") : "Επιλογή παιδιού")
                }
            }
        }
    }

    @ViewBuilder private func homeTile(_ route: MemberNavigation.Route, title: String? = nil, detail: String? = nil) -> some View {
        if model.navigation.menu.contains(route) {
            tile(title ?? route.title,route.symbol,detail:detail) { choose(route) }
        }
    }

    private var clubActions: some View {
        let child = model.homeAgenda?.family?.current
        return LazyVGrid(columns:homeColumns,spacing:10) {
            if let card = model.homeAgenda, let target = card.goalTarget {
                tile("Αθλητικοί στόχοι","target",detail:child?.label ?? target.name) {
                    guard lifecycle == .active else { return }
                    model.openGoals(sequence:card.sequence)
                }
            }
            if model.role == "parent" {
                homeTile(.calendar,detail:child?.label)
                if let child, child.child.academy {
                    homeTile(.finance,title:"Χρεώσεις",detail:child.label)
                } else {
                    tile("Χρεώσεις","wallet.pass",detail:"Όλα τα παιδιά") { model.finances(nil) }
                }
                homeTile(.parents)
            } else {
                if model.role == "player" { homeTile(.playerX) }
                if model.role == "coach" { homeTile(.report) }
                homeTile(.calendar,title:model.scheduleTitle)
                homeTile(.alerts,detail:model.homeUnread > 0 ? "\(model.homeUnread) αδιάβαστες" : nil)
                if model.role == "management" { homeTile(.account) }
            }
            homeTile(.news)
        }
    }

    @ViewBuilder private func upcoming(_ card: MemberSession.HomeAgenda, _ next: Record) -> some View {
        let when = next["date"] == card.day ? "Σήμερα" : ClubAgenda.label(next["date"],day:true)
        let mayReply = ClubAgenda.canReply(next,role:model.role,selected:card.selected)
        let reply = card.replyLabel.map { $0+" · Αλλαγή" } ?? "Δήλωση συμμετοχής"
        MemberFeature(overline:when+" · "+String(next["start_time"].prefix(5)),
                      title:next["title"],tint:accent) {
            if let profile = card.family?.current {
                Label(profile.label,systemImage:"person.crop.circle").font(.headline)
            } else if card.selected.isEmpty, let owner = ClubAgenda.owners[next["organization_id"]] {
                Label(owner,systemImage:"person.3").font(.headline)
            }
            eventPlace(next)
            action(mayReply ? reply : "Άνοιγμα δραστηριότητας",true) {
                model.openAgenda(.next,sequence:card.sequence)
            }.accessibilityHint("Άνοιγμα δραστηριότητας στο πρόγραμμα")
            dayActions(card)
        }
    }

    @ViewBuilder private func dayActions(_ card: MemberSession.HomeAgenda) -> some View {
        if card.pending > 0 {
            action("Χωρίς απάντηση · \(card.pending)") { model.openAgenda(.pending,sequence:card.sequence) }
        }
        action("Πρόγραμμα ημέρας",card.next == nil) { model.openAgenda(.today,sequence:card.sequence) }
        if !model.dailySummary.isEmpty {
            Text(model.dailySummary).font(.subheadline).foregroundStyle(muted)
        }
    }

    private var dayCard: some View {
        Group {
            if let card = model.homeAgenda, let next = card.next {
                upcoming(card,next)
            } else if let card = model.homeAgenda {
                MemberFeature(overline:card.family?.current?.label ?? "Σήμερα",
                              title:ClubAgenda.label(card.day,day:true),tint:accent) {
                    dayActions(card)
                }
            } else if model.homeReadFailed {
                note(model.dailySummary)
                action("Ανανέωση προγράμματος",true) { model.retryHomeAgenda() }
                if model.homeSelectionFailed {
                    action("Επιλογή από την αρχή") { model.resetHomeChild() }
                } else { action("Πρόγραμμα ημέρας") { choose(.today) } }
            } else {
                ProgressView("Έλεγχος προγράμματος…").tint(accent)
                action("Πρόγραμμα ημέρας",true) { choose(.today) }
            }
        }.task(id:model.homeAgenda?.expires) {
            if let expires = model.homeAgenda?.expires { await model.expireAgenda(expires) }
        }
    }

    @ViewBuilder private var home: some View {
        if Client.school {
            schoolHome
        } else {
            if !model.name.isEmpty { heading(model.name) }
            if model.role == "management" { workspace }
            if model.agendaReady {
                if model.role == "parent" {
                    Text("Τα παιδιά μου").font(.title3.bold()).accessibilityAddTraits(.isHeader)
                    if let card = model.homeAgenda, let family = card.family {
                        childCards(family,home:true) { model.chooseHomeChild($0,sequence:card.sequence) }
                    }
                }
                dayCard
                clubActions
                if let family = model.homeAgenda?.family, family.current?.child.academy == true, family.profiles.count > 1 {
                    action("Χρεώσεις για όλα τα παιδιά") { model.finances(nil) }
                }
            }
            #if !PLAYER_X
            if model.clubAppActions {
                FootVersLauncher(model:model,visit:$visit)
                Menu {
                    AppStoreUpdateAction(updates:updates,name:"ΛΕΥΤΕΡΙΑ FC OS")
                    if let version = Bundle.main.object(forInfoDictionaryKey:"CFBundleShortVersionString") as? String {
                        Text("Έκδοση "+version)
                    }
                } label: { Label("Ενημερώσεις εφαρμογής",systemImage:"arrow.triangle.2.circlepath").frame(minHeight:44) }
            }
            #endif
        }
    }
    @ViewBuilder private var account: some View {
        heading("Ο λογαριασμός μου")
        let role = MemberSession.clubRoles[model.role] ?? "Συνδρομή"
        MemberFeature(overline:Client.school ? "PlayerX" : "ΛΕΥΤΕΡΙΑ FC OS",
                      title:model.name.isEmpty ? role : model.name,tint:accent) {
            if !model.name.isEmpty { Text(role).foregroundStyle(accent) }
            schoolCodeLabel
        }
        if Client.school {
            if model.external {
                shortcut(.updates)
                action("Η συνδρομή μου") { choose(.home) }
            }
        } else {
            ForEach(model.available,id:\.self) { role in
                action("Αλλαγή ρόλου · " + (MemberSession.clubRoles[role] ?? "")) { model.selectRole(role) }
            }
        }
        action("Αποσύνδεση") { model.logout() }
    }
    @ViewBuilder private var workspace: some View {
        if let scope = model.organization {
            if scope.combined {
                Text("Οργανισμός").font(.headline).accessibilityAddTraits(.isHeader)
                let choices: [String?] = [nil] + scope.options.map { Optional($0) }
                LazyVGrid(columns:[GridItem(.adaptive(minimum:textSize > .large ? 158 : 110),spacing:8)],spacing:8) {
                    ForEach(choices,id:\.self) { owner in
                        let selected = model.organizationFilter == owner
                        let title = ClubAgenda.owners[owner ?? ""] ?? "Όλα"
                        action(title,selected) {
                            if !selected { model.filterOrganization(owner) }
                        }.accessibilityAddTraits(selected ? .isSelected : [])
                    }
                }
            } else {
                Text(ClubAgenda.owners[scope.owner ?? ""] ?? "Επίλεξε οργανισμό").font(.headline)
                ForEach(scope.options,id:\.self) { id in
                    if id != scope.owner, let name = ClubAgenda.owners[id] {
                        action(name) { model.selectOrganization(id) }
                    }
                }
            }
        } else {
            action("Έλεγχος οργανισμού") { model.refresh() }
        }
    }
    @ViewBuilder private var filterLabel: some View {
        if let id = model.organizationFilter, let label = ClubAgenda.owners[id] {
            Text(label).font(.headline).foregroundStyle(accent)
        }
    }
    private func rows<V:View>(_ data: [Record], @ViewBuilder row: @escaping (Record) -> V) -> some View {
        ForEach(data.indices,id:\.self) { i in row(data[i]) }
    }
    @ViewBuilder private var announcements: some View {
        heading("Ανακοινώσεις")
        filterLabel
        if let archive = model.archive {
            let notices = model.matchingNotices
            note("Σελίδα \(archive.offset / ClubAnnouncements.size + 1) · Ώρα Κύπρου")
            action("Ανανέωση") { model.announcements(archive.offset) }
            field("Αναζήτηση σε αυτή τη σελίδα",Binding(get:{ model.noticeQuery },set:{ model.searchNotices($0) }))
                .submitLabel(.search)
            if !model.noticeQuery.isEmpty {
                action("Καθαρισμός αναζήτησης") { model.searchNotices("") }
            } else {
                note("Τίτλος, τμήμα ή προεπισκόπηση")
            }
            if notices.isEmpty {
                note(archive.visible.isEmpty ? "Δεν υπάρχουν ανακοινώσεις για την επιλογή σου σε αυτή τη σελίδα." :
                     "Δεν βρέθηκε ανακοίνωση σε αυτή τη σελίδα.")
            } else {
                note("Ανακοινώσεις · \(notices.count)")
            }
            ForEach(notices) { item in
                let full = model.fullNotice?.id == item.id ? model.fullNotice?.body : nil
                Text((ClubAgenda.owners[item.owner] ?? "")+" · "+item.name).foregroundStyle(accent)
                note(item.dateLabel)
                Text(item.title).font(.headline).accessibilityAddTraits(.isHeader)
                note(full ?? item.preview)
                if item.expandable {
                    action(full == nil ? "Ολόκληρη η ανακοίνωση" : "Σύμπτυξη") { model.toggleNotice(item) }
                        .accessibilityHint(Text(item.title))
                }
                Divider()
            }
            if archive.offset > 0 {
                action("Νεότερες ανακοινώσεις") { model.announcements(archive.offset-ClubAnnouncements.size) }
            }
            if let next = archive.next {
                action("Παλαιότερες ανακοινώσεις") { model.announcements(next) }
            }
            if archive.offset > ClubAnnouncements.size {
                action("Πρώτη σελίδα") { model.announcements() }
            }
        }
    }
    @ViewBuilder private func inboxSearch(_ label: String, _ count: Int) -> some View {
        TextField(label,text:Binding(get:{model.inboxQuery}, set:{model.inboxQuery = String($0.prefix(120))}))
            .focused($typing).autocorrectionDisabled().textInputAutocapitalization(.never)
            .padding(12).frame(minHeight:52).background(raised,in:RoundedRectangle(cornerRadius:12))
        if !model.inboxQuery.isEmpty {
            note("Αποτελέσματα · \(count)")
            action("Καθαρισμός αναζήτησης") { model.inboxQuery = "" }
        }
    }
    @ViewBuilder private var alerts: some View {
        heading("Ειδοποιήσεις")
        filterLabel
        if let page = model.inbox {
            if let detail = model.alertDetail {
                let item = detail.item
                action("Επιστροφή στις ειδοποιήσεις") { model.closeAlert() }
                Text(item.title).font(.title3.bold())
                note((ClubAgenda.owners[item.owner] ?? "")+" · "+item.name)
                note(item.dateLabel)
                note(page.unseen.contains(item.id) ? "Αδιάβαστη · Η κατάσταση αλλάζει μόνο με σήμανση." : "Αναγνωσμένη")
                Text(detail.text).lineSpacing(4)
                if page.unseen.contains(item.id) {
                    action("Σήμανση ως αναγνωσμένη",true) { model.markSeen() }
                }
            } else {
                action("Ανανέωση") { model.alerts(page.offset) }
                if !page.enabled {
                    note("Οι ειδοποιήσεις είναι απενεργοποιημένες. Οι ανακοινώσεις παραμένουν διαθέσιμες.")
                } else {
                    Text("Αδιάβαστες · \(page.unread)"+(model.organizationFilter == nil ? "" : " σε αυτή τη σελίδα"))
                        .font(.headline).foregroundStyle(accent)
                    note("Σελίδα \(page.offset/30+1) · Ώρα Κύπρου")
                    note("Αναγνωσμένες σε αυτή τη σελίδα · \(page.visible.count-page.unseen.count) από \(page.visible.count)")
                    Toggle("Μόνο αδιάβαστες · \(page.unseen.count) σε αυτή τη σελίδα", isOn: $model.unreadOnly)
                    let rows = page.visible.filter {
                        (!model.unreadOnly || page.unseen.contains($0.id)) && $0.matches(model.inboxQuery)
                    }
                    inboxSearch("Αναζήτηση σε αυτή τη σελίδα",rows.count)
                    if rows.isEmpty {
                        note(!model.inboxQuery.isEmpty ? "Δεν βρέθηκε ειδοποίηση σε αυτή τη σελίδα." :
                             model.unreadOnly ? "Δεν υπάρχουν αδιάβαστες ειδοποιήσεις σε αυτή τη σελίδα." :
                             "Δεν υπάρχουν ειδοποιήσεις σε αυτή τη σελίδα.")
                    }
                    ForEach(rows) { item in
                        note((ClubAgenda.owners[item.owner] ?? "")+" · "+item.name+" · "+item.dateLabel)
                        action((page.unseen.contains(item.id) ? "Νέα · " : "")+item.title) { model.openAlert(item) }
                    }
                    if page.offset > 0 { action("Νεότερες") { model.alerts(page.offset-30) } }
                    if let next = page.next { action("Παλαιότερες") { model.alerts(next) } }
                }
                action("Όλες οι ανακοινώσεις") { model.announcements() }
            }
        } else if !model.busy { action("Νέα προσπάθεια") { model.alerts(model.inboxOffset) } }
    }

    @ViewBuilder private var coachReport: some View {
        heading("Παρουσίες προπόνησης")
        if model.fromCalendar { action("Πίσω στην επιλογή μου") { model.back() } }
        if let report = model.report {
            Text("Ακαδημία · "+ClubAgenda.label(report.month)).font(.headline)
            Text(report.rate).font(.title2.bold()).foregroundStyle(accent)
            if report.sessions > 0 {
                note("Προπονήσεις με καταχωρίσεις · \(report.sessions)")
                Text("Παρουσίες · \(report.present)     Απουσίες · \(report.absent)")
            }
            note("Μετρούν μόνο οι καταχωρίσεις στο παρουσιολόγιο των ομάδων σου.")
            action("Ανανέωση") { model.attendanceReport(report.month) }
            if let prev = ClubAgenda.month(report.month,shift:-1) {
                action("Προηγούμενος μήνας") { model.attendanceReport(prev) }
            }
            if let next = ClubAgenda.month(report.month,shift:1), next <= ClubAgenda.current() {
                action("Επόμενος μήνας") { model.attendanceReport(next) }
            }
            action("Πρόγραμμα μήνα") { model.calendar(report.month) }
        } else if !model.busy { action("Νέα προσπάθεια") { model.attendanceReport(model.reportMonth) } }
    }

    @ViewBuilder private func squad(_ target: ClubAgenda.ResponseTarget) -> some View {
        heading("Αποστολή αγώνα")
        action("Πίσω στο πρόγραμμα") { model.closeMatch() }
        Text(target.title).font(.headline)
        note(ClubAgenda.label(target.date,day:true)+" · "+(ClubAgenda.owners[target.owner] ?? ""))
        action("Ανανέωση") { model.openMatch(target) }
        if let sheet = model.match {
            if sheet.stale { note("Η σύνθεση άλλαξε. Έλεγξε ξανά την αποστολή.") }
            else if sheet.squad.isEmpty { note("Δεν έχει οριστεί αποστολή.") }
            else if let review = model.matchReview {
                heading("Έλεγχος παρουσιών")
                Text("Παρόντες · \(review.here.count)").font(.headline).foregroundStyle(accent)
                ForEach(review.here) { Text($0.label) }
                Text("Απόντες · \(review.away.count)").font(.headline)
                ForEach(review.away) { Text($0.label) }
                action("Οριστική καταχώριση",true) { model.confirmPlayers(review) }
                action("Ακύρωση") { model.cancelReview() }
            } else if sheet.canEdit() {
                squadEditor(sheet)
            } else {
                if model.matchSaved { Text("Οι παρουσίες καταχωρίστηκαν.").foregroundStyle(accent) }
                if sheet.confirmed { Text("Παρόντες · \(sheet.present.count) / \(sheet.squad.count)").font(.headline) }
                else { note("Προβολή αποστολής · \(sheet.squad.count) παίκτες") }
                ForEach(sheet.squad) { player in
                    Text(player.label).font(.headline)
                    note(sheet.confirmed ? (sheet.present.contains(player.id) ? "Παρών" : "Απών") : (player.starter ? "Βασικός" : "Αναπληρωματικός"))
                }
            }
        } else if !model.busy { note("Ανανέωσε για να ελέγξεις την τελευταία καταχώριση.") }
    }

    @ViewBuilder private func squadEditor(_ sheet: ClubMatch) -> some View {
        let visible = sheet.squad.filter { $0.matches(model.squadQuery) }
        Text("Παρόντες · \(model.checked.count) / \(sheet.squad.count)").font(.headline)
        note("Επίλεξε μόνο όσους βρίσκονται στο γήπεδο. Ο έλεγχος περιλαμβάνει όλη την αποστολή.")
        field("Αναζήτηση παίκτη ή αριθμού",Binding(get:{ model.squadQuery },set:{ model.squadQuery = String($0.prefix(120)) }))
            .submitLabel(.search)
        if !model.squadQuery.isEmpty {
            note("Αποτελέσματα · \(visible.count) από \(sheet.squad.count)")
            action("Καθαρισμός αναζήτησης") { model.squadQuery = "" }
        }
        ForEach(visible) { player in
            let present = model.checked.contains(player.id)
            Button { model.togglePlayer(player.id) } label: {
                Label(player.label,systemImage:present ? "checkmark.square.fill" : "square")
                    .frame(maxWidth:.infinity,minHeight:48,alignment:.leading)
            }.accessibilityValue(present ? "Παρών" : "Χωρίς επιλογή")
        }
        action("Έλεγχος παρουσιών · \(model.checked.count)",true) { model.reviewPlayers() }
            .disabled(model.checked.isEmpty)
    }

    private func listFilter<T: Hashable>(_ title: String, options: [T], selected: Binding<T>,
                                         label: @escaping (T) -> String) -> some View {
        Menu {
            Picker(title, selection: selected) {
                ForEach(options, id: \.self) { option in Text(label(option)).tag(option) }
            }
        } label: {
            Label(label(selected.wrappedValue), systemImage: "line.3.horizontal.decrease.circle")
                .frame(maxWidth:.infinity,minHeight:48,alignment:.leading)
        }.accessibilityLabel(title).accessibilityValue(label(selected.wrappedValue))
    }

    @ViewBuilder private var athleticGoals: some View {
        heading("Αθλητικοί στόχοι")
        if let target = model.goalTarget {
            Label(target.name+" · Ακαδημία",systemImage:"person.crop.circle")
                .font(.headline).foregroundStyle(accent)
        }
        if let goals = model.goals {
            if goals.isEmpty {
                note("Δεν έχουν κοινοποιηθεί αθλητικοί στόχοι.")
            } else {
                let active = goals.filter { $0.progress < 100 }
                Text("Ολοκληρωμένοι · \(goals.count-active.count) από \(goals.count)").font(.headline)
                Toggle("Μόνο σε εξέλιξη · \(active.count)",isOn:$model.activeGoalsOnly)
                    .frame(minHeight:48)
                if model.activeGoalsOnly && active.isEmpty { note("Όλοι οι στόχοι ολοκληρώθηκαν.") }
                ForEach(model.activeGoalsOnly ? active : goals) { goal in
                    VStack(alignment:.leading,spacing:8) {
                        Text(goal.title).font(.headline)
                        Text(goal.progress == 100 ? "Ολοκληρώθηκε" : "Σε εξέλιξη · \(goal.progress)%")
                            .foregroundStyle(accent)
                        ProgressView(value:Double(goal.progress),total:100).tint(accent)
                            .accessibilityLabel(goal.title)
                        if let date = goal.targetDate {
                            let day = date.split(separator:"-").reversed().joined(separator:"/")
                            Label("Ημερομηνία στόχου · "+day,systemImage:"calendar")
                                .font(.subheadline).foregroundStyle(muted)
                        }
                    }.frame(maxWidth:.infinity,alignment:.leading).padding(14)
                        .background(raised,in:RoundedRectangle(cornerRadius:16))
                }
            }
        }
        if !model.busy {
            action(model.goals == nil ? "Νέα προσπάθεια" : "Ανανέωση") { model.refreshGoals() }
        }
    }

    @ViewBuilder private var finance: some View {
        heading("Οικονομικά")
        if let wallet = model.wallet {
            let child = model.childFilter
            let today = ClubDay.today()
            let due = wallet.items(child,.due,today).reduce(0) { $0 + $1.cents }
            note("Για πληρωμή έως σήμερα · "+today.split(separator:"-").reversed().joined(separator:"/"))
            Text(wallet.fees.count == 100 && due == 0 ? "Μη επιβεβαιωμένο" : ClubFinance.money(due))
                .font(.largeTitle.bold()).foregroundStyle(accent)
            if wallet.fees.count == 100 { note("Τα ποσά αφορούν μόνο τις 100 πιο πρόσφατες χρεώσεις της οικογένειας.") }
            if wallet.children.count > 1 || child != nil {
                Menu {
                    Button("Όλα τα παιδιά") { model.finances(nil) }
                    ForEach(wallet.children) { profile in
                        Button(profile.label) { model.finances(profile.id) }
                    }
                } label: {
                    Label(wallet.children.first(where:{ $0.id == child })?.label ?? "Όλα τα παιδιά",systemImage:"person.2")
                        .frame(maxWidth:.infinity,minHeight:48,alignment:.leading)
                }
            }
            action("Ανανέωση") { model.finances(child) }
            let filter = model.feeFilter
            listFilter("Προβολή χρεώσεων",options:ClubFinance.Filter.allCases,selected:$model.feeFilter) { option in
                option.rawValue+" (\(wallet.count(child,option,today)))"
            }
            if wallet.count(child,filter,today) == 0 {
                note(filter == .receipts ? "Δεν υπάρχουν αποδείξεις στην τρέχουσα προβολή." :
                     "Δεν υπάρχουν χρεώσεις στην τρέχουσα προβολή.")
            }
            ForEach(ClubFinance.Bucket.allCases.filter { filter.includes($0) },id:\.self) { bucket in
                let rows = wallet.items(child,bucket,today)
                if !rows.isEmpty {
                    let total = rows.reduce(0) { $0 + $1.cents }
                    Text(bucket.rawValue+" · "+ClubFinance.money(total)).font(.headline).foregroundStyle(accent)
                    ForEach(rows) { fee in
                        let label = wallet.children.first(where:{ $0.id == fee.child })?.label ?? ""
                        Text(label+" · "+ClubAgenda.label(fee.month)).font(.headline)
                        note(ClubFinance.money(fee.cents)+" · Προθεσμία "+fee.date)
                        if fee.receipt != nil {
                            action("Αποθήκευση απόδειξης PDF") { model.receipt(fee) }
                                .accessibilityHint(Text(label+" · "+ClubAgenda.label(fee.month)))
                        }
                        Divider()
                    }
                }
            }
        } else if model.feeChoiceUnavailable {
            Text("Χρεώσεις Ακαδημίας").font(.headline)
            note("Δεν επιβεβαιώθηκε το επιλεγμένο παιδί στην Ακαδημία. Μπορείς να επιλέξεις άλλο παιδί από την αρχική.")
            action("Επιλογή παιδιού",true) { choose(.home) }
            action("Όλα τα παιδιά της Ακαδημίας") { model.finances(nil) }
        } else if !model.busy { action("Νέα προσπάθεια") { model.finances(model.childFilter) } }
    }

    @ViewBuilder private var calendar: some View {
        let visible = model.visibleRows("items")
        let pending = ClubAgenda.unanswered(visible,role:model.role,selected:page["selected_player_id"])
        let shown = model.calendarItems
        heading(model.dayOnly ? "Σήμερα" : model.scheduleTitle)
        let paged = model.pageOffset > 0 || !(page.values["next_offset"] is NSNull)
        HStack(spacing:4) {
            Button { model.changeMonth(-1) } label: { Image(systemName:"chevron.left").frame(width:48,height:48) }
                .accessibilityLabel("Προηγούμενος μήνας")
            Text(ClubAgenda.label(page["month"])).font(.headline).foregroundStyle(accent)
                .multilineTextAlignment(.center).frame(maxWidth:.infinity).accessibilityAddTraits(.isHeader)
            Button { model.changeMonth(1) } label: { Image(systemName:"chevron.right").frame(width:48,height:48) }
                .accessibilityLabel("Επόμενος μήνας")
        }
        filterLabel
        calendarChild
        dayPicker(paged:paged)
        ViewThatFits(in:.horizontal) {
            HStack(spacing:8) { calendarActions.fixedSize(horizontal:true,vertical:false) }
                .frame(maxWidth:.infinity)
            VStack(spacing:8) { calendarActions }
        }
        if model.role == "coach" && page["month"] <= ClubAgenda.current() {
            action("Παρουσίες προπόνησης") { model.attendanceReport(page["month"]) }
        }
        if model.pageOffset > 0 {
            action("Αρχή του μήνα") { model.changeMonth(0) }
            if model.pageOffset > 200 {
                action("Προηγούμενη σελίδα") { model.calendar(page["month"],page["selected_player_id"],model.pageOffset-200,keepFilter:true) }
            }
        }
        if model.pendingOnly || !pending.isEmpty || (paged && !page["selected_player_id"].isEmpty) {
            action("Χωρίς απάντηση · \(pending.count)"+(model.pendingOnly ? "   ×" : ""),model.pendingOnly) {
                model.togglePending()
            }.accessibilityLabel(model.pendingOnly ? "Χωρίς απάντηση · \(pending.count) · Προβολή όλου του προγράμματος" :
                                    "Μόνο δραστηριότητες χωρίς απάντηση · \(pending.count)")
        }
        calendarSearch(shown.count)
        if shown.isEmpty {
            note(!model.calendarQuery.isEmpty || model.calendarKind != .all ?
                 "Δεν βρέθηκε δραστηριότητα με αυτά τα φίλτρα σε αυτή τη σελίδα." : model.pinnedDay != nil ?
                 (paged ? "Δεν υπάρχουν δραστηριότητες για αυτή την ημέρα σε αυτή τη σελίδα." : "Δεν υπάρχουν δραστηριότητες για αυτή την ημέρα.") :
                 model.dayOnly ? "Δεν υπάρχουν σημερινές δραστηριότητες σε αυτή τη σελίδα." :
                 model.pendingOnly ? "Δεν εκκρεμεί απάντηση σε αυτή τη σελίδα." :
                 !paged && page.rows("items").isEmpty ? "Δεν υπάρχουν δραστηριότητες για αυτόν τον μήνα." :
                 "Δεν υπάρχουν δραστηριότητες για την επιλογή σου σε αυτή τη σελίδα.")
        }
        ForEach(shown.indices,id:\.self) { i in
            VStack(alignment:.leading,spacing:10) { event(shown[i]) }
                .frame(maxWidth:.infinity,alignment:.leading).padding(14)
                .background(Color(white:0.065),in:RoundedRectangle(cornerRadius:18))
                .overlay(RoundedRectangle(cornerRadius:18).stroke(Color(white:0.17)))
        }
        if let more = Int(page["next_offset"]), more > model.pageOffset, more <= 100000 {
            action("Συνέχεια") { model.calendar(page["month"],page["selected_player_id"],more,keepFilter:true) }
        }
    }
    @ViewBuilder private func calendarSearch(_ count: Int) -> some View {
        let revision = model.agendaRevision
        let query = Binding<String>(get:{ model.calendarQuery },set:{ value in
            model.filterCalendar(value,kind:model.calendarKind,revision:revision)
        })
        HStack(spacing:8) {
            Image(systemName:"magnifyingglass").foregroundStyle(muted).accessibilityHidden(true)
            TextField("Τίτλος, τοποθεσία ή ώρα",text:query).focused($typing).autocorrectionDisabled()
                .accessibilityLabel("Αναζήτηση σε αυτή τη σελίδα").submitLabel(.search)
                .onSubmit { typing = false }
            if !model.calendarQuery.isEmpty {
                Button { query.wrappedValue = "" } label: {
                    Image(systemName:"xmark.circle.fill").frame(width:44,height:48)
                }.accessibilityLabel("Καθαρισμός αναζήτησης")
            }
            Menu {
                ForEach(ClubDay.Kind.allCases,id:\.self) { kind in
                    Button { model.filterCalendar(model.calendarQuery,kind:kind,revision:revision) } label: {
                        if kind == model.calendarKind { Label(kind.label,systemImage:"checkmark") }
                        else { Text(kind.label) }
                    }
                }
            } label: {
                Image(systemName:model.calendarKind == .all ? "line.3.horizontal.decrease.circle" :
                      "line.3.horizontal.decrease.circle.fill").font(.title2).frame(width:44,height:48)
            }.accessibilityLabel("Είδος δραστηριότητας").accessibilityValue(model.calendarKind.label)
        }.padding(.leading,12).padding(.trailing,4).frame(minHeight:52)
            .background(raised,in:RoundedRectangle(cornerRadius:14))
        if !model.calendarQuery.isEmpty || model.calendarKind != .all {
            Text(model.calendarKind.label+" · \(count) στη σελίδα").font(.subheadline.bold()).foregroundStyle(accent)
            action("Καθαρισμός φίλτρων") { model.filterCalendar("",kind:.all,revision:revision) }
        }
    }

    @ViewBuilder private func dayPicker(paged: Bool) -> some View {
        let days = model.calendarDays
        let revision = model.agendaRevision
        let today = ClubDay.today()
        let selected = model.dayOnly ? today : model.pinnedDay
        let pageLabel = paged ? " · Σελίδα \(model.pageOffset / 200 + 1)" : ""
        let legend = days.contains(where:{ $0.cancelled > 0 }) ? "  * Περιλαμβάνονται ακυρώσεις" : ""
        note("Δραστηριότητες ανά ημέρα"+pageLabel+legend)
        ScrollViewReader { reader in
            ScrollView(.horizontal,showsIndicators:false) {
                HStack(spacing:6) {
                    ForEach(days,id:\.date) { slot in
                        dayButton(slot,selected:slot.date == selected,today:slot.date == today,revision:revision)
                            .id(slot.date)
                    }
                }
            }
            .onChange(of:revision,initial:true) { _,_ in
                let target = selected ?? today
                if days.contains(where:{ $0.date == target }) { reader.scrollTo(target,anchor:.center) }
                else if let first = days.first { reader.scrollTo(first.date,anchor:.leading) }
            }
        }
        if let pin = model.pinnedDay { Text(ClubAgenda.label(pin,day:true)).font(.headline) }
    }

    private func dayButton(_ slot: ClubDay.DayCount,selected: Bool,today: Bool,revision: Int) -> some View {
        let count = slot.total == 0 ? "–" : "\(slot.total)" + (slot.cancelled > 0 ? "*" : "")
        let label = (today ? "Σήμερα · " : "") + slot.label
        return Button { model.pickDay(slot.date,revision:revision) } label: {
            VStack(spacing:3) {
                Text(slot.weekday).font(.caption.bold())
                Text(String(slot.date.suffix(2))).font(.headline.monospacedDigit())
                Text(count).font(.caption.bold().monospacedDigit())
            }.padding(.vertical,8).padding(.horizontal,6).frame(minWidth:48,minHeight:48)
                .foregroundStyle(selected ? Color.black : today || slot.total > 0 ? accent : Color(white:0.74))
                .background(selected ? accent : raised,in:RoundedRectangle(cornerRadius:14))
                .overlay(RoundedRectangle(cornerRadius:14).stroke(today ? accent : Color.clear))
        }.buttonStyle(.plain)
            .accessibilityLabel(label+" · Δραστηριότητες \(slot.total) · Ακυρωμένες \(slot.cancelled)")
            .accessibilityAddTraits(selected ? .isSelected : [])
    }

    @ViewBuilder private var calendarChild: some View {
        let revision = model.agendaRevision
        if model.role == "parent", let family = MemberNavigation.Family(page.values,expected:model.familyChoice) {
            childCards(family,home:false) { model.chooseCalendarChild($0,revision:revision) }
        } else if let selected = page.rows("players").first(where:{ $0["id"] == page["selected_player_id"] }) {
            Text(selected["name"]).font(.headline)
        }
    }

    @ViewBuilder private var calendarActions: some View {
        let revision = model.agendaRevision
        if model.pinnedDay != nil {
            action("Όλος ο μήνας") { model.pickDay(nil,revision:revision) }
        } else if page["month"] == ClubAgenda.current() {
            action(model.dayOnly ? "Όλος ο μήνας" : "Σήμερα") { model.toggleDay() }
        } else {
            action("Τρέχων μήνας") { model.calendar(ClubAgenda.current(),page["selected_player_id"]) }
        }
        action("Ανανέωση") {
            model.calendar(model.dayOnly ? ClubAgenda.current() : page["month"],page["selected_player_id"],
                           model.pageOffset,keepFilter:true,today:model.dayOnly)
        }
    }
    private func eventTime(_ item: Record) -> String {
        let last = item["end_date"]
        let span = last.isEmpty || last == item["date"] ? "" : " – "+ClubAgenda.label(last,day:true)
        let kind = (ClubDay.Kind(rawValue:item["kind"]) ?? .all).title
        return kind+" · "+ClubAgenda.label(item["date"],day:true)+span+"  "+item["start_time"]
    }

    @ViewBuilder private func eventPlace(_ item: Record) -> some View {
        if !item["location"].isEmpty {
            Label(item["location"],systemImage:"mappin.and.ellipse").fixedSize(horizontal:false,vertical:true)
        }
        if !item.flag("is_cancelled"), !item["arrival_time"].isEmpty {
            Label("Άφιξη · "+item["arrival_time"],systemImage:"clock").foregroundStyle(muted)
        }
    }

    /// One verified event or the full calendar. Both share the same live actions.
    @ViewBuilder private func activity(_ item: Record) -> some View {
        let revision = model.agendaRevision
        let owner = ClubAgenda.owners[item["organization_id"]] ?? ""
        if let current = MemberNavigation.Family(page.values,expected:model.familyChoice)?.current {
            Label(current.label+" · "+owner,systemImage:"person.crop.circle")
                .font(.headline).accessibilityAddTraits(.isHeader)
        } else {
            Label(owner,systemImage:"person.3").font(.headline)
        }
        MemberFeature(overline:eventTime(item),title:item["title"],tint:accent) {
            eventPlace(item)
            if model.verifyingReply == nil {
                eventActions(item,focused:true)
            } else if !model.busy {
                action("Ανανέωση δραστηριότητας",true) { model.refreshActivity() }
            }
        }
        if model.verifyingReply == nil {
            action("Όλο το πρόγραμμα") { model.fullCalendar(revision:revision) }
        }
        if !item["member_summary"].isEmpty || !item["preparation"].isEmpty {
            DisclosureGroup {
                VStack(alignment:.leading,spacing:10) { eventNotes(item) }
                    .frame(maxWidth:.infinity,alignment:.leading)
            } label: { Label("Οδηγίες και προετοιμασία",systemImage:"info.circle").font(.headline).frame(minHeight:48) }
            .id(revision)
        }
    }

    @ViewBuilder private func eventNotes(_ item: Record) -> some View {
        if !item["member_summary"].isEmpty { note(item["member_summary"]) }
        if !item.flag("is_cancelled"), !item["preparation"].isEmpty { note(item["preparation"]) }
    }

    @ViewBuilder private func event(_ item: Record) -> some View {
        Text(eventTime(item)).foregroundStyle(accent)
        Text(item["title"]).font(.title3.bold()).accessibilityAddTraits(.isHeader)
        if ["coach","management"].contains(model.role), let owner = ClubAgenda.owners[item["organization_id"]] {
            note(owner)
        }
        eventPlace(item)
        eventNotes(item)
        if item.flag("is_cancelled") {
            Text("Ακυρώθηκε").foregroundStyle(accent)
            if !item["cancel_reason"].isEmpty { note(item["cancel_reason"]) }
        } else { eventActions(item,focused:false) }
    }

    @ViewBuilder private func eventActions(_ item: Record,focused: Bool) -> some View {
        if let target = model.responseTarget(item) {
            action("Δηλώσεις συμμετοχής",focused) { model.responses(target) }
            if target.kind == "match" {
                action("Αποστολή και παρουσίες") { model.openMatch(target) }
            }
        }
        if ClubDay.recapPath(item,role:model.role,player:page["selected_player_id"]) != nil {
            if let details = model.postgame, details.id == item["id"], details.owner == item["organization_id"] {
                ForEach(details.lines,id:\.self) { line in note(line) }
                action("Σύμπτυξη") { model.recap(item) }
            } else { action("Στοιχεία αγώνα") { model.recap(item) } }
        } else if ClubAgenda.canReply(item,role:model.role,selected:page["selected_player_id"]) {
            if let reply = ClubDay.ownReply(item,selected:page["selected_player_id"]) {
                if focused {
                    Text(reply == .pending ? "Δήλωση συμμετοχής" : "Η δήλωσή σου")
                        .font(.headline).accessibilityAddTraits(.isHeader)
                }
                attendance(item)
            } else {
                note("Δεν επιβεβαιώθηκε η συμμετοχή. Ανανέωσε το πρόγραμμα.")
                if focused { action("Ανανέωση δραστηριότητας") { model.refreshActivity() } }
            }
        }
    }
    @ViewBuilder private func participation(_ target: ClubAgenda.ResponseTarget) -> some View {
        heading("Δηλώσεις συμμετοχής")
        action("Πίσω στο πρόγραμμα") { model.closeResponses() }
        Text(target.title).font(.title3.bold())
        note(ClubAgenda.label(target.date,day:true)+" · "+(ClubAgenda.owners[target.owner] ?? ""))
        action("Ανανέωση") { model.responses(target) }
        if let page = model.staffReplies {
            note("Διαθεσιμότητα παικτών · Σελίδα \(target.offset / 200 + 1)")
            if page.names.isEmpty { note("Δεν υπάρχουν παίκτες σε αυτή τη σελίδα.") }
            ForEach(ClubAgenda.Answer.allCases,id:\.self) { answer in
                let names = page.names[answer] ?? []
                Text("\(answer.title) · \(names.count)").font(.headline).foregroundStyle(accent)
                    .accessibilityAddTraits(.isHeader)
                ForEach(names.indices,id:\.self) { index in Text(names[index]) }
            }
            if target.offset > 0 {
                action("Προηγούμενη σελίδα") { model.changeResponses(target.offset-200) }
            }
            if let next = page.next {
                action("Επόμενη σελίδα") { model.changeResponses(next) }
            }
        }
    }
    @ViewBuilder private func attendance(_ item: Record) -> some View {
        ViewThatFits(in:.horizontal) {
            HStack(spacing:6) { replyOptions(item).fixedSize(horizontal:true,vertical:false) }
                .frame(maxWidth:.infinity)
            VStack(spacing:6) { replyOptions(item) }
        }
    }
    private func replyOptions(_ item: Record) -> some View {
        let revision = model.agendaRevision
        let reply = item.rows("responses").first { $0["player_id"] == page["selected_player_id"] }
        return ForEach(["going","not_going","maybe"],id:\.self) { status in
            let label = status == "going" ? "Πάω" : status == "maybe" ? "Ίσως" : "Δεν πάω"
            let chosen = reply?["status"] == status
            action(chosen ? "✓ "+label : label,chosen) { model.reply(item,status,revision:revision) }
                .disabled(chosen)
                .accessibilityLabel((chosen ? "Η απάντησή μου · " : "")+label+" · "+item["title"])
                .accessibilityAddTraits(chosen ? .isSelected : [])
        }
    }
    @ViewBuilder private var schoolHome: some View {
        #if PLAYER_X
        SchoolPanel(model:model)
        #endif
    }
    #if PLAYER_X
    private var otherCourse: some View {
        action(model.external ? "Επόμενο μάθημα" : "Οι τάξεις μου") {
            model.schoolLink(model.external ? .lesson : .classes)
        }
    }
    #endif
    @ViewBuilder private var classes: some View {
        heading("Οι τάξεις μου")
        action("Η διαδρομή μου") { choose(.journey) }
        ForEach(ClassroomOwner.allCases,id:\.self) { owner in
            VStack(alignment:.leading,spacing:10) {
                Text(owner.label).font(.title3.bold()).foregroundStyle(accent).accessibilityAddTraits(.isHeader)
                action("Η τάξη μου") { model.openClass(owner,.classroom) }
                action("Επόμενο μάθημα") { model.openClass(owner,.lesson) }
                action("Εβδομαδιαίο κουίζ") { model.openClass(owner,.quiz) }
            }.accessibilityElement(children:.contain).accessibilityLabel(owner.label)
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
    @ViewBuilder private var schoolCodeLabel: some View {
        if Client.school && !model.schoolCode.isEmpty {
            note("Κωδικός μαθητή · " + model.schoolCode)
        }
    }
    @ViewBuilder private var subscription: some View {
        heading("Η συνδρομή μου")
        schoolCodeLabel
        let labels = ["active":"Ενεργή συνδρομή","pending":"Αναμονή επιβεβαίωσης πληρωμής",
                      "age_review_required":"Χρειάζεται έλεγχος ηλικίας",
                      "parent_only":"Η συνδρομή δεν περιλαμβάνει μαθήματα παικτών.",
                      "past_due":"Η συνδρομή δεν είναι πλέον ενεργή."]
        Text(labels[page["status"]] ?? "Χρειάζεσαι συνδρομή για να ξεκινήσεις.").foregroundStyle(accent)
        if !page["expires_at"].isEmpty { note("Λήξη · "+localTime(page["expires_at"])) }
        if let cents = Int(page["monthly_price_cents"]), cents > 0, page["currency"] == "EUR" {
            note(String(format:"%.2f € / μήνα",locale:Locale(identifier:"el_CY"),Double(cents)/100))
        }
        if page["status"] == "active" { schoolHome }
        else { note("Για ενεργοποίηση ή ανανέωση επικοινώνησε με τη σχολή.") }
        shortcut(.updates)
        action("Ανανέωση κατάστασης") { model.home() }
    }
    @ViewBuilder private var schoolNotices: some View {
        heading("Ενημερώσεις συνδρομής")
        if let review = model.schoolReview {
            Text("Αδιάβαστες στις πρόσφατες · \(review.count)").font(.headline).foregroundStyle(accent)
            note("Τελευταία ενημέρωση · "+review.date+" · Ώρα Κύπρου")
            note("Θα σημειωθούν ως αναγνωσμένες και τυχόν παλαιότερες ενημερώσεις εκτός λίστας. Όσες φτάσουν αργότερα θα μείνουν αδιάβαστες.")
            action("Ακύρωση") { model.cancelSchoolReview() }
            action("Σήμανση όλων ως αναγνωσμένων",true) { model.schoolUpdates(mark:true) }
        } else if let page = model.schoolInbox {
            note("Έως 30 πρόσφατες ενημερώσεις · Ώρα Κύπρου")
            Toggle("Μόνο αδιάβαστες · \(page.unread) από \(page.items.count)", isOn: $model.unreadOnly)
            action("Ανανέωση") { model.schoolUpdates() }
            listFilter("Κατηγορία ενημερώσεων",options:SchoolNotices.Topic.allCases,selected:$model.schoolTopic) { topic in
                topic.rawValue+" (\(page.filtered(topic,unreadOnly:model.unreadOnly).count))"
            }
            let rows = page.filtered(model.schoolTopic,unreadOnly:model.unreadOnly,query:model.inboxQuery)
            inboxSearch("Αναζήτηση στις πρόσφατες ενημερώσεις",rows.count)
            if rows.isEmpty {
                note(!model.inboxQuery.isEmpty || model.schoolTopic != .all ? "Δεν βρέθηκε ενημέρωση με αυτά τα φίλτρα." :
                     model.unreadOnly ? "Δεν υπάρχουν αδιάβαστες ενημερώσεις." : "Δεν υπάρχουν ακόμη ενημερώσεις.")
            }
            ForEach(rows) { row in
                note((row.seen ? "" : "Νέα · ")+row.date)
                Text(row.text).lineSpacing(4)
            }
            if page.readThrough(model.schoolTopic,query:model.inboxQuery) != nil {
                action("Έλεγχος πριν από τη σήμανση όλων") { model.reviewSchoolUpdates() }
            }
        } else if !model.busy { action("Νέα προσπάθεια") { model.schoolUpdates() } }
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
            #if PLAYER_X
            action("Η διαδρομή μου") { model.schoolLink(.journey) }
            #endif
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
                questions(quiz)
            } else { note("Δεν υπάρχει νέο κουίζ αυτή την εβδομάδα.") }
        default: EmptyView()
        }
    }

    @ViewBuilder private func questions(_ payload: Record) -> some View {
        let items = payload.rows("questions")
        if let step = model.quiz, step.keys.count == items.count {
            if step.sent {
                if !model.busy {
                    note("Έλεγξε αν καταχωρίστηκαν οι απαντήσεις σου.")
                    action("Έλεγχος κατάστασης",true) { model.checkSubmission(step.id) }
                }
            } else {
                VStack(alignment:.leading,spacing:14) {
                    Text(step.reviewing ? "Έλεγχος απαντήσεων" : "Ερώτηση \(step.position+1) από \(items.count)")
                        .font(.title3.bold()).foregroundStyle(accent).accessibilityAddTraits(.isHeader)
                    ProgressView(value:Double(step.answers.count),total:Double(items.count)) {
                        Text("Απαντήσεις · \(step.answers.count) / \(items.count)").font(.subheadline)
                    }.tint(accent)
                    if step.reviewing { reviewQuiz(step,items) }
                    else if items.indices.contains(step.position) { questionStep(step,items[step.position]) }
                }.frame(maxWidth:.infinity,alignment:.leading).padding(14)
                    .background(raised,in:RoundedRectangle(cornerRadius:18))
            }
        } else { note("Δεν φορτώθηκαν σωστά οι ερωτήσεις. Άνοιξε ξανά την ενότητα.") }
    }

    private func questionLink(_ title: String,_ step: MemberForm.Quiz,to target: Int,primary: Bool = false) -> some View {
        action(title,primary) { model.moveQuestion(step.id,from:step.position,to:target) }
    }

    @ViewBuilder private func questionStep(_ step: MemberForm.Quiz,_ item: Record) -> some View {
        let options = item.options("choices")
        let current = step.position
        let count = step.keys.count
        Text(item["prompt"]).font(.headline)
        ForEach(options.indices,id:\.self) { index in
            let selected = step.answers[item["id"]] == index
            Button { model.chooseAnswer(step.id,at:current,choice:index) } label: {
                HStack(spacing:10) {
                    Image(systemName:selected ? "checkmark.circle.fill" : "circle").accessibilityHidden(true)
                    Text(options[index]).multilineTextAlignment(.leading)
                    Spacer(minLength:0)
                }.padding(.horizontal,12).padding(.vertical,8).frame(minHeight:52)
                    .foregroundStyle(selected ? Color.black : Color.white)
                    .background(selected ? accent : Color(white:0.19),in:RoundedRectangle(cornerRadius:14))
                    .contentShape(Rectangle())
            }.buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected : [])
        }
        let last = current+1 == count
        if !last && !step.editing {
            questionLink("Επόμενη ερώτηση",step,to:current+1,primary:true)
        }
        questionLink("Έλεγχος απαντήσεων",step,to:count,primary:last || step.editing)
        if current > 0 && !step.editing { questionLink("Προηγούμενη ερώτηση",step,to:current-1) }
    }

    @ViewBuilder private func reviewQuiz(_ step: MemberForm.Quiz,_ items: [Record]) -> some View {
        if let first = step.missing.first {
            questionLink("Πρώτη αναπάντητη ερώτηση · \(first)",step,to:first-1,primary:true)
        } else { note("Διάλεξε μια απάντηση για αλλαγή ή υπέβαλε στο τέλος.") }
        ForEach(items.indices,id:\.self) { i in
            let item = items[i]
            let options = item.options("choices")
            let answer = step.answers[item["id"]]
            Button { model.moveQuestion(step.id,from:step.position,to:i) } label: {
                HStack {
                    VStack(alignment:.leading,spacing:5) {
                        Text("\(i+1). "+item["prompt"]).font(.headline)
                        if let answer, options.indices.contains(answer) { Text(options[answer]) }
                        else { Text("Χωρίς απάντηση").foregroundStyle(accent) }
                    }.multilineTextAlignment(.leading)
                    Spacer(minLength:4)
                    Image(systemName:"pencil").foregroundStyle(accent).accessibilityHidden(true)
                }.padding(12).frame(minHeight:52)
                    .background(Color(white:0.19),in:RoundedRectangle(cornerRadius:14))
            }.buttonStyle(.plain).accessibilityHint("Επεξεργασία απάντησης")
        }
        if step.missing.isEmpty {
            action("Υποβολή απαντήσεων",true) { model.submitQuiz(step.id) }
        }
    }

    @ViewBuilder private var journey: some View {
        switch model.screen {
        case .enrollment:
            heading("Η διαδρομή μου")
            #if PLAYER_X
            otherCourse
            #endif
            if page["status"] == "not_started" { action("Εγγραφή στη σχολή",true) { model.journey(true) } }
            else { note("Η σχολή ελέγχει την προηγούμενη πρόοδό σου.") }
        case .unit:
            heading("Η διαδρομή μου")
            #if PLAYER_X
            otherCourse
            #endif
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
            #if PLAYER_X
            if let enabled = PlayerProgress.boolean(page.values["quiz_reminders_enabled"]) {
                note("Υπενθύμιση για εκκρεμή αξιολόγηση μετά από 48 ώρες · "+(enabled ? "Ενεργή" : "Ανενεργή"))
                action(enabled ? "Απενεργοποίηση υπενθύμισης" : "Ενεργοποίηση υπενθύμισης") {
                    model.setReminders(!enabled)
                }
            }
            #endif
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
            #if PLAYER_X
            if model.classroomOwner == nil { action("Η διαδρομή μου",true) { model.schoolLink(.journey) } }
            else { action("Οι τάξεις μου",true) { model.schoolLink(.classes) } }
            #endif
            action("Επιστροφή στη σχολή") { model.home() }
        default: EmptyView()
        }
    }
    @ViewBuilder private var unit: some View {
        if let lesson = page.nested("lesson"), let clock = page.nested("clock") {
            Text("Ενότητα "+page["unit_number"]+" · "+page["estimated_minutes"]+" λεπτά").foregroundStyle(accent)
            Text(lesson["title"]).font(.title2.bold())
            if page.flag("quiz_reminder") { note("Έχεις μια αξιολόγηση σε εκκρεμότητα.") }
            else if page.flag("quiz_ready_notice") { note("Η αξιολόγησή σου είναι διαθέσιμη.") }
            else if page.flag("lesson_ready_notice") { note("Το νέο σου μάθημα είναι διαθέσιμο.") }
            note(page["objective"])
            if !page["lesson_completed_at"].isEmpty { Text("✓  Ολοκλήρωσες το μάθημα").foregroundStyle(accent) }
            if page["lesson_completed_at"].isEmpty {
                note(lesson["body"])
                action("Ολοκλήρωση μαθήματος",true) { model.delivery("complete") }
            } else if let grade = page.nested("assessment") {
                Text(grade["score"]+" / "+grade["total"]+" σωστές απαντήσεις").foregroundStyle(accent)
                if clock.flag("next_ready") { action("Επόμενη ενότητα",true) { model.delivery("advance") } }
                else { note("Επόμενη ενότητα στις "+localTime(clock["next_at"])) }
            } else if clock.flag("quiz_ready") {
                action("Έναρξη αξιολόγησης",true) { model.delivery("assessment") }
            } else { note("Η αξιολόγηση ανοίγει στις "+localTime(clock["quiz_at"])) }
            #if PLAYER_X
            if !page["lesson_completed_at"].isEmpty {
                action("Εξάσκηση ανά θέση") { model.schoolLink(.practice) }
                DisclosureGroup("Δες ξανά το μάθημα") { note(lesson["body"]) }
            }
            #endif
        }
    }
}

#if !PLAYER_X
// An App Store visit can outlive the card. Keep its non-account outcome on
// MemberView while the club session rechecks itself on foregrounding.
private enum FootVersVisit: Equatable {
    case initial, visiting(UUID), returned, linkFailed, storeFailed

    var retryLinkOnly: Bool {
        self == .returned || self == .linkFailed || self == .storeFailed
    }

    var openingStore: Bool {
        if case .visiting = self { return true }
        return false
    }
}

@MainActor
private struct FootVersLauncher: View {
    @ObservedObject var model: MemberSession
    @Binding var visit: FootVersVisit
    @Environment(\.scenePhase) private var lifecycle
    @Environment(\.dynamicTypeSize) private var typeSize
    @State private var ticket: UUID?

    private var ready: Bool {
        lifecycle == .active && UIApplication.shared.applicationState == .active &&
            Bundle.main.bundleIdentifier == "cy.lefteria.os" && model.clubAppActions && !Client.school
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

    private var working: Bool { ticket != nil || visit.openingStore }

    private var explanation: String {
        switch visit {
        case .visiting:
            return "Άνοιγμα του App Store…"
        case .returned:
            return installedLink == nil ? "Μετά την εγκατάσταση, άνοιξε το FootVers από τη συσκευή σου." :
                "Αν ολοκλήρωσες την εγκατάσταση, δοκίμασε τώρα να ανοίξεις την εφαρμογή."
        case .linkFailed:
            return store == nil ? "Το FootVers δεν άνοιξε. Η εγκατάσταση από το App Store δεν είναι ακόμη διαθέσιμη." :
                "Το FootVers δεν άνοιξε. Έλεγξε αν ολοκληρώθηκε η εγκατάσταση."
        case .storeFailed:
            return "Το App Store δεν άνοιξε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά."
        case .initial:
            if store == nil {
                return installedLink == nil ? "Η εφαρμογή δεν είναι ακόμη διαθέσιμη στο App Store." :
                    "Προς το παρόν ανοίγει μόνο αν το έχεις ήδη εγκαταστήσει."
            }
            return installedLink == nil ? "Βρες την ποδοσφαιρική κοινότητα στο App Store." :
                "Αν δεν ανοίξει η εφαρμογή, θα μεταφερθείς στο App Store."
        }
    }

    private var action: String {
        if working { return "Άνοιγμα…" }
        if installedLink == nil { return "Προβολή στο App Store" }
        return visit.retryLinkOnly ? "Δοκίμασε ξανά" : "Άνοιγμα FootVers"
    }

    private func openStore() {
        guard ready, !visit.openingStore, let store else { return }
        let request = UUID()
        let outcome = $visit
        outcome.wrappedValue = .visiting(request)
        UIApplication.shared.open(store, options: [:]) { opened in
            guard outcome.wrappedValue == .visiting(request) else { return }
            outcome.wrappedValue = opened ? .returned : .storeFailed
        }
    }

    private func open() async {
        guard let request = ticket, !Task.isCancelled else { return }
        defer { if ticket == request { ticket = nil } }
        guard ready else { return }
        if let link = installedLink {
            let retry = visit.retryLinkOnly
            visit = .initial
            if await UIApplication.shared.open(link, options: [.universalLinksOnly: true]) { return }
            guard ready, ticket == request, !Task.isCancelled else { return }
            // Never bounce the user straight back to the store after a visit.
            if retry || store == nil { visit = .linkFailed; return }
        }
        openStore()
    }

    private var card: some View {
        let layout = typeSize.isAccessibilitySize
            ? AnyLayout(VStackLayout(alignment: .leading, spacing: 10))
            : AnyLayout(HStackLayout(alignment: .center, spacing: 14))
        return layout {
            Image("footvers").resizable().scaledToFit().frame(width: 56, height: 56)
                .clipShape(RoundedRectangle(cornerRadius: 12)).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 5) {
                Text("FootVers").font(.headline).foregroundStyle(.white)
                Text(explanation).font(.subheadline).foregroundStyle(muted)
                if installedLink != nil || store != nil {
                    Label(action, systemImage: installedLink == nil ? "arrow.down.app" : "arrow.up.right")
                        .font(.subheadline.bold()).foregroundStyle(accent)
                }
            }
            .fixedSize(horizontal: false, vertical: true)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .multilineTextAlignment(.leading)
        .padding(14)
        .background(raised, in: RoundedRectangle(cornerRadius: 16))
        .overlay { RoundedRectangle(cornerRadius: 16).stroke(accent.opacity(0.35)) }
        .contentShape(Rectangle())
    }

    var body: some View {
        if installedLink != nil || store != nil {
            Button {
                guard ready, !working else { return }
                ticket = UUID()
            } label: { card }
            .buttonStyle(.plain)
            .disabled(working)
            .accessibilityLabel(installedLink == nil ? "FootVers στο App Store" : "Άνοιγμα FootVers")
            .accessibilityHint(explanation)
            .task(id: ticket) { await open() }
            .onDisappear { ticket = nil }
            .onChange(of: visit) { _, result in
                if ready && result != .initial { UIAccessibility.post(notification: .announcement, argument: explanation) }
            }
            if (visit == .linkFailed || visit == .storeFailed) && installedLink != nil && store != nil {
                Button("Προβολή στο App Store") { openStore() }
                    .frame(minHeight: 44).disabled(working)
            }
        } else {
            card.accessibilityElement(children: .combine)
        }
    }
}
#endif
