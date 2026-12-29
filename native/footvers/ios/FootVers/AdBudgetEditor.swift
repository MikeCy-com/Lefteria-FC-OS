import SwiftUI
import UIKit

@MainActor
struct AdBudgetEditor: View {
    let token: String
    let report: AdReport
    let reload: () async -> Void
    let submit: (AdBudgetPreview) -> Void
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @State private var budget = ""
    @State private var pending: UUID?
    @State private var estimate: AdBudgetPreview?
    @State private var notice: String?
    @State private var confirm = false

    private var active: Bool {
        report.allowsBudget && phase == .active && !token.isEmpty && token == account.token
    }
    private var changed: Bool {
        guard let cents = BusinessAmount.cents(budget) else { return false }
        return report.validCap(cents)
    }
    private var ready: AdBudgetPreview? {
        guard active, let estimate, estimate.valid(for: report, token: token, input: budget) else { return nil }
        return estimate
    }

    private func clear(_ message: String? = nil) {
        pending = nil
        estimate = nil
        notice = message
        confirm = false
    }

    private func preview() async {
        guard let ticket = pending, active, changed, !Task.isCancelled else { return }
        let input = budget
        do {
            let response = try await report.budgetPreview(token: token, input: input)
            guard !Task.isCancelled, ticket == pending, active, input == budget else { return }
            pending = nil
            if let response, response.valid(for: report, token: token, input: input) {
                estimate = response
                UIAccessibility.post(notification: .announcement, argument: summary(response))
            } else if response == nil {
                notice = "Το κοινό είναι πολύ μικρό για νέα εκτίμηση. Η αλλαγή προϋπολογισμού δεν είναι διαθέσιμη."
            } else {
                notice = "Η εκτίμηση έληξε. Υπολόγισε ξανά την απήχηση."
            }
        } catch {
            guard !Task.isCancelled, ticket == pending, active, input == budget else { return }
            switch error {
            case ClientFailure.invalidSession:
                NotificationCenter.default.post(name: lostSession, object: nil)
            case ClientFailure.limited:
                notice = "Έφτασες το όριο εκτιμήσεων. Δοκίμασε αργότερα."
            case ClientFailure.conflict, ClientFailure.unauthorised:
                notice = "Τα στοιχεία άλλαξαν. Έλεγξε ξανά τη διαφήμιση."
                await reload()
            default: notice = communityNotice(error)
            }
            if pending == ticket { pending = nil }
        }
    }

    private func summary(_ preview: AdBudgetPreview) -> String {
        if let range = preview.receipt.range { return "Νέα εκτίμηση · \(range) διαφορετικά άτομα" }
        return "Δεν υπάρχουν αρκετά δεδομένα για εκτίμηση. Μπορείς να υποβάλεις το αίτημα χωρίς προβλεπόμενη απήχηση."
    }

    private func warning(_ preview: AdBudgetPreview) -> String {
        let amount = BusinessAmount.euros(preview.cents)
        let plan = preview.receipt.funding
        let effect: String
        if plan.spent == preview.cents {
            effect = "Με αυτό το όριο δεν απομένει ποσό για νέες εμφανίσεις."
        } else if let reserved = report.reserved_cents, plan.credit < reserved && plan.due == 0 {
            effect = "Η πίστωση που περισσεύει μένει στην ίδια σελίδα."
        } else {
            effect = plan.explanation
        }
        return "Το νέο συνολικό όριο είναι \(amount), μαζί με τη δαπάνη των \(BusinessAmount.euros(plan.spent)). Η τιμή παραμένει \(BusinessAmount.euros(plan.unitCost)) ανά εμφάνιση. \(effect) Η διαφήμιση, οι ημερομηνίες και τα στατιστικά της παραμένουν ίδια. Δεν χρεώνεται κάρτα."
    }

    @ViewBuilder private var previewControls: some View {
        if pending != nil {
            ProgressView("Υπολογισμός νέας απήχησης…").frame(minHeight: 44)
        } else {
            Button {
                guard active, changed, pending == nil else { return }
                clear()
                pending = UUID()
            } label: {
                Label("Υπολογισμός νέας απήχησης", systemImage: "chart.bar").frame(minHeight: 44)
            }.buttonStyle(.bordered).disabled(!active || !changed)
        }
        if let notice { Text(notice).font(.callout).foregroundStyle(gold) }
        if let ready {
            VStack(alignment: .leading, spacing: 8) {
                Text(summary(ready)).font(.headline).foregroundStyle(gold)
                Text("Νέο όριο · \(BusinessAmount.euros(ready.cents))")
                AdPreviewFunding(plan: ready.receipt.funding, editing: true)
                Text("Η απήχηση δεν είναι εγγυημένη. Η εκτίμηση ισχύει έως \(WorldText.date(ready.receipt.expires)).")
                    .font(.footnote).foregroundStyle(.secondary)
            }
            .padding(12)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(gold.opacity(0.10), in: RoundedRectangle(cornerRadius: 12))
            .accessibilityElement(children: .combine)
            Text(warning(ready)).font(.callout)
            Button("Έλεγχος νέου ορίου") { confirm = true }
                .buttonStyle(.bordered).frame(minHeight: 44)
        }
    }

    var body: some View {
        Section {
            DisclosureGroup {
                VStack(alignment: .leading, spacing: 12) {
                    Text("Αλλάζεις το όριο στην ίδια διαφήμιση. Το κοινό, το περιεχόμενο και η αρχική εκτίμηση διατηρούνται. Ο υπολογισμός νέας απήχησης δεν αλλάζει το όριο.")
                        .font(.callout)
                    if let cents = report.budget_cents {
                        Text("Τρέχων προϋπολογισμός · \(BusinessAmount.euros(cents))").font(.subheadline)
                    }
                    if let rate = report.unit_cost_cents {
                        Text("Σταθερή τιμή ανά εμφάνιση · \(BusinessAmount.euros(rate))").font(.footnote)
                    }
                    BusinessBudgetEditor(raw: $budget)
                    if let cents = BusinessAmount.cents(budget), cents < report.spend_cents {
                        Text("Το όριο πρέπει να καλύπτει τουλάχιστον τα \(BusinessAmount.euros(report.spend_cents)) που έχουν ήδη δαπανηθεί.")
                            .font(.footnote).foregroundStyle(gold)
                    } else if let cents = BusinessAmount.cents(budget), cents == report.budget_cents {
                        Text("Βάλε διαφορετικό ποσό για τον νέο προϋπολογισμό.").font(.footnote).foregroundStyle(gold)
                    } else if let amount = BusinessAmount.cents(budget), !report.validCap(amount),
                              let rate = report.unit_cost_cents {
                        Text("Το όριο πρέπει να καλύπτει άλλη μία εμφάνιση. Ελάχιστο ποσό για συνέχιση · \(BusinessAmount.euros(report.spend_cents + rate)).")
                            .font(.footnote).foregroundStyle(gold)
                        if report.running && report.spend_cents > 0 {
                            Text("Για να μη γίνουν άλλες εμφανίσεις, βάλε ακριβώς \(BusinessAmount.euros(report.spend_cents)).")
                                .font(.footnote)
                        }
                    }
                    previewControls
                }
                .padding(.vertical, 8)
                .fixedSize(horizontal: false, vertical: true)
            } label: {
                Label("Αλλαγή προϋπολογισμού", systemImage: "eurosign.circle").frame(minHeight: 44)
            }
        }
        .task(id: pending) { await preview() }
        .task(id: estimate?.receipt.deadline) {
            guard let deadline = estimate?.receipt.deadline else { return }
            do { try await ContinuousClock().sleep(until: deadline) } catch { return }
            if !Task.isCancelled, deadline == estimate?.receipt.deadline {
                clear("Η εκτίμηση έληξε. Υπολόγισε ξανά την απήχηση.")
            }
        }
        .onChange(of: budget) { _, _ in clear() }
        .onChange(of: report.version) { _, _ in clear() }
        .onChange(of: report.spend_cents) { _, spent in
            if let estimate, spent > estimate.receipt.funding.spent {
                clear("Η δαπάνη άλλαξε. Υπολόγισε ξανά την απήχηση.")
            }
        }
        .onChange(of: report.available_cents) { _, _ in
            if estimate != nil || pending != nil { clear("Η πίστωση άλλαξε. Υπολόγισε ξανά την απήχηση.") }
        }
        .onChange(of: token) { _, _ in clear() }
        .onChange(of: active) { _, visible in if !visible { clear() } }
        .onChange(of: notice) { _, value in
            if active, let value { UIAccessibility.post(notification: .announcement, argument: value) }
        }
        .onDisappear { clear() }
        .alert("Αλλαγή ορίου δαπάνης;", isPresented: $confirm) {
            Button("Εφαρμογή ορίου") {
                guard let request = ready else {
                    clear("Χρειάζεται νέα εκτίμηση πριν από την υποβολή.")
                    return
                }
                clear()
                submit(request)
            }
            Button("Ακύρωση", role: .cancel) {}
        } message: {
            if let ready { Text(warning(ready)) }
        }
    }
}
