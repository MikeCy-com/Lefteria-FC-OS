import SwiftUI

struct Friend: Decodable, Identifiable {
    let member_id: UUID
    let name, handle: String
    var id: UUID { member_id }
}
private struct FriendPage: Decodable { let enabled: Bool; let items: [Friend]; let next_offset: Int? }
private struct Note: Decodable, Identifiable {
    struct Attachment: Decodable { let kind: String; let available: Bool }
    let number: Int64
    let outgoing: Bool
    let body: String
    let attachment: Attachment?
    var id: Int64 { number }
}
private struct History: Decodable { let items: [Note]; let next_before: Int64? }
private struct Receipt: Decodable { let client_id, member_id: UUID; let number: Int64 }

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
            var seen = Set(members.map(\.id))
            members += page.items.filter { seen.insert($0.id).inserted }
            next = page.next_offset.flatMap { $0 == offset + 20 && $0 <= 10_000 ? $0 : nil }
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
                    VStack(alignment: .leading) {
                        Text(friend.name).font(.headline)
                        Text("@\(friend.handle)").foregroundStyle(.secondary)
                    }
                }
            }
            if let next { Button("Περισσότερα") { Task { await load(next) } } }
        }
        .disabled(job.working)
        .task { await load() }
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
    @State private var attempt = UUID()
    @State private var shared = false
    private var path: String { API.network + "/members/\(friend.id)/messages" }

    private func load(_ cursor: Int64? = nil) async {
        await job.run {
            if cursor == nil { messages = []; before = nil }
            guard try await API.settings().messages else { throw ClientFailure.unauthorised }
            let page: History = try await API.request(path + (cursor.map { "?before=\($0)" } ?? ""), token: token)
            var seen = Set(messages.map(\.id))
            messages = page.items.filter { seen.insert($0.id).inserted } + messages
            before = page.next_before.flatMap { $0 > 0 && $0 < (cursor ?? Int64.max) ? $0 : nil }
        }
    }

    private func send() async {
        guard !shared, draft.utf16.count <= 1000, sharing != nil || !draft.trimmed.isEmpty else { return }
        await job.run {
            guard try await API.settings().messages else { throw ClientFailure.unauthorised }
            var payload: [String: Any] = ["client_id": attempt.uuidString, "body": draft.trimmed]
            if let post = sharing {
                guard post.audience == "public", post.signals?.can_share == true else { throw ClientFailure.unauthorised }
                payload["expected_revision"] = post.revision
                let route = API.social + "/posts/\(post.id)/messages/\(friend.id)"
                let receipt: Receipt = try await API.request(route, "POST", token: token, body: payload)
                guard receipt.number > 0, receipt.client_id == attempt, receipt.member_id == friend.id else {
                    throw ClientFailure.unavailable
                }
                shared = true
            } else {
                let page: History = try await API.request(path, "POST", token: token, body: payload)
                messages = page.items; before = page.next_before
            }
            draft = ""; attempt = UUID(); job.notice = "Το μήνυμα στάλθηκε."
        }
    }

    var body: some View {
        List {
            if let sharing {
                Section("Κοινοποίηση στον χρήστη @\(friend.handle)") {
                    Text(sharing.author.display_name).font(.headline)
                    Text(sharing.body).lineLimit(4)
                }
            } else {
                if let before { Button("Παλαιότερα μηνύματα") { Task { await load(before) } } }
                if !job.working && messages.isEmpty && job.notice == nil { Text("Ξεκίνα τη συνομιλία.") }
                ForEach(messages) { note in
                    VStack(alignment: .leading) {
                        Text(note.outgoing ? "Εσύ" : friend.name).font(.caption).foregroundStyle(gold)
                        if let file = note.attachment {
                            if file.available && ["post", "story"].contains(file.kind) {
                                NavigationLink(file.kind == "story" ? "Ιστορία" : "Ανάρτηση") {
                                    SourceViewer(token: token, story: nil,
                                                 attachment: (friend.id, note.number, file.kind))
                                }
                            } else { Text("Μη διαθέσιμο συνημμένο").font(.footnote) }
                        }
                        if !note.body.isEmpty { Text(note.body) }
                    }
                }
                Button("Ανανέωση") { Task { await load() } }
            }
            Status(job: job)
            if !shared {
                Section {
                    TextField(sharing == nil ? "Μήνυμα" : "Σχόλιο (προαιρετικό)", text: $draft, axis: .vertical)
                        .lineLimit(1...4).onChange(of: draft) { _, _ in attempt = UUID() }
                    Button("Αποστολή στον χρήστη @\(friend.handle)") { Task { await send() } }
                        .disabled(draft.utf16.count > 1000 || (sharing == nil && draft.trimmed.isEmpty))
                }
            }
        }
        .navigationTitle(friend.name)
        .disabled(job.working)
        .task { if sharing == nil { await load() } }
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
        guard let member = source.post.author.member_id, !reply.trimmed.isEmpty, reply.utf16.count <= 1000 else { return }
        await job.run {
            guard try await API.settings().messages, (end ?? ContinuousClock().now) > ContinuousClock().now else { throw ClientFailure.unauthorised }
            let receipt: Receipt = try await API.request(API.social + "/stories/\(source.post.id)/replies", "POST",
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
                    Button("Αποστολή") { Task { await send(source) } }
                        .disabled(reply.trimmed.isEmpty || reply.utf16.count > 1000)
                }
            }
            Button("Ανανέωση") { Task { await load() } }
        }.disabled(job.working).task { await load() }
        .onDisappear { expiry?.cancel(); value = nil }
    }
}
