import SwiftUI

private let ink = Color(white: 8 / 255)
private let surface = Color(white: 18 / 255)
let gold = Color(red: 246 / 255, green: 187 / 255, blue: 56 / 255)

enum Channel: String, CaseIterable {
    case club = "Νέα", community = "Για εσένα", following = "Ακολουθείς"
}

struct ReportTarget: Identifiable {
    let id = UUID()
    let postID: UUID
    let version: Int
    let feedRevision: Int
    let author: String
}

enum ReportOutcome { case choosing, sending, accepted, limited, unconfirmed }

@MainActor
final class StreamModel: ObservableObject {
    @Published private(set) var sponsoredSlot = UUID()
    @Published private(set) var news: [PublicFeed.Item] = []
    @Published private(set) var posts: [Post] = []
    @Published private(set) var more: Int?
    @Published private(set) var token: String?
    @Published private(set) var channel = Channel.club
    @Published private(set) var busy = false
    @Published private(set) var challenge: String?
    @Published var prompt = false
    @Published private(set) var clubName = "τον σύλλογο"
    @Published var features: FeatureSettings?
    @Published var notice: String?
    @Published var reportTarget: ReportTarget?
    @Published private(set) var launching = true
    @Published private(set) var canRetryLaunch = false
    @Published private(set) var confirmingChange = false
    private struct Exchange {
        let path: String
        let body: [String: String]
        let previous: String?
    }
    private var replacement: Exchange?
    private var started = false
    private var revision = 0
    private var startup: Task<Void, Never>?
    private var deadline: Task<Void, Never>?

    func launch() {
        guard !started else { return }
        started = true
        restore()
    }

    // Keep an unverified Keychain candidate out of the signed-in UI. A retry is
    // explicit and never hands a late response to a newer login.
    func restore() {
        guard !busy, token == nil, !prompt, challenge == nil else { return }
        revision += 1
        let current = revision
        let end = ContinuousClock.now.advanced(by: .seconds(5))
        busy = true; notice = nil; canRetryLaunch = false
        clear()
        deadline = Task { [weak self] in
            do { try await Task.sleep(until: end, clock: .continuous) }
            catch { return }
            guard let self, self.revision == current, self.startup != nil else { return }
            self.useGuest()
        }
        startup = Task {
            do {
                let registration = try await API.registration()
                guard current == revision, ContinuousClock.now < end else { return }
                let saved = try await Self.savedSession()
                guard current == revision, ContinuousClock.now < end else { return }
                let controls = try? await API.settings()
                guard current == revision, ContinuousClock.now < end else { return }
                let destination: Channel = saved == nil ? .club : .community
                try await read(destination, offset: 0, current: current, session: saved, client: registration)
                guard current == revision else { return }
                guard ContinuousClock.now < end else { useGuest(); return }
                channel = destination; token = saved; features = controls
                clubName = registration.clubName
                stopRestore()
            } catch {
                guard current == revision else { return }
                guard ContinuousClock.now < end else { useGuest(); return }
                useGuest()
                failure(error)
                if case ClientFailure.invalidSession = error { canRetryLaunch = false }
            }
        }
    }

    private nonisolated static func savedSession() async throws -> String? {
        try Vault.get("session")
    }

    private func stopRestore() {
        startup?.cancel(); startup = nil
        deadline?.cancel(); deadline = nil
        busy = false; launching = false; canRetryLaunch = false
    }

    private func useGuest() {
        revision += 1
        stopRestore()
        token = nil; features = nil; channel = .club
        clear()
        canRetryLaunch = true
        notice = "Μπήκες ως επισκέπτης. Μπορείς να δοκιμάσεις ξανά."
    }

    private func clear() {
        sponsoredSlot = UUID()
        reportTarget = nil
        news = []; posts = []; more = nil
    }

    func failure(_ error: Error) {
        switch error {
        case ClientFailure.invalidSession:
            revision += 1; busy = false
            FootVersAlertDelegate.disableLocally()
            token = nil; clear(); channel = .club
            try? Vault.remove("session")
            notice = "Η σύνδεσή σου έληξε. Συνδέσου ξανά."
        case ClientFailure.misconfigured:
            notice = "Το FootVers δεν έχει ρυθμιστεί για αυτόν τον σύλλογο."
        case ClientFailure.invalidCallback:
            notice = "Ο σύνδεσμος έληξε ή δεν είναι έγκυρος. Ξεκίνησε ξανά τη σύνδεση."
        case ClientFailure.invalidInput, ClientFailure.limited, ClientFailure.conflict:
            notice = communityNotice(error)
        case ClientFailure.unauthorised:
            clear()
            notice = "Δεν υπάρχει πρόσβαση σε αυτή την ενέργεια."
        default:
            notice = "Η ενέργεια δεν ολοκληρώθηκε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά."
        }
    }

    func open(_ destination: Channel, append: Bool = false) async {
        guard !busy else { return }
        if destination != .club && token == nil { prompt = true; return }
        reportTarget = nil
        let offset = append ? more ?? 0 : 0
        if !append { clear() }
        channel = destination
        notice = nil; busy = true
        revision += 1
        let current = revision
        defer { if current == revision { busy = false } }
        do {
            let controls = try? await API.settings()
            guard current == revision else { return }
            features = controls
            let client = destination == .club ? try await API.registration() : nil
            guard current == revision else { return }
            try await read(destination, offset: offset, current: current, session: token, client: client)
        } catch { if current == revision { failure(error) } }
    }

    private func read(_ destination: Channel, offset: Int, current: Int, session: String?, client: Registration?) async throws {
        if destination == .club {
            guard let client else { throw ClientFailure.misconfigured }
            let feed: PublicFeed = try await API.request("/app/fan-feed.json")
            guard current == revision else { return }
            news = try feed.editorial(for: client)
            clubName = client.clubName
            if feed.partial { notice = "Μερικά νέα δεν είναι διαθέσιμα αυτή τη στιγμή." }
        } else {
            guard let session, !session.isEmpty else { throw ClientFailure.unavailable }
            let view = destination == .community ? "for-you" : "following"
            let feed: SocialFeed = try await API.request(API.social + "/feed?view=\(view)&offset=\(offset)", token: session)
            guard current == revision else { return }
            guard feed.items.allSatisfy({ $0.state == "published" && $0.is_story != true }) else {
                throw ClientFailure.unavailable
            }
            var present = Set(posts.map(\.id))
            posts.append(contentsOf: feed.items.filter { present.insert($0.id).inserted })
            more = feed.next_offset.flatMap { $0 > offset && $0 <= 10_000 ? $0 : nil }
        }
    }

    func background() {
        if startup != nil { useGuest(); return }
        if confirmingChange { resetLogin(); prompt = false }
        if channel != .club { revision += 1; clear(); busy = false }
    }

    func beginReport(_ post: Post) {
        guard token != nil, !busy, channel != .club, post.reportable,
              posts.contains(where: { $0.id == post.id && $0.revision == post.revision && $0.reportable })
        else { return }
        reportTarget = ReportTarget(postID: post.id, version: post.revision, feedRevision: revision,
                                    author: post.author.display_name)
    }

    func submitReport(_ target: ReportTarget, reason: PostReportReason) async -> ReportOutcome {
        guard !busy, let token, channel != .club, reportTarget?.id == target.id,
              revision == target.feedRevision, let post = posts.first(where: {
                  $0.id == target.postID && $0.revision == target.version && $0.reportable
              }) else { return .unconfirmed }
        busy = true
        notice = nil
        defer { if revision == target.feedRevision { busy = false } }
        do {
            try await API.report(post, reason: reason, token: token)
            guard revision == target.feedRevision, self.token == token, reportTarget?.id == target.id
            else { return .unconfirmed }
            return .accepted
        } catch {
            guard revision == target.feedRevision, self.token == token, reportTarget?.id == target.id
            else { return .unconfirmed }
            switch error {
            case ClientFailure.invalidSession, ClientFailure.unauthorised:
                failure(error)
            case ClientFailure.conflict:
                clear()
                notice = "Η ανάρτηση άλλαξε ή δεν είναι διαθέσιμη. Ανανέωσε τη ροή."
            case ClientFailure.limited:
                return .limited
            default:
                break
            }
            return .unconfirmed
        }
    }

    func like(_ post: Post) async {
        guard let token, !busy, features?.posts == true else { return }
        let current = revision
        busy = true; notice = nil
        defer { if current == revision { busy = false } }
        do {
            let result: Like = try await API.request(API.social + "/posts/\(post.id)/like", "PUT",
                                                      token: token, body: ["liked": !post.liked])
            guard current == revision, let index = posts.firstIndex(where: { $0.id == post.id }) else { return }
            posts[index].liked = result.liked
            posts[index].likes_count = result.likes_count
        } catch { if current == revision { failure(error) } }
    }

    func block(_ post: Post) async {
        guard let token, !busy, !post.own, let member = post.author.member_id,
              posts.contains(where: { $0.id == post.id && $0.author.member_id == member }) else { return }
        let current = revision
        busy = true; notice = nil
        do {
            let path = "/api/mobile/fan-community/network/members/\(member)/relationships"
            let result: RelationshipChange = try await API.request(path, "POST", token: token, body: ["action": "block"])
            guard current == revision else { return }
            guard result.updated else { throw ClientFailure.unavailable }
            busy = false
            await open(channel)
        } catch { if current == revision { busy = false; failure(error) } }
    }

    func startPlayer() async {
        guard !busy && token == nil else { return }
        busy = true; notice = nil
        defer { busy = false }
        do {
            let registration = try await API.registration()
            let target = try PendingLogin.begin(registration)
            prompt = false; challenge = nil
            guard await UIApplication.shared.open(target) else {
                try Vault.remove("pending")
                throw ClientFailure.unavailable
            }
        } catch { failure(error) }
    }

    func startOTP(_ phone: String, registration: [String: String]? = nil) async {
        guard !busy && token == nil else { return }
        busy = true; notice = nil
        defer { busy = false }
        do {
            _ = try await API.registration()
            try Vault.remove("pending")
            var payload: [String: Any] = ["phone": phone]
            if let registration {
                let latest = try await API.settings()
                features = latest
                guard latest.registration else { throw ClientFailure.unauthorised }
                payload["first_name"] = registration["first_name"]
                payload["last_name"] = registration["last_name"]
                payload["birthday"] = registration["birthday"]
                payload["name"] = NSNull()
            }
            let route = registration == nil ? "/request-otp" : "/register-fan"
            let result: PhoneChallenge = try await API.request(API.auth + route, "POST", body: payload)
            challenge = result.phone
        } catch { failure(error) }
    }

    func finish(url: URL? = nil, code: String? = nil) async {
        guard token == nil, !confirmingChange else { return }
        let body: [String: String]
        do {
            if let url { body = try PendingLogin.consume(url) }
            else if let challenge, let code, !busy { body = ["phone": challenge, "code": code, "role": "fan"] }
            else { return }
        } catch { failure(error); return }
        stopRestore()
        started = true; revision += 1; notice = nil
        do {
            let request = Exchange(path: API.auth + (url == nil ? "/verify-otp" : "/exchange"),
                                   body: body, previous: try Vault.get("session"))
            // A cold callback can arrive after a timeout or process restart.
            // Ask before exchanging a code, even when no session is in memory.
            if request.previous != nil {
                replacement = request
                challenge = nil; confirmingChange = true; prompt = true
                return
            }
            await exchange(request)
        } catch { canRetryLaunch = true; failure(error) }
    }

    func approveChange() async {
        guard let request = replacement, !busy, token == nil else { return }
        replacement = nil; confirmingChange = false
        await exchange(request)
    }

    private func exchange(_ request: Exchange) async {
        let current = revision
        busy = true
        do {
            // A cold callback or delayed confirmation may outlive the original registration.
            let client = try await API.registration()
            guard current == revision else { return }
            if request.path == API.auth + "/exchange", request.body["club_id"] != client.clubID {
                throw ClientFailure.invalidCallback
            }
            if let previous = request.previous {
                // A five-second guest fallback can still have a valid saved session.
                // Fence its device registration before accepting a new identity.
                let saved: String? = try Vault.get("session")
                guard saved == previous else { throw ClientFailure.conflict }
                FootVersAlertDelegate.disableLocally()
                do {
                    _ = try await API.removeAlerts(token: previous)
                } catch ClientFailure.invalidSession {
                    // An expired session cannot authorize removal or receive new
                    // alerts. Continue the approved exchange only on this 401.
                }
                guard current == revision else { return }
            }
            let result: Login = try await API.request(request.path, "POST", body: request.body)
            guard current == revision else { return }
            guard !result.token.isEmpty else { throw ClientFailure.unavailable }
            let saved: String? = try Vault.get("session")
            guard saved == request.previous else { throw ClientFailure.conflict }
            try Vault.put(result.token, "session")
            clubName = client.clubName
            token = result.token; challenge = nil; prompt = false
            busy = false
            await open(.community)
        } catch {
            guard current == revision else { return }
            canRetryLaunch = request.previous != nil
            busy = false; failure(error)
        }
    }

    func logout() async {
        guard let token, !busy else { return }
        busy = true; notice = nil; clear(); channel = .club
        do {
            let result: Logout = try await API.request("/api/mobile/auth/training-session/logout", "POST", token: token)
            guard result.revoked else { throw ClientFailure.unavailable }
            FootVersAlertDelegate.disableLocally()
            try Vault.remove("session")
            self.token = nil
            busy = false
            await open(.club)
        } catch {
            busy = false
            failure(error)
            if self.token != nil { notice = "Η αποσύνδεση δεν επιβεβαιώθηκε. Δοκίμασε ξανά." }
        }
    }

    func resetLogin() {
        if confirmingChange { canRetryLaunch = true }
        replacement = nil; confirmingChange = false
        challenge = nil; notice = nil
    }
}

private struct AccessSheet: View {
    @ObservedObject var model: StreamModel
    @Environment(\.verticalSizeClass) private var heightClass
    @State private var phone = ""
    @State private var pin = ""
    @State private var signup = false
    @State private var first = ""
    @State private var last = ""
    @State private var birthday = ""
    private var registration: [String: String]? {
        guard signup else { return nil }
        return ["first_name": first.trimmed, "last_name": last.trimmed, "birthday": birthday]
    }
    private var incomplete: Bool {
        phone.trimmed.isEmpty || signup && (first.trimmed.isEmpty || last.trimmed.isEmpty ||
            first.utf16.count > 100 || last.utf16.count > 100 || !birthday.isBirthDate)
    }

    var body: some View {
        NavigationStack {
            Form {
                if model.confirmingChange {
                    Section("Υπάρχει αποθηκευμένη σύνδεση") {
                        Text("Η νέα σύνδεση θα αντικαταστήσει την αποθηκευμένη σύνδεση σε αυτή τη συσκευή.")
                        Text("Πρώτα θα διακοπούν οι ειδοποιήσεις της προηγούμενης σύνδεσης, ακόμη κι αν η νέα σύνδεση αποτύχει.")
                        Button("Αντικατάσταση σύνδεσης") { Task { await model.approveChange() } }
                        Button("Διατήρηση σύνδεσης", role: .cancel) {
                            model.resetLogin(); model.prompt = false
                        }
                    }
                } else if model.challenge == nil {
                    Image("FootVersLogo").resizable().scaledToFit()
                        .frame(height: heightClass == .compact ? 64 : 120)
                        .frame(maxWidth: .infinity)
                        .listRowInsets(EdgeInsets())
                        .listRowBackground(Color.clear)
                        .accessibilityLabel("FootVers")
                    Section {
                        Button("Συνέχεια με \(model.clubName)") { Task { await model.startPlayer() } }
                    } footer: {
                        Text("Για παίκτες με πρόσβαση στο FootVers. Θα επιβεβαιώσεις τη σύνδεση στον σύλλογο.")
                    }
                    if model.features?.registration == true {
                        Picker("Φίλαθλος", selection: $signup) {
                            Text("Σύνδεση").tag(false)
                            Text("Εγγραφή").tag(true)
                        }.pickerStyle(.segmented)
                    }
                    Section(signup ? "Δημιουργία λογαριασμού" : "Σύνδεση φιλάθλου") {
                        if signup {
                            TextField("Όνομα", text: $first).textContentType(.givenName)
                            TextField("Επώνυμο", text: $last).textContentType(.familyName)
                            TextField("Γέννηση · ΕΕΕΕ-ΜΜ-ΗΗ", text: $birthday).keyboardType(.numbersAndPunctuation)
                            Text("Η ημερομηνία γέννησης καθορίζει την πρόσβαση στις λειτουργίες της κοινότητας.").font(.footnote)
                        }
                        TextField("Κινητό τηλέφωνο", text: $phone).keyboardType(.phonePad).textContentType(.telephoneNumber)
                        Button("Αποστολή κωδικού SMS") { Task { await model.startOTP(phone.trimmed, registration: registration) } }
                            .disabled(incomplete)
                    }
                } else {
                    Section("Κωδικός SMS") {
                        SecureField("6 ψηφία", text: $pin).keyboardType(.numberPad).textContentType(.oneTimeCode)
                        Button("Επιβεβαίωση") { Task { await model.finish(code: pin); pin = "" } }
                            .disabled(pin.count != 6)
                        Button("Άλλος αριθμός") { pin = ""; model.resetLogin() }
                    }
                }
                if let notice = model.notice { Text(notice) }
                if model.busy { ProgressView() }
            }
            .navigationTitle("Σύνδεση")
            .toolbar { Button("Κλείσιμο") { model.prompt = false } }
            .disabled(model.busy)
            .interactiveDismissDisabled(model.busy)
        }
    }
}

struct Cover: View {
    let path: String
    let token: String?
    @State private var image: CGImage?
    @State private var failed = false
    var body: some View {
        Group {
            if let image {
                Image(decorative: image, scale: 1).resizable().scaledToFit().frame(maxHeight: 420)
            } else if failed {
                Text("Η εικόνα δεν είναι διαθέσιμη.").font(.caption).foregroundStyle(.secondary)
            } else { ProgressView().frame(height: 100) }
        }.task(id: path) {
            image = nil; failed = false
            do {
                let value = try await API.cover(path, token: token)
                if !Task.isCancelled { image = value }
            } catch { failed = true }
        }
    }
}

private struct ReportSheet: View {
    @ObservedObject var model: StreamModel
    let target: ReportTarget
    @Environment(\.scenePhase) private var phase
    @State private var reason: PostReportReason?
    @State private var outcome = ReportOutcome.choosing

    var body: some View {
        NavigationStack {
            Form {
                if outcome == .accepted {
                    Label("Λάβαμε την αναφορά σου.", systemImage: "checkmark.circle")
                } else {
                    Section {
                        ForEach(PostReportReason.allCases, id: \.self) { option in
                            Button {
                                reason = option
                                outcome = .choosing
                            } label: {
                                HStack {
                                    Text(option.title).foregroundStyle(.primary)
                                    Spacer()
                                    Image(systemName: reason == option ? "checkmark.circle.fill" : "circle")
                                }.frame(minHeight: 44).contentShape(Rectangle())
                            }
                            .accessibilityAddTraits(reason == option ? .isSelected : [])
                        }
                    } header: {
                        Text("Ανάρτηση · \(target.author)")
                    } footer: {
                        Text("Η ομάδα ελέγχου βλέπει την ανάρτηση και τον λόγο της αναφοράς. Το όνομά σου δεν εμφανίζεται στην αναφορά.")
                    }.disabled(outcome == .sending || outcome == .limited)
                    if outcome == .limited {
                        Text("Έφτασες το όριο αναφορών. Δοκίμασε αργότερα.")
                    } else if outcome == .unconfirmed {
                        Text("Η αποστολή δεν επιβεβαιώθηκε. Μπορείς να δοκιμάσεις ξανά.")
                    }
                    if outcome == .sending {
                        ProgressView("Αποστολή…")
                    } else if outcome != .limited {
                        Button("Αποστολή αναφοράς") {
                            guard let reason, phase == .active, outcome != .sending else { return }
                            outcome = .sending
                            Task { @MainActor in
                                guard phase == .active else { outcome = .unconfirmed; return }
                                let result = await model.submitReport(target, reason: reason)
                                if model.reportTarget?.id == target.id { outcome = result }
                            }
                        }.disabled(reason == nil)
                    }
                }
            }
            .navigationTitle("Αναφορά ανάρτησης")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(outcome == .choosing ? "Ακύρωση" : "Κλείσιμο") {
                        model.reportTarget = nil
                    }.disabled(outcome == .sending)
                }
            }
        }
        .interactiveDismissDisabled(outcome == .sending)
        .overlay { if phase != .active { ink.ignoresSafeArea() } }
    }
}

private struct Stream: View {
    let notifications: FootVersAlertDelegate
    @StateObject private var model = StreamModel()
    @StateObject private var updates = AppStoreUpdates(bundleID: "cy.lefteria.footvers", key: "FootVersAppStoreID")
    @State private var alertsOpen = false
    @Environment(\.scenePhase) private var phase
    @State private var wasBackgrounded = false
    @State private var blocking: Post?
    @State private var panel: MemberPanel?
    @State private var menu: FeedMenuSession?
    @State private var showingMenu = false

    private var readyForUpdates: Bool {
        phase == .active && !model.launching && !model.busy && !model.prompt && !model.confirmingChange &&
            model.challenge == nil && model.reportTarget == nil && !alertsOpen && blocking == nil && panel == nil
    }

    private func showMenu() {
        guard readyForUpdates, menu == nil else { return }
        menu = FeedMenuSession(account: model.token)
        showingMenu = true
    }

    private func cancelMenu() {
        menu?.pending = nil
        showingMenu = false
    }

    private func select(_ tool: FeedTool) {
        guard showingMenu, readyForUpdates, let captured = menu, captured.account == model.token,
              tool.available(signedIn: captured.account != nil, features: model.features) else {
            cancelMenu()
            return
        }
        menu?.pending = tool
        showingMenu = false
    }

    // Keep the sponsored slot obscured through the dismissal transition.
    // A simple close neither replaces the feed nor navigates to a member panel.
    private func finishMenu() {
        let captured = menu
        menu = nil
        guard readyForUpdates, let captured, captured.account == model.token, let tool = captured.pending,
              tool.available(signedIn: captured.account != nil, features: model.features) else { return }
        switch tool {
        case .signIn: model.prompt = true
        case .signOut:
            Task { @MainActor in
                guard phase == .active, captured.account == model.token, !model.busy else { return }
                await model.logout()
            }
        case .alerts: alertsOpen = true
        default: panel = tool.destination
        }
    }

    private func receive(_ url: URL) {
        // A launcher link simply foregrounds this app. It has no authorization
        // payload and must never consume a pending player login, even at launch.
        if EnvironmentConfig.configured && url.absoluteString == EnvironmentConfig.origin + "/app/footvers/open" {
            model.launch()
            return
        }
        guard url.path == "/app/footvers/callback/ios" else { return }
        cancelMenu()
        Task { await model.finish(url: url) }
    }

    @ViewBuilder private var sponsored: some View {
        if let token = model.token, model.channel == .community, !model.launching, model.features?.ads == true {
            SponsoredFeedCard(account: model, token: token, menuCovered: menu != nil,
                unobscured: panel == nil && !alertsOpen && blocking == nil && model.reportTarget == nil && !model.prompt) {
                    panel = .business($0)
                }.id(model.sponsoredSlot)
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            FeedHeader(signedIn: model.token != nil, canPost: model.features?.posts == true,
                       signIn: { model.prompt = true },
                       compose: {
                           if model.token != nil && model.features?.posts == true { panel = .compose }
                       }, activity: {
                           if model.token != nil { panel = .activity }
                       }, world: {
                           if model.token != nil && readyForUpdates && menu == nil { panel = .world }
                       }, menu: showMenu)
                .disabled(model.busy || menu != nil)
            Divider()
            ScrollView {
                if readyForUpdates && updates.hasNotice {
                    AppStoreUpdatePanel(updates: updates, name: "FootVers", accent: gold)
                        .padding(.horizontal).padding(.top, 8).frame(maxWidth: 680)
                        .allowsHitTesting(menu == nil).accessibilityHidden(menu != nil)
                }
                LazyVStack(alignment: .leading, spacing: 16) {
                    if let notice = model.notice { Text(notice).foregroundStyle(gold) }
                    if model.canRetryLaunch {
                        Button("Νέα προσπάθεια") {
                            if model.challenge != nil { model.prompt = true }
                            else { model.restore() }
                        }
                            .frame(minHeight: 44).disabled(model.busy)
                    }
                    ForEach(model.news, id: \.key) { item in
                        VStack(alignment: .leading, spacing: 10) {
                            Text(item.title).font(.headline)
                            if let image = item.image { Cover(path: image, token: nil) }
                            if let summary = item.summary { Text(summary) }
                        }.frame(maxWidth: .infinity, alignment: .leading).padding().background(surface)
                        if model.channel == .club && item.key == model.news.first?.key { StadiumDisclosure() }
                    }
                    if model.channel == .club && model.news.isEmpty && !model.busy { StadiumDisclosure() }
                    ForEach(model.posts) { post in
                        VStack(alignment: .leading, spacing: 10) {
                            HStack {
                                Text(post.author.display_name).font(.headline).foregroundStyle(gold)
                                Spacer()
                                if !post.own && (post.reportable || post.author.member_id != nil) {
                                    Menu {
                                        if post.reportable {
                                            Button("Αναφορά ανάρτησης") { model.beginReport(post) }
                                        }
                                        if post.author.member_id != nil {
                                            Button("Αποκλεισμός χρήστη", role: .destructive) { blocking = post }
                                        }
                                    } label: { Image(systemName: "ellipsis").frame(width: 44, height: 44) }
                                    .accessibilityLabel("Ενέργειες ανάρτησης").disabled(model.busy)
                                }
                            }
                            if let token = model.token { PostMedia(post: post, token: token) }
                            if !post.body.isEmpty { Text(post.body) }
                            Button {
                                Task { await model.like(post) }
                            } label: {
                                Label("\(post.likes_count)", systemImage: post.liked ? "heart.fill" : "heart")
                                    .frame(minWidth: 48, minHeight: 44)
                            }.accessibilityLabel(post.liked ? "Αφαίρεση Μου αρέσει" : "Μου αρέσει")
                                .accessibilityValue("\(post.likes_count)").disabled(model.busy || model.features?.posts != true)
                            if post.regularPost {
                                Button { panel = .comments(post.id) } label: {
                                    Label("Σχόλια", systemImage: "bubble.left").frame(minHeight: 44)
                                }.disabled(model.busy)
                            }
                            if post.audience == "public", post.signals?.can_share == true, model.features?.messages == true {
                                Button("Αποστολή σε φίλο") { panel = .share(post) }.disabled(model.busy)
                            }
                        }.frame(maxWidth: .infinity, alignment: .leading).padding().background(surface)
                        if post.id == model.posts.first?.id { sponsored }
                    }
                    if model.posts.isEmpty && !model.busy && model.notice == nil { sponsored }
                    if model.busy { ProgressView().frame(maxWidth: .infinity) }
                    else {
                        if model.news.isEmpty && model.posts.isEmpty && model.notice == nil {
                            Text("Δεν υπάρχουν ακόμη αναρτήσεις εδώ.").foregroundStyle(.secondary)
                        }
                        if model.notice != nil || (model.news.isEmpty && model.posts.isEmpty) {
                            Button("Ανανέωση") { Task { await model.open(model.channel) } }
                        } else if model.more != nil {
                            Button("Περισσότερα") { Task { await model.open(model.channel, append: true) } }
                        }
                    }
                }.padding().frame(maxWidth: 680)
            }.businessViewport().id(model.channel).refreshable { await model.open(model.channel) }
            Divider()
            HStack {
                ForEach(Channel.allCases, id: \.self) { tab in
                    Button(tab.rawValue) { Task { await model.open(tab) } }
                        .frame(maxWidth: .infinity, minHeight: 50)
                        .foregroundStyle(model.channel == tab ? gold : Color.white)
                        .overlay(alignment: .top) {
                            if model.channel == tab {
                                Capsule().fill(gold).frame(width: 32, height: 3).accessibilityHidden(true)
                            }
                        }
                        .accessibilityAddTraits(model.channel == tab ? .isSelected : [])
                }
            }.disabled(model.busy)
        }
        .disabled(model.launching)
        .accessibilityHidden(model.launching)
        .overlay {
            if model.launching { FootVersLoader() }
        }
        .background(ink.ignoresSafeArea()).tint(gold).preferredColorScheme(.dark)
        .modifier(AppStoreUpdateLifecycle(updates: updates, name: "FootVers", enabled: readyForUpdates))
        .sheet(isPresented: $showingMenu, onDismiss: finishMenu) {
            if let menu {
                MemberTools(model: model, updates: updates, account: menu.account, select: select)
            }
        }
        .onChange(of: readyForUpdates) { _, ready in if !ready { cancelMenu() } }
        .sheet(isPresented: $model.prompt, onDismiss: { model.resetLogin() }) { AccessSheet(model: model) }
        .sheet(isPresented: $alertsOpen) {
            if let token = model.token {
                NativeAlertPreferences(model: model, token: token, notifications: notifications)
            }
        }
        .onChange(of: model.token) { _, _ in
            alertsOpen = false
            cancelMenu()
        }
        .sheet(item: $model.reportTarget) { target in
            ReportSheet(model: model, target: target).id(target.id)
        }
        .sheet(item: $panel, onDismiss: {
            if model.token != nil && phase == .active { Task { await model.open(model.channel) } }
        }) { destination in
            if let token = model.token {
                MemberScreen(model: model, token: token, destination: destination)
            }
        }
        .alert(item: $blocking) { post in
            Alert(title: Text("Αποκλεισμός χρήστη"), message: Text(post.author.display_name),
                  primaryButton: .destructive(Text("Αποκλεισμός")) { Task { await model.block(post) } },
                  secondaryButton: .cancel(Text("Ακύρωση")))
        }
        .overlay { if phase != .active { ink.ignoresSafeArea() } }
        .task { model.launch() }
        .onOpenURL(perform: receive)
        .onChange(of: phase) { _, value in
            if value == .background { wasBackgrounded = true; blocking = nil; model.background() }
            if value == .active && wasBackgrounded {
                wasBackgrounded = false
                if model.channel != .club { Task { await model.open(model.channel) } }
            }
        }
    }
}

@main
struct FootVersApp: App {
    @UIApplicationDelegateAdaptor(FootVersAlertDelegate.self) private var notifications
    init() {
        // Remove interrupted private playback before restoring a session.
        let files = FileManager.default
        let paths = try? files.contentsOfDirectory(at: files.temporaryDirectory, includingPropertiesForKeys: nil)
        for path in paths ?? [] where path.lastPathComponent.hasPrefix("fv-") && path.pathExtension == "mp4" {
            let name = String(path.deletingPathExtension().lastPathComponent.dropFirst(3))
            if UUID(uuidString: name) != nil { try? files.removeItem(at: path) }
        }
    }
    var body: some Scene { WindowGroup { Stream(notifications: notifications) } }
}
