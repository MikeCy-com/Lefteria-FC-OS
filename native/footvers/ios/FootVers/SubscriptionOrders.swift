import SwiftUI

@MainActor
extension SubscriptionOrderHistory {
    static func fetch(token: String, change: SubscriptionOrderChange? = nil) async throws -> PageSnapshot<Self> {
        let start = ContinuousClock.now
        let result = try await API.subscriptionOrders(token: token, change: change)
        let clock = try WorldTime(result.date, started: start)
        let history = try decode(result.data, now: clock.now)
        guard change?.confirms(history) ?? true else { throw ClientFailure.conflict }
        let limit = SubscriptionCatalog.deadline(started: start, earlier: history.transition.map(clock.deadline))
        return PageSnapshot(value: history, until: limit)
    }
}

// Read only the owner's inbox. Keep just a count on the profile screen and
// leave the destination reachable even if the private lookup is unavailable.
@MainActor
struct SubscriptionProfileLink: View {
    let token: String
    @StateObject private var badge = PageResource<Int>()

    private func read() async throws -> PageSnapshot<Int> {
        let response = try await SubscriptionOrderHistory.fetch(token: token)
        return PageSnapshot(value: response.value.unread_count, until: response.until)
    }

    var body: some View {
        NavigationLink {
            SubscriptionPlans(token: token)
        } label: {
            HStack {
                Label("Συνδρομές και ειδοποιήσεις", systemImage: "bell")
                Spacer()
                if let count = badge.value, count > 0 {
                    Text("\(count)").bold().monospacedDigit().foregroundStyle(.black)
                        .padding(.horizontal, 10).padding(.vertical, 4)
                        .background(gold, in: Capsule())
                        .accessibilityLabel("Αδιάβαστες ειδοποιήσεις: \(count)")
                }
            }
            .frame(minHeight: 44)
            .privacySensitive()
            .modifier(FreshPage(data: badge, token: token, read: read))
        }.buttonStyle(.borderless)
    }
}

enum SubscriptionPrompt: Equatable {
    case interest(SubscriptionPlan)
    case method(SubscriptionPlan)
    case confirm(SubscriptionOrderChange)
}

private extension SubscriptionOrder {
    var headline: String {
        switch status {
        case .pending: return "Αίτημα σε αναμονή"
        case .cancelled: return "Το αίτημα ακυρώθηκε"
        case .expired: return "Το αίτημα έληξε"
        case .verifying: return "Η πληρωμή ελέγχεται"
        case .active: return "Η πληρωμή επιβεβαιώθηκε"
        case .expiring: return "Η συνδρομή λήγει σύντομα"
        case .ended: return "Η συνδρομή έληξε"
        case .reversed: return "Η πληρωμή ανακλήθηκε"
        }
    }

    var symbol: String {
        switch status {
        case .pending, .verifying: return "hourglass"
        case .active: return "checkmark.circle.fill"
        case .reversed: return "arrow.uturn.backward.circle.fill"
        case .expiring: return "clock.badge.exclamationmark"
        default: return "calendar"
        }
    }

    var details: String {
        let format = Date.FormatStyle(date: .abbreviated, time: .shortened, locale: Locale(identifier: "el_CY"),
                                      timeZone: TimeZone(identifier: "Asia/Nicosia") ?? .current)
        let date = (paid_until ?? expires_at).formatted(format)
        switch status {
        case .pending: return "Ισχύει έως \(date). Μπορείς να το ακυρώσεις όσο εκκρεμεί. Η εφαρμογή δεν σε χρεώνει."
        case .expired: return "Έληξε στις \(date) χωρίς ενεργοποίηση."
        case .cancelled: return "Δεν θα ενεργοποιηθεί συνδρομή από αυτό το αίτημα."
        case .verifying: return "Η πληρωμή καταγράφηκε. Ο έλεγχος πρόσβασης εκκρεμεί."
        case .active, .expiring: return "Λήξη περιόδου: \(date). Δεν υπάρχει αυτόματη ανανέωση."
        case .ended: return "Η πληρωμένη περίοδος έληξε στις \(date)."
        case .reversed: return "Η συγκεκριμένη πληρωμή δεν καλύπτει πλέον τη συνδρομή σου."
        }
    }
}

@MainActor
struct SubscriptionInbox: View {
    @ObservedObject var data: PageResource<SubscriptionOrderHistory>
    @Binding var prompt: SubscriptionPrompt?
    let send: (SubscriptionOrderChange) -> Void
    let refresh: () -> Void
    @State private var filter: SubscriptionOrderHistory.HistoryFilter = .unread

    @ViewBuilder private func entry(_ row: SubscriptionOrder) -> some View {
        VStack(alignment: .leading, spacing: 7) {
            if row.unread {
                Label("Νέα ειδοποίηση", systemImage: "bell.fill")
                    .font(.subheadline.bold()).foregroundStyle(gold)
            }
            Label(row.headline, systemImage: row.symbol).font(.headline)
                .accessibilityAddTraits(.isHeader)
            Text(row.name).font(.headline).foregroundStyle(.mint)
            Text("\(row.terms.price) · \(row.terms.duration) · \(row.method.title)").font(.subheadline)
            Text(row.details).font(.callout)
            let date = row.created_at.formatted(Date.FormatStyle(date: .abbreviated, time: .shortened,
                locale: Locale(identifier: "el_CY"), timeZone: TimeZone(identifier: "Asia/Nicosia") ?? .current))
            Text("Αίτημα στις \(date)").font(.caption).foregroundStyle(.secondary)
            if row.unread {
                Button("Σήμανση ως διαβασμένη") { send(.init(order: row, action: .read)) }
                    .buttonStyle(.borderless).frame(minHeight: 44).accessibilityHint(row.name)
            }
            if row.status == .pending {
                let cancel = SubscriptionOrderChange(order: row, action: .cancel)
                if prompt == .confirm(cancel) {
                    Text("Να ακυρώσεις το αίτημα για το πλάνο «\(row.name)»;")
                    Button("Επιβεβαίωση ακύρωσης", role: .destructive) { send(cancel) }
                        .buttonStyle(.bordered).frame(minHeight: 44)
                    Button("Διατήρηση αιτήματος") { prompt = nil }
                        .buttonStyle(.borderless).frame(minHeight: 44)
                } else {
                    Button("Ακύρωση αιτήματος") { prompt = .confirm(cancel) }
                        .buttonStyle(.bordered).frame(minHeight: 44)
                }
            }
        }.padding(.vertical, 6)
    }

    var body: some View {
        Section {
            if let notice = data.notice { Text(notice).foregroundStyle(gold) }
            if let inbox = data.value {
                let historyCount = inbox.history(.all).count
                if inbox.unread_count > 0 {
                    Label("Αδιάβαστες: \(inbox.unread_count)", systemImage: "bell.badge.fill")
                        .font(.headline).foregroundStyle(gold)
                } else {
                    Label("Δεν έχεις νέες ειδοποιήσεις.", systemImage: "bell").font(.callout)
                }
                if let current = inbox.currentOrder {
                    Text("Τρέχον αίτημα ή συνδρομή").font(.headline)
                    entry(current)
                }
                if historyCount > 0 {
                    let rows = inbox.history(filter)
                    Text("Παλαιότερα αιτήματα (\(historyCount))").font(.headline)
                    Picker("Φίλτρο ιστορικού",selection:$filter) {
                        ForEach(SubscriptionOrderHistory.HistoryFilter.allCases,id:\.self) { option in
                            Text("\(option.rawValue) (\(inbox.history(option).count))").tag(option)
                        }
                    }.pickerStyle(.menu).frame(minHeight:44)
                    if rows.isEmpty { Text("Δεν υπάρχουν ενημερώσεις με αυτό το φίλτρο.").foregroundStyle(.secondary) }
                    ForEach(rows) { row in entry(row) }
                } else if inbox.currentOrder == nil {
                    Text("Δεν έχεις υποβάλει ακόμη αίτημα.")
                }
            }
            if data.busy { ProgressView("Έλεγχος ειδοποιήσεων…") }
            Button("Ανανέωση ειδοποιήσεων", action: refresh)
                .buttonStyle(.borderless).frame(minHeight: 44)
        } header: {
            Text("Ειδοποιήσεις και αιτήματα")
        } footer: {
            Text("Τα 20 πιο πρόσφατα αιτήματα. Οι ώρες είναι Κύπρου.")
        }
    }
}

@MainActor
struct OrderRequestControls: View {
    let plan: SubscriptionPlan
    let methods: [OrderMethod]
    @Binding var prompt: SubscriptionPrompt?
    let send: (SubscriptionOrderChange) -> Void

    var body: some View {
        if case .confirm(let change) = prompt, change.action == .request, change.terms == plan,
           methods.contains(change.method) {
            Text("\(plan.name) · \(plan.price) · \(plan.duration) · \(change.method.title)")
                .font(.headline).foregroundStyle(.mint)
            Text("Η τιμή και η διάρκεια ισχύουν για 24 ώρες. Μπορείς να ακυρώσεις όσο το αίτημα εκκρεμεί. Δεν γίνεται χρέωση, ενεργοποίηση ή αυτόματη ανανέωση με το αίτημα.")
                .font(.callout)
            Button {
                send(change)
            } label: {
                Text("Υποβολή χωρίς χρέωση").frame(maxWidth: .infinity, minHeight: 44)
            }.buttonStyle(.borderedProminent).tint(gold).foregroundStyle(.black)
            Button("Πίσω") { prompt = nil }.buttonStyle(.borderless).frame(minHeight: 44)
        } else if prompt == .method(plan) {
            Text("Επίλεξε τρόπο πληρωμής για το αίτημα. Δεν θα ζητηθούν στοιχεία πληρωμής.")
                .font(.callout)
            ForEach(methods, id: \.rawValue) { option in
                Button(option.title) { prompt = .confirm(.init(plan: plan, method: option)) }
                    .buttonStyle(.bordered).frame(minHeight: 44)
            }
            Button("Πίσω") { prompt = nil }.buttonStyle(.borderless).frame(minHeight: 44)
        } else if !methods.isEmpty && prompt != .interest(plan) {
            Button("Αίτημα συνδρομής") { prompt = .method(plan) }
                .buttonStyle(.bordered).tint(.mint).frame(minHeight: 44)
                .accessibilityHint(plan.name)
        }
    }
}
