import SwiftUI

@MainActor
struct BusinessPosts: View {
    let token: String
    let business: UUID
    @EnvironmentObject private var account: StreamModel
    @State private var picker = false
    @State private var offset = 0
    @State private var comments: UUID?
    @State private var sharing: Post?
    @State private var insights = false
    @State private var create = false

    var body: some View {
        BusinessPostList(token: token, business: business, available: picker, offset: offset,
            browse: { picker = $0; offset = $1 },
            comment: { comments = $0 }, share: { sharing = $0 },
            statistics: { insights = true }, compose: { create = true })
            .id("\(business)/\(picker)/\(offset)")
            .navigationTitle(picker ? "Οι αναρτήσεις μου" : "Σελίδα επιχείρησης")
            .navigationDestination(item: $comments) { id in
                PostComments(account: account, token: token, postID: id).id(id).navigationTitle("Σχόλια")
            }
            .navigationDestination(isPresented: $insights) {
                BusinessInsights(token: token, business: business)
            }
            .navigationDestination(isPresented: $create) {
                Creator(token: token).navigationTitle("Δημιουργία")
            }
            .navigationDestination(isPresented: Binding(get: { sharing != nil }, set: { if !$0 { sharing = nil } })) {
                if let sharing { Friends(token: token, sharing: sharing).navigationTitle("Αποστολή σε φίλο") }
            }
    }
}

private enum BusinessPostAction {
    case attach, detach, like, block, report(PostReportReason)
    case save(Bool), repost(Bool)
    case boost(id: UUID, days: Int, cents: Int)

    var confirmation: String? {
        switch self {
        case .attach: return "Η ανάρτηση προστέθηκε στη σελίδα."
        case .detach: return "Η ανάρτηση αφαιρέθηκε από τη σελίδα."
        case .like: return nil
        case .save(let add): return add ? "Η ανάρτηση αποθηκεύτηκε." : "Αφαιρέθηκε από τα αποθηκευμένα."
        case .repost(let add): return add ? "Η ανάρτηση αναδημοσιεύτηκε." : "Η αναδημοσίευση αφαιρέθηκε."
        case .report: return "Λάβαμε την αναφορά σου."
        case .block: return "Ο χρήστης αποκλείστηκε."
        case .boost: return "Το αίτημα προώθησης υποβλήθηκε. Η προσφορά θα εμφανιστεί στις επιχειρήσεις σου."
        }
    }

    func apply(page: BusinessPostsResponse, post: Post, token: String, available: Bool) async throws {
        guard page.contains(post), post.regularPost, post.audience == "public" else { throw ClientFailure.conflict }
        var body: [String: Any] = ["business_id": page.business_id.uuidString.lowercased(),
                                   "post_id": post.id.uuidString.lowercased(), "revision": post.revision]
        switch self {
        case .attach, .detach:
            guard page.owned, post.own else { throw ClientFailure.unauthorised }
            if case .attach = self {
                guard available && page.eligible else { throw ClientFailure.unauthorised }
                body["attach"] = true
            } else {
                guard !available else { throw ClientFailure.invalidInput }
                body["attach"] = false
            }
            try await WorldAPI.post(.pagePost, token: token, body: body)
        case .boost(let id, let days, let cents):
            guard !available, page.owned, page.eligible, post.own,
                  (1...90).contains(days), (1...10_000_000).contains(cents) else { throw ClientFailure.unauthorised }
            body["id"] = id.uuidString.lowercased()
            body["days"] = days
            body["budget_cents"] = cents
            try await WorldAPI.post(.boost, token: token, body: body)
        case .like:
            let result: Like = try await API.request(API.social + "/posts/\(post.id)/like", "PUT",
                                                      token: token, body: ["liked": !post.liked])
            guard result.liked != post.liked else { throw ClientFailure.conflict }
        case .save(let enabled), .repost(let enabled):
            let mark: String
            if case .save = self {
                mark = "save"
            } else {
                guard !enabled || post.signals?.can_repost == true else { throw ClientFailure.unauthorised }
                mark = "repost"
            }
            let result: Post = try await API.request(API.social + "/posts/\(post.id)/\(mark)", "PUT", token: token,
                body: ["expected_revision": post.revision, "enabled": enabled])
            let state = mark == "save" ? result.signals?.saved : result.signals?.reposted
            guard result.id == post.id, result.revision == post.revision, state == enabled
            else { throw ClientFailure.conflict }
        case .report(let reason):
            try await API.report(post, reason: reason, token: token)
        case .block:
            guard !post.own, let member = post.author.member_id else { throw ClientFailure.unauthorised }
            let result: RelationshipChange = try await API.request(API.network + "/members/\(member)/relationships",
                "POST", token: token, body: ["action": "block"])
            guard result.updated else { throw ClientFailure.conflict }
        }
    }
}

@MainActor
private struct BusinessPostList: View {
    let token: String
    let business: UUID
    let available: Bool
    let offset: Int
    let browse: (Bool, Int) -> Void
    let comment: (UUID) -> Void
    let share: (Post) -> Void
    let statistics, compose: () -> Void
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @StateObject private var data = PageResource<BusinessPostsResponse>()
    @State private var submittedBoost = false
    @State private var blocked = false

    private func read() async throws -> PageSnapshot<BusinessPostsResponse> {
        try await BusinessPostsResponse.load(token: token, business: business, offset: offset, available: available)
    }

    private func perform(_ action: BusinessPostAction, post: Post) {
        Task { @MainActor in
            guard phase == .active, account.token == token, let current = data.value, current.contains(post) else { return }
            if case .boost = action, submittedBoost || account.features?.ads != true { return }
            await data.run({
                try await action.apply(page: current, post: post, token: token, available: available)
                guard !Task.isCancelled, account.token == token, phase == .active else { throw CancellationError() }
                if case .boost = action { submittedBoost = true }
                if case .block = action {
                    blocked = true
                    data.clear()
                    throw CancellationError()
                }
                return try await read()
            }, success: action.confirmation)
        }
    }

    @ViewBuilder private func title(_ page: BusinessPostsResponse) -> some View {
        Section {
            VStack(alignment: .leading, spacing: 6) {
                Label("Επιχείρηση", systemImage: "storefront").font(.subheadline).foregroundStyle(gold)
                Text(page.name).font(.title2.bold())
                if page.owned {
                    Text(page.listed ? "Στον κατάλογο" : "Εκτός καταλόγου").foregroundStyle(.secondary)
                }
            }
            .padding(.vertical, 6)
            .modifier(BusinessExposure(token: token, signal: !page.owned && offset == 0 ? .visit(business) : nil,
                                       until: data.snapshot?.until))
            if page.owned {
                Button(action: statistics) {
                    Label("Στατιστικά σελίδας", systemImage: "chart.bar").frame(minHeight: 44)
                }
                if page.eligible {
                    if account.features?.posts == true {
                        if available {
                            Text("Διάλεξε δημοσιευμένη ανάρτησή σου με δημόσια ορατότητα. Η επιλογή συνδέει την τρέχουσα έκδοση με τη σελίδα.")
                                .font(.callout)
                            Button("Δημιουργία ανάρτησης", action: compose).frame(minHeight: 44)
                        } else {
                            Button { browse(true, 0) } label: {
                                Label("Προσθήκη δημόσιας ανάρτησης", systemImage: "plus.circle").frame(minHeight: 44)
                            }
                        }
                    } else { Text("Η δημοσίευση αναρτήσεων δεν είναι διαθέσιμη.").font(.callout) }
                } else { BusinessEligibilityNotice() }
            }
        }
    }

    var body: some View {
        List {
            if available { Button("Πίσω στη σελίδα") { browse(false, 0) }.frame(minHeight: 44) }
            if data.busy { ProgressView("Ενημέρωση αναρτήσεων…") }
            if let notice = data.notice { Text(notice).foregroundStyle(gold) }
            if blocked {
                Label("Ο χρήστης αποκλείστηκε.", systemImage: "checkmark.circle")
            } else if let page = data.value {
                title(page)
                if page.items.isEmpty {
                    Text(available ? "Δεν υπάρχουν άλλες διαθέσιμες δημόσιες αναρτήσεις." : "Δεν υπάρχουν διαθέσιμες αναρτήσεις.")
                        .foregroundStyle(.secondary)
                }
                ForEach(page.items) { post in
                    BusinessPostRow(token: token, page: page, post: post, available: available,
                                    canBoost: !submittedBoost && account.features?.ads == true && account.features?.posts == true,
                                    until: data.snapshot?.until, comment: comment, share: share) {
                        perform($0, post: post)
                    }.id("\(post.id)/\(post.revision)")
                }
                BusinessPaging(offset: offset, next: page.next_offset) { browse(available, $0) }
            } else if !data.busy {
                Button("Δοκίμασε ξανά") { Task { await data.run(read) } }.frame(minHeight: 44)
                if offset > 0 { Button("Πρώτη σελίδα") { browse(available, 0) } }
            }
        }
        .businessViewport()
        .scrollDismissesKeyboard(.interactively)
        .refreshable { await data.run(read) }
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}

@MainActor
private struct BusinessPostRow: View {
    let token: String
    let page: BusinessPostsResponse
    let post: Post
    let available, canBoost: Bool
    let until: ContinuousClock.Instant?
    let comment: (UUID) -> Void
    let share: (Post) -> Void
    let perform: (BusinessPostAction) -> Void
    @EnvironmentObject private var account: StreamModel
    @State private var expanded = false
    @State private var report = false
    @State private var block = false
    @State private var confirmLink = false
    @State private var confirmRepost = false

    private var signal: BusinessSignal? {
        page.owned || available || post.own ? nil : .post(page.business_id, post.id)
    }

    private var preview: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(post.author.display_name).font(.headline).foregroundStyle(gold)
            if expanded {
                PostMedia(post: post, token: token)
            } else if let cover = post.cover {
                Cover(path: cover, token: token)
            }
            if !post.body.isEmpty { Text(post.body).lineLimit(expanded ? nil : 4) }
            Button(expanded ? "Σύμπτυξη" : "Άνοιγμα ανάρτησης") {
                guard until.map({ ContinuousClock.now < $0 }) == true, account.token == token else { return }
                expanded.toggle()
                if expanded, let signal { Task { await signal.record(token: token, click: true) } }
            }.frame(minHeight: 44)
        }
        .padding(.vertical, 8)
        .buttonStyle(.borderless)
        .modifier(BusinessExposure(token: token, signal: signal, until: until))
    }

    @ViewBuilder private var controls: some View {
        if page.owned {
            if !available || (page.eligible && account.features?.posts == true) {
                Button(available ? "Προσθήκη στη σελίδα" : "Αφαίρεση από τη σελίδα") { confirmLink = true }
                    .frame(minHeight: 44)
            }
            if page.eligible && !available && canBoost { BoostEditor(send: perform) }
        }
        if expanded && !available {
            Button { perform(.like) } label: {
                Label("\(post.likes_count)", systemImage: post.liked ? "heart.fill" : "heart").frame(minHeight: 44)
            }
            .accessibilityLabel(post.liked ? "Αφαίρεση Μου αρέσει" : "Μου αρέσει")
            .accessibilityValue("\(post.likes_count)")
            .disabled(account.features?.posts != true)
            Button("Σχόλια") { comment(post.id) }.frame(minHeight: 44)
            if let saved = post.signals?.saved {
                Button(saved ? "Αφαίρεση από τα αποθηκευμένα" : "Αποθήκευση ανάρτησης") {
                    perform(.save(!saved))
                }.frame(minHeight: 44)
            }
            if post.signals?.reposted == true {
                Button("Αφαίρεση αναδημοσίευσης") { perform(.repost(false)) }.frame(minHeight: 44)
            } else if post.signals?.can_repost == true && account.features?.posts == true {
                Button("Αναδημοσίευση") { confirmRepost = true }.frame(minHeight: 44)
            }
            if post.signals?.can_share == true && account.features?.messages == true {
                Button("Αποστολή σε φίλο") { share(post) }.frame(minHeight: 44)
            }
            if post.reportable {
                Button("Αναφορά ανάρτησης") { report = true }.frame(minHeight: 44)
            }
            if !post.own && post.author.member_id != nil {
                Button("Αποκλεισμός χρήστη", role: .destructive) { block = true }.frame(minHeight: 44)
            }
        }
    }

    var body: some View {
        Section {
            preview
            controls
        }
        .confirmationDialog("Αναφορά ανάρτησης", isPresented: $report, titleVisibility: .visible) {
            ForEach(PostReportReason.allCases, id: \.self) { reason in
                Button(reason.title) { perform(.report(reason)) }
            }
            Button("Ακύρωση", role: .cancel) {}
        } message: { Text("Επίλεξε τον λόγο για να στείλεις αναφορά στην ομάδα ελέγχου.") }
        .alert("Αναδημοσίευση ανάρτησης;", isPresented: $confirmRepost) {
            Button("Αναδημοσίευση") { perform(.repost(true)) }
            Button("Ακύρωση", role: .cancel) {}
        } message: { Text("Η ανάρτηση μπορεί να εμφανιστεί στη ροή όσων σε ακολουθούν.") }
        .alert("Αποκλεισμός χρήστη;", isPresented: $block) {
            Button("Αποκλεισμός", role: .destructive) { perform(.block) }
            Button("Πίσω", role: .cancel) {}
        } message: { Text(post.author.display_name) }
        .alert(available ? "Προσθήκη στη σελίδα;" : "Αφαίρεση από τη σελίδα;", isPresented: $confirmLink) {
            Button("Επιβεβαίωση") { perform(available ? .attach : .detach) }
            Button("Πίσω", role: .cancel) {}
        } message: {
            Text(available ? "Η δημόσια ανάρτηση θα εμφανίζεται και στη σελίδα της επιχείρησης."
                           : "Η αρχική ανάρτηση μένει στο προσωπικό σου προφίλ. Τυχόν προώθησή της σταματά χωρίς αυτόματη επιστροφή χρημάτων.")
        }
    }
}

private struct BoostEditor: View {
    let send: (BusinessPostAction) -> Void
    @State private var days = 7
    @State private var budget = ""
    @State private var requestID = UUID()
    @State private var confirm = false

    var body: some View {
        DisclosureGroup {
            Stepper("Ημέρες · \(days)", value: $days, in: 1...90)
            BusinessBudgetEditor(raw: $budget)
            Text("Κάθε σελίδα μπορεί να έχει μία εκκρεμή ή ενεργή διαφήμιση.").font(.footnote)
            Button("Αίτημα προώθησης") { confirm = true }
                .disabled(BusinessAmount.cents(budget) == nil).frame(minHeight: 44)
        } label: {
            Label("Προώθηση ανάρτησης", systemImage: "megaphone").frame(minHeight: 44)
        }
        .onChange(of: days) { _, _ in requestID = UUID() }
        .onChange(of: budget) { _, _ in requestID = UUID() }
        .alert("Αποστολή αιτήματος προώθησης;", isPresented: $confirm) {
            Button("Υποβολή") {
                guard let cents = BusinessAmount.cents(budget) else { return }
                send(.boost(id: requestID, days: days, cents: cents))
            }
            Button("Ακύρωση", role: .cancel) {}
        } message: {
            if let cents = BusinessAmount.cents(budget) {
                Text("\(days) ημέρες · \(BusinessAmount.euros(cents)) συνολικά. Η υποβολή δεν επιφέρει χρέωση.")
            }
        }
    }
}
