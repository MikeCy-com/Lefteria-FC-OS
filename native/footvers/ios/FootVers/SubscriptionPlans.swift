import SwiftUI

@MainActor
private struct CurrentSubscriptionAccess: View {
    let token: String
    @StateObject private var status = PageResource<SubscriptionAccess>()

    private func read() async throws -> PageSnapshot<SubscriptionAccess> {
        try await SubscriptionAccess.owner(token: token)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let access = status.value {
                Label(access.title, systemImage: "checkmark.seal.fill").font(.headline).foregroundStyle(.mint)
            } else if let notice = status.notice {
                Text(notice)
                Button("Ανανέωση προφίλ") { Task { await status.run(read) } }
                    .buttonStyle(.borderless).frame(minHeight: 44)
            } else {
                ProgressView("Έλεγχος προφίλ…")
            }
        }
        .modifier(FreshPage(data: status, token: token, read: read))
    }
}

// This destination is linked only from the owner's profile. Plan changes
// are non-billing preferences, never changes to the current access badge.
@MainActor
struct SubscriptionPlans: View {
    let token: String
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @StateObject private var data = PageResource<SubscriptionCatalog>()
    @StateObject private var orders = PageResource<SubscriptionOrderHistory>()
    @State private var pending: SubscriptionPrompt?
    @State private var inboxFocus = 0

    private func readOrders() async throws -> PageSnapshot<SubscriptionOrderHistory> {
        try await SubscriptionOrderHistory.fetch(token: token)
    }

    private func send(_ change: SubscriptionOrderChange) {
        guard phase == .active, account.token == token, !orders.busy,
              change.action == .read || pending == .confirm(change) else { return }
        let cycle = orders.expirationID, terms = data.expirationID
        let success: String
        switch change.action {
        case .request: success = "Το αίτημα καταχωρίστηκε χωρίς χρέωση."
        case .cancel: success = "Το αίτημα ακυρώθηκε."
        case .read: success = "Η ειδοποίηση διαβάστηκε."
        }
        pending = nil
        if change.action == .request { inboxFocus += 1 }
        Task {
            await orders.run({
                guard phase == .active, account.token == token, orders.expirationID == cycle,
                      change.action != .request || data.expirationID == terms && !data.busy,
                      let inbox = orders.value, inbox.allows(change, catalog: data.value)
                else { throw ClientFailure.conflict }
                return try await SubscriptionOrderHistory.fetch(token: token, change: change)
            }, success: success)
        }
    }

    private func refreshOrders() {
        pending = nil
        Task { await orders.run(readOrders) }
    }

    private func read() async throws -> PageSnapshot<SubscriptionCatalog> {
        let until = SubscriptionCatalog.deadline()
        let catalog = try await API.subscriptionPlans(token: token)
        return PageSnapshot(value: catalog, until: until)
    }

    private func confirm(_ plan: SubscriptionPlan) {
        guard pending == .interest(plan), phase == .active, account.token == token, !data.busy else { return }
        let cycle = data.expirationID
        pending = nil
        Task {
            await data.run({
                guard phase == .active, account.token == token, data.expirationID == cycle,
                      let catalog = data.value, let body = catalog.change(plan) else { throw ClientFailure.conflict }
                let until = SubscriptionCatalog.deadline()
                let receipt = try await API.subscriptionPlans(token: token, change: body)
                guard catalog.confirms(plan, receipt: receipt) else { throw ClientFailure.conflict }
                return PageSnapshot(value: receipt, until: until)
            }, success: plan.interested ? "Το ενδιαφέρον σου αποσύρθηκε." : "Το ενδιαφέρον σου καταχωρίστηκε χωρίς χρέωση.")
        }
    }

    @ViewBuilder private func offer(_ plan: SubscriptionPlan, canChoose: Bool) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(plan.name).font(.title3.bold()).accessibilityAddTraits(.isHeader)
            Text("\(plan.price) · \(plan.duration)").font(.headline).monospacedDigit().foregroundStyle(gold)
            if plan.interested {
                Label("Έχεις δηλώσει ενδιαφέρον", systemImage: "checkmark.circle.fill")
                    .font(.subheadline).foregroundStyle(.mint)
            }
            OrderRequestControls(plan: plan, methods: orders.value?.methods ?? [], prompt: $pending, send: send)
            if pending == .interest(plan) {
                Text(plan.interested ? "Να αποσύρεις το ενδιαφέρον σου για το πλάνο «\(plan.name)»;" :
                    "Να δηλώσεις ενδιαφέρον για το πλάνο «\(plan.name)»; Δεν ξεκινά συνδρομή και δεν θα σταλεί ειδοποίηση.")
                    .font(.callout)
                Button {
                    confirm(plan)
                } label: {
                    Text(plan.interested ? "Επιβεβαίωση απόσυρσης" : "Επιβεβαίωση χωρίς χρέωση")
                        .frame(maxWidth: .infinity, minHeight: 44)
                }.buttonStyle(.borderedProminent).tint(gold).foregroundStyle(.black)
                Button("Ακύρωση") { pending = nil }
                    .buttonStyle(.borderless).frame(minHeight: 44)
            } else if (canChoose || plan.interested) && pending == nil {
                Button(plan.interested ? "Απόσυρση ενδιαφέροντος" : "Με ενδιαφέρει") {
                    pending = .interest(plan)
                }
                .buttonStyle(.bordered).tint(gold).frame(minHeight: 44)
                .accessibilityHint(plan.name)
            }
        }.padding(.vertical, 6)
    }

    var body: some View {
        ScrollViewReader { reader in
            content.onChange(of: inboxFocus) { _, _ in
                reader.scrollTo("owner-access", anchor: .top)
            }
        }
    }

    private var content: some View {
        List {
            Section("Το προφίλ σου σήμερα") {
                CurrentSubscriptionAccess(token: token).id("owner-access")
            }
            SubscriptionInbox(data: orders, prompt: $pending, send: send, refresh: refreshOrders)
            Section {
                Label("Ενισχυμένο προφίλ", systemImage: "person.crop.rectangle")
                    .font(.headline).foregroundStyle(gold)
                Text("Προσωπική ποδοσφαιρική κάρτα με θέση, αριθμό φανέλας, δυνατό πόδι και χρώμα.")
                Text("Η δήλωση ενδιαφέροντος είναι προαιρετική και ανεξάρτητη από τα αιτήματα. Δεν χρεώνεσαι μέσα στην εφαρμογή.")
                    .font(.callout).foregroundStyle(gold)
            }
            Section("Διαθέσιμα πλάνα") {
                if let notice = data.notice { Text(notice).foregroundStyle(gold) }
                if let catalog = data.value {
                    if catalog.plans.isEmpty {
                        Text("Δεν υπάρχουν δημοσιευμένα πλάνα αυτή τη στιγμή.")
                    } else {
                        Text("Η τιμή αφορά όλη τη διάρκεια. Η ομάδα βλέπει μόνο το πλήθος δηλώσεων ανά πλάνο.")
                            .font(.callout)
                        if !catalog.can_express_interest {
                            Text("Για νέα δήλωση χρειάζεται επιλέξιμος ενήλικος λογαριασμός. Μπορείς να αποσύρεις προηγούμενες δηλώσεις.")
                                .font(.callout).foregroundStyle(.secondary)
                        }
                        ForEach(catalog.plans) { plan in
                            offer(plan, canChoose: catalog.can_express_interest)
                        }
                    }
                }
                if data.busy { ProgressView("Ενημέρωση πλάνων…") }
                Button("Ανανέωση πλάνων") { pending = nil; Task { await data.run(read) } }
                    .buttonStyle(.borderless).frame(minHeight: 44)
            }
        }
        .navigationTitle("Συνδρομές προφίλ")
        .navigationBarTitleDisplayMode(.inline)
        .privacySensitive()
        .onChange(of: data.snapshot?.until) { _, _ in pending = nil }
        .onChange(of: phase) { _, current in if current != .active { pending = nil } }
        .onChange(of: account.token) { _, _ in pending = nil }
        .onDisappear { pending = nil }
        .onChange(of: orders.snapshot?.until) { _, _ in
            if case .interest = pending { return }
            pending = nil
        }
        .modifier(FreshPage(data: data, token: token, read: read))
        .modifier(FreshPage(data: orders, token: token, read: readOrders))
    }
}
