import SwiftUI
import UIKit

@MainActor
struct AdManagement: View {
    let token: String
    let business, campaign: UUID
    let pageName: String
    @State private var history: [UUID] = []
    @State private var showWallet = false

    var body: some View {
        let current = history.last ?? campaign
        AdReportScreen(token: token, business: business, campaign: current,
                       hasPrevious: !history.isEmpty,
                       wallet: { showWallet = true },
                       previous: { _ = history.popLast() },
                       next: { if $0 != campaign && !history.contains($0) { history.append($0) } })
            .id(current)
            .navigationDestination(isPresented: $showWallet) {
                AdWalletScreen(token: token, business: business, name: pageName).id(business)
            }
            .navigationTitle("Διαχείριση διαφήμισης")
            .navigationBarTitleDisplayMode(.inline)
    }
}

@MainActor
private struct AdReportScreen: View {
    let token: String
    let business, campaign: UUID
    let hasPrevious: Bool
    let wallet: () -> Void
    let previous: () -> Void
    let next: (UUID) -> Void
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @StateObject private var data = PageResource<AdReport>()
    @State private var operation: UUID?
    @State private var feedback: String?

    private var active: Bool { phase == .active && !token.isEmpty && token == account.token }

    private func read() async throws -> PageSnapshot<AdReport> {
        try await AdReport.load(token: token, business: business, campaign: campaign)
    }

    private func refresh() async {
        guard active, !data.busy else { return }
        feedback = nil
        await data.run(read)
    }

    private func change(_ action: AdAction, version: AdReport.Version) {
        Task { @MainActor in
            guard active, operation == nil else { return }
            guard !data.busy, let report = data.value, report.version == version else {
                if !data.busy { await refresh() }
                feedback = "Η διαφήμιση ενημερώθηκε. Έλεγξε ξανά την επιλογή σου."
                return
            }
            let ticket = UUID()
            operation = ticket
            feedback = nil
            defer { if operation == ticket { operation = nil } }
            await data.run({
                let message: String
                do {
                    try await report.change(token: token, action: action)
                    message = action.confirmation
                } catch ClientFailure.invalidSession {
                    throw ClientFailure.invalidSession
                } catch ClientFailure.conflict {
                    message = "Τα στοιχεία άλλαξαν ή η εκτίμηση έληξε. Έλεγξε ξανά την κατάσταση της διαφήμισης."
                } catch ClientFailure.limited {
                    message = "Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα."
                } catch {
                    message = "Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε την κατάσταση πριν δοκιμάσεις ξανά."
                }
                guard operation == ticket, active, !Task.isCancelled else { throw CancellationError() }
                feedback = message
                // Always reconcile this campaign and page credit on the server,
                // including after an ambiguous acknowledgement.
                return try await read()
            })
        }
    }

    @ViewBuilder private func overview(_ report: AdReport) -> some View {
        Section {
            VStack(alignment: .leading, spacing: 8) {
                Label(report.kind == "boost" ? "Προώθηση ανάρτησης" : "Διαφήμιση", systemImage: "megaphone")
                    .font(.subheadline.bold()).foregroundStyle(gold)
                if !report.label.trimmed.isEmpty { Text(report.label).font(.headline) }
                Text(report.status).font(.headline).foregroundStyle(gold)
                if report.state == "paused" {
                    if report.metered {
                        Text("Η δαπάνη έχει παγώσει. Το υπόλοιπο μένει δεσμευμένο και η ημερομηνία λήξης δεν αλλάζει.")
                    }
                    if !report.allowsResume { Text("Η συνέχιση δεν είναι διαθέσιμη αυτή τη στιγμή.") }
                } else if report.state == "exhausted" {
                    Text("Το υπόλοιπο του ορίου δεν καλύπτει άλλη εμφάνιση. Για να συνεχιστεί η προβολή, αύξησε τον προϋπολογισμό.")
                } else if report.state == "unfunded" {
                    Text("Το διαθέσιμο ποσό της διαφήμισης δεν καλύπτει άλλη εμφάνιση. Απαιτείται πρόσθετη χρηματοδότηση.")
                } else if report.state == "stopped" && report.metered {
                    Text("Η διαφήμιση σταμάτησε οριστικά. Τυχόν αχρησιμοποίητο ποσό αποδεσμεύτηκε για την ίδια σελίδα.")
                } else if report.state == "held" {
                    Text("Οι προϋποθέσεις προβολής δεν πληρούνται αυτή τη στιγμή.")
                } else if report.state == "replaced" {
                    Text("Η αρχική εκτίμηση, η δαπάνη και τα αποτελέσματα παραμένουν σε αυτή τη διαφήμιση.")
                }
            }.padding(.vertical, 6)
            LabeledContent("Διάρκεια", value: report.duration)
            if let expiry = report.expires_at {
                LabeledContent("Λήξη", value: WorldText.date(expiry))
            }
            if let replacement = report.replacement_id {
                Button { next(replacement) } label: {
                    Label("Άνοιγμα νέου αιτήματος", systemImage: "arrow.right.circle").frame(minHeight: 44)
                }
            }
        }
    }

    var body: some View {
        List {
            if hasPrevious {
                Button(action: previous) {
                    Label("Προηγούμενη διαφήμιση", systemImage: "arrow.left.circle").frame(minHeight: 44)
                }
            }
            if data.busy { ProgressView(operation == nil ? "Ενημέρωση στοιχείων…" : "Επιβεβαίωση αλλαγής…") }
            if let notice = data.notice { Text(notice).foregroundStyle(gold) }
            if operation == nil, let report = data.value {
                overview(report)
                Section {
                    if let available = report.available_cents, let held = report.funds_held {
                        PageAdCredit(cents: available, held: held)
                    }
                    WalletButton(open: wallet)
                }
                AdLifetimePerformance(report: report)
                AdControlButtons(report: report) { change($0, version: report.version) }
                if report.allowsBudget {
                    AdBudgetEditor(token: token, report: report, reload: refresh) {
                        change(.budget($0), version: report.version)
                    }.id(report.version)
                }
            } else if !data.busy {
                Button("Δοκίμασε ξανά") { Task { await refresh() } }.frame(minHeight: 44)
            }
        }
        .safeAreaInset(edge: .top) {
            if let feedback {
                Text(feedback).font(.callout).padding(10).frame(maxWidth: .infinity, alignment: .leading)
                    .background(gold.opacity(0.12))
            }
        }
        .scrollDismissesKeyboard(.interactively)
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Button { Task { await refresh() } } label: { Label("Ανανέωση", systemImage: "arrow.clockwise") }
                    .disabled(data.busy || !active)
            }
        }
        .refreshable { await refresh() }
        .onChange(of: feedback) { _, value in
            if active, let value { UIAccessibility.post(notification: .announcement, argument: value) }
        }
        .onChange(of: active) { _, visible in
            if !visible { operation = nil; feedback = nil }
        }
        .onDisappear { operation = nil; feedback = nil }
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}

private struct AdLifetimePerformance: View {
    let report: AdReport

    private var comparison: String? {
        guard let lower = report.estimated_lower, let upper = report.estimated_upper else { return nil }
        if report.state == "pending" || report.state == "quoted" { return "Η προβολή δεν έχει ξεκινήσει." }
        if report.reach == 0 { return "Δεν έχουν καταγραφεί ακόμα προβολές." }
        if report.reach < lower { return "Κάτω από το αρχικό εύρος εκτίμησης" }
        if report.reach > upper { return "Πάνω από το αρχικό εύρος εκτίμησης" }
        return "Μέσα στο αρχικό εύρος εκτίμησης"
    }

    var body: some View {
        Section {
            VStack(alignment: .leading, spacing: 8) {
                Text("Πραγματική απήχηση").font(.subheadline.bold())
                Text(report.reach, format: .number).font(.largeTitle.bold().monospacedDigit()).foregroundStyle(gold)
                Text("Διαφορετικά άτομα που είδαν τη διαφήμιση").font(.footnote).foregroundStyle(.secondary)
                Divider()
                LabeledContent("Αρχική εκτίμηση", value: report.originalForecast ?? "Μη διαθέσιμη")
                    .font(.headline).monospacedDigit()
                if let comparison { Text(comparison).font(.subheadline.bold()).foregroundStyle(gold) }
            }
            .padding(.vertical, 6)
            .accessibilityElement(children: .combine)
        } header: {
            Text("Συνολικά από την αρχή")
        } footer: {
            Text("Η εκτίμηση αφορά όλη τη διάρκεια. Η πραγματική απήχηση μετρά κάθε θεατή μία φορά.")
        }
        Section {
            if let budget = report.budget_cents {
                LabeledContent("Προϋπολογισμός", value: BusinessAmount.euros(budget))
            }
            if let unit = report.unit_cost_cents, let reserved = report.reserved_cents, let due = report.funding_due_cents {
                AdSpendingLines(spent: report.spend_cents, reserved: reserved, due: due,
                                awaitingApproval: report.awaitingApproval)
                if let remainder = report.releasedRemainder { ReleasedAdCredit(amount: remainder) }
                Text("Σταθερή τιμή \(BusinessAmount.euros(unit)) ανά επιβεβαιωμένη εμφάνιση. Η τιμή της συγκεκριμένης διαφήμισης διατηρείται και μετά από αλλαγή ορίου.")
                    .font(.footnote).foregroundStyle(.secondary)
                if due > 0 && !report.awaitingApproval && report.creditToUse == nil {
                    Text("Για το πλήρες όριο χρειάζεται έγκριση της διαφοράς. Μέχρι τότε η δαπάνη περιορίζεται στο χρηματοδοτημένο ποσό.")
                        .font(.footnote).foregroundStyle(.secondary)
                }
            } else {
                LabeledContent("Επαληθευμένη δαπάνη", value: BusinessAmount.euros(report.spend_cents))
                Text("Παλαιότερη διαφήμιση με σταθερή τιμή. Η δαπάνη αντιστοιχεί στην καθαρή προπληρωμή.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
            LabeledContent("Αλληλεπιδράσεις") { Text(report.interactions, format: .number).monospacedDigit() }
            LabeledContent("Κόστος ανά αλληλεπίδραση", value: report.interactionCost ?? "—")
                .accessibilityValue(report.interactionCost ?? "Μη διαθέσιμο")
        } header: {
            Text("Δαπάνη και αλληλεπιδράσεις")
        } footer: {
            Text("Το μέσο κόστος προκύπτει διαιρώντας τη δαπάνη με το πλήθος των αλληλεπιδράσεων. Μετρούν τα κλικ, τα «Μου αρέσει», τα σχόλια, οι αποθηκεύσεις, οι αναδημοσιεύσεις, οι κοινοποιήσεις και οι νέες ακολουθήσεις. Δεν υπάρχει χωριστή χρέωση για αυτές τις ενέργειες. Χωρίς δαπάνη ή αλληλεπιδράσεις δεν υπολογίζεται κόστος.")
        }
    }
}

private struct AdControlButtons: View {
    let report: AdReport
    let send: (AdAction) -> Void
    @State private var confirmStop = false
    @State private var creditConfirmation: Int?

    var body: some View {
        if let amount = report.creditToUse {
            Section("Χρήση πίστωσης σελίδας") {
                Button { creditConfirmation = amount } label: {
                    Label("Χρήση \(BusinessAmount.euros(amount))", systemImage: "wallet.pass")
                        .frame(minHeight: 44)
                }
                .onChange(of: report.version) { _, _ in creditConfirmation = nil }
                .onChange(of: report.creditToUse) { _, _ in creditConfirmation = nil }
                .alert("Χρήση πίστωσης στη διαφήμιση;", isPresented: Binding(
                    get: { creditConfirmation != nil }, set: { if !$0 { creditConfirmation = nil } }
                ), presenting: creditConfirmation) { confirmed in
                    Button("Εφαρμογή πίστωσης") {
                        if confirmed == report.creditToUse { send(.applyCredit(confirmed)) }
                    }
                    Button("Ακύρωση", role: .cancel) {}
                } message: { confirmed in
                    Text("Θα δεσμευτούν \(BusinessAmount.euros(confirmed)) από την πίστωση της σελίδας χωρίς νέα χρέωση. Μια εγκεκριμένη διαφήμιση μπορεί να αρχίσει να προβάλλεται αμέσως μόλις υπάρχει επαρκής πίστωση. Τυχόν παύση παραμένει σε ισχύ.")
                }
            }
        }
        if report.can_pause || report.allowsResume || report.can_stop {
            Section("Έλεγχος προβολής") {
                if report.can_pause {
                    Button { send(.pause) } label: {
                        Label("Παύση διαφήμισης", systemImage: "pause.circle").frame(minHeight: 44)
                    }
                    Text(report.metered
                         ? "Η παύση παγώνει αμέσως τη δαπάνη, ακόμη και για εκκρεμείς εμφανίσεις. Το υπόλοιπο μένει δεσμευμένο έως τη συνέχιση, τη διακοπή ή τη λήξη. Η λήξη δεν παρατείνεται."
                         : "Η παύση δεν παρατείνει τη διάρκεια και δεν επιστρέφει χρήματα.")
                        .font(.footnote).foregroundStyle(.secondary)
                }
                if report.allowsResume {
                    Button { send(.resume) } label: {
                        Label("Συνέχιση διαφήμισης", systemImage: "play.circle").frame(minHeight: 44)
                    }
                    if report.metered {
                        Text("Η δαπάνη συνεχίζεται μόνο με νέες εμφανίσεις, χωρίς αναδρομική χρέωση.")
                            .font(.footnote).foregroundStyle(.secondary)
                    }
                }
                if report.can_stop {
                    Button(role: .destructive) { confirmStop = true } label: {
                        Label("Οριστική διακοπή", systemImage: "stop.circle").frame(minHeight: 44)
                    }
                    .onChange(of: report.version) { _, _ in confirmStop = false }
                    .alert("Να σταματήσει οριστικά η διαφήμιση;", isPresented: $confirmStop) {
                        Button("Οριστική διακοπή", role: .destructive) { send(.stop) }
                        Button("Ακύρωση", role: .cancel) {}
                    } message: {
                        Text(report.metered
                             ? "Η δαπάνη σταματά οριστικά. Κάθε αχρησιμοποίητο ποσό αποδεσμεύεται ως πίστωση για διαφημίσεις της ίδιας σελίδας. Η χρήση του απαιτεί ολοκληρωμένο οικονομικό έλεγχο. Δεν γίνεται επιστροφή χρημάτων."
                             : "Η διαφήμιση τερματίζεται αμέσως και δεν θα μπορεί να συνεχιστεί. Δεν γίνεται επιστροφή χρημάτων. Τα στοιχεία απόδοσης παραμένουν διαθέσιμα.")
                    }
                }
            }
        }
    }
}
