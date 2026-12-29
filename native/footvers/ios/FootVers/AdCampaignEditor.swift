import SwiftUI
import UIKit

private struct AdAudienceEditor: View {
    @Binding var selection: AdAudience

    private func group(_ title: String, _ symbol: String, _ choices: [AdChoice],
                       _ selected: Binding<[String]>) -> some View {
        DisclosureGroup {
            AdChoiceRows(choices: choices, selected: selected)
        } label: {
            VStack(alignment: .leading, spacing: 4) {
                Label(title, systemImage: symbol).font(.subheadline.bold())
                Text(selected.wrappedValue.isEmpty ? "Χωρίς περιορισμό" :
                    AdChoice.titles(selected.wrappedValue, in: choices))
                    .font(.footnote).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .padding(.vertical, 6).frame(minHeight: 44)
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text("Κοινό διαφήμισης").font(.headline).accessibilityAddTraits(.isHeader)
            Text("Το κοινό είναι ενήλικο. Μπορείς να διαλέξεις πολλές επιλογές ανά κατηγορία. Αρκεί μία αντιστοιχία σε κάθε κατηγορία που συμπληρώνεις.")
                .font(.callout).fixedSize(horizontal: false, vertical: true)
            group("Επαρχίες", "map", AdChoice.districts, $selection.districts)
            group("Ηλικιακές ομάδες", "person.2", AdChoice.ages, $selection.age_bands)
            group("Ποδοσφαιρικά ενδιαφέροντα", "soccerball", AdChoice.interests, $selection.interests)
            if selection.broad {
                Label("Χωρίς πρόσθετα φίλτρα", systemImage: "person.3").font(.subheadline)
            } else {
                Text("Η στόχευση αφορά μόνο άτομα που επέλεξαν εξατομικευμένες διαφημίσεις.")
                    .font(.footnote).foregroundStyle(.secondary)
                Button("Καθαρισμός όλων των φίλτρων") { selection = AdAudience() }.frame(minHeight: 44)
            }
        }
    }
}

// Both the standalone advert and a boost use this editor. A fresh server
// preview is the only route to a request. Edits invalidate in-flight replies.
@MainActor
struct AdCampaignEditor: View {
    let token: String
    let business: UUID
    let source: AdDraft.Source
    var pageCredit: Int? = nil
    var pageRate: Int? = nil
    let send: (AdRequest) -> Void
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    // A post is outside the World response. Look up pricing only while its
    // boost form is open and retain no payments or history in this editor.
    private struct Terms {
        let rate, credit: Int
        let held: Bool
    }
    @StateObject private var terms = PageResource<Terms>()
    @State private var pricingRefresh: UUID?
    @State private var days = 7
    @State private var budget = ""
    @State private var audience = AdAudience()
    @State private var pending: UUID?
    @State private var preview: AdRequest?
    @State private var notice: String?
    @State private var confirm = false

    private var draft: AdDraft {
        AdDraft(business: business, source: source, days: days, budget: budget, audience: audience)
    }

    private var active: Bool { phase == .active && !token.isEmpty && token == account.token }
    private var rate: Int? { pageRate ?? terms.value?.rate }
    private var credit: Int? { pageCredit ?? terms.value?.credit }
    private var canEstimate: Bool {
        guard active, draft.body != nil, let rate, AdPricing.valid(rate), terms.value?.held != true,
              let cap = BusinessAmount.cents(budget) else { return false }
        return cap >= rate
    }

    private func readTerms() async throws -> PageSnapshot<Terms> {
        let result = try await AdWallet.load(token: token, business: business)
        let wallet = result.value
        return PageSnapshot(value: Terms(rate: wallet.unit_cost_cents, credit: wallet.available_cents, held: wallet.funds_held),
                            until: result.until)
    }

    private var title: String {
        if case .post = source { return "Αίτημα προώθησης" }
        return "Αίτημα διαφήμισης"
    }
    private var duration: String { days == 1 ? "1 ημέρα" : "\(days) ημέρες" }
    private var ready: AdRequest? {
        guard canEstimate, let preview, preview.funding.unitCost == rate,
              preview.valid(for: token, draft: draft) else { return nil }
        return preview
    }

    private func invalidate(_ message: String? = nil) {
        pending = nil
        preview = nil
        confirm = false
        notice = message
    }

    private func forecast() async {
        guard let ticket = pending, canEstimate, !Task.isCancelled else { return }
        let input = draft
        do {
            let response = try await AdRequest.forecast(token: token, draft: input)
            guard !Task.isCancelled, active, ticket == pending, input == draft else { return }
            pending = nil
            if let response {
                guard response.funding.unitCost == rate else {
                    invalidate("Η τιμή ανά εμφάνιση άλλαξε. Έλεγξε τη νέα τιμή και υπολόγισε ξανά την απήχηση.")
                    if pageRate == nil { pricingRefresh = UUID() }
                    return
                }
                preview = response
                UIAccessibility.post(notification: .announcement, argument: summary(response))
            } else {
                notice = "Το κοινό είναι πολύ μικρό για ασφαλή εκτίμηση. Πρόσθεσε επιλογές στην ίδια κατηγορία ή αφαίρεσε φίλτρα και δοκίμασε ξανά."
            }
        } catch {
            guard !Task.isCancelled, active, ticket == pending, input == draft else { return }
            pending = nil
            switch error {
            case ClientFailure.invalidSession:
                NotificationCenter.default.post(name: lostSession, object: nil)
            case ClientFailure.limited:
                notice = "Έφτασες το όριο εκτιμήσεων. Περίμενε λίγο και δοκίμασε ξανά."
            case ClientFailure.conflict, ClientFailure.invalidInput:
                notice = "Η εκτίμηση δεν είναι πλέον διαθέσιμη. Έλεγξε την τιμή και τον προϋπολογισμό και υπολόγισε ξανά."
                if pageRate == nil { pricingRefresh = UUID() }
            default: notice = communityNotice(error)
            }
        }
    }

    private func summary(_ result: AdRequest) -> String {
        if let range = result.range { return "Εκτιμώμενη απήχηση · \(range) διαφορετικά άτομα" }
        return "Δεν υπάρχουν αρκετά δεδομένα για εκτίμηση. Μπορείς να συνεχίσεις χωρίς φίλτρα κοινού."
    }

    @ViewBuilder private var estimate: some View {
        if pending != nil {
            ProgressView("Υπολογισμός απήχησης…").frame(minHeight: 44)
        } else {
            Button {
                guard canEstimate, pending == nil else { return }
                invalidate()
                pending = UUID()
                UIAccessibility.post(notification: .announcement, argument: "Υπολογισμός απήχησης")
            } label: {
                Label(ready == nil ? "Υπολογισμός απήχησης" : "Νέος υπολογισμός", systemImage: "chart.bar")
                    .frame(minHeight: 44)
            }
            .buttonStyle(.bordered)
            .disabled(!canEstimate)
        }
        if let notice { Text(notice).font(.callout).foregroundStyle(gold) }
        if let ready {
            VStack(alignment: .leading, spacing: 6) {
                Text(summary(ready)).font(.headline).foregroundStyle(gold)
                if let cents = BusinessAmount.cents(ready.draft.budget) {
                    Text("\(BusinessAmount.euros(cents)) συνολικά · \(duration)").font(.subheadline.bold())
                }
                Text(ready.draft.audience.summary)
                Divider()
                AdPreviewFunding(plan: ready.funding, editing: false)
                Text(ready.funding.explanation)
                Text("Η πραγματική απήχηση εξαρτάται από τη δραστηριότητα και τις άλλες διαφημίσεις. Δεν είναι εγγυημένη.")
                Text("Ισχύει έως \(WorldText.date(ready.expires))").foregroundStyle(.secondary)
            }
            .font(.footnote).padding(12)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(gold.opacity(0.10), in: RoundedRectangle(cornerRadius: 12))
            .accessibilityElement(children: .combine)
        }
        Button(title) { confirm = ready != nil }
            .buttonStyle(.borderedProminent).frame(minHeight: 44)
            .disabled(ready == nil)
    }

    var body: some View {
        if let pageRate {
            if AdPricing.valid(pageRate) { form }
            else { Text("Η τιμή ανά εμφάνιση δεν είναι διαθέσιμη. Ανανέωσε τη σελίδα.") }
        } else {
            VStack(alignment: .leading, spacing: 8) {
                if let pricing = terms.value {
                    if pricing.held {
                        PageAdCredit(cents: pricing.credit, held: true)
                    } else { form }
                } else if let notice = terms.notice {
                    Text(notice).font(.callout).foregroundStyle(gold)
                    Button("Ανανέωση τιμής") { Task { await terms.run(readTerms) } }.frame(minHeight: 44)
                } else {
                    ProgressView("Ενημέρωση τιμής…")
                }
            }
            .task(id: pricingRefresh) {
                guard pricingRefresh != nil, active else { return }
                await terms.run(readTerms)
            }
            .modifier(FreshPage(data: terms, token: token, read: readTerms))
        }
    }

    private var form: some View {
        VStack(alignment: .leading, spacing: 12) {
            Stepper("Ημέρες · \(days)", value: $days, in: 1...90)
            if let rate {
                LabeledContent("Τιμή ανά εμφάνιση", value: BusinessAmount.euros(rate)).font(.headline)
                if let credit {
                    LabeledContent("Διαθέσιμη πίστωση", value: BusinessAmount.euros(credit)).font(.subheadline)
                }
            }
            BusinessBudgetEditor(raw: $budget)
            if let rate, let cap = BusinessAmount.cents(budget), cap < rate {
                Text("Για μία εμφάνιση χρειάζεσαι τουλάχιστον \(BusinessAmount.euros(rate)).")
                    .font(.footnote).foregroundStyle(gold)
            }
            Text("Η πίστωση της σελίδας καλύπτει πρώτα το αίτημα. Η προβολή απαιτεί έγκριση.")
                .font(.footnote).foregroundStyle(.secondary)
            Divider()
            AdAudienceEditor(selection: $audience)
            Divider()
            Text("Απήχηση για όλη τη διάρκεια").font(.headline).accessibilityAddTraits(.isHeader)
            if draft.body == nil {
                Text("Συμπλήρωσε τα στοιχεία της διαφήμισης και τον προϋπολογισμό για να δεις εκτίμηση.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
            estimate
        }
        .buttonStyle(.borderless)
        .fixedSize(horizontal: false, vertical: true)
        .padding(.vertical, 6)
        .task(id: pending) { await forecast() }
        .task(id: preview?.deadline) {
            guard let deadline = preview?.deadline else { return }
            do { try await ContinuousClock().sleep(until: deadline) } catch { return }
            guard !Task.isCancelled, deadline == preview?.deadline else { return }
            invalidate("Η εκτίμηση έληξε. Υπολόγισε ξανά την απήχηση.")
        }
        .onChange(of: draft) { _, _ in invalidate() }
        .onChange(of: rate) { _, _ in
            invalidate("Η τιμή ανά εμφάνιση άλλαξε. Έλεγξε τη νέα τιμή και υπολόγισε ξανά την απήχηση.")
        }
        .onChange(of: credit) { _, _ in
            if preview != nil || pending != nil { invalidate("Η πίστωση άλλαξε. Υπολόγισε ξανά την απήχηση.") }
        }
        .onChange(of: active) { _, visible in if !visible { invalidate() } }
        .onChange(of: token) { _, _ in invalidate() }
        .onDisappear { invalidate() }
        .onChange(of: notice) { _, value in
            if active, let value { UIAccessibility.post(notification: .announcement, argument: value) }
        }
        .alert("Υποβολή αιτήματος διαφήμισης;", isPresented: $confirm) {
            Button("Υποβολή") {
                guard let request = ready else {
                    invalidate("Υπολόγισε ξανά την απήχηση πριν από την υποβολή.")
                    return
                }
                invalidate()
                send(request)
            }
            Button("Ακύρωση", role: .cancel) {}
        } message: {
            if let ready, let cents = BusinessAmount.cents(budget) {
                Text("\(duration) · \(BusinessAmount.euros(cents)) συνολικά\n\(BusinessAmount.euros(ready.funding.unitCost)) ανά εμφάνιση με την αποδοχή του αιτήματος\n\(audience.summary)\n\(summary(ready))\nΑπό πίστωση σελίδας · \(BusinessAmount.euros(ready.funding.credit))\n\(ready.funding.explanation) Η υποβολή δεν χρεώνει κάρτα.")
            }
        }
    }
}
