import SwiftUI

private enum ActivityFilter: String, CaseIterable {
    case all, conversation, mentions, reposts

    var title: String {
        switch self {
        case .all: return "Όλα"
        case .conversation: return "Συζητήσεις"
        case .mentions: return "Αναφορές σε εμένα"
        case .reposts: return "Αναδημοσιεύσεις"
        }
    }
}

private struct ActivityEvent: Decodable, Identifiable {
    enum Kind: String, Decodable {
        case comment, reply, mention, tagged, repost

        var category: ActivityFilter {
            switch self {
            case .comment, .reply: return .conversation
            case .mention, .tagged: return .mentions
            case .repost: return .reposts
            }
        }

        var label: String {
            switch self {
            case .comment: return "σχολίασε την ανάρτησή σου"
            case .reply: return "απάντησε στο σχόλιό σου"
            case .mention: return "σε ανέφερε σε ανάρτηση"
            case .tagged: return "σε ανέφερε σε σχόλιο"
            case .repost: return "αναδημοσίευσε την ανάρτησή σου"
            }
        }
    }

    let post_id: UUID
    let revision: Int
    let comment_id: UUID?
    let kind: Kind
    let created_at, excerpt, name: String
    var id: String { post_id.uuidString + "/" + (comment_id?.uuidString ?? kind.rawValue) }

    func valid(for filter: ActivityFilter) -> Bool {
        let empty = "00000000-0000-0000-0000-000000000000"
        return (filter == .all || filter == kind.category) &&
            (kind == .mention || kind == .repost) == (comment_id == nil) &&
            post_id.uuidString != empty && comment_id?.uuidString != empty &&
            (1...Int(Int32.max)).contains(revision) && created_at.instant != nil &&
            !name.trimmed.isEmpty && name.unicodeScalars.count <= 100 && excerpt.unicodeScalars.count <= 160
    }

    // Only the context returned by the activity endpoint can establish a
    // reply target. A reply to a child is attached to its approved root.
    func thread(token: String) async throws -> [FanComment] {
        guard let comment_id else { throw ClientFailure.conflict }
        let query = "postId=\(post_id)&revision=\(revision)&commentId=\(comment_id)"
        let page: CommentPage = try await API.request(API.social + "/activity/thread?" + query, token: token)
        guard page.next_offset == nil, page.valid(on: post_id, offset: 0),
              let first = page.items.first, first.parent_id == nil,
              let last = page.items.last, last.id == comment_id, !last.own,
              page.items.allSatisfy({ $0.post_id == post_id && $0.state == "approved" }),
              (last.parent_id == nil ? page.items.count == 1 : page.items.count == 2 && last.parent_id == first.id)
        else { throw ClientFailure.conflict }
        return page.items
    }
}

private struct ActivityPage: Decodable {
    let items: [ActivityEvent]
    let next_offset: Int?

    func valid(filter: ActivityFilter, offset: Int) -> Bool {
        items.count <= 20 && Set(items.map(\.id)).count == items.count &&
            items.allSatisfy { $0.valid(for: filter) } &&
            (next_offset == nil || (items.count == 20 && offset <= 9980 && next_offset == offset + 20))
    }
}

private struct ActivityFocus {
    let event: ActivityEvent
    let author: String
    let text: String
    let comments: [FanComment]
}

@MainActor
struct FanActivity: View {
    @ObservedObject var account: StreamModel
    let token: String
    @Environment(\.scenePhase) private var phase
    @Environment(\.dismiss) private var dismiss
    @State private var active = false
    @State private var job: Task<Void, Never>?
    @State private var filter = ActivityFilter.all
    @State private var search = ""
    @State private var pageOffset = 0
    @State private var rows: [ActivityEvent] = []
    @State private var next: Int?
    @State private var focus: ActivityFocus?
    @State private var draft = ""
    @State private var attempt: CommentWrite?
    @State private var notice: String?
    @FocusState private var editing: Bool

    private var current: Bool { active && !Task.isCancelled && !token.isEmpty && account.token == token }
    private var text: String { draft.trimmed }
    private var canPost: Bool { account.features?.posts == true }

    private func discard() {
        draft = ""; attempt = nil; editing = false
    }

    private func clear() {
        discard(); rows = []; next = nil; focus = nil; notice = nil
    }

    private func invalidate() {
        active = false; job?.cancel(); job = nil; clear()
        search = ""; pageOffset = 0
    }

    private func run(_ action: @escaping @MainActor () async throws -> Void) {
        guard current, job == nil else { return }
        notice = nil
        job = Task { @MainActor in
            defer { if !Task.isCancelled { job = nil } }
            guard current else { return }
            do { try await action() }
            catch {
                guard current else { return }
                switch error {
                case ClientFailure.invalidSession:
                    invalidate()
                    NotificationCenter.default.post(name: lostSession, object: nil)
                case ClientFailure.unauthorised:
                    invalidate(); account.failure(error); dismiss()
                case ClientFailure.conflict:
                    clear(); notice = "Η συζήτηση άλλαξε ή δεν είναι διαθέσιμη. Ανανέωσε τη δραστηριότητα."
                case ClientFailure.invalidInput:
                    attempt = nil; notice = communityNotice(error)
                default:
                    // Keep the write ID only while this same editor is open.
                    if attempt == nil { clear() }
                    notice = communityNotice(error)
                }
            }
        }
    }

    private func load(_ selected: ActivityFilter, offset: Int = 0) {
        guard (0...10000).contains(offset), offset % 20 == 0,
              offset == 0 || (selected == filter && (offset == next || offset == pageOffset || offset == pageOffset - 20))
        else { return }
        run {
            if selected != filter { search = "" }
            clear(); filter = selected; pageOffset = offset
            let query = "?filter=\(selected.rawValue)&offset=\(offset)"
            let page: ActivityPage = try await API.request(API.social + "/activity" + query, token: token)
            guard current else { return }
            guard page.valid(filter: selected, offset: offset) else { throw ClientFailure.unavailable }
            rows = page.items
            next = page.next_offset
        }
    }

    private func open(_ item: ActivityEvent) {
        run {
            clear()
            // Never render a post, media or links from the activity excerpt.
            let post: Post = try await API.request(API.social + "/posts/\(item.post_id)", token: token)
            guard current else { return }
            guard post.regularPost, post.id == item.post_id, post.revision == item.revision,
                  item.kind != .repost || post.own, item.kind != .mention || !post.own
            else { throw ClientFailure.conflict }
            let comments = item.comment_id == nil ? [] : try await item.thread(token: token)
            guard current else { return }
            focus = ActivityFocus(event: item, author: post.author.display_name, text: post.body, comments: comments)
        }
    }

    private func send(_ selection: ActivityFocus) {
        guard phase == .active, canPost, let comment = selection.event.comment_id,
              let root = selection.comments.first, !text.isEmpty, text.utf16.count <= 1000 else { return }
        let write = attempt ?? CommentWrite(text: text, parent: root.id)
        guard write.parent == root.id, write.text == text else { return }
        run {
            editing = false
            let item = selection.event
            guard focus?.event.id == item.id, canPost else { return }
            attempt = write
            let settings = try await API.settings()
            guard current, attempt?.id == write.id else { return }
            account.features = settings
            guard settings.posts else {
                discard(); notice = "Οι απαντήσεις δεν είναι διαθέσιμες αυτή τη στιγμή."; return
            }
            let verified = try await item.thread(token: token)
            guard current, attempt?.id == write.id, canPost, phase == .active else { return }
            guard verified == selection.comments else { throw ClientFailure.conflict }
            let reply: FanComment = try await API.request(
                API.social + "/activity/thread/\(comment)/replies/\(write.id)", "PUT", token: token,
                body: ["post_id": item.post_id.uuidString, "expected_revision": item.revision, "body": write.text])
            guard current, attempt?.id == write.id else { return }
            guard write.accepts(reply, on: item.post_id) else { throw ClientFailure.unavailable }
            discard()
            notice = reply.state == "pending" ? "Η απάντησή σου στάλθηκε για έλεγχο." : "Η απάντησή σου δημοσιεύτηκε."
        }
    }

    private func folded(_ value: String) -> String {
        value.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "el_GR"))
            .replacingOccurrences(of: "ς", with: "σ")
    }

    private var timeline: some View {
        let term = folded(search.trimmed)
        let matches = term.isEmpty ? rows : rows.filter {
            folded($0.name+" "+$0.kind.label+" "+$0.excerpt).contains(term)
        }
        return Group {
            Section("Τελευταίες 30 ημέρες") {
                Picker("Προβολή", selection: Binding(get: { filter }, set: { load($0) })) {
                    ForEach(ActivityFilter.allCases, id: \.self) { Text($0.title).tag($0) }
                }.pickerStyle(.menu)
                Button("Ανανέωση") { load(filter, offset: pageOffset) }
                TextField("Αναζήτηση στη σελίδα", text: Binding(get: { search }, set: { search = String($0.prefix(80)) }))
                    .autocorrectionDisabled().textInputAutocapitalization(.never)
                if !search.isEmpty { Button("Καθαρισμός αναζήτησης") { search = "" } }
                Text("Σελίδα \(pageOffset/20+1) · \(matches.count) από \(rows.count)").font(.subheadline)
            }
            if rows.isEmpty && notice == nil && job == nil {
                Text("Δεν υπάρχουν νέες ενημερώσεις σε αυτή την προβολή.")
            } else if !rows.isEmpty && matches.isEmpty {
                Text("Δεν βρέθηκαν αποτελέσματα σε αυτή τη σελίδα.")
            }
            ForEach(matches) { item in
                Button { open(item) } label: {
                    VStack(alignment: .leading, spacing: 6) {
                        Text(verbatim: item.name).font(.headline)
                        Text(item.kind.label)
                        if !item.excerpt.isEmpty {
                            Text(verbatim: item.excerpt).lineLimit(3).foregroundStyle(.secondary)
                        }
                        if let date = item.created_at.instant {
                            Text(date, format: .dateTime.day().month().hour().minute()).font(.caption)
                        }
                        Label(item.comment_id == nil ? "Ανάρτηση" : "Συζήτηση", systemImage: "chevron.right")
                            .font(.callout).foregroundStyle(gold)
                    }.frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
                }.buttonStyle(.plain)
            }
            if pageOffset > 0 { Button("Νεότερες ενημερώσεις") { load(filter, offset: pageOffset-20) } }
            if let next { Button("Παλαιότερες ενημερώσεις") { load(filter, offset: next) } }
        }
    }

    @ViewBuilder private func detail(_ selection: ActivityFocus) -> some View {
        Button("Πίσω στη δραστηριότητα") { load(filter, offset: pageOffset) }
        Section("Ανάρτηση") {
            Text(verbatim: selection.author).font(.headline)
            Text(verbatim: selection.text.trimmed.isEmpty ? "Ανάρτηση με πολυμέσα" : selection.text)
        }
        ForEach(selection.comments) { item in
            VStack(alignment: .leading) {
                Text(verbatim: item.author_name).font(.headline).foregroundStyle(gold)
                Text(verbatim: item.body)
            }.padding(.leading, item.parent_id == nil ? 0 : 16)
        }
        if !selection.comments.isEmpty && canPost {
            Section("Απάντηση στη συζήτηση") {
                TextField("Γράψε απάντηση", text: $draft, axis: .vertical)
                    .lineLimit(1...5).textFieldStyle(.roundedBorder).focused($editing)
                    .disabled(attempt != nil).autocorrectionDisabled()
                if attempt != nil && job == nil {
                    Text("Η αποστολή δεν επιβεβαιώθηκε. Επανάλαβε την ίδια προσπάθεια ή ακύρωσέ την.")
                }
                HStack {
                    if !draft.isEmpty || attempt != nil {
                        Button("Ακύρωση") { discard(); notice = nil }.frame(minHeight: 44)
                    }
                    Spacer()
                    Text("\(text.utf16.count)/1000").font(.caption.monospacedDigit())
                    Button(attempt == nil ? "Απάντηση" : "Επανάληψη") { send(selection) }
                        .frame(minHeight: 44).disabled(text.isEmpty || text.utf16.count > 1000)
                }.buttonStyle(.borderless)
            }
        }
    }

    var body: some View {
        List {
            if job != nil { ProgressView("Ενημέρωση δραστηριότητας…") }
            if let notice { Text(notice).foregroundStyle(gold) }
            if let focus { detail(focus) } else { timeline }
        }.disabled(job != nil || !active)
        .onAppear {
            guard account.token == token, phase != .background else { return }
            active = true; load(.all)
        }
        .onChange(of: account.token) { _, _ in
            // The presenting sheet can update its token in the same render.
            // Never reuse another session's timeline or editor.
            invalidate(); dismiss()
        }
        .onChange(of: canPost) { _, allowed in if !allowed { discard() } }
        .onChange(of: phase) { _, state in if state == .background { invalidate() } }
        .onDisappear { invalidate() }
    }
}
