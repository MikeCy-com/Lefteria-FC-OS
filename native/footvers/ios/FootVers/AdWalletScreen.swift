import SwiftUI
import UIKit

private struct WalletQuery: Hashable {
    let filter: AdWalletFilter
    let before: String?
}

private struct DepositDraft {
    var amount = ""
    var method: AdPaymentMethod?
    // Preserve the request ID across an uncertain write, refresh or filter
    // change. An explicit retry uses the exact same instruction.
    var uncertain: AdTopUp?

    func order(for wallet: AdWallet) -> AdTopUp? {
        guard let cents = BusinessAmount.cents(amount), let method, wallet.methods.contains(method),
              wallet.can_top_up, wallet.pending == nil else { return nil }
        if let uncertain, uncertain.business == wallet.business_id, uncertain.cents == cents,
           uncertain.method == method { return uncertain }
        return AdTopUp(business: wallet.business_id, cents: cents, method: method, requestID: UUID())
    }
}

@MainActor
struct AdWalletScreen: View {
    let token: String
    let business: UUID
    let name: String
    @State private var draft = DepositDraft()
    @State private var filter = AdWalletFilter.all
    @State private var cursors = [String]()

    var body: some View {
        let query = WalletQuery(filter: filter, before: cursors.last)
        AdWalletPage(token: token, business: business, name: name, query: query, draft: $draft,
                     select: { filter = $0; cursors = [] },
                     earlier: { if !cursors.contains($0) { cursors.append($0) } },
                     later: { _ = cursors.popLast() })
            .id(query)
            .navigationTitle("Υπόλοιπο και κινήσεις")
            .navigationBarTitleDisplayMode(.inline)
            .privacySensitive()
            .onChange(of: token) { _, _ in draft = DepositDraft(); cursors = [] }
    }
}

@MainActor
private struct AdWalletPage: View {
    let token: String
    let business: UUID
    let name: String
    let query: WalletQuery
    @Binding var draft: DepositDraft
    let select: (AdWalletFilter) -> Void
    let earlier: (String) -> Void
    let later: () -> Void
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @StateObject private var data = PageResource<AdWallet>()
    @State private var write: UUID?
    @State private var message: String?

    private var active: Bool { phase == .active && !token.isEmpty && token == account.token }

    private func read() async throws -> PageSnapshot<AdWallet> {
        try await AdWallet.load(token: token, business: business, filter: query.filter, before: query.before)
    }

    private func refresh() async {
        guard active, !data.busy else { return }
        message = nil
        await data.run(read)
    }

    private func perform(_ change: AdWalletChange) {
        Task { @MainActor in
            guard active, !data.busy, write == nil, let current = data.value else { return }
            let ticket = UUID()
            write = ticket
            message = nil
            defer { if write == ticket { write = nil } }
            await data.run({
                if case .create(let order) = change { draft.uncertain = order }
                do {
                    try await change.send(token: token, wallet: current)
                    guard active, write == ticket, !Task.isCancelled else { throw CancellationError() }
                    switch change {
                    case .create:
                        draft = DepositDraft()
                        message = "Το αίτημα καταχωρίστηκε. Η πίστωση απαιτεί επιβεβαίωση πληρωμής και έγκριση."
                    case .cancel:
                        message = "Το αίτημα ακυρώθηκε."
                    }
                } catch ClientFailure.invalidSession {
                    throw ClientFailure.invalidSession
                } catch {
                    guard active, write == ticket, !Task.isCancelled else { throw CancellationError() }
                    if case ClientFailure.limited = error {
                        message = communityNotice(error)
                    } else {
                        message = "Δεν επιβεβαιώθηκε η αλλαγή. Έλεγξε το ιστορικό πριν δοκιμάσεις ξανά."
                    }
                }
                // Read the authoritative balance even after an uncertain write.
                // Neither a request nor a cancellation adjusts local credit.
                let updated = try await read()
                guard active, write == ticket, !Task.isCancelled else { throw CancellationError() }
                return updated
            })
        }
    }

    @ViewBuilder private func summary(_ wallet: AdWallet) -> some View {
        Section {
            Text(name).font(.title2.bold())
            if let warning = wallet.shortfallNotice {
                VStack(alignment: .leading, spacing: 6) {
                    Label("Έλλειμμα μετά από αντιλογισμό", systemImage: "exclamationmark.triangle")
                        .font(.subheadline.bold()).foregroundStyle(gold)
                    Text(BusinessAmount.euros(wallet.shortfall_cents)).font(.title2.bold().monospacedDigit())
                    Text(warning).font(.footnote)
                }
                .accessibilityElement(children: .combine)
                LabeledContent("Διαθέσιμη πίστωση", value: BusinessAmount.euros(wallet.available_cents))
            } else {
                PageAdCredit(cents: wallet.available_cents, held: wallet.funds_held)
            }
            LabeledContent("Δεσμευμένο για διαφημίσεις", value: BusinessAmount.euros(wallet.reserved_cents))
            LabeledContent("Συνολική δαπάνη από την αρχή", value: BusinessAmount.euros(wallet.spend_cents))
            LabeledContent("Τιμή ανά εμφάνιση", value: BusinessAmount.euros(wallet.unit_cost_cents))
        } footer: {
            Text("Η τιμή αφορά νέες διαφημίσεις και προωθήσεις. Κάθε υπάρχουσα διαφήμιση διατηρεί τη δική της τιμή.")
        }
        if let pending = wallet.pending {
            PendingAdDeposit(deposit: pending) { perform(.cancel($0)) }
        } else if query.before == nil {
            if wallet.methods.isEmpty {
                Section("Προσθήκη πίστωσης") {
                    Text("Δεν υπάρχει διαθέσιμος τρόπος πληρωμής αυτή τη στιγμή.")
                }
            } else if !wallet.can_top_up {
                Section("Προσθήκη πίστωσης") {
                    Text("Δεν μπορείς να προσθέσεις πίστωση σε αυτή τη σελίδα τώρα. Το ιστορικό παραμένει διαθέσιμο.")
                }
            } else {
                DepositEditor(name: name, wallet: wallet, draft: $draft) { perform(.create($0)) }
            }
        }
    }

    @ViewBuilder private func history(_ wallet: AdWallet) -> some View {
        Section {
            Picker("Τύπος κίνησης", selection: Binding(get: { query.filter }, set: select)) {
                ForEach(AdWalletFilter.allCases, id: \.self) { Text($0.title).tag($0) }
            }
            .pickerStyle(.menu)
            if query.before != nil {
                Button("Νεότερες κινήσεις", action: later).frame(minHeight: 44)
                Button("Πιο πρόσφατες κινήσεις") { select(query.filter) }.frame(minHeight: 44)
            }
            if wallet.entries.isEmpty {
                Text("Δεν υπάρχουν κινήσεις για αυτή την επιλογή.").foregroundStyle(.secondary)
            }
            ForEach(wallet.entries.indices, id: \.self) { index in
                WalletHistoryEntry(entry: wallet.entries[index]).id(wallet.entries[index])
            }
            if let next = wallet.next_before {
                Button { earlier(next) } label: {
                    Label("Παλαιότερες κινήσεις", systemImage: "chevron.right.circle").frame(minHeight: 44)
                }
            }
        } header: {
            Text("Ιστορικό · Ώρα Κύπρου")
        } footer: {
            Text("Οι εμφανίσεις αθροίζονται ανά διαφήμιση και ημέρα Κύπρου. Οι πληρωμές, οι αντιλογισμοί και οι δαπάνες εμφανίζονται χωριστά.")
        }
    }

    var body: some View {
        List {
            if data.busy { ProgressView(write == nil ? "Ενημέρωση υπολοίπου…" : "Επιβεβαίωση αιτήματος…") }
            if let notice = data.notice { Text(notice).foregroundStyle(gold) }
            if let message { Text(message).foregroundStyle(gold) }
            if let wallet = data.value {
                summary(wallet)
                history(wallet)
            } else if !data.busy {
                Button("Δοκίμασε ξανά") { Task { await refresh() } }.frame(minHeight: 44)
                if query.before != nil || query.filter != .all {
                    Button("Επιστροφή στις πρόσφατες κινήσεις") { select(.all) }
                }
            }
        }
        .scrollDismissesKeyboard(.interactively)
        .refreshable { await refresh() }
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Button { Task { await refresh() } } label: { Label("Ανανέωση", systemImage: "arrow.clockwise") }
                    .disabled(data.busy || !active)
            }
        }
        .onChange(of: data.expirationID) { _, _ in
            guard active, let wallet = data.value, let retry = draft.uncertain else { return }
            if wallet.pending?.request_id == retry.requestID || wallet.entries.contains(where: { $0.request_id == retry.requestID }) {
                draft = DepositDraft()
                message = "Το αίτημα εμφανίζεται στο ιστορικό. Έλεγξε την κατάστασή του."
            }
        }
        .onChange(of: message) { _, text in
            if active, let text { UIAccessibility.post(notification: .announcement, argument: text) }
        }
        .onChange(of: active) { _, visible in if !visible { write = nil; message = nil } }
        .onDisappear { write = nil; message = nil }
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}

private struct DepositEditor: View {
    let name: String
    let wallet: AdWallet
    @Binding var draft: DepositDraft
    let submit: (AdTopUp) -> Void
    @State private var confirming: AdTopUp?

    var body: some View {
        Section {
            if let retry = draft.uncertain, retry.business == wallet.business_id {
                Label("Εκκρεμεί επιβεβαίωση υποβολής", systemImage: "clock").font(.headline)
                Text("\(BusinessAmount.euros(retry.cents)) · \(retry.method.title)")
                WalletReference(title: "Κωδικός υποβολής", value: retry.requestID)
                Text("Έλεγξε πρώτα το ιστορικό. Η επανάληψη χρησιμοποιεί τον ίδιο κωδικό. Μην πληρώσεις πριν επιβεβαιωθεί το αίτημα.")
                    .font(.footnote)
                if retry.accepted(by: wallet) {
                    Button("Έλεγχος και επανάληψη") { confirming = retry }.frame(minHeight: 44)
                }
            }
            DisclosureGroup {
                if let warning = wallet.shortfallNotice {
                    Text(warning).font(.footnote.bold()).foregroundStyle(gold)
                }
                TextField("Ποσό σε ευρώ, π.χ. 25,00", text: $draft.amount)
                    .keyboardType(.decimalPad)
                    .accessibilityLabel("Ποσό πίστωσης σε ευρώ")
                if !draft.amount.isEmpty && BusinessAmount.cents(draft.amount) == nil {
                    Text("Βάλε ποσό από 0,01 έως 100.000 € με έως δύο δεκαδικά, χωρίς διαχωριστικό χιλιάδων.")
                        .font(.footnote).foregroundStyle(gold)
                }
                Picker("Τρόπος πληρωμής", selection: $draft.method) {
                    Text("Επίλεξε").tag(AdPaymentMethod?.none)
                    ForEach(wallet.methods, id: \.self) { method in Text(method.title).tag(Optional(method)) }
                }
                Text("Το αίτημα αφορά μόνο τη σελίδα \(name). Η πληρωμή γίνεται χωριστά. Η πίστωση προστίθεται μετά την αντιστοίχιση της πληρωμής και την έγκριση από την ομάδα του FootVers.")
                    .font(.footnote)
                Button("Έλεγχος αιτήματος") { confirming = draft.order(for: wallet) }
                    .disabled(!wallet.methods.contains(draft.method ?? .unknown) || BusinessAmount.cents(draft.amount) == nil)
                    .frame(minHeight: 44)
            } label: {
                Label("Προσθήκη πίστωσης", systemImage: "plus.circle").frame(minHeight: 44)
            }
        }
        .onChange(of: wallet.shortfall_cents) { _, _ in confirming = nil }
        .onChange(of: wallet.methods) { _, methods in
            confirming = nil
            if let method = draft.method, !methods.contains(method) { draft.method = nil }
        }
        .alert("Αίτημα προσθήκης πίστωσης;", isPresented: Binding(
            get: { confirming != nil }, set: { if !$0 { confirming = nil } }
        ), presenting: confirming) { order in
            Button("Υποβολή αιτήματος") { submit(order) }
            Button("Ακύρωση", role: .cancel) {}
        } message: { order in
            let warning = wallet.shortfallNotice.map { "\n\($0)" } ?? ""
            Text("\(name)\n\(BusinessAmount.euros(order.cents)) · \(order.method.title)\(warning)\nΗ υποβολή δεν εκτελεί πληρωμή και δεν αυξάνει αμέσως το υπόλοιπο.")
        }
    }
}
