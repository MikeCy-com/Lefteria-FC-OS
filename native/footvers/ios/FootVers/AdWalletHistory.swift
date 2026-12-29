import SwiftUI
import UIKit
import UniformTypeIdentifiers

struct WalletButton: View {
    let open: () -> Void
    var body: some View {
        Button(action: open) {
            Label("Υπόλοιπο και κινήσεις", systemImage: "wallet.pass")
                .frame(minHeight: 44)
        }
    }
}

struct WalletReference: View {
    let title: String
    let value: UUID
    @State private var copied = false

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title).font(.footnote.bold()).foregroundStyle(.secondary)
            Text(verbatim: value.uuidString.lowercased()).font(.footnote.monospaced())
                .textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
            Button {
                UIPasteboard.general.setItems([[UTType.plainText.identifier: value.uuidString.lowercased()]],
                    options: [.localOnly: true, .expirationDate: Date().addingTimeInterval(120)])
                copied = true
                UIAccessibility.post(notification: .announcement, argument: "Ο κωδικός αντιγράφηκε")
            } label: {
                Label(copied ? "Αντιγράφηκε" : "Αντιγραφή", systemImage: copied ? "checkmark" : "doc.on.doc")
                    .font(.subheadline).frame(minHeight: 44)
            }.buttonStyle(.borderless)
            .accessibilityLabel("Αντιγραφή · \(title)")
        }
        .onChange(of: value) { _, _ in copied = false }
        .task(id: copied) {
            if copied {
                do { try await Task.sleep(for: .seconds(3)) } catch { return }
                copied = false
            }
        }
    }
}

struct WalletHistoryEntry: View {
    let entry: AdWalletEntry

    private var symbol: String {
        switch entry.kind {
        case .topUp: return "plus.circle"
        case .campaign: return "eurosign.circle"
        case .reversal: return "arrow.uturn.backward.circle"
        case .spend, .legacy: return "megaphone"
        }
    }

    var body: some View {
        DisclosureGroup {
            if entry.kind == .spend, let count = entry.impressions, let rate = entry.unit_cost_cents {
                LabeledContent("Επιβεβαιωμένες εμφανίσεις") { Text(count, format: .number) }
                LabeledContent("Τιμή ανά εμφάνιση", value: BusinessAmount.euros(rate))
            } else if entry.kind == .legacy {
                Text("Παλαιότερη διαφήμιση σταθερής τιμής χωρίς χρέωση ανά εμφάνιση.").font(.footnote)
            } else {
                LabeledContent("Τρόπος πληρωμής", value: entry.method.title)
                if entry.status == .received {
                    Text("Εκκρεμεί επιβεβαίωση από το FootVers. Δεν χρειάζεται δεύτερη πληρωμή.")
                        .font(.footnote)
                } else if entry.status == .refundPending {
                    Text("Η πληρωμή καταγράφηκε μετά την ακύρωση του αιτήματος. Το ποσό δεν πιστώθηκε στη σελίδα και εκκρεμεί η επιστροφή του.")
                        .font(.footnote)
                }
                if let verified = entry.verified_at {
                    LabeledContent("Επαλήθευση", value: WalletDate.text(verified))
                }
            }
            if let request = entry.request_id { WalletReference(title: "Κωδικός αιτήματος", value: request) }
            if let campaign = entry.campaign_id { WalletReference(title: "Κωδικός διαφήμισης", value: campaign) }
            if let revision = entry.quote_revision { LabeledContent("Έκδοση προσφοράς", value: String(revision)) }
        } label: {
            VStack(alignment: .leading, spacing: 5) {
                Label(entry.kind.title, systemImage: symbol).font(.subheadline.bold())
                Text(BusinessAmount.euros(entry.amount_cents))
                    .font(.title3.bold().monospacedDigit()).foregroundStyle(gold)
                Text(entry.status.title).font(.subheadline)
                Text(WalletDate.text(entry.occurred_at, dayOnly: entry.kind == .spend))
                    .font(.footnote).foregroundStyle(.secondary)
                if entry.kind == .spend, let count = entry.impressions, let rate = entry.unit_cost_cents {
                    Text("\(count) × \(BusinessAmount.euros(rate))").font(.caption.monospacedDigit())
                        .accessibilityLabel("\(count) εμφανίσεις με τιμή \(BusinessAmount.euros(rate))")
                }
            }
            .fixedSize(horizontal: false, vertical: true)
            .padding(.vertical, 6)
        }
    }
}

struct PendingAdDeposit: View {
    let deposit: AdDeposit
    let cancel: (AdDeposit) -> Void
    @State private var confirm = false

    var body: some View {
        Section {
            Text(deposit.business_name).font(.headline)
            LabeledContent("Ποσό", value: BusinessAmount.euros(deposit.amount_cents))
            LabeledContent("Τρόπος πληρωμής", value: deposit.method.title)
            LabeledContent("Υποβολή", value: WalletDate.text(deposit.requested_at))
            WalletReference(title: "Κωδικός αιτήματος", value: deposit.request_id)
            if deposit.status == .received {
                if let paid = deposit.paid_at {
                    LabeledContent("Καταγραφή πληρωμής", value: WalletDate.text(paid))
                }
                Text("Η πληρωμή περιμένει έγκριση από το FootVers. Δεν χρειάζεται δεύτερη πληρωμή. Η πίστωση θα προστεθεί μετά την έγκριση.")
            } else {
                Text("Το αίτημα περιμένει πληρωμή. Η εφαρμογή δεν εκτελεί τη συναλλαγή. Αν έχεις ήδη πληρώσει, περίμενε την επιβεβαίωση.")
                Button("Ακύρωση αιτήματος", role: .destructive) { confirm = true }
                    .frame(minHeight: 44)
                    .alert("Ακύρωση αιτήματος;", isPresented: $confirm) {
                        Button("Ακύρωση αιτήματος", role: .destructive) { cancel(deposit) }
                        Button("Πίσω", role: .cancel) {}
                    } message: {
                        Text("\(deposit.business_name) · \(BusinessAmount.euros(deposit.amount_cents)) · \(deposit.method.title)\nΑκύρωσε μόνο αν δεν έχεις πληρώσει. Αυτή η ενέργεια δεν επιστρέφει χρήματα.")
                    }
            }
        } header: {
            Text(deposit.status == .received ? "Σε αναμονή έγκρισης" : "Σε αναμονή πληρωμής")
        }
        .onChange(of: deposit) { _, _ in confirm = false }
    }
}
