import SwiftUI

enum BusinessDestination: Hashable {
    case posts(UUID)
    case insights(UUID)
    case ad(UUID, UUID, String)
    case wallet(UUID, String)

    @MainActor @ViewBuilder func screen(token: String) -> some View {
        switch self {
        case .posts(let id): BusinessPosts(token: token, business: id).id(id)
        case .insights(let id): BusinessInsights(token: token, business: id).id(id)
        case .ad(let page, let campaign, let name):
            AdManagement(token: token, business: page, campaign: campaign, pageName: name).id(campaign)
        case .wallet(let page, let name):
            AdWalletScreen(token: token, business: page, name: name).id(page)
        }
    }
}

struct BusinessPaging: View {
    let offset: Int
    let next: Int?
    let move: (Int) -> Void

    var body: some View {
        if offset > 0 || next != nil {
            Section("Σελίδα \(offset / 20 + 1)") {
                if offset > 0 { Button("Προηγούμενη σελίδα") { move(max(0, offset - 20)) }.frame(minHeight: 44) }
                if let next { Button("Επόμενη σελίδα") { move(next) }.frame(minHeight: 44) }
            }
        }
    }
}

private struct PerformanceCounts: View {
    let counts: BusinessMetrics
    let spend: Int

    private func count(_ title: String, _ amount: Int) -> some View {
        LabeledContent(title) { Text(amount, format: .number).monospacedDigit().foregroundStyle(.primary) }
    }

    var body: some View {
        Group {
            count("Επισκέψεις", counts.visits)
            count("Μοναδικοί θεατές", counts.reach)
            count("Εμφανίσεις", counts.impressions)
            count("Κλικ", counts.clicks)
            LabeledContent("Κλικ ανά εμφάνιση") { Text(counts.clickRate).monospacedDigit() }
            count("Μου αρέσει", counts.likes)
            count("Σχόλια", counts.comments)
        }
        Group {
            count("Αποθηκεύσεις", counts.saves)
            count("Αναδημοσιεύσεις", counts.reposts)
            count("Κοινοποιήσεις", counts.shares)
            count("Νέες ακολουθήσεις", counts.follows)
            count("Διακοπές ακολούθησης", counts.unfollows)
            count("Αποστολές σε ροή και χάρτη", counts.served)
            LabeledContent("Επαληθευμένη δαπάνη") {
                Text(BusinessAmount.euros(spend)).font(.headline).foregroundStyle(gold)
            }
        }
    }
}

private struct PerformanceEntry: View {
    let row: BusinessReport.Entry

    var body: some View {
        DisclosureGroup {
            PerformanceCounts(counts: row.metrics, spend: row.spend_cents)
        } label: {
            VStack(alignment: .leading, spacing: 6) {
                Text("\(row.category) · \(row.status)").font(.subheadline).foregroundStyle(.secondary)
                if !row.label.isEmpty { Text(row.label).font(.headline).lineLimit(4) }
                Text("\(row.metrics.impressions) εμφανίσεις · \(row.metrics.clicks) κλικ")
                    .font(.subheadline.monospacedDigit()).foregroundStyle(gold)
                if row.spend_cents > 0 { Text(BusinessAmount.euros(row.spend_cents)).font(.subheadline) }
            }.frame(minHeight: 44).padding(.vertical, 6)
        }
    }
}

@MainActor
struct BusinessInsights: View {
    let token: String
    let business: UUID
    @State private var days = 30
    @State private var offset = 0
    @State private var destination: BusinessDestination?

    var body: some View {
        VStack(spacing: 0) {
            Picker("Περίοδος", selection: Binding(get: { days }, set: { days = $0; offset = 0 })) {
                Text("7 ημέρες").tag(7)
                Text("30 ημέρες").tag(30)
                Text("90 ημέρες").tag(90)
                Text("Από την αρχή").tag(0)
            }.pickerStyle(.menu).frame(minHeight: 44)
            BusinessReportList(token: token, business: business, days: days, offset: offset,
                               move: { offset = $0 }, manage: { destination = $0 })
                .id("\(business)/\(days)/\(offset)")
        }
        .navigationTitle("Στατιστικά")
        .navigationDestination(item: $destination) { $0.screen(token: token) }
    }
}

@MainActor
private struct BusinessReportList: View {
    let token: String
    let business: UUID
    let days, offset: Int
    let move: (Int) -> Void
    let manage: (BusinessDestination) -> Void
    @StateObject private var data = PageResource<BusinessReport>()

    private func read() async throws -> PageSnapshot<BusinessReport> {
        try await BusinessReport.load(token: token, business: business, days: days, offset: offset)
    }

    private func entries(_ title: String, _ rows: [BusinessReport.Entry], pageName: String) -> some View {
        Section(title) {
            if rows.isEmpty { Text("Δεν υπάρχουν στοιχεία σε αυτή τη σελίδα.").foregroundStyle(.secondary) }
            ForEach(rows) { row in
                PerformanceEntry(row: row)
                if row.kind == "ad" || row.kind == "boost" {
                    Button { manage(.ad(business, row.id, pageName)) } label: {
                        Label("Συνολική απόδοση και διαχείριση", systemImage: "chart.bar.xaxis")
                            .frame(minHeight: 44)
                    }
                    .accessibilityHint(Text(row.label))
                }
            }
        }
    }

    var body: some View {
        List {
            if data.busy { ProgressView("Ενημέρωση στατιστικών…") }
            if let notice = data.notice { Text(notice).foregroundStyle(gold) }
            if let report = data.value {
                Section {
                    Text(report.name).font(.title2.bold())
                    WalletButton { manage(.wallet(business, report.name)) }
                    LabeledContent("Ακόλουθοι τώρα") { Text(report.followers, format: .number).monospacedDigit() }
                } footer: {
                    Text("Οι αποστολές μετρούν διαφημίσεις που έφτασαν στην εφαρμογή. Οι εμφανίσεις μετρούν προβολές στην οθόνη. Οι αλληλεπιδράσεις μετρούν από τη σύνδεση της ανάρτησης με τη σελίδα.")
                }
                Section {
                    PerformanceCounts(counts: report.totals, spend: report.totals.spend_cents)
                } header: {
                    Text("Σύνολα περιόδου")
                } footer: {
                    Text("Στις νέες διαφημίσεις η δαπάνη προκύπτει από τις επιβεβαιωμένες εμφανίσεις. Οι παλαιότερες διαφημίσεις και οι καταχωρίσεις χάρτη διατηρούν τη σταθερή τιμή τους.")
                }
                entries("Αναρτήσεις", report.posts, pageName: report.name)
                entries("Διαφημίσεις και προωθήσεις", report.ads, pageName: report.name)
                BusinessPaging(offset: offset, next: report.next_offset, move: move)
            } else if !data.busy {
                Button("Δοκίμασε ξανά") { Task { await data.run(read) } }.frame(minHeight: 44)
                if offset > 0 { Button("Πρώτη σελίδα") { move(0) } }
            }
        }
        .refreshable { await data.run(read) }
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}
