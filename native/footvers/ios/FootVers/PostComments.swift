import SwiftUI

private struct FanComment: Decodable, Identifiable {
    let id: UUID
    let post_id, parent_id: UUID?
    let body, author_name, state, created_at: String
    let own: Bool

    // A missing relationship is not proof that this is a root comment.
    private enum Key: String, CodingKey { case id, post_id, parent_id, body, author_name, state, created_at, own }
    init(from decoder: Decoder) throws {
        let fields = try decoder.container(keyedBy: Key.self)
        id = try fields.decode(UUID.self, forKey: .id)
        post_id = try fields.decodeIfPresent(UUID.self, forKey: .post_id)
        parent_id = try fields.decode(UUID?.self, forKey: .parent_id)
        body = try fields.decode(String.self, forKey: .body)
        author_name = try fields.decode(String.self, forKey: .author_name)
        state = try fields.decode(String.self, forKey: .state)
        created_at = try fields.decode(String.self, forKey: .created_at)
        own = try fields.decode(Bool.self, forKey: .own)
    }

    var canReply: Bool { parent_id == nil && state == "approved" }

    func visible(on post: UUID) -> Bool {
        (post_id == nil || post_id == post) && parent_id != id &&
            (state == "approved" || (state == "pending" && own)) &&
            !body.trimmed.isEmpty && body.unicodeScalars.count <= 1000 &&
            !author_name.trimmed.isEmpty && author_name.unicodeScalars.count <= 100 &&
            created_at.instant != nil
    }
}

private struct CommentPage: Decodable {
    let items: [FanComment]
    let next_offset: Int?

    func valid(on post: UUID, offset: Int) -> Bool {
        items.count <= 20 && Set(items.map(\.id)).count == items.count &&
            items.allSatisfy { $0.visible(on: post) } &&
            (next_offset == nil || (items.count == 20 && offset <= 9980 && next_offset == offset + 20))
    }
}

// One explicit submission keeps its identity through an uncertain response.
// Discarding it is a separate choice from retrying it.
private struct CommentWrite {
    let id = UUID()
    let text: String
    let parent: UUID?

    var payload: [String: Any] {
        var result: [String: Any] = ["body": text, "parent_id": NSNull()]
        if let parent { result["parent_id"] = parent.uuidString }
        return result
    }

    func accepts(_ item: FanComment, on post: UUID) -> Bool {
        item.visible(on: post) && item.own && item.id == id && item.parent_id == parent && item.body == text
    }
}

@MainActor
struct PostComments: View {
    @ObservedObject var account: StreamModel
    let token: String
    let postID: UUID
    @Environment(\.scenePhase) private var phase
    @Environment(\.dismiss) private var dismiss
    @State private var active = false
    @State private var busy = false
    @State private var loaded = false
    @State private var mentions = false
    @State private var rows: [FanComment] = []
    @State private var next: Int?
    @State private var reply: FanComment?
    @State private var deletion: FanComment?
    @State private var draft = ""
    @State private var attempt: CommentWrite?
    @State private var notice: String?
    @FocusState private var editing: Bool

    private var path: String { API.social + "/posts/\(postID)/comments" }
    private var current: Bool { active && account.token == token && !token.isEmpty }
    private var canWrite: Bool { loaded && account.features?.posts == true }
    private var text: String { draft.trimmed }
    private var composing: Bool { attempt != nil || reply != nil || !text.isEmpty }

    private func discard() {
        draft = ""; reply = nil; attempt = nil; editing = false
    }

    private func invalidate() {
        active = false; rows = []; loaded = false; next = nil; notice = nil; deletion = nil
        discard()
    }

    private func failed(_ error: Error) {
        guard current else { return }
        switch error {
        case ClientFailure.invalidSession:
            invalidate()
            NotificationCenter.default.post(name: lostSession, object: nil)
        case ClientFailure.unauthorised:
            invalidate()
            account.failure(error)
            dismiss()
        case ClientFailure.invalidInput:
            attempt = nil
            notice = "Έλεγξε το κείμενο, τις αναφορές μελών και τα hashtag."
        case ClientFailure.conflict:
            notice = "Η συζήτηση άλλαξε. Έλεγξε το σχόλιο πριν συνεχίσεις."
        default:
            notice = communityNotice(error)
        }
    }

    private func load(onlyMentions: Bool, offset: Int = 0, message: String? = nil) async {
        guard current, !busy, !composing, offset == 0 || (offset == next && mentions == onlyMentions) else { return }
        busy = true; notice = nil; mentions = onlyMentions
        defer { busy = false }
        if offset == 0 { rows = []; next = nil; loaded = false }
        do {
            let page: CommentPage = try await API.request(path + "?offset=\(offset)&mentions=\(onlyMentions)", token: token)
            guard current else { return }
            guard page.valid(on: postID, offset: offset) else { throw ClientFailure.unavailable }
            let present = Set(rows.map(\.id))
            rows.append(contentsOf: page.items.filter { !present.contains($0.id) })
            next = page.next_offset; loaded = true; notice = message
        } catch {
            guard current else { return }
            rows = []; next = nil; loaded = false
            failed(error)
        }
    }

    private func submit() async {
        guard current, phase == .active, !busy, canWrite, !text.isEmpty, text.utf16.count <= 1000 else { return }
        if let reply {
            guard rows.contains(where: { $0.id == reply.id && $0.canReply }) else { return }
        }
        let write = attempt ?? CommentWrite(text: text, parent: reply?.id)
        guard write.parent == reply?.id, write.text == text else { return }
        attempt = write; busy = true; editing = false; notice = nil
        defer { busy = false }
        do {
            let item: FanComment = try await API.request(path + "/\(write.id)", "PUT", token: token, body: write.payload)
            guard current, attempt?.id == write.id else { return }
            guard write.accepts(item, on: postID) else { throw ClientFailure.unavailable }
            discard()
            if mentions {
                // A newly authored comment does not belong in the mentions filter.
                mentions = false; rows = []; next = nil; loaded = false
                busy = false
                await load(onlyMentions: false, message: "Το σχόλιό σου καταχωρίστηκε.")
            } else {
                rows.removeAll { $0.id == item.id }
                rows.insert(item, at: 0)
                notice = item.state == "pending" ? "Το σχόλιό σου στάλθηκε για έλεγχο." : "Το σχόλιό σου καταχωρίστηκε."
            }
        } catch { failed(error) }
    }

    private func remove(_ item: FanComment) async {
        guard current, phase == .active, !busy, !composing, item.own,
              rows.contains(where: { $0.id == item.id && $0.own }) else { return }
        busy = true; notice = nil
        defer { busy = false }
        do {
            try await API.removeComment(post: postID, comment: item.id, token: token)
            guard current else { return }
            busy = false
            await load(onlyMentions: mentions, message: "Το σχόλιο αφαιρέθηκε.")
        } catch {
            guard current else { return }
            rows = []; loaded = false; next = nil
            failed(error)
        }
    }

    private var composer: some View {
        VStack(alignment: .leading, spacing: 8) {
            if let reply {
                Text("Απάντηση σε \(reply.author_name)").font(.headline)
                Text(verbatim: reply.body).font(.callout).lineLimit(3).foregroundStyle(.secondary)
            }
            TextField("Γράψε σχόλιο", text: $draft, axis: .vertical)
                .lineLimit(1...5).textFieldStyle(.roundedBorder).focused($editing)
                .disabled(attempt != nil).autocorrectionDisabled()
            if attempt != nil && !busy {
                Text("Η αποστολή δεν επιβεβαιώθηκε. Δοκίμασε ξανά με το ίδιο σχόλιο ή ακύρωσε την προσπάθεια.")
                    .font(.callout)
            }
            HStack {
                if composing {
                    Button("Ακύρωση") { discard(); notice = nil }.frame(minHeight: 44)
                }
                Spacer()
                Text("\(text.utf16.count)/1000").font(.caption.monospacedDigit())
                Button(attempt != nil ? "Επανάληψη" : reply == nil ? "Αποστολή" : "Απάντηση") {
                    Task { await submit() }
                }.frame(minHeight: 44).disabled(text.isEmpty || text.utf16.count > 1000)
            }.buttonStyle(.borderless)
            Text("Τα νέα σχόλια εμφανίζονται μετά τον έλεγχο της ομάδας.").font(.caption)
        }
    }

    private func row(_ item: FanComment, reader: ScrollViewProxy) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            if item.parent_id != nil { Label("Απάντηση", systemImage: "arrow.turn.down.right").font(.caption) }
            Text(verbatim: item.author_name).font(.headline).foregroundStyle(gold)
            Text(verbatim: item.body)
            if item.state == "pending" {
                Text("Σε έλεγχο · ορατό μόνο σε εσένα").font(.caption)
            } else if let date = item.created_at.instant {
                Text(date, format: .dateTime.day().month().hour().minute()).font(.caption).foregroundStyle(.secondary)
            }
            HStack {
                if item.canReply && canWrite {
                    Button("Απάντηση") {
                        reply = item; notice = nil
                        reader.scrollTo("compose", anchor: .top); editing = true
                    }.frame(minHeight: 44)
                }
                if item.own {
                    Button("Διαγραφή", role: .destructive) { deletion = item }.frame(minHeight: 44)
                }
            }.buttonStyle(.borderless).disabled(composing)
        }.padding(.leading, item.parent_id == nil ? 0 : 16)
    }

    var body: some View {
        ScrollViewReader { reader in
            List {
                Picker("Προβολή σχολίων", selection: Binding(get: { mentions }, set: { value in
                    Task { await load(onlyMentions: value) }
                })) {
                    Text("Όλα").tag(false)
                    Text("Αναφορές σε εμένα").tag(true)
                }.pickerStyle(.segmented).disabled(composing)
                Button("Ανανέωση") { Task { await load(onlyMentions: mentions) } }.disabled(composing)
                if busy { ProgressView("Ενημέρωση σχολίων…") }
                if let notice { Text(notice).foregroundStyle(gold) }
                if canWrite { composer.id("compose") }
                if loaded && rows.isEmpty {
                    Text(mentions ? "Δεν υπάρχει σχόλιο που να σε αναφέρει." : "Δεν υπάρχουν ακόμη σχόλια.")
                }
                ForEach(rows) { item in row(item, reader: reader) }
                if let next {
                    Button("Περισσότερα σχόλια") {
                        Task { await load(onlyMentions: mentions, offset: next) }
                    }.disabled(composing)
                }
            }.disabled(busy || !current)
        }
        .alert(item: $deletion) { item in
            Alert(title: Text(item.parent_id == nil ? "Να διαγραφεί το σχόλιο και να κρυφτούν οι απαντήσεις του;" :
                "Να διαγραφεί η απάντησή σου;"), primaryButton: .destructive(Text("Διαγραφή")) {
                    Task { await remove(item) }
                }, secondaryButton: .cancel(Text("Ακύρωση")))
        }
        .task {
            guard !Task.isCancelled, account.token == token, phase != .background else { return }
            active = true
            await load(onlyMentions: false)
        }
        .onChange(of: account.token) { _, value in
            if value != token { invalidate(); dismiss() }
        }
        .onChange(of: phase) { _, value in if value == .background { invalidate() } }
        .onDisappear { invalidate() }
    }
}
