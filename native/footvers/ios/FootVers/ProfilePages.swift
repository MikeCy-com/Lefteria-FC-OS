import Foundation
import SwiftUI

// Only the display choices, revision and withdrawal intent go back to the server. Membership,
// payment evidence and account identity are never part of a client edit.
private struct FootballProfile: Decodable, Hashable {
    let tier, source: String
    let paid_until: Date?
    let revision: Int
    var visible: Bool
    var position, foot: String
    var number: Int
    var theme: String

    static let positions = [("fan", "Φίλαθλος"), ("keeper", "Τερματοφύλακας"), ("defence", "Άμυνα"),
                            ("midfield", "Κέντρο"), ("attack", "Επίθεση")]
    static let feet = [("none", "Χωρίς επιλογή"), ("left", "Αριστερό"), ("right", "Δεξί"), ("both", "Και τα δύο")]
    static let themes = [("gold", "Χρυσό"), ("mint", "Μέντα"), ("violet", "Βιολετί")]
    var dedicated: Bool { tier == "dedicated" }
    var positionTitle: String { Self.positions.first { $0.0 == position }?.1 ?? "" }
    var footTitle: String { Self.feet.first { $0.0 == foot }?.1 ?? "" }
    var edit: [String: Any] {
        ["revision": revision, "visible": visible, "position": position, "foot": foot, "number": number,
         "theme": theme, "withdraw_only": !dedicated]
    }

    static func fetch(token: String, member: UUID?, save: Self? = nil) async throws -> PageSnapshot<Self> {
        let start = ContinuousClock.now
        let result = try await API.profilePageResponse(member: member, token: token, edit: save?.edit)
        let page: Self = try WorldAPI.decode(result.data)
        guard page.revision >= 0, page.dedicated || page.tier == "basic",
              !page.positionTitle.isEmpty, !page.footTitle.isEmpty,
              themes.contains(where: { $0.0 == page.theme }), (0...99).contains(page.number),
              !page.visible || (page.dedicated && page.revision > 0)
        else { throw ClientFailure.unavailable }
        var limit = start.advanced(by: .seconds(60))
        if member != nil {
            guard page.source == "private", page.paid_until == nil,
                  page.dedicated == page.visible, page.dedicated || page.revision == 0
            else { throw ClientFailure.unavailable }
        } else if page.source == "paid", page.dedicated, let end = page.paid_until {
            let time = try WorldTime(result.date, started: start)
            limit = min(limit, time.deadline(end))
        } else {
            guard page.source == (page.dedicated ? "player" : "basic") else { throw ClientFailure.unavailable }
        }
        if let save {
            guard page.revision > save.revision, page.visible == save.visible else { throw ClientFailure.conflict }
            if save.dedicated {
                guard page.dedicated, page.theme == save.theme, page.number == save.number,
                      page.position == save.position, page.foot == save.foot else { throw ClientFailure.conflict }
            }
        }
        return PageSnapshot(value: page, until: limit)
    }
}

extension SubscriptionAccess {
    static func owner(token: String) async throws -> PageSnapshot<Self> {
        let start = ContinuousClock.now
        let current = try await FootballProfile.fetch(token: token, member: nil)
        let profile = current.value
        guard let access = Self(tier: profile.tier, source: profile.source, until: profile.paid_until)
        else { throw ClientFailure.unavailable }
        return PageSnapshot(value: access, until: SubscriptionCatalog.deadline(started: start, earlier: current.until))
    }
}

private struct SharedFixture: Decodable, Identifiable, Equatable {
    let id, home, away, date, time, status: String
    let shared: Bool
    let home_score, away_score: Int?

    var score: String? {
        guard status == "Completed", let home_score, let away_score,
              home_score >= 0, away_score >= 0 else { return nil }
        return "\(home_score) – \(away_score)"
    }
    var stamp: String {
        let day = date.split(separator: "-").reversed().joined(separator: "/")
        let when = time.isEmpty ? day : "\(day) · \(time) ώρα Κύπρου"
        let label = ["Scheduled": "Προγραμματισμένος", "Live": "Σε εξέλιξη", "HalfTime": "Ημίχρονο",
                     "Completed": "Τελικό", "Cancelled": "Ακυρώθηκε"][status]
        return label.map { "\(when) · \($0)" } ?? when
    }
}

private struct CommunityPage: Decodable, Identifiable, Equatable {
    let id, name, description: String
    let official, following, owned, listed: Bool
    let followers: Int
    let matches: [SharedFixture]

    var valid: Bool {
        guard !name.trimmed.isEmpty, followers >= 0, listed || owned,
              matches.allSatisfy(\.shared), Set(matches.map(\.id)).count == matches.count else { return false }
        if official { return EnvironmentConfig.editorialSources.contains(id) && listed && !owned }
        return UUID(uuidString: id)?.uuidString.lowercased() == id && matches.isEmpty
    }
}

private struct PageDirectory: Decodable {
    let pages: [CommunityPage]
    let can_create_business: Bool?
    var eligible: Bool { can_create_business == true }

    static func fetch(token: String, change: PageChange? = nil) async throws -> PageSnapshot<Self> {
        let start = ContinuousClock.now
        let body = change.map { ["page_id": $0.page.id, "action": $0.action] }
        let result: Self = try await API.request(API.auth + "/pages", change == nil ? "GET" : "PUT",
                                                 token: token, body: body)
        guard Set(result.pages.map(\.id)).count == result.pages.count,
              result.pages.allSatisfy(\.valid) else { throw ClientFailure.unavailable }
        if let change {
            guard let page = result.pages.first(where: { $0.id == change.page.id }),
                  change.accepted(page) else { throw ClientFailure.conflict }
        }
        return PageSnapshot(value: result, until: start.advanced(by: .seconds(60)))
    }
}

private struct PageChange: Identifiable {
    let page: CommunityPage
    let action: String
    var id: String { page.id + "/" + action }
    func accepted(_ current: CommunityPage) -> Bool {
        switch action {
        case "follow": return current.following
        case "unfollow": return !current.following
        case "list": return current.owned && !current.official && current.listed
        case "unlist": return current.owned && !current.official && !current.listed
        default: return false
        }
    }
}

struct PageSnapshot<Value> {
    let value: Value
    let until: ContinuousClock.Instant
}

// Recheck on foregrounding and while open. A late reply cannot restore a
// dismissed page or reuse a previous member's card in another session.
@MainActor
final class PageResource<Value>: ObservableObject {
    @Published private(set) var snapshot: PageSnapshot<Value>?
    @Published private(set) var expirationID = UUID()
    @Published private(set) var busy = false
    @Published private(set) var notice: String?
    private var request = UUID()
    private var available = false
    var value: Value? {
        guard let snapshot, ContinuousClock.now < snapshot.until else { return nil }
        return snapshot.value
    }
    func clear() {
        request = UUID()
        available = false
        snapshot = nil
        notice = nil
        busy = false
    }
    func run(_ operation: () async throws -> PageSnapshot<Value>, success: String? = nil) async {
        guard available, !busy, !Task.isCancelled else { return }
        let current = UUID()
        request = current
        busy = true
        notice = nil
        defer { if current == request { busy = false } }
        do {
            let result = try await operation()
            guard current == request, !Task.isCancelled else { return }
            guard ContinuousClock.now < result.until else { throw ClientFailure.unavailable }
            snapshot = result
            expirationID = UUID()
            notice = success
        } catch {
            guard current == request, !Task.isCancelled else { return }
            snapshot = nil
            switch error {
            case ClientFailure.invalidSession:
                clear()
                NotificationCenter.default.post(name: lostSession, object: nil)
            case ClientFailure.conflict:
                notice = "Τα στοιχεία άλλαξαν. Ανανέωσε για να δεις την τρέχουσα κατάσταση."
            case ClientFailure.unauthorised:
                notice = "Η σελίδα δεν είναι διαθέσιμη για αυτόν τον λογαριασμό."
            default: notice = communityNotice(error)
            }
        }
    }
    func watch(_ read: () async throws -> PageSnapshot<Value>) async {
        available = true
        await run(read)
        while !Task.isCancelled && available {
            do { try await Task.sleep(for: .seconds(45)) } catch { return }
            if snapshot != nil { await run(read) }
        }
    }
    func expire(_ read: () async throws -> PageSnapshot<Value>) async {
        guard let until = snapshot?.until else { return }
        do { try await ContinuousClock().sleep(until: until) } catch { return }
        guard !Task.isCancelled, available, snapshot?.until == until else { return }
        snapshot = nil
        await run(read)
    }
}

@MainActor
struct FreshPage<Value>: ViewModifier {
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @ObservedObject var data: PageResource<Value>
    let token: String
    let read: () async throws -> PageSnapshot<Value>

    func body(content: Content) -> some View {
        let active = phase == .active && !token.isEmpty && account.token == token
        content
            .opacity(active ? 1 : 0)
            .disabled(!active || data.busy)
            .task(id: active) {
                if active { await data.watch(read) } else { data.clear() }
            }
            .task(id: data.expirationID) { await data.expire(read) }
            .onChange(of: active) { _, visible in if !visible { data.clear() } }
            .onDisappear { data.clear() }
    }
}

private struct FootballCardFace: View {
    let name: String
    let handle: String?
    var page: FootballProfile?

    private var accent: Color {
        switch page?.theme {
        case "mint": return .mint
        case "violet": return Color(red: 0.79, green: 0.68, blue: 1)
        default: return gold
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Image(systemName: "soccerball")
                Text("FootVers").font(.subheadline.bold())
                Spacer()
                if let page, page.number > 0 {
                    Text("#\(page.number)").font(.title.bold().monospacedDigit())
                        .accessibilityLabel("Αριθμός φανέλας \(page.number)")
                }
            }.foregroundStyle(accent)
            Text(name).font(.title2.bold()).fixedSize(horizontal: false, vertical: true)
            if let handle, !handle.isEmpty { Text("@\(handle)").font(.subheadline).foregroundStyle(.secondary) }
            if let page {
                Divider()
                Text(page.positionTitle).font(.headline).foregroundStyle(accent)
                if page.foot != "none" { Text("Καλό πόδι · \(page.footTitle)").font(.callout) }
            }
        }
        .padding()
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(LinearGradient(colors: [accent.opacity(0.20), .black],
                                   startPoint: .topTrailing, endPoint: .bottomLeading),
                    in: RoundedRectangle(cornerRadius: 16))
        .overlay { RoundedRectangle(cornerRadius: 16).stroke(accent.opacity(0.5)) }
        .accessibilityElement(children: .combine)
    }
}

private struct FootballCardEditor: View {
    let original: FootballProfile
    let name: String
    let handle: String?
    let save: (FootballProfile) -> Void
    @State private var draft: FootballProfile
    @State private var editing = false

    init(page: FootballProfile, name: String, handle: String?, save: @escaping (FootballProfile) -> Void) {
        original = page
        self.name = name
        self.handle = handle
        self.save = save
        _draft = State(initialValue: page)
    }

    private func selection(_ title: String, _ key: WritableKeyPath<FootballProfile, String>,
                           _ options: [(String, String)]) -> some View {
        Picker(title, selection: Binding(get: { draft[keyPath: key] }, set: { draft[keyPath: key] = $0 })) {
            ForEach(options, id: \.0) { choice in Text(choice.1).tag(choice.0) }
        }.pickerStyle(.menu).frame(minHeight: 44)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            FootballCardFace(name: name, handle: handle, page: editing ? draft : original)
            if original.source == "player" {
                Label("Ενισχυμένο προφίλ · Δωρεάν όσο είσαι ενεργός παίκτης", systemImage: "checkmark.seal")
            } else if let end = original.paid_until {
                Label("Ενισχυμένο προφίλ · Πληρωμένο έως \(WorldText.date(end))", systemImage: "calendar")
            }
            Label(original.visible ? "Ορατή στα μέλη που έχουν πρόσβαση στο προφίλ σου" : "Ιδιωτική κάρτα",
                  systemImage: original.visible ? "eye" : "lock")
                .font(.subheadline).foregroundStyle(.secondary)
            DisclosureGroup("Επεξεργασία κάρτας", isExpanded: $editing) {
                VStack(alignment: .leading, spacing: 8) {
                    selection("Θέση", \.position, FootballProfile.positions)
                    selection("Καλό πόδι", \.foot, FootballProfile.feet)
                    Picker("Αριθμός φανέλας", selection: $draft.number) {
                        Text("Κανένας").tag(0)
                        ForEach(1...99, id: \.self) { number in Text("\(number)").tag(number) }
                    }.pickerStyle(.menu).frame(minHeight: 44)
                    selection("Χρώμα", \.theme, FootballProfile.themes)
                    Toggle("Εμφάνιση κάρτας σε μέλη", isOn: $draft.visible)
                    Text("Μόνο τα μέλη που έχουν ήδη πρόσβαση στο προφίλ σου μπορούν να δουν την κάρτα. Ο τρόπος απόκτησής της παραμένει ιδιωτικός.")
                        .font(.footnote).foregroundStyle(.secondary)
                    Button("Αποθήκευση κάρτας") { save(draft) }
                        .buttonStyle(.borderedProminent).foregroundStyle(.black)
                        .disabled(draft == original).frame(minHeight: 44)
                    Button("Ακύρωση") { editing = false; draft = original }
                        .buttonStyle(.borderless).frame(minHeight: 44)
                }
            }.frame(minHeight: 44)
        }
    }
}

@MainActor
struct FootballProfileCard: View {
    let token: String
    let member: UUID?
    let name: String
    let handle: String?
    @StateObject private var data = PageResource<FootballProfile>()

    private func read() async throws -> PageSnapshot<FootballProfile> {
        try await FootballProfile.fetch(token: token, member: member)
    }

    private func save(_ edit: FootballProfile) {
        guard member == nil, let current = data.value, current.revision == edit.revision,
              current.dedicated || (current == edit && edit.revision > 0 && !edit.visible) else { return }
        Task {
            await data.run({
                try await FootballProfile.fetch(token: token, member: nil, save: edit)
            }, success: edit.dedicated ? "Η κάρτα σου αποθηκεύτηκε." : "Η εμφάνιση της κάρτας απενεργοποιήθηκε.")
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let value = data.value {
                if member != nil {
                    FootballCardFace(name: name, handle: handle, page: value.dedicated && value.visible ? value : nil)
                } else if value.dedicated {
                    FootballCardEditor(page: value, name: name, handle: handle, save: save).id(value)
                } else {
                    FootballCardFace(name: name, handle: handle, page: nil)
                    Text("Βασικό προφίλ · Δωρεάν").font(.headline)
                    Text("Το ενισχυμένο προφίλ προσθέτει κάρτα με θέση, αριθμό φανέλας και χρώμα. Διατίθεται με πληρωμή ή δωρεάν για ενεργούς παίκτες. Οι αγορές δεν είναι ακόμη διαθέσιμες.")
                        .font(.callout).foregroundStyle(.secondary)
                    if value.revision > 0 {
                        Text("Η προηγούμενη κάρτα σου δεν εμφανίζεται. Μπορείς να την κρατήσεις ιδιωτική και σε μελλοντική αναβάθμιση.")
                            .font(.callout)
                        Button("Διατήρηση ιδιωτικής κάρτας") { save(value) }
                            .buttonStyle(.borderless).frame(minHeight: 44)
                    }
                }
            }
            if data.busy { ProgressView("Ενημέρωση…") }
            if let notice = data.notice { Text(notice).font(.callout).foregroundStyle(gold) }
            if member == nil, !token.isEmpty {
                NavigationLink {
                    SubscriptionPlans(token: token)
                } label: {
                    Label("Σύγκριση συνδρομών", systemImage: "rectangle.stack")
                        .frame(minHeight: 44)
                }.buttonStyle(.borderless)
            }
            Button("Ανανέωση κάρτας") { Task { await data.run(read) } }
                .buttonStyle(.borderless).frame(minHeight: 44)
        }
        .padding(.vertical, 8)
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}

private struct PageMatchRow: View {
    let match: SharedFixture

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(match.stamp).font(.footnote).foregroundStyle(.secondary)
            if let score = match.score {
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: 12) {
                        Text(match.home)
                        Text(score).foregroundStyle(gold).monospacedDigit()
                        Text(match.away)
                    }.fixedSize(horizontal: true, vertical: false)
                    VStack(alignment: .leading, spacing: 4) {
                        Text(match.home)
                        Text(score).foregroundStyle(gold).monospacedDigit()
                        Text(match.away)
                    }
                }.font(.headline)
            } else {
                Text("\(match.home) – \(match.away)").font(.headline)
            }
        }.padding(.vertical, 6).accessibilityElement(children: .combine)
    }
}

private struct CommunityPageHeader: View {
    let page: CommunityPage

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 12) {
                if page.official {
                    Image("Crest").resizable().scaledToFit().frame(width: 50, height: 50).accessibilityHidden(true)
                } else {
                    Image(systemName: "storefront.fill").font(.title2).foregroundStyle(gold)
                        .frame(width: 50, height: 50).background(gold.opacity(0.12), in: Circle()).accessibilityHidden(true)
                }
                VStack(alignment: .leading, spacing: 4) {
                    Text(page.name).font(.title3.bold()).fixedSize(horizontal: false, vertical: true)
                    if page.official {
                        Label("Επίσημη σελίδα", systemImage: "checkmark.seal.fill").foregroundStyle(gold).font(.subheadline)
                    } else {
                        Text(page.owned ? "Η επιχείρησή μου" : "Επιχείρηση").font(.subheadline).foregroundStyle(.secondary)
                    }
                }
            }
            if !page.description.isEmpty { Text(page.description) }
            Text(page.followers == 1 ? "1 ακόλουθος" : "\(page.followers) ακόλουθοι")
                .font(.subheadline.monospacedDigit()).foregroundStyle(.secondary)
        }.padding(.vertical, 8)
    }
}

@MainActor
struct CommunityPages: View {
    let token: String
    @StateObject private var data = PageResource<PageDirectory>()
    @EnvironmentObject private var account: StreamModel
    @State private var term = ""
    @State private var filter = Filter.all
    @State private var pending: PageChange?
    @State private var destination: BusinessDestination?
    @Environment(\.scenePhase) private var phase

    private enum Filter: String, CaseIterable {
        case all = "Όλες", following = "Ακολουθώ", mine = "Δικές μου"
    }

    private func read() async throws -> PageSnapshot<PageDirectory> {
        try await PageDirectory.fetch(token: token)
    }

    private func submit(_ change: PageChange) {
        guard let latest = data.value, latest.pages.contains(change.page),
              change.action != "list" || latest.eligible else { return }
        Task {
            await data.run({
                try await PageDirectory.fetch(token: token, change: change)
            })
        }
    }

    private func matches(_ item: CommunityPage) -> Bool {
        guard term.trimmed.isEmpty || item.name.localizedStandardContains(term.trimmed) else { return false }
        switch filter {
        case .all: return true
        case .following: return item.following
        case .mine: return item.owned
        }
    }

    private func profile(_ page: CommunityPage, eligible: Bool) -> some View {
        Section {
            CommunityPageHeader(page: page)
            if !page.official, let id = UUID(uuidString: page.id) {
                Button { destination = .posts(id) } label: {
                    Label("Αναρτήσεις σελίδας", systemImage: "rectangle.stack").frame(minHeight: 44)
                }
                if page.owned {
                    WalletButton { destination = .wallet(id, page.name) }
                    Button { destination = .insights(id) } label: {
                        Label("Στατιστικά σελίδας", systemImage: "chart.bar").frame(minHeight: 44)
                    }
                }
            }
            if page.owned {
                Label(page.listed ? "Στον κατάλογο" : "Εκτός καταλόγου",
                      systemImage: page.listed ? "eye" : "eye.slash").font(.callout)
                if page.listed || eligible {
                    Button(page.listed ? "Αφαίρεση από τον κατάλογο" : "Εμφάνιση στον κατάλογο") {
                        pending = PageChange(page: page, action: page.listed ? "unlist" : "list")
                    }.frame(minHeight: 44)
                } else if filter != .mine {
                    BusinessEligibilityNotice()
                }
            } else {
                Button {
                    submit(PageChange(page: page, action: page.following ? "unfollow" : "follow"))
                } label: {
                    Label(page.following ? "Διακοπή ακολούθησης" : "Ακολούθησε",
                          systemImage: page.following ? "checkmark.circle.fill" : "plus.circle")
                        .frame(minHeight: 44)
                }
            }
            if page.official {
                if page.matches.isEmpty {
                    Text("Δεν έχουν κοινοποιηθεί αγώνες.").font(.callout).foregroundStyle(.secondary)
                } else {
                    DisclosureGroup("Αγώνες · \(page.matches.count)") {
                        ForEach(page.matches) { match in PageMatchRow(match: match) }
                    }
                }
            }
        }
    }

    var body: some View {
        List {
            Picker("Σελίδες", selection: $filter) {
                ForEach(Filter.allCases, id: \.self) { item in Text(item.rawValue).tag(item) }
            }.pickerStyle(.segmented)
            if filter == .mine {
                if data.value?.eligible == false { BusinessEligibilityNotice() }
                NavigationLink {
                    WorldScreen(account: account, token: token, initialSection: .pages)
                        .navigationTitle("Οι επιχειρήσεις μου")
                } label: {
                    Label(data.value?.eligible == true ? "Δημιουργία και διαχείριση σελίδων" : "Διαχείριση σελίδων", systemImage: "storefront")
                        .frame(minHeight: 44)
                }
            }
            if let notice = data.notice { Text(notice).foregroundStyle(gold) }
            if data.busy { ProgressView("Ενημέρωση…") }
            if let directory = data.value {
                let pages = directory.pages.filter(matches).sorted { $0.official && !$1.official }
                if pages.isEmpty {
                    if filter == .mine && term.trimmed.isEmpty {
                        Text("Δεν έχεις εγκεκριμένες σελίδες. Μετά την έγκριση επιλέγεις εδώ αν θα εμφανίζονται στον κατάλογο.")
                    } else {
                        Text(filter == .following && term.trimmed.isEmpty ? "Δεν ακολουθείς ακόμη σελίδες." : "Δεν βρέθηκαν σελίδες.")
                    }
                }
                ForEach(pages) { page in profile(page, eligible: directory.eligible) }
            } else if !data.busy {
                Button("Δοκίμασε ξανά") { Task { await data.run(read) } }.frame(minHeight: 44)
            }
        }
        .navigationTitle(MemberPanel.pages.id)
        .navigationDestination(item: $destination) { target in target.screen(token: token) }
        .searchable(text: $term, prompt: "Αναζήτηση σελίδας")
        .refreshable { await data.run(read) }
        .alert(item: $pending) { change in
            let adding = change.action == "list"
            let detail = adding
                ? "Τα μέλη θα βλέπουν την επωνυμία και την περιγραφή. Η εμφάνιση στον κατάλογο απαιτεί ενεργή πληρωμένη συνδρομή."
                : "Η σελίδα θα πάψει να εμφανίζεται στον κατάλογο. Οι πληρωμένες προβολές παραμένουν ξεχωριστές."
            return Alert(title: Text(change.page.name), message: Text(detail),
                         primaryButton: .default(Text(adding ? "Εμφάνιση" : "Αφαίρεση")) { submit(change) },
                         secondaryButton: .cancel(Text("Ακύρωση")))
        }
        .onChange(of: phase) { _, value in if value != .active { pending = nil } }
        .onChange(of: data.snapshot?.until) { _, _ in
            if let pending, data.value?.pages.contains(pending.page) != true ||
                (pending.action == "list" && data.value?.eligible != true) { self.pending = nil }
        }
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}

// The network directory, football card and timeline have separate visibility
// checks. Nothing from a feed card can substitute for any of the three reads.
@MainActor
struct AuthorProfile: View {
    private struct Snapshot {
        let person: Member
        let card: FootballProfile
        let posts: [Post]
        let more: Int?
        let friend: Friend?
    }

    let token: String
    let member: UUID
    @EnvironmentObject private var account: StreamModel
    @StateObject private var data = PageResource<Snapshot>()
    @State private var offset = 0
    @State private var filter = ProfileFilter.all
    @State private var recipient: Friend?
    @State private var discussion: UUID?

    private func read() async throws -> PageSnapshot<Snapshot> {
        let start = ContinuousClock.now
        let selected = offset
        let path = API.network + "/members?view=member&member=\(member)&offset=0"
        let list: Members = try await API.request(path, token: token)
        try Task.checkCancellation()
        guard account.token == token, selected == offset else { throw CancellationError() }
        guard list.items.count == 1, list.next_offset == nil, let person = list.items.first, person.id == member,
              !person.display_name.trimmed.isEmpty, !person.handle.isEmpty else { throw ClientFailure.unauthorised }
        let card = try await FootballProfile.fetch(token: token, member: member)
        try Task.checkCancellation()
        guard account.token == token, selected == offset else { throw CancellationError() }
        let feed: SocialFeed = try await API.request(
            API.social + "/feed?view=for-you&author=\(member)&offset=\(selected)", token: token)
        guard feed.items.count <= 20, Set(feed.items.map(\.id)).count == feed.items.count,
              feed.items.allSatisfy({ ProfileFilter.all.shows($0, member: member) }),
              feed.next_offset == nil || (feed.items.count == 20 && selected <= 9980 && feed.next_offset == selected + 20)
        else { throw ClientFailure.unavailable }
        var friend: Friend?
        try Task.checkCancellation()
        guard account.token == token, selected == offset else { throw CancellationError() }
        if person.mutualMessaging && account.features?.messages == true {
            var query = URLComponents()
            query.path = API.social + "/share-friends"
            query.queryItems = [URLQueryItem(name: "offset", value: "0"), URLQueryItem(name: "query", value: person.handle)]
            if let url = query.string {
                do {
                    let page: FriendPage = try await API.request(url, token: token)
                    if page.valid(at: 0) { friend = page.items.first { $0.id == member && $0.handle == person.handle } }
                } catch ClientFailure.invalidSession { throw ClientFailure.invalidSession }
                catch { friend = nil }
            }
        }
        try Task.checkCancellation()
        guard account.token == token, selected == offset else { throw CancellationError() }
        let result = Snapshot(person: person, card: card.value, posts: feed.items, more: feed.next_offset, friend: friend)
        return PageSnapshot(value: result, until: min(card.until, start.advanced(by: .seconds(60))))
    }

    private func page(_ index: Int) {
        guard !data.busy, index >= 0, index == data.value?.more || index == offset - 20 else { return }
        offset = index
        Task { await data.run(read) }
    }

    private func refreshClip(_ post: Post) async throws {
        guard let reference = ClipReference(post), reference.member == member,
              data.value?.posts.contains(where: reference.matches) == true, account.token == token
        else { throw ClientFailure.unauthorised }
        let current: Post = try await API.request(API.social + reference.detail, token: token)
        guard account.token == token, reference.matches(current), data.value?.posts.contains(where: reference.matches) == true
        else { throw ClientFailure.unauthorised }
    }

    @ViewBuilder private func timeline(_ value: Snapshot) -> some View {
        let visible = value.posts.filter { filter.shows($0, member: member) }
        let person = value.person
        FootballCardFace(name: person.display_name, handle: person.handle,
                         page: value.card.visible && value.card.dedicated ? value.card : nil)
        if !person.bio.isEmpty { Text(person.bio) }
        if let friend = value.friend {
            Button { recipient = friend } label: {
                Label("Μήνυμα", systemImage: "bubble.left.fill").frame(minHeight: 44)
            }
        }
        Picker("Αναρτήσεις", selection: $filter) {
            ForEach(ProfileFilter.allCases, id: \.self) { Text($0.rawValue).tag($0) }
        }.pickerStyle(.segmented)
        Text("Αναρτήσεις σε αυτή τη σελίδα · \(visible.count) από \(value.posts.count)")
            .font(.subheadline).foregroundStyle(.secondary)
        if visible.isEmpty { Text("Δεν υπάρχουν αναρτήσεις σε αυτή την κατηγορία.") }
        ForEach(visible) { post in
            VStack(alignment: .leading, spacing: 10) {
                if let album = FeedAlbum(post) {
                    FeedPhotos(album: album, token: token).id(album)
                } else if ClipReference(post) != nil {
                    PostMedia(post: post, token: token, authorizePlayback: { try await refreshClip(post) })
                        .id(post.revision)
                }
                if !post.body.isEmpty { Text(post.body) }
                HStack {
                    Label("\(post.likes_count)", systemImage: "heart.fill").foregroundStyle(gold)
                    Spacer()
                    Button("Σχόλια") { discussion = post.id }.frame(minHeight: 44)
                }
            }.padding().background(.thinMaterial, in: RoundedRectangle(cornerRadius: 16))
        }
        HStack {
            if offset > 0 { Button("Προηγούμενα") { page(offset - 20) } }
            Spacer()
            if let next = value.more { Button("Επόμενα") { page(next) } }
        }.frame(minHeight: 44)
    }

    var body: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: 14) {
                if let value = data.value { timeline(value) }
                if data.busy { ProgressView() }
                if let notice = data.notice {
                    Text(notice)
                    Button("Δοκίμασε ξανά") { Task { await data.run(read) } }
                }
            }.padding()
        }
        .refreshable { await data.run(read) }
        .navigationDestination(item: $recipient) { friend in
            Conversation(token: token, friend: friend, sharing: nil)
        }
        .navigationDestination(item: $discussion) { post in
            PostComments(account: account, token: token, postID: post).navigationTitle("Σχόλια")
        }
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}
