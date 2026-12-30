import SwiftUI

private let ink = Color(white: 8 / 255)
private let surface = Color(white: 18 / 255)
let gold = Color(red: 246 / 255, green: 187 / 255, blue: 56 / 255)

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
    @Published private(set) var feedID = UUID()
    @Published private(set) var news: [PublicFeed.Item] = []
    @Published private(set) var posts: [Post] = []
    private var paging = FeedPaging()
    private var pageTask: Task<Void, Never>?
    @Published private(set) var loadingMore = false
    var more: Int? { paging.next }
    @Published private var feedRead = FeedGuide.Read.idle
    private(set) var allowsSponsored = false
    var showsStadium: Bool {
        token != nil && channel == .club && (feedRead == .ready || feedRead == .partial)
    }
    var guide: FeedGuide? {
        guard !busy, !launching, !loadingMore else { return nil }
        return FeedGuide.make(signedIn: token != nil, channel: channel, state: feedRead,
                              empty: posts.isEmpty && news.isEmpty, next: paging.next)
    }
    private var route = FeedRoute()
    private var visible: FeedPlace?
    private var awaitingScroll = false
    var rootChannel: Channel { route.root }
    @Published private(set) var returnTarget: FeedRowID?
    @Published private(set) var token: String? {
        didSet {
            if token != oldValue {
                route = FeedRoute()
                visible = nil
                cancelReturn(in: feedID)
            }
        }
    }

    @Published private(set) var channel = Channel.club
    @Published private(set) var topic: String?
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

    func trackVisible(_ row: FeedRowID?, in source: UUID) {
        guard token != nil, source == feedID, Channel.tabs.contains(channel) else { return }
        if let row, !row.belongs(to: source, channel: channel) { return }
        visible = row?.place
    }

    func cancelReturn(in source: UUID) {
        guard source == feedID else { return }
        awaitingScroll = false
        if returnTarget != nil { returnTarget = nil }
    }

    func takeReturn(_ row: FeedRowID) -> Bool {
        guard returnTarget == row else { return false }
        returnTarget = nil
        return awaitingScroll && token != nil && row.belongs(to: feedID, channel: channel)
    }

    func launch() {
        guard !started else { return }
        started = true
        restore()
    }

    // Keep an unverified Keychain candidate out of the signed-in UI. A retry is
    // explicit and never hands a late response to a newer login.
    func restore(retrying: Bool = false) {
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
            var readingNews = false
            do {
                let registration = try await API.registration()
                guard current == revision, ContinuousClock.now < end else { return }
                let saved = try await Self.savedSession()
                readingNews = saved == nil
                guard current == revision, ContinuousClock.now < end else { return }
                let controls = try? await API.settings()
                guard current == revision, ContinuousClock.now < end else { return }
                let destination: Channel = saved == nil ? .club : .community
                try await read(destination, current: current, session: saved, client: registration)
                guard current == revision else { return }
                guard ContinuousClock.now < end else { useGuest(); return }
                channel = destination; token = saved; features = controls
                allowsSponsored = !retrying
                clubName = registration.clubName
                stopRestore()
            } catch {
                guard current == revision else { return }
                guard ContinuousClock.now < end else { useGuest(); return }
                useGuest()
                if readingNews {
                    canRetryLaunch = false
                    notice = nil
                    failedRead(error)
                } else {
                    failure(error)
                }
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

    private func cancelPage() {
        pageTask?.cancel()
        pageTask = nil
        loadingMore = false
    }

    private func clear() {
        cancelPage()
        visible = nil
        cancelReturn(in: feedID)
        feedID = UUID()
        feedRead = .idle
        allowsSponsored = false
        reportTarget = nil
        news = []; posts = []; paging = FeedPaging()
    }

    func failure(_ error: Error) {
        switch error {
        case ClientFailure.invalidSession:
            revision += 1; busy = false
            FootVersAlertDelegate.disableLocally()
            token = nil; features = nil; canRetryLaunch = false
            clear(); channel = .club; topic = nil
            try? Vault.remove("session")
            notice = "Η σύνδεσή σου έληξε. Συνδέσου ξανά."
        case ClientFailure.misconfigured:
            canRetryLaunch = false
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

    private func failedRead(_ error: Error) {
        switch error {
        case ClientFailure.invalidSession, ClientFailure.unauthorised:
            failure(error)
        case ClientFailure.invalidInput, ClientFailure.misconfigured:
            clear()
            failure(error)
        case ClientFailure.conflict:
            clear()
            notice = nil
            feedRead = .changed
        case ClientFailure.limited:
            feedRead = .limited
        default:
            // No mutation or new feed identity. The next explicit GET keeps its cursor.
            feedRead = .failed
        }
    }

    private(set) var lockedChannel: Channel?

    func open(_ destination: Channel, tag: String? = nil, retrying: Bool = false) async {
        guard !busy else { return }
        if destination != .club && token == nil {
            lockedChannel = Channel.tabs.contains(destination) ? destination : nil
            prompt = true
            return
        }
        let nextTag = destination == .tag ? (tag ?? topic) : nil
        guard destination != .tag || destination.path(offset: 0, tag: nextTag) != nil else { return }
        let returning = !Channel.tabs.contains(channel) && Channel.tabs.contains(destination)
        let target = route.move(signedIn: token != nil, from: channel, to: destination, visible: visible)
        clear()
        awaitingScroll = returning
        let source = feedID, session = token
        canRetryLaunch = false
        topic = nextTag
        channel = destination
        notice = nil; busy = true
        revision += 1
        let current = revision
        defer { if current == revision { busy = false } }
        do {
            let controls = try? await API.settings()
            guard current == revision, source == feedID, session == token else { return }
            features = controls
            let client = destination == .club ? try await API.registration() : nil
            guard current == revision, source == feedID, session == token else { return }
            try await read(destination, current: current, session: session, client: client)
            guard current == revision, source == feedID, session == token else { return }
            allowsSponsored = !retrying && !returning
            if awaitingScroll, let target {
                let found = news.contains { target.matches(signedIn: token != nil, channel: channel, row: .news($0.key)) }
                    || posts.contains { target.matches(signedIn: token != nil, channel: channel, row: .post($0.id, $0.revision)) }
                if found { returnTarget = FeedRowID(source: source, place: target) }
            }
        } catch {
            if current == revision, source == feedID, session == token { failedRead(error) }
        }
    }

    private func read(_ destination: Channel, current: Int, session: String?, client: Registration?) async throws {
        let source = feedID
        if destination == .club {
            guard let client else { throw ClientFailure.misconfigured }
            let feed: PublicFeed = try await API.request("/app/fan-feed.json")
            guard current == revision, source == feedID else { return }
            news = try feed.editorial(for: client)
            clubName = client.clubName
            feedRead = feed.partial ? .partial : .ready
        } else {
            guard let session, !session.isEmpty else { throw ClientFailure.unavailable }
            guard let path = destination.path(offset: 0, tag: topic) else { throw ClientFailure.invalidInput }
            let feed: SocialFeed = try await API.request(API.social + path, token: session)
            guard current == revision, source == feedID else { return }
            guard let added = paging.additions(feed, to: posts, channel: destination, offset: 0) else {
                throw ClientFailure.unavailable
            }
            posts = added
            feedRead = .ready
        }
    }

    // Paging neither locks navigation nor starts another settings or ad request.
    // Leaving the feed, a moderation action or an account change cancels it.
    func nextPage(near id: UUID? = nil, in source: UUID) {
        guard !busy, pageTask == nil, source == feedID, let token, !token.isEmpty, reportTarget == nil,
              id == nil || (feedRead == .ready && !awaitingScroll),
              let offset = paging.takeOffset(near: id, posts: posts),
              let path = channel.path(offset: offset, tag: topic) else { return }
        let current = revision
        let destination = channel
        loadingMore = true
        pageTask = Task { @MainActor in
            defer {
                if !Task.isCancelled {
                    pageTask = nil
                    loadingMore = false
                }
            }
            do {
                let feed: SocialFeed = try await API.request(API.social + path, token: token)
                guard !Task.isCancelled, source == feedID, current == revision,
                      channel == destination, self.token == token else { return }
                guard let added = paging.additions(feed, to: posts, channel: destination, offset: offset) else {
                    throw ClientFailure.conflict
                }
                posts.append(contentsOf: added)
                feedRead = .ready
            } catch {
                guard !Task.isCancelled, source == feedID, current == revision,
                      channel == destination, self.token == token else { return }
                failedRead(error)
            }
        }
    }

    func background() {
        cancelReturn(in: feedID)
        if startup != nil { useGuest(); return }
        if confirmingChange { resetLogin(); prompt = false }
        if channel != .club { revision += 1; clear(); busy = false }
    }

    func beginReport(_ post: Post) {
        guard token != nil, !busy, channel != .club, post.reportable,
              posts.contains(where: { $0.id == post.id && $0.revision == post.revision && $0.reportable })
        else { return }
        cancelPage()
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
                failedRead(error)
            case ClientFailure.limited:
                return .limited
            default:
                break
            }
            return .unconfirmed
        }
    }

    func set(_ mark: FeedMark, enabled: Bool, post: Post, in source: UUID) async {
        guard !busy, reportTarget == nil, let token, source == feedID,
              let row = posts.firstIndex(where: { $0.id == post.id && $0.revision == post.revision }),
              mark.change(for: posts[row], canPost: features?.posts == true) == enabled else { return }
        let current = revision
        let destination = channel
        let original = posts[row]
        cancelPage()
        busy = true; notice = nil
        defer { if current == revision { busy = false } }
        do {
            let path = API.social + "/posts/\(post.id)/\(mark.rawValue)"
            let receipt: Post = try await API.request(path, "PUT", token: token,
                body: ["enabled": enabled, "expected_revision": original.revision])
            guard current == revision, source == feedID, channel == destination, self.token == token else { return }
            guard mark.confirms(receipt, for: original, enabled: enabled) else { throw ClientFailure.conflict }
            if !destination.accepts(receipt) {
                // Removing a mark shifts every later offset. Discard the old
                // collection even if the request for its first page fails.
                busy = false
                await open(destination)
            } else {
                posts[row] = receipt
            }
        } catch {
            guard current == revision, source == feedID, self.token == token else { return }
            if case ClientFailure.conflict = error {
                failedRead(error)
            } else {
                // A failed receipt cannot establish where the next page starts.
                if destination.collection == mark { clear(); feedRead = .changed }
                failure(error)
            }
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
              posts.contains(where: { $0.id == post.id && $0.revision == post.revision && $0.author.member_id == member })
        else { return }
        cancelPage()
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
        route = FeedRoute()
        busy = true; notice = nil; clear(); channel = .club; topic = nil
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
        lockedChannel = nil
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
    private var formHint: String? {
        if signup {
            if first.trimmed.isEmpty { return "Συμπλήρωσε το όνομά σου." }
            if last.trimmed.isEmpty { return "Συμπλήρωσε το επώνυμό σου." }
            if first.utf16.count > 100 || last.utf16.count > 100 { return "Έως 100 χαρακτήρες ανά όνομα." }
            if !birthday.isBirthDate { return "Γράψε την ημερομηνία γέννησης στη μορφή ΕΕΕΕ-ΜΜ-ΗΗ." }
        }
        return phone.trimmed.isEmpty ? "Συμπλήρωσε το κινητό σου." : nil
    }

    private var validDigits: Bool {
        pin.utf8.count <= 6 && pin.utf8.allSatisfy { (48...57).contains($0) }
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
                        .frame(height: heightClass == .compact ? 48 : 72)
                        .frame(maxWidth: .infinity)
                        .listRowInsets(EdgeInsets())
                        .listRowBackground(Color.clear)
                        .accessibilityLabel("FootVers")
                    if let locked = model.lockedChannel {
                        Label("Η ροή «\(locked.rawValue)» είναι διαθέσιμη μετά τη σύνδεση.", systemImage: "lock")
                            .font(.subheadline)
                    }
                    Section("Παίκτης συλλόγου") {
                        Button { Task { await model.startPlayer() } } label: {
                            HStack {
                                Image("Crest").resizable().scaledToFit().frame(width: 26, height: 26)
                                Text("Συνέχεια με \(model.clubName)").multilineTextAlignment(.leading)
                                Spacer(minLength: 0)
                                Image(systemName: "arrow.up.right")
                            }.frame(minHeight: 44)
                        }.tint(feedAccent).accessibilityHint("Επιβεβαίωση σύνδεσης στον σύλλογο")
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
                        if let hint = formHint { Text(hint).font(.footnote).foregroundStyle(.secondary) }
                        Button { Task { await model.startOTP(phone.trimmed, registration: registration) } } label: {
                            Label("Αποστολή κωδικού SMS", systemImage: "message")
                                .frame(maxWidth: .infinity, minHeight: 44)
                        }.buttonStyle(.borderedProminent).tint(feedAccent).foregroundStyle(.black)
                            .disabled(formHint != nil)
                    }
                } else {
                    Section("Κωδικός SMS") {
                        SecureField("6 ψηφία", text: $pin).keyboardType(.numberPad).textContentType(.oneTimeCode)
                        Text(!validDigits ? "Χρειάζονται ακριβώς 6 ψηφία." :
                             pin.count == 6 ? "Ο κωδικός συμπληρώθηκε. Πάτησε «Επιβεβαίωση»." :
                             "Κωδικός SMS · \(pin.count) από 6 ψηφία")
                            .font(.footnote).foregroundStyle(.secondary)
                        Button("Επιβεβαίωση") { Task { await model.finish(code: pin); pin = "" } }
                            .disabled(!validDigits || pin.count != 6)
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
    var retry: (() -> Void)? = nil
    @State private var image: CGImage?
    @State private var failed = false
    var body: some View {
        Group {
            if let image {
                Image(decorative: image, scale: 1).resizable().scaledToFit().frame(maxHeight: 420)
            } else if failed {
                VStack {
                    Text("Η εικόνα δεν είναι διαθέσιμη.").font(.subheadline).foregroundStyle(.secondary)
                    if let retry { Button("Νέα προσπάθεια", action: retry).frame(minHeight: 44) }
                }
            } else { ProgressView().frame(height: 100) }
        }.task(id: path) {
            image = nil; failed = false
            do {
                let value = try await API.cover(path, token: token)
                if !Task.isCancelled { image = value }
            } catch { if !Task.isCancelled { failed = true } }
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
    @State private var guestStadium = false
    @State private var alertsOpen = false
    @State private var exploring = false
    @State private var clipLaunch: ClipLaunch?
    private var videosOpen: Bool { clipLaunch != nil }
    @State private var pendingTopic: String?
    @State private var pendingChannel: Channel?
    @Environment(\.scenePhase) private var phase
    @State private var wasBackgrounded = false
    @State private var confirmation: FeedConfirmation?
    @State private var panel: MemberPanel?
    @State private var menu: FeedMenuSession?
    @State private var showingMenu = false

    private var readyForUpdates: Bool {
        phase == .active && !guestStadium && !model.launching && !model.busy && !model.prompt && !model.confirmingChange &&
            model.challenge == nil && model.reportTarget == nil && !exploring && !videosOpen && !alertsOpen && confirmation == nil && panel == nil
    }

    private func showMenu(collectionsOnly: Bool = false) {
        guard readyForUpdates, menu == nil, !collectionsOnly || model.token != nil else { return }
        menu = FeedMenuSession(account: model.token, source: model.feedID, collectionsOnly: collectionsOnly)
        showingMenu = true
    }

    private func cancelMenu() {
        menu?.pending = nil
        showingMenu = false
    }

    private func select(_ tool: FeedTool) {
        guard showingMenu, readyForUpdates, let captured = menu, captured.account == model.token,
              captured.source == model.feedID, !captured.collectionsOnly || tool.collection != nil,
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
        guard readyForUpdates, let captured, captured.account == model.token, captured.source == model.feedID,
              let tool = captured.pending, tool.available(signedIn: captured.account != nil, features: model.features) else { return }
        switch tool {
        case .signIn: model.prompt = true
        case .signOut:
            Task { @MainActor in
                guard readyForUpdates, menu == nil, captured.source == model.feedID, captured.account == model.token else { return }
                await model.logout()
            }
        case .discover: exploring = true
        case .alerts: alertsOpen = true
        case .saved, .reposts, .topics:
            guard let destination = tool.collection, model.channel != destination else { return }
            Task { @MainActor in
                guard readyForUpdates, menu == nil, captured.source == model.feedID, captured.account == model.token else { return }
                await model.open(destination)
            }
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
        guestStadium = false
        Task { await model.finish(url: url) }
    }

    @ViewBuilder private var sponsored: some View {
        if let token = model.token, model.channel == .community, model.allowsSponsored,
           !model.launching, model.features?.ads == true {
            SponsoredFeedCard(account: model, token: token, menuCovered: menu != nil,
                unobscured: panel == nil && !exploring && !videosOpen && !alertsOpen && confirmation == nil && model.reportTarget == nil && !model.prompt) {
                    panel = .business($0)
                }.id(model.feedID)
        }
    }

    private var destinations: [FeedDestination] {
        FeedDestination.dock(signedIn: model.token != nil, posts: model.features?.posts == true,
                             messages: model.features?.messages == true)
    }

    private func openChannel(_ channel: Channel, source: UUID) {
        Task { @MainActor in
            guard readyForUpdates, menu == nil, model.feedID == source, Channel.tabs.contains(channel) else { return }
            await model.open(channel)
        }
    }

    private func navigate(_ destination: FeedDestination, source: UUID, reader: ScrollViewProxy) {
        guard readyForUpdates, menu == nil, source == model.feedID, destinations.contains(destination) else { return }
        switch destination {
        case .feed:
            if Channel.tabs.contains(model.channel) { reader.scrollTo("feed-top", anchor: .top) }
            else { openChannel(model.rootChannel, source: source) }
        case .world: panel = .world
        case .create: panel = .compose
        case .inbox: panel = .inbox
        case .profile: panel = .profile
        case .stadium: guestStadium = true
        case .signIn: model.prompt = true
        }
    }

    private func follow(_ step: FeedGuide.Step, guide: FeedGuide, source: UUID) {
        Task { @MainActor in
            guard readyForUpdates, menu == nil, source == model.feedID,
                  model.guide == guide, guide.actions.contains(step) else { return }
            switch step {
            case .more, .retryPage: model.nextPage(in: source)
            case .retry, .refresh: await model.open(model.channel, retrying: true)
            case .stadium: guestStadium = true
            case .explore: exploring = true
            case .forYou: await model.open(.community)
            case .saved: await model.open(.saved)
            case .reposts: await model.open(.reposts)
            }
        }
    }

    private func openVideos(source: UUID) {
        guard readyForUpdates, menu == nil, model.token != nil, model.feedID == source else { return }
        clipLaunch = ClipLaunch(feedID: source, channel: model.channel)
    }

    @ViewBuilder private func channelBar(source: UUID) -> some View {
        if Channel.tabs.contains(model.channel) {
            FeedChannels(channel: model.channel, signedIn: model.token != nil,
                         open: { openChannel($0, source: source) },
                         videos: { openVideos(source: source) })
        } else {
            HStack(spacing: 6) {
                Button { openChannel(model.rootChannel, source: source) } label: {
                    Image(systemName: "chevron.left").font(.headline).frame(width: 44, height: 44)
                }.accessibilityLabel("Επιστροφή · \(model.rootChannel.rawValue)")
                if let collection = model.channel.collection {
                    Label(model.channel.rawValue, systemImage: collection == .save ? "bookmark.fill" : "arrow.2.squarepath")
                        .foregroundStyle(gold).accessibilityAddTraits(.isHeader)
                } else {
                    Button { if model.token != nil && model.feedID == source { exploring = true } } label: {
                        Label(model.topic.map { "#"+$0 } ?? "Τα θέματά μου", systemImage: "number")
                            .lineLimit(1).frame(minHeight: 44)
                    }
                }
                Spacer(minLength: 0)
                Button { openVideos(source: source) } label: {
                    Image(systemName: "play.rectangle").frame(width: 44, height: 44)
                }.accessibilityLabel("Βίντεο σε πλήρη οθόνη")
            }.font(.headline)
        }
    }

    private func layout(_ reader: ScrollViewProxy) -> some View {
        let source = model.feedID
        let channel = model.channel
        let tracking = model.token != nil && Channel.tabs.contains(channel)
        return VStack(spacing: 0) {
            FeedHeader(signedIn: model.token != nil, activity: {
                if model.token != nil && model.feedID == source { panel = .activity }
            }, discover: {
                if model.token != nil && model.feedID == source { exploring = true }
            }, menu: { showMenu() })
                .disabled(!readyForUpdates || menu != nil)
            HStack(spacing: 4) {
                channelBar(source: source)
                if model.token != nil {
                    FeedCollectionsButton(selected: FeedDestination.collections(signedIn: true).contains(channel)) {
                        if source == model.feedID { showMenu(collectionsOnly: true) }
                    }.padding(.trailing, 8).padding(.bottom, 6)
                }
            }.disabled(!readyForUpdates || menu != nil)
            Divider()
            ScrollView {
                Color.clear.frame(height: 1).id("feed-top").accessibilityHidden(true)
                if readyForUpdates && updates.hasNotice {
                    AppStoreUpdatePanel(updates: updates, name: "FootVers", accent: gold)
                        .padding(.horizontal).padding(.top, 8).frame(maxWidth: 680)
                        .allowsHitTesting(menu == nil).accessibilityHidden(menu != nil)
                }
                LazyVStack(alignment: .leading, spacing: 16) {
                    if let notice = model.notice { Text(notice).foregroundStyle(gold) }
                    if model.canRetryLaunch && model.token == nil {
                        Button("Έλεγχος σύνδεσης") {
                            guard phase == .active, menu == nil, model.feedID == source,
                                  model.canRetryLaunch, model.token == nil, !model.busy else { return }
                            if model.challenge != nil { model.prompt = true }
                            else if readyForUpdates { model.restore(retrying: true) }
                        }.frame(minHeight: 44).disabled(model.busy)
                    }
                    ForEach(model.news, id: \.key) { item in
                        VStack(alignment: .leading, spacing: 10) {
                            Text(item.title).font(.headline)
                            if let image = item.image { Cover(path: image, token: nil) }
                            if let summary = item.summary { Text(summary) }
                        }.frame(maxWidth: .infinity, alignment: .leading).padding()
                            .background(surface, in: RoundedRectangle(cornerRadius: 16))
                            .feedRow(FeedRowID(source: source, place: FeedPlace(channel: channel, row: .news(item.key))),
                                     tracking: tracking)
                        if model.showsStadium && item.key == model.news.first?.key {
                            StadiumDisclosure()
                        }
                    }
                    if model.showsStadium && model.news.isEmpty && !model.busy { StadiumDisclosure() }
                    ForEach(model.posts) { post in
                        let place = FeedPlace(channel: channel, row: .post(post.id, post.revision))
                        FeedCard(model: model, post: post, feedID: source,
                                 allowPlayback: !videosOpen && !exploring && panel == nil && !alertsOpen &&
                                     menu == nil && confirmation == nil && model.reportTarget == nil,
                                 openClip: { reference in
                                     guard model.token != nil, source == model.feedID, readyForUpdates, menu == nil else { return }
                                     clipLaunch = ClipLaunch(feedID: source, channel: model.channel, selected: reference,
                                                             loaded: model.posts, next: model.more)
                                 }, panel: { panel = $0 }, confirm: { confirmation = $0 })
                            .feedRow(FeedRowID(source: source, place: place), tracking: tracking)
                            .onAppear {
                                guard readyForUpdates, menu == nil, model.more != nil else { return }
                                model.nextPage(near: post.id, in: source)
                            }
                        if post.id == model.posts.first?.id { sponsored }
                    }
                    if model.posts.isEmpty && !model.busy && model.notice == nil { sponsored }
                    if model.busy || model.loadingMore {
                        ProgressView("Φόρτωση…").frame(maxWidth: .infinity)
                    } else if let guide = model.guide {
                        FeedGuideCard(guide: guide) { follow($0, guide: guide, source: source) }
                            .disabled(!readyForUpdates || menu != nil)
                    }
                }.padding().frame(maxWidth: 680)
            }.businessViewport().id(channel)
            .onPreferenceChange(FirstVisibleRow.self) { row in
                Task { @MainActor in
                    if phase == .active && menu == nil && !exploring { model.trackVisible(row, in: source) }
                }
            }
            .simultaneousGesture(DragGesture(minimumDistance: 6).onChanged { drag in
                if abs(drag.translation.height) > abs(drag.translation.width) { model.cancelReturn(in: source) }
            })
            .refreshable {
                guard readyForUpdates, menu == nil, model.feedID == source else { return }
                await model.open(model.channel)
            }
            Divider()
            FeedDock(destinations: destinations, nested: !Channel.tabs.contains(model.channel)) {
                navigate($0, source: source, reader: reader)
            }
            .disabled(!readyForUpdates || menu != nil)
        }
    }

    var body: some View {
        ScrollViewReader { reader in
            layout(reader).onChange(of: model.returnTarget) { _, target in
                guard let target, model.takeReturn(target), readyForUpdates, menu == nil else { return }
                // No scheduled second jump after the reader starts scrolling.
                reader.scrollTo(target, anchor: .top)
            }
        }
        .disabled(model.launching)
        .accessibilityHidden(model.launching)
        .overlay {
            if model.launching { FootVersLoader() }
        }
        .background(ink.ignoresSafeArea()).tint(gold).preferredColorScheme(.dark)
        .modifier(AppStoreUpdateLifecycle(updates: updates, name: "FootVers", enabled: readyForUpdates))
        .sheet(isPresented: $guestStadium) { GuestStadium() }
        .sheet(isPresented: $showingMenu, onDismiss: finishMenu) {
            if let menu {
                MemberTools(model: model, updates: updates, session: menu, select: select)
            }
        }
        .onChange(of: readyForUpdates) { _, ready in if !ready { cancelMenu() } }
        .sheet(isPresented: $model.prompt, onDismiss: { model.resetLogin() }) { AccessSheet(model: model) }
        .sheet(isPresented: $exploring, onDismiss: {
            let destination = pendingChannel ?? model.channel
            let tag = pendingTopic
            pendingTopic = nil; pendingChannel = nil
            let source = model.feedID
            guard let account = model.token, phase == .active else { return }
            Task { @MainActor in
                guard readyForUpdates, menu == nil, source == model.feedID, account == model.token else { return }
                await model.open(destination, tag: tag)
            }
        }) {
            if let token = model.token {
                TopicBrowser(model: model, token: token) { tag in
                    guard phase == .active, model.token == token else { return }
                    pendingChannel = tag == nil ? .topics : .tag
                    pendingTopic = tag
                    exploring = false
                }
            }
        }
        .onChange(of: model.feedID) { _, source in
            if let menu, menu.source != source { cancelMenu() }
            if let launch = clipLaunch, launch.feedID != source { clipLaunch = nil }
        }
        .fullScreenCover(item: $clipLaunch, onDismiss: {
            if model.token != nil && phase == .active { Task { await model.open(model.channel) } }
        }) { launch in
            if let token = model.token, launch.feedID == model.feedID {
                ClipFeed(model: model, token: token, launch: launch).id(launch.id)
            }
        }
        .sheet(isPresented: $alertsOpen) {
            if let token = model.token {
                NativeAlertPreferences(model: model, token: token, notifications: notifications)
            }
        }
        .onChange(of: model.token) { _, _ in
            guestStadium = false
            panel = nil
            alertsOpen = false; exploring = false; clipLaunch = nil
            pendingTopic = nil; pendingChannel = nil
            confirmation = nil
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
        .alert(item: $confirmation) { target in
            let post = target.post
            switch target.action {
            case .block:
                return Alert(title: Text("Αποκλεισμός χρήστη"), message: Text(post.author.display_name),
                    primaryButton: .destructive(Text("Αποκλεισμός")) {
                        Task { @MainActor in
                            guard phase == .active, model.feedID == target.feedID else { return }
                            await model.block(post)
                        }
                    }, secondaryButton: .cancel(Text("Ακύρωση")))
            case .repost:
                return Alert(title: Text("Αναδημοσίευση ανάρτησης;"),
                    message: Text("Η δημόσια ανάρτηση του προφίλ \(post.author.display_name) μπορεί να εμφανιστεί σε όσους σε ακολουθούν."),
                    primaryButton: .default(Text("Αναδημοσίευση")) {
                        Task { @MainActor in
                            guard phase == .active else { return }
                            await model.set(.repost, enabled: true, post: post, in: target.feedID)
                        }
                    }, secondaryButton: .cancel(Text("Ακύρωση")))
            }
        }
        .overlay { if phase != .active { ink.ignoresSafeArea() } }
        .task { model.launch() }
        .onOpenURL(perform: receive)
        .onChange(of: phase) { _, value in
            if value != .active { guestStadium = false }
            if value == .background {
                wasBackgrounded = true; confirmation = nil; clipLaunch = nil; model.background()
            }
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
