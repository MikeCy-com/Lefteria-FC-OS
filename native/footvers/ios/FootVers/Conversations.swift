import SwiftUI

private extension FriendPage {
    static func read(_ query: ContactQuery, token: String) async throws -> FriendPage {
        var url = URLComponents()
        url.path = API.social + "/share-friends"
        url.queryItems = [URLQueryItem(name: "offset", value: String(query.offset)),
                          URLQueryItem(name: "query", value: query.text)]
        guard let route = url.string else { throw ClientFailure.invalidInput }
        let page: FriendPage = try await API.request(route, token: token)
        guard page.enabled else { throw ClientFailure.unauthorised }
        guard page.valid(at: query.offset) else { throw ClientFailure.unavailable }
        return page
    }
}

struct Friends: View {
    let token: String
    let sharing: Post?
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @State private var page: FriendPage?
    @State private var selected: Friend?
    @State private var search = ""
    @State private var applied = ContactQuery.all
    @State private var generation = UUID()
    @State private var notice: String?

    private var active: Bool { phase == .active && account.token == token }
    private var current: Bool { applied.matches(search) }
    private var scope: String { applied.text.isEmpty ? "Όλοι οι φίλοι" : "«\(applied.text)»" }

    private func request(_ query: ContactQuery) {
        guard active, selected == nil else { return }
        applied = query
        search = query.text
        invalidate()
    }

    private func invalidate() {
        generation = UUID()
        page = nil
        notice = nil
    }

    private func reload() async {
        let ticket = generation
        let query = applied
        func live() -> Bool { ticket == generation && active && !Task.isCancelled && selected == nil }
        guard live() else { return }
        page = nil
        notice = nil
        do {
            guard try await API.settings().messages else { throw ClientFailure.unauthorised }
            guard live() else { return }
            let verified = try await FriendPage.read(query, token: token)
            guard live() else { return }
            page = verified
        } catch {
            guard live() else { return }
            if case ClientFailure.invalidSession = error { account.failure(error) }
            else { notice = communityNotice(error) }
        }
    }

    private func choose(_ friend: Friend, origin: UUID) -> some View {
        Button {
            guard active, current, generation == origin, selected == nil, page?.items.contains(friend) == true else { return }
            selected = friend
        } label: {
            HStack(spacing: 12) {
                Text(String(friend.name.prefix(1)).uppercased()).font(.headline)
                    .foregroundStyle(gold).frame(width: 44, height: 44)
                    .background(gold.opacity(0.14), in: Circle()).accessibilityHidden(true)
                VStack(alignment: .leading) {
                    Text(friend.name).font(.headline)
                    Text("@\(friend.handle)").foregroundStyle(.secondary)
                    if sharing == nil, let date = friend.last_message_at?.instant {
                        Text(date, format: .dateTime.day().month().hour().minute())
                            .font(.footnote).foregroundStyle(.secondary)
                    }
                }
                Spacer()
                Image(systemName: sharing == nil ? "bubble.left" : "paperplane").foregroundStyle(gold)
            }.contentShape(Rectangle())
        }.buttonStyle(.plain)
        .accessibilityHint(sharing == nil ? "Άνοιγμα συνομιλίας" : "Έλεγχος πριν από την αποστολή")
    }

    private var searchBox: some View {
        Section("Φίλοι με ενεργά μηνύματα") {
            TextField("Όνομα ή όνομα χρήστη", text: $search)
                .textInputAutocapitalization(.never).autocorrectionDisabled().submitLabel(.search)
                .onSubmit { if let query = ContactQuery(search) { request(query) } }
            Button { if let query = ContactQuery(search) { request(query) } } label: {
                Label("Αναζήτηση", systemImage: "magnifyingglass").frame(minHeight: 44)
            }.disabled(ContactQuery(search) == nil)
            if applied != .all || !search.isEmpty {
                Button("Όλοι οι φίλοι") { request(.all) }
            }
            if !current {
                Text(search.utf16.count > 60 ? "Χρησιμοποίησε έως 60 χαρακτήρες."
                     : "Πάτησε «Αναζήτηση» για τα νέα αποτελέσματα.").font(.callout)
                Button("Επιστροφή στα αποτελέσματα") { search = applied.text }
            } else {
                Text("Απαιτείται αμοιβαία ακολούθηση και συναίνεση για μηνύματα.").font(.caption)
            }
        }
    }

    var body: some View {
        List {
            searchBox
            if active && current {
                Section("\(scope) · Σελίδα \(applied.number)") {
                    if let page {
                        Button("Ανανέωση") { request(applied) }
                        if let previous = applied.previous {
                            Button("Προηγούμενη σελίδα") { request(previous) }
                        }
                        if page.items.isEmpty { Text("Δεν βρέθηκαν διαθέσιμοι φίλοι.") }
                        ForEach(page.items) { friend in choose(friend, origin: generation) }
                        if page.next_offset != nil, let next = applied.next {
                            Button("Επόμενη σελίδα") { request(next) }
                        }
                    } else if let notice {
                        Text(notice).foregroundStyle(gold)
                        Button("Δοκίμασε ξανά") { request(applied) }
                    } else {
                        ProgressView("Αναζήτηση φίλων…")
                    }
                }
            }
        }
        .disabled(!active)
        .navigationDestination(item: $selected) { friend in
            Conversation(token: token, friend: friend, sharing: sharing, selection: applied)
        }
        .task(id: generation) { await reload() }
        .onDisappear { invalidate() }
        .onChange(of: selected) { _, value in if value == nil { invalidate() } }
        .onChange(of: phase) { _, _ in invalidate() }
        .onChange(of: account.token) { _, _ in invalidate() }
    }
}

private struct MessageBudget: View {
    let draft: String
    var optional = false
    var body: some View {
        let used = draft.utf16.count
        HStack {
            if used > MessageForm.limit {
                Text("Το κείμενο ξεπερνά το όριο.").foregroundStyle(gold)
            } else if !optional && !MessageForm.ready(draft) {
                Text("Γράψε ένα μήνυμα.")
            }
            Spacer()
            Text("\(used) / \(MessageForm.limit)").monospacedDigit()
        }
        .font(.footnote).foregroundStyle(.secondary)
        .accessibilityElement(children:.combine)
    }
}

// Protect the sheet as well as the navigation stack. Session loss and backgrounding
// still clear private content immediately in MemberScreen.
struct HoldMessageSheet: PreferenceKey {
    static let defaultValue = false
    static func reduce(value: inout Bool, nextValue: () -> Bool) { value = value || nextValue() }
}

private struct MessageNavigation: ViewModifier {
    let token: String
    let decision: MessageExit
    @ObservedObject var job: RequestState
    var holdingParent = false
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @Environment(\.dismiss) private var back
    @State private var asking = false

    private var held: Bool { job.working || decision != .leave }
    private var canLeave: Bool { phase == .active && !job.working && account.token == token }
    private var uncertain: Bool { decision == .uncertain }

    func body(content: Content) -> some View {
        content
            .preference(key: HoldMessageSheet.self, value: held || holdingParent)
            .interactiveDismissDisabled(held || holdingParent)
            .navigationBarBackButtonHidden(held)
            .toolbar {
                if held {
                    ToolbarItem(placement: .topBarLeading) {
                        Button { if canLeave { asking = true } } label: {
                            Label("Πίσω", systemImage: "chevron.backward")
                        }.disabled(!canLeave)
                    }
                }
            }
            .alert(uncertain ? "Η αποστολή δεν επιβεβαιώθηκε" : "Απόρριψη πρόχειρου;", isPresented: $asking) {
                Button("Παραμονή", role: .cancel) {}
                Button(uncertain ? "Έξοδος" : "Απόρριψη", role: .destructive) {
                    if canLeave { back() }
                }
            } message: {
                Text(uncertain ? "Το μήνυμα μπορεί να στάλθηκε. Δεν θα γίνει νέα αποστολή."
                               : "Το κείμενό σου θα χαθεί.")
            }
            .onDisappear { asking = false }
            .onChange(of: phase) { _, _ in asking = false }
    }
}

private struct ChatAttachment: Hashable {
    let number: Int64
    let kind: String
}

struct Conversation: View {
    let token: String
    let friend: Friend
    let sharing: Post?
    var selection: ContactQuery? = nil
    @StateObject private var job = RequestState()
    @State private var messages = [Note]()
    @State private var before: Int64?
    @State private var draft = ""
    @State private var attempt: MessageAttempt?
    @State private var shared = false
    @State private var cancelAttempt = false
    @State private var attachment: ChatAttachment?
    @State private var verifiedShare: Post?
    @State private var search = ""
    @State private var ready = false
    @State private var generation = UUID()
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase

    private var path: String { API.network + "/members/\(friend.id)/messages" }
    private var matches: [Note] {
        search.trimmed.isEmpty ? messages : messages.filter { MessageForm.matches($0.body,query:search) }
    }

    private func live(_ request: UUID) -> Bool {
        request == generation && phase == .active && !Task.isCancelled && account.token == token
    }

    private func clear() {
        ready = false; before = nil; messages = []; verifiedShare = nil
    }

    private func verify(_ current: UUID) async throws {
        guard live(current), let query = ContactQuery(friend.handle), !query.text.isEmpty,
              try await API.settings().messages, live(current) else { throw ClientFailure.unauthorised }
        let picker = try await FriendPage.read(query, token: token)
        guard live(current) else { throw CancellationError() }
        switch picker.recipientCheck(friend, selection: selection) {
        case .verified: return
        case .denied: throw ClientFailure.unauthorised
        case .checkSelection:
            guard let selection else { throw ClientFailure.unauthorised }
            let refreshed = try await FriendPage.read(selection, token: token)
            guard live(current), refreshed.contains(friend, at: selection.offset)
            else { throw ClientFailure.unauthorised }
        }
    }

    private func load(_ cursor: Int64? = nil) async {
        guard !job.working, !shared, cursor == nil || cursor == before, attachment == nil else { return }
        let current = generation
        await job.run {
            do {
                try await verify(current)
                if let sharing {
                    guard sharing.regularPost, sharing.audience == "public", sharing.signals?.can_share == true
                    else { throw ClientFailure.unauthorised }
                    let post: Post = try await API.request(API.social + "/posts/\(sharing.id)", token: token)
                    guard live(current) else { return }
                    guard post.id == sharing.id, post.revision == sharing.revision, post.regularPost,
                          post.audience == "public", post.signals?.can_share == true
                    else { throw ClientFailure.unauthorised }
                    verifiedShare = post
                } else {
                    let page: History = try await API.request(path + (cursor.map { "?before=\($0)" } ?? ""), token: token)
                    guard live(current) else { return }
                    guard page.valid(before: cursor), page.items.allSatisfy({ $0.created_at.instant != nil })
                    else { throw ClientFailure.unavailable }
                    messages = cursor == nil ? page.items : page.items + messages
                    before = page.next_before
                }
                ready = true
            } catch {
                if live(current) { clear(); throw error }
            }
        }
    }

    private func send(_ current: UUID) async {
        guard !job.working, !shared, live(current), ready, attachment == nil,
              MessageForm.ready(draft,optional:sharing != nil) else { return }
        let pending = attempt ?? MessageAttempt(text: draft.trimmed, latest: messages.last?.number ?? 0)
        await job.run {
            do {
                try await verify(current)
                guard live(current), ready, pending.text == draft.trimmed else { return }
                var payload: [String: Any] = ["client_id": pending.id.uuidString, "body": pending.text]
                if let post = sharing {
                    guard post.regularPost, post.audience == "public", post.signals?.can_share == true,
                          verifiedShare?.id == post.id, verifiedShare?.revision == post.revision
                    else { throw ClientFailure.unauthorised }
                    payload["expected_revision"] = post.revision
                    let route = API.social + "/posts/\(post.id)/messages/\(friend.id)"
                    attempt = pending
                    let receipt: MessageReceipt = try await API.request(route, "POST", token: token, body: payload)
                    guard live(current), attempt?.id == pending.id else { return }
                    guard receipt.confirms(attempt: pending.id, recipient: friend.id)
                    else { throw ClientFailure.unavailable }
                    shared = true
                } else {
                    attempt = pending
                    let page: History = try await API.request(path, "POST", token: token, body: payload)
                    guard live(current), attempt?.id == pending.id else { return }
                    guard page.confirms(text: pending.text, after: pending.latest),
                          page.items.allSatisfy({ $0.created_at.instant != nil }) else { throw ClientFailure.unavailable }
                    messages = page.items; before = page.next_before
                }
                draft = ""; attempt = nil; search = ""
                job.notice = "Το μήνυμα στάλθηκε."
            } catch {
                guard live(current) else { return }
                switch error {
                case ClientFailure.invalidSession, ClientFailure.unauthorised:
                    clear(); throw error
                case ClientFailure.invalidInput, ClientFailure.conflict:
                    clear()
                    job.notice = "Έλεγξε το μήνυμα και την ανάρτηση πριν συνεχίσεις."
                default:
                    if attempt == nil { clear(); throw error }
                    job.notice = "Η αποστολή δεν επιβεβαιώθηκε. Δοκίμασε ξανά με το ίδιο μήνυμα."
                }
            }
        }
    }

    private func bubble(_ note: Note) -> some View {
        HStack {
            if note.outgoing { Spacer(minLength: 36) }
            VStack(alignment: .leading, spacing: 6) {
                if let file = note.attachment {
                    if file.available && ["post", "story"].contains(file.kind) {
                        Button {
                            guard ready, live(generation), !job.working else { return }
                            attachment = ChatAttachment(number: note.number, kind: file.kind)
                        } label: {
                            Label(file.kind == "story" ? "Ιστορία" : "Ανάρτηση", systemImage: "rectangle.stack.fill")
                                .frame(minHeight: 44)
                        }.buttonStyle(.plain)
                    } else { Text("Μη διαθέσιμο συνημμένο").font(.footnote) }
                }
                if !note.body.isEmpty { Text(note.body).fixedSize(horizontal: false, vertical: true) }
                if let date = note.created_at.instant {
                    Text(date, format: .dateTime.day().month().hour().minute())
                        .font(.caption.monospacedDigit()).opacity(0.82)
                }
            }
            .padding(.horizontal, 14).padding(.vertical, 10)
            .foregroundStyle(note.outgoing ? Color.black : Color.white)
            .background(note.outgoing ? gold : Color(white: 0.16), in: RoundedRectangle(cornerRadius: 18))
            .accessibilityElement(children: .contain)
            .accessibilityLabel(note.outgoing ? "Εσύ" : friend.name)
            if !note.outgoing { Spacer(minLength: 36) }
        }
    }

    private var composer: some View {
        VStack(spacing: 6) {
            Status(job: job)
            if !shared && ready {
                HStack(alignment: .bottom) {
                    TextField(sharing == nil ? "Μήνυμα" : "Σχόλιο (προαιρετικό)", text: $draft, axis: .vertical)
                        .lineLimit(1...4).textFieldStyle(.roundedBorder).disabled(attempt != nil)
                    Button {
                        let current = generation
                        Task { await send(current) }
                    } label: {
                        Image(systemName: attempt == nil ? "paperplane.fill" : "arrow.clockwise")
                            .frame(width: 44, height: 44).foregroundStyle(.black).background(gold, in: Circle())
                    }
                    .accessibilityLabel(attempt == nil ? "Αποστολή στον χρήστη @\(friend.handle)" : "Νέα προσπάθεια")
                    .disabled(!MessageForm.ready(draft,optional:sharing != nil))
                }
                MessageBudget(draft:draft,optional:sharing != nil)
                if attempt != nil && !job.working {
                    Button("Ακύρωση προσπάθειας") { cancelAttempt = true }
                        .confirmationDialog("Το μήνυμα μπορεί να στάλθηκε. Η ακύρωση δεν το αποσύρει.",
                                            isPresented: $cancelAttempt, titleVisibility: .visible) {
                            Button("Απόρριψη πρόχειρου", role: .destructive) {
                                guard live(generation), !job.working else { return }
                                attempt = nil; draft = ""; job.notice = nil
                            }
                            Button("Παραμονή", role: .cancel) {}
                        }
                }
            }
        }.padding(.horizontal).padding(.vertical, 8).background(.ultraThinMaterial)
    }

    private var thread: some View {
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(spacing: 10) {
                    if let before { Button("Παλαιότερα μηνύματα") { Task { await load(before) } } }
                    let visible = matches
                    if ready && !search.trimmed.isEmpty {
                        Text("Αποτελέσματα · \(visible.count) από \(messages.count)").font(.footnote)
                        Button("Καθαρισμός αναζήτησης") { search = "" }.frame(minHeight:44)
                    }
                    if !job.working && ready && visible.isEmpty {
                        Text(search.trimmed.isEmpty ? "Ξεκίνα τη συνομιλία." : "Δεν βρέθηκε μήνυμα.")
                            .foregroundStyle(.secondary)
                    }
                    ForEach(visible) { note in bubble(note).id(note.number) }
                    if !ready && !job.working { Button("Δοκίμασε ξανά") { Task { await load() } } }
                }.padding()
            }
            .scrollDismissesKeyboard(.interactively)
            .onChange(of: messages.last?.number) { _, last in
                if let last, search.trimmed.isEmpty { proxy.scrollTo(last, anchor: .bottom) }
            }
            .searchable(text: $search, prompt: "Στα φορτωμένα μηνύματα")
            .refreshable { await load() }
            .toolbar {
                ToolbarItem(placement: .primaryAction) {
                    Button { Task { await load() } } label: {
                        Label("Ανανέωση", systemImage: "arrow.clockwise")
                    }
                }
            }
        }
    }

    var body: some View {
        Group {
            if sharing != nil {
                List {
                    if let post = verifiedShare {
                        Section("Κοινοποίηση στον χρήστη @\(friend.handle)") {
                            Text(post.author.display_name).font(.headline)
                            Text(post.body).lineLimit(4)
                        }
                    } else if !job.working {
                        Button("Δοκίμασε ξανά") { Task { await load() } }
                    }
                }
            } else { thread }
        }
        .safeAreaInset(edge: .bottom) { composer }
        .navigationTitle(ready ? friend.name : "Μηνύματα")
        .disabled(job.working || phase != .active || account.token != token)
        .modifier(MessageNavigation(token: token, decision: MessageExit(draft: draft, attempted: attempt != nil), job: job))
        .navigationDestination(item: $attachment) { link in
            SourceViewer(token: token, story: nil, attachment: (friend.id, link.number, link.kind),
                         holdingParent: !draft.isEmpty || attempt != nil)
        }
        .task(id: attachment) { if attachment == nil { await load() } }
        .onDisappear { generation = UUID(); cancelAttempt = false; clear() }
        .onChange(of: phase) { _, value in
            if value == .background { generation = UUID(); clear(); search = ""; draft = ""; attempt = nil }
        }
    }
}

private struct Story: Decodable, Identifiable {
    let id, member_id: UUID
    let revision: Int
    let name, expires_at: String
    let own: Bool
}
private struct StoryList: Decodable { let items: [Story]; let next_offset: Int?; let server_time: String }
private struct Source: Decodable {
    let server_time: String
    let expires_at: String?
    let post: Post
    let can_reply: Bool
}

// Use the OS interval and charge the round trip against the remaining lifetime.
private func deadline(end: String?, server: String, started: ContinuousClock.Instant) -> ContinuousClock.Instant? {
    guard let end = end?.instant, let issued = server.instant else { return nil }
    let remaining = end.timeIntervalSince(issued)
    guard remaining > 0 && remaining <= 86_400 else { return nil }
    return started.advanced(by: .seconds(remaining))
}

struct Stories: View {
    let token: String
    @StateObject private var job = RequestState()
    @State private var rows = [Story]()
    @State private var ends = [UUID: ContinuousClock.Instant]()
    @State private var next: Int?

    private func load(_ offset: Int = 0) async {
        await job.run {
            if offset == 0 { rows = []; ends = [:]; next = nil }
            guard try await API.settings().stories else { throw ClientFailure.unauthorised }
            let start = ContinuousClock().now
            let page: StoryList = try await API.request(API.social + "/stories?offset=\(offset)", token: token)
            for item in page.items where ends[item.id] == nil {
                if let end = deadline(end: item.expires_at, server: page.server_time, started: start), end > ContinuousClock().now {
                    rows.append(item); ends[item.id] = end
                }
            }
            next = page.next_offset.flatMap { $0 == offset + 20 && $0 <= 10_000 ? $0 : nil }
        }
    }

    var body: some View {
        List {
            Button("Ανανέωση") { Task { await load() } }
            Status(job: job)
            TimelineView(.periodic(from: .now, by: 1)) { _ in
                let active = rows.filter { (ends[$0.id] ?? ContinuousClock().now) > ContinuousClock().now }
                if active.isEmpty && !job.working { Text("Δεν υπάρχουν ενεργές ιστορίες.") }
                VStack(alignment: .leading, spacing: 10) {
                    ForEach(active) { story in
                        NavigationLink {
                            SourceViewer(token: token, story: story, attachment: nil)
                        } label: {
                            Label(story.own ? "Η ιστορία μου" : story.name, systemImage: "circle.dotted")
                                .frame(minHeight: 44)
                        }.buttonStyle(.borderless)
                    }
                }
            }
            if let next { Button("Περισσότερα") { Task { await load(next) } } }
        }
        .disabled(job.working).task { await load() }
    }
}

private struct SourceViewer: View {
    let token: String
    let story: Story?
    let attachment: (UUID, Int64, String)?
    var holdingParent = false
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @State private var generation = UUID()
    @StateObject private var job = RequestState()
    @State private var value: Source?
    @State private var end: ContinuousClock.Instant?
    @State private var reply = ""
    @State private var canReply = false
    @State private var attempt: MessageAttempt?
    @State private var expiry: Task<Void, Never>?

    private func live(_ request: UUID) -> Bool {
        request == generation && phase == .active && !Task.isCancelled && account.token == token
    }

    private func load() async {
        let current = generation
        guard live(current) else { return }
        await job.run {
            value = nil; end = nil; expiry?.cancel()
            let settings = try await API.settings()
            guard live(current) else { return }
            if story != nil || attachment?.2 == "story" {
                guard settings.stories else { throw ClientFailure.unauthorised }
            }
            guard attachment == nil || settings.messages else { throw ClientFailure.unauthorised }
            canReply = settings.messages
            let path: String
            if let story { path = "/stories/\(story.id)?revision=\(story.revision)" }
            else if let file = attachment { path = "/messages/\(file.1)/source?memberId=\(file.0)" }
            else { throw ClientFailure.unavailable }
            let started = ContinuousClock().now
            let source: Source = try await API.request(API.social + path, token: token)
            guard live(current) else { return }
            let post = source.post
            guard post.state == "published", post.audience != "private" else { throw ClientFailure.unauthorised }
            if let story {
                guard post.id == story.id && post.author.member_id == story.member_id && post.own == story.own &&
                      post.revision == story.revision else { throw ClientFailure.conflict }
            }
            if story != nil || attachment?.2 == "story" {
                guard post.is_story == true, post.story_active == true, post.story_expires_at == source.expires_at,
                      let expiryTime = deadline(end: source.expires_at, server: source.server_time, started: started),
                      expiryTime > ContinuousClock().now else { throw ClientFailure.unauthorised }
                end = expiryTime
                expiry = Task { @MainActor in
                    do { try await ContinuousClock().sleep(until: expiryTime) } catch { return }
                    guard generation == current, end == expiryTime else { return }
                    value = nil; end = nil; job.notice = "Η ιστορία έληξε."
                }
            } else {
                guard post.is_story != true, post.audience == "public", post.signals?.can_share == true,
                      !source.can_reply, source.expires_at == nil else { throw ClientFailure.unauthorised }
            }
            value = source
        }
    }

    private func send(_ source: Source, current: UUID) async {
        guard live(current), let member = source.post.author.member_id, MessageForm.ready(reply),
              source.can_reply, !source.post.own, source.post.is_story == true else { return }
        let pending = attempt ?? MessageAttempt(text: reply.trimmed, latest: 0)
        await job.run {
            let settings = try await API.settings()
            guard settings.messages, settings.stories, live(current),
                  value?.post.id == source.post.id, value?.post.revision == source.post.revision,
                  pending.text == reply.trimmed, (end ?? ContinuousClock().now) > ContinuousClock().now
            else { throw ClientFailure.unauthorised }
            attempt = pending
            let receipt: MessageReceipt = try await API.request(API.social + "/stories/\(source.post.id)/replies", "POST",
                token: token, body: ["client_id": pending.id.uuidString, "expected_revision": source.post.revision, "body": pending.text])
            guard live(current), attempt?.id == pending.id else { return }
            guard receipt.confirms(attempt: pending.id, recipient: member) else { throw ClientFailure.unavailable }
            reply = ""; attempt = nil; job.notice = "Η ιδιωτική απάντηση στάλθηκε."
        }
    }

    var body: some View {
        List {
            Status(job: job)
            if let source = value {
                Text(source.post.author.display_name).font(.headline)
                PostMedia(post: source.post, token: token)
                Text(source.post.body)
                if canReply && source.can_reply && !source.post.own && source.post.is_story == true {
                    TextField("Ιδιωτική απάντηση", text: $reply, axis: .vertical)
                        .disabled(attempt != nil)
                    MessageBudget(draft:reply)
                    Button(attempt == nil ? "Αποστολή" : "Νέα προσπάθεια") {
                        let current = generation
                        Task { await send(source, current: current) }
                    }.disabled(!MessageForm.ready(reply))
                }
            }
            Button("Ανανέωση") { Task { await load() } }
        }
        .disabled(job.working || phase != .active || account.token != token)
        .modifier(MessageNavigation(token: token, decision: MessageExit(draft: reply, attempted: attempt != nil),
                                    job: job, holdingParent: holdingParent))
        .task { await load() }
        .onDisappear { generation = UUID(); expiry?.cancel(); value = nil }
        .onChange(of: phase) { _, value in
            if value == .background { generation = UUID(); expiry?.cancel(); reply = ""; attempt = nil }
        }
    }
}
