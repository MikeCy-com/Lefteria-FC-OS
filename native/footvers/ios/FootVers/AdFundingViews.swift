import SwiftUI

// This credit belongs to the page. A stopped campaign can still lead an
// owner here to see what is available for the next approved advertisement.
struct PageAdCredit: View {
    let cents: Int
    let held: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Label(held ? "Πίστωση σελίδας υπό έλεγχο" : "Διαθέσιμη πίστωση σελίδας",
                  systemImage: held ? "lock.circle" : "wallet.pass")
                .font(.subheadline.bold()).foregroundStyle(gold)
            Text(BusinessAmount.euros(cents)).font(.title2.bold().monospacedDigit())
            if held {
                Text("Η χρήση της πίστωσης και οι νέες δαπάνες έχουν ανασταλεί μέχρι να ολοκληρωθεί ο έλεγχος.")
            } else {
                Text("Χρησιμοποιείται για διαφημίσεις και προωθήσεις μόνο αυτής της σελίδας.")
            }
        }
        .font(.footnote)
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(gold.opacity(0.10), in: RoundedRectangle(cornerRadius: 12))
        .accessibilityElement(children: .combine)
    }
}

struct AdSpendingLines: View {
    let spent, reserved, due: Int
    let awaitingApproval: Bool

    var body: some View {
        Group {
            LabeledContent("Πραγματική δαπάνη") {
                Text(BusinessAmount.euros(spent)).font(.headline).foregroundStyle(gold)
            }
            LabeledContent("Δεσμευμένο υπόλοιπο", value: BusinessAmount.euros(reserved))
            LabeledContent(awaitingApproval ? "Σε αναμονή έγκρισης" : "Επιπλέον ποσό για το όριο",
                           value: BusinessAmount.euros(due))
            if awaitingApproval {
                Text("Η ομάδα του FootVers θα ελέγξει το ποσό. Δεν χρειάζεται να πληρώσεις ξανά.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
        }
        .monospacedDigit()
    }
}

struct AdPreviewFunding: View {
    let plan: AdFundingPlan
    let editing: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            if editing {
                LabeledContent("Δαπάνη έως τώρα", value: BusinessAmount.euros(plan.spent))
            }
            LabeledContent(editing ? "Από δεσμευμένο και διαθέσιμο υπόλοιπο" : "Από πίστωση σελίδας",
                           value: BusinessAmount.euros(plan.credit))
            LabeledContent("Επιπλέον πληρωμή", value: BusinessAmount.euros(plan.due)).fontWeight(.semibold)
            Text("\(BusinessAmount.euros(plan.unitCost)) ανά επιβεβαιωμένη εμφάνιση διαφήμισης. Τα κλικ και οι άλλες ενέργειες δεν χρεώνονται χωριστά.")
                .foregroundStyle(.secondary)
        }
        .font(.footnote)
        .monospacedDigit()
        .fixedSize(horizontal: false, vertical: true)
    }
}
