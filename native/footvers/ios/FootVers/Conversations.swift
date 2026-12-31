import SwiftUI

struct Friend: Decodable, Identifiable, Hashable {
    let member_id: UUID
    let name, handle: String
    var last_message_at, last_kind: String?
    var outgoing: Bool?
    var id: UUID { member_id }
}
struct FriendPage: Decodable {
    let enabled: Bool
    let items: [Friend]
    let next_offset: Int?

    func valid(at offset: Int) -> Bool {
        guard enabled, items.count <= 20, Set(items.map(\.id)).count == items.count,
              items.allSatisfy({ !$0.name.trimmed.isEmpty && !$0.handle.trimmed.isEmpty }) else { return false }
        guard let next_offset else { return true }
        return items.count == 20 && next_offset == offset + 20 && next_offset <= 10_000
    }
}
struct Friends: View {
    let token: String
    let sharing: Post?
    @StateObject private var job = RequestState()
    @State private var members = [Friend]()
    @State private var next: Int?
    @State private var search = ""
    @State private var applied = ""
    @State private var enabled = false

    private func load(_ offset: Int = 0) async {
        await job.run {
            if offset == 0 { applied = search.trimmed; members = []; next = nil; enabled = false }
            guard try await API.settings().messages else { throw ClientFailure.unauthorised }
            guard var query = URLComponents(string: API.social + "/share-friends") else { throw ClientFailure.unavailable }
            query.queryItems = [URLQueryItem(name: "offset", value: String(offset)), URLQueryItem(name: "query", value: applied)]
            guard let url = query.string else { throw ClientFailure.unavailable }
            let page: FriendPage = try await API.request(url, token: token)
            enabled = page.enabled
            guard enabled else { members = []; next = nil; job.notice = "Τα μηνύματα δεν είναι διαθέσιμα."; return }
            guard page.valid(at: offset) else {
                enabled = false; members = []; next = nil
                throw ClientFailure.unavailable
            }
            var seen = Set(members.map(\.id))
            members += page.items.filter { seen.insert($0.id).inserted }
            next = page.next_offset
        }
    }

    var body: some View {
        List {
            Section("Φίλοι με ενεργά μηνύματα") {
                TextField("Όνομα ή όνομα χρήστη", text: $search)
                Button("Αναζήτηση") { Task { await load() } }.disabled(search.utf16.count > 60)
                Text("Για ιδιωτικά μηνύματα χρειάζεται αμοιβαία ακολούθηση και συναίνεση.").font(.caption)
            }
            Status(job: job)
            if enabled && members.isEmpty && !job.working { Text("Δεν βρέθηκαν διαθέσιμοι φίλοι.") }
            ForEach(members) { friend in
                NavigationLink {
                    Conversation(token: token, friend: friend, sharing: sharing)
                } label: {
                    HStack(spacing: 12) {
                        Text(String(friend.name.prefix(1)).uppercased()).font(.headline)
                            .foregroundStyle(gold).frame(width: 44, height: 44)
                            .background(gold.opacity(0.14), in: Circle()).accessibilityHidden(true)
                        VStack(alignment: .leading) {
                            Text(friend.name).font(.headline)
                            Text("@\(friend.handle)").foregroundStyle(.secondary)
                            if let date = friend.last_message_at?.instant {
                                Text(date, format: .dateTime.day().month().hour().minute())
                                    .font(.footnote).foregroundStyle(.secondary)
                            }
                        }
                    }
                }
            }
            if let next { Button("Περισσότερα") { Task { await load(next) } } }
        }
        .disabled(job.working)
        .task { await load() }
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

struct Conversation: View {
    let token: String
    let friend: Friend
    let sharing: Post?
    @StateObject private var job = RequestState()
    @State private var messages = [Note]()
    @State private var before: Int64?
    @State private var draft = ""
    @State private var attempt: MessageAttempt?
    @State private var shared = false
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
        ready = false; before = nil; messages = []
    }

    private func load(_ cursor: Int64? = nil) async {
        guard sharing == nil, !job.working, cursor == nil || cursor == before else { return }
        let current = generation
        await job.run {
            do {
                guard live(current), try await API.settings().messages, live(current)
                else { throw ClientFailure.unauthorised }
                let page: History = try await API.request(path + (cursor.map { "?before=\($0)" } ?? ""), token: token)
                guard live(current) else { return }
                guard page.valid(before: cursor), page.items.allSatisfy({ $0.created_at.instant != nil })
                else { throw ClientFailure.unavailable }
                messages = cursor == nil ? page.items : page.items + messages
                before = page.next_before
                ready = true
            } catch {
                if live(current) { clear(); throw error }
            }
        }
    }

    private func send() async {
        let current = generation
        guard !job.working, !shared, live(current), ready || sharing != nil,
              MessageForm.ready(draft,optional:sharing != nil) else { return }
        let pending = attempt ?? MessageAttempt(text: draft.trimmed, latest: messages.last?.number ?? 0)
        attempt = pending
        await job.run {
            do {
                guard try await API.settings().messages, live(current) else { throw ClientFailure.unauthorised }
                var payload: [String: Any] = ["client_id": pending.id.uuidString, "body": pending.text]
                if let post = sharing {
                    guard post.regularPost, post.audience == "public", post.signals?.can_share == true
                    else { throw ClientFailure.unauthorised }
                    payload["expected_revision"] = post.revision
                    let route = API.social + "/posts/\(post.id)/messages/\(friend.id)"
                    let receipt: MessageReceipt = try await API.request(route, "POST", token: token, body: payload)
                    guard live(current), attempt?.id == pending.id else { return }
                    guard receipt.confirms(attempt: pending.id, recipient: friend.id)
                    else { throw ClientFailure.unavailable }
                    shared = true
                } else {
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
                    clear(); attempt = nil; throw error
                case ClientFailure.invalidInput, ClientFailure.conflict:
                    attempt = nil
                    job.notice = "Έλεγξε το μήνυμα και την ανάρτηση πριν συνεχίσεις."
                default:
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
                        NavigationLink {
                            SourceViewer(token: token, story: nil, attachment: (friend.id, note.number, file.kind))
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
            if !shared && (sharing != nil || ready) {
                HStack(alignment: .bottom) {
                    TextField(sharing == nil ? "Μήνυμα" : "Σχόλιο (προαιρετικό)", text: $draft, axis: .vertical)
                        .lineLimit(1...4).textFieldStyle(.roundedBorder).disabled(attempt != nil)
                    Button { Task { await send() } } label: {
                        Image(systemName: attempt == nil ? "paperplane.fill" : "arrow.clockwise")
                            .frame(width: 44, height: 44).foregroundStyle(.black).background(gold, in: Circle())
                    }
                    .accessibilityLabel(attempt == nil ? "Αποστολή στον χρήστη @\(friend.handle)" : "Νέα προσπάθεια")
                    .disabled(!MessageForm.ready(draft,optional:sharing != nil))
                }
                MessageBudget(draft:draft,optional:sharing != nil)
                if attempt != nil && !job.working {
                    Button("Ακύρωση προσπάθειας") { attempt = nil; draft = ""; job.notice = nil }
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
            if let sharing {
                List {
                    Section("Κοινοποίηση στον χρήστη @\(friend.handle)") {
                        Text(sharing.author.display_name).font(.headline)
                        Text(sharing.body).lineLimit(4)
                    }
                }
            } else { thread }
        }
        .safeAreaInset(edge: .bottom) { composer }
        .navigationTitle(friend.name)
        .disabled(job.working || phase != .active || account.token != token)
        .task { if sharing == nil { await load() } }
        .onDisappear { generation = UUID() }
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
    @StateObject private var job = RequestState()
    @State private var value: Source?
    @State private var end: ContinuousClock.Instant?
    @State private var reply = ""
    @State private var canReply = false
    @State private var attempt = UUID()
    @State private var expiry: Task<Void, Never>?

    private func load() async {
        await job.run {
            value = nil; end = nil; expiry?.cancel()
            let settings = try await API.settings()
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
                    value = nil; reply = ""; job.notice = "Η ιστορία έληξε."
                }
            } else {
                guard post.is_story != true, post.audience == "public", post.signals?.can_share == true,
                      !source.can_reply, source.expires_at == nil else { throw ClientFailure.unauthorised }
            }
            value = source
        }
    }

    private func send(_ source: Source) async {
        guard let member = source.post.author.member_id, MessageForm.ready(reply) else { return }
        await job.run {
            guard try await API.settings().messages, (end ?? ContinuousClock().now) > ContinuousClock().now else { throw ClientFailure.unauthorised }
            let receipt: MessageReceipt = try await API.request(API.social + "/stories/\(source.post.id)/replies", "POST",
                token: token, body: ["client_id": attempt.uuidString, "expected_revision": source.post.revision, "body": reply.trimmed])
            guard receipt.number > 0, receipt.client_id == attempt, receipt.member_id == member else { throw ClientFailure.unavailable }
            reply = ""; attempt = UUID(); job.notice = "Η ιδιωτική απάντηση στάλθηκε."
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
                        .onChange(of: reply) { _, _ in attempt = UUID() }
                    MessageBudget(draft:reply)
                    Button("Αποστολή") { Task { await send(source) } }
                        .disabled(!MessageForm.ready(reply))
                }
            }
            Button("Ανανέωση") { Task { await load() } }
        }.disabled(job.working).task { await load() }
        .onDisappear { expiry?.cancel(); value = nil }
    }
}
