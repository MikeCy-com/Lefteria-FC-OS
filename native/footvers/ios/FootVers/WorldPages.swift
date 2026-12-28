import SwiftUI

struct WorldPages: View {
    @ObservedObject var store: WorldStore
    let world: WorldSnapshot

    var body: some View {
        let now = world.clock.now
        let mine = world.businesses.filter(\.mine)
        let adverts = world.adverts(at: now)
        return Form {
            if world.canCreateBusiness {
                NewWorldPage(store: store)
            } else {
                BusinessEligibilityNotice()
            }
            if mine.isEmpty { Text("Δεν έχεις καταχωρίσει επιχείρηση.") }
            if mine.contains(where: { $0.state == "approved" }) {
                Text("Η ορατότητα στον κατάλογο ρυθμίζεται από το προφίλ σου, στις «Ομάδες και επιχειρήσεις».").font(.callout)
            }
            ForEach(mine) { page in
                WorldOwnerPage(store: store, world: world, page: page)
            }
            if !adverts.isEmpty {
                Section("Χορηγούμενες διαφημίσεις") {
                    ForEach(adverts) { page in
                        if let campaign = page.live("ad", at: now) {
                            VStack(alignment: .leading, spacing: 8) {
                                Label("Διαφήμιση · \(page.kind)", systemImage: "megaphone.fill")
                                    .font(.caption.bold()).foregroundStyle(gold)
                                Text(page.name).font(.title2.bold())
                                Text(campaign.copy)
                                Text(page.address).font(.callout).foregroundStyle(.secondary)
                                Text(page.description).font(.footnote)
                                WorldPageLink(store: store, page: page, campaign: campaign)
                                // Ad-only businesses must never become map pins or meeting targets.
                                if world.meetingsEnabled, page.live("listing", at: now) != nil {
                                    Button("Συνάντηση εδώ") { store.select(.meet, venue: page.id) }
                                        .buttonStyle(.borderless).frame(minHeight: 44)
                                }
                            }.padding(.vertical, 8)
                            .modifier(BusinessExposure(token: store.token, signal: page.exposure(campaign),
                                                      until: world.exposureDeadline(campaign)))
                        }
                    }
                }
            }
        }
        .businessViewport()
        .pickerStyle(.menu)
        .disabled(store.busy)
        .scrollDismissesKeyboard(.interactively)
        .refreshable { await store.refresh() }
    }
}

private struct NewWorldPage: View {
    @ObservedObject var store: WorldStore
    @State private var draft = BusinessDraft()
    @State private var expanded = false
    @State private var confirm = false
    @State private var id = UUID()

    private struct BusinessDraft: Equatable {
        var name = ""
        var address = ""
        var details = ""
        var category = "cafe"
        var lat = ""
        var lon = ""

        private func coordinate(_ input: String) -> Double? {
            let value = input.trimmed.replacingOccurrences(of: ",", with: ".")
            guard value.range(of: #"^-?[0-9]{1,3}(\.[0-9]{1,10})?$"#, options: .regularExpression) != nil else { return nil }
            return Double(value)
        }
        var point: WorldPoint? { WorldPoint(coordinate(lat), coordinate(lon)) }
        var valid: Bool {
            WorldText.valid(name, 2, 80) && WorldText.valid(address, 3, 180) &&
                WorldText.valid(details, 1, 400) && WorldText.categories[category] != nil && point != nil
        }
    }

    private func send() async {
        let request = draft
        guard request.valid, let point = request.point else { return }
        let done = await store.write(.business, success: "Η σελίδα υποβλήθηκε για έλεγχο.") { latest in
            guard latest.canCreateBusiness else { return nil }
            return ["id": id.uuidString.lowercased(), "name": request.name.trimmed, "category": request.category,
                    "address": request.address.trimmed, "description": request.details.trimmed,
                    "latitude": point.latitude, "longitude": point.longitude]
        }
        if done { expanded = false; draft = BusinessDraft(); id = UUID() }
    }

    var body: some View {
        Section {
            DisclosureGroup(isExpanded: $expanded) {
                Text("Δώσε μόνο δημόσια στοιχεία. Μετά την έγκριση επιλέγεις αν θα εμφανίζεται στον κατάλογο. Η επαγγελματική σελίδα απαιτεί ενεργή πληρωμένη συνδρομή.")
                    .font(.footnote)
                TextField("Επωνυμία · 2–80 χαρακτήρες", text: $draft.name)
                Picker("Κατηγορία", selection: $draft.category) { WorldCategoryOptions() }
                TextField("Διεύθυνση · 3–180 χαρακτήρες", text: $draft.address)
                TextField("Περιγραφή · έως 400 χαρακτήρες", text: $draft.details, axis: .vertical)
                    .lineLimit(2...5)
                Text("Συντεταγμένες του καταστήματος σε δεκαδικές μοίρες").font(.callout.bold())
                TextField("Πλάτος · −90 έως 90", text: $draft.lat).keyboardType(.numbersAndPunctuation)
                TextField("Μήκος · −180 έως 180", text: $draft.lon).keyboardType(.numbersAndPunctuation)
                if !draft.lat.isEmpty && !draft.lon.isEmpty && draft.point == nil {
                    Text("Έλεγξε τις συντεταγμένες του δημόσιου χώρου.").font(.footnote).foregroundStyle(gold)
                }
                Button("Υποβολή για έλεγχο") { confirm = true }.disabled(!draft.valid)
            } label: {
                Label("Νέα επαγγελματική σελίδα", systemImage: "storefront").frame(minHeight: 44)
            }
            .onChange(of: draft) { _, _ in id = UUID() }
            .alert("Υποβολή της επιχείρησης;", isPresented: $confirm) {
                Button("Υποβολή") { Task { await send() } }
                Button("Πίσω", role: .cancel) {}
            } message: {
                Text("\(draft.name.trimmed) · \(draft.address.trimmed)\n\(draft.lat)°, \(draft.lon)°\nΗ υποβολή δεν επιφέρει χρέωση.")
            }
        } header: {
            Text("Οι επιχειρήσεις μου")
        }
    }
}

private struct WorldOwnerPage: View {
    @ObservedObject var store: WorldStore
    let world: WorldSnapshot
    let page: WorldBusiness
    @State private var removal: Removal?

    private struct Removal: Identifiable {
        let id: UUID
        let revision: Int
        let target: String
        let title: String
        let cancelsMeetings: Bool
        var metered = false
    }

    private func withdraw(_ request: Removal) async {
        _ = await store.write(.withdraw, success: "Η απόσυρση επιβεβαιώθηκε.") { latest in
            guard let owned = latest.businesses.first(where: { $0.id == page.id && $0.mine }) else { return nil }
            switch request.target {
            case "business":
                guard owned.id == request.id, owned.revision == request.revision,
                      ["pending", "approved"].contains(owned.state) else { return nil }
            case "campaign":
                guard owned.state == "approved", owned.campaigns.contains(where: {
                    $0.id == request.id && $0.revision == request.revision && $0.open(at: latest.clock.now)
                }) else { return nil }
            default: return nil
            }
            return ["id": request.id.uuidString, "target": request.target, "revision": request.revision]
        }
    }

    private func status(_ campaign: WorldCampaign) -> String {
        if campaign.state == "active" && !campaign.open(at: world.clock.now) { return "expired" }
        guard campaign.kind == "ad", campaign.state == "active" else { return campaign.state }
        if campaign.paused { return "paused" }
        if campaign.metered {
            if page.funds_held == true { return "held" }
            if let reserve = campaign.reserved_cents, let rate = campaign.unit_cost_cents, reserve < rate {
                return campaign.funding_due_cents == 0 ? "exhausted" : "unfunded"
            }
        }
        return campaign.sponsored && world.deliveryCurrent && world.ads ? "active" : "held"
    }

    @ViewBuilder private func funding(_ campaign: WorldCampaign, key: String) -> some View {
        if campaign.metered {
            if let spent = campaign.spend_cents, let reserve = campaign.reserved_cents,
               let due = campaign.funding_due_cents, min(spent, reserve, due) >= 0 {
                AdSpendingLines(spent: spent, reserved: reserve, due: due,
                                awaitingApproval: campaign.funding_received == true)
                    .font(.subheadline)
                if let rate = campaign.unit_cost_cents, AdPricing.valid(rate) {
                    Text("Σταθερή τιμή ανά εμφάνιση · \(BusinessAmount.euros(rate))").font(.footnote)
                    if campaign.state == "active", campaign.open(at: world.clock.now),
                       let remainder = AdPricing.remainder(cap: campaign.budget_cents, spent: spent,
                                                          reserve: reserve, due: due, unit: rate) {
                        ReleasedAdCredit(amount: remainder)
                    }
                }
                if due > 0 && campaign.funding_received != true {
                    Text("Άνοιξε τη διαχείριση για να ελέγξεις αν μπορείς να καλύψεις τη διαφορά με πίστωση της σελίδας.")
                        .font(.footnote).foregroundStyle(.secondary)
                }
            } else {
                Text("Ανανέωσε για να ελέγξεις τα ποσά της διαφήμισης.").font(.footnote)
            }
        } else {
            if let amount = campaign.amount_cents, (1...10_000_000).contains(amount) {
                Text("Ποσό προσφοράς · \(BusinessAmount.euros(amount))").font(.headline)
            }
            if key == "quoted" {
                Text("Η τιμή καλύπτει όλη τη διάρκεια. Η προβολή ξεκινά μόνο αφού επαληθευτεί η εξόφληση αυτής της προσφοράς. Δεν γίνεται χρέωση στην εφαρμογή.")
                    .font(.footnote)
            }
        }
        if key == "quoted" || (campaign.metered && campaign.open(at: world.clock.now) &&
            (campaign.funding_due_cents ?? 0) > 0 && key != "pending") {
            Text("Κωδικός αιτήματος · Έκδοση \(campaign.revision)").font(.caption.bold())
            Text(verbatim: campaign.id.uuidString.lowercased()).font(.caption.monospaced()).textSelection(.enabled)
        }
    }

    private func placement(_ campaign: WorldCampaign) -> some View {
        let open = campaign.open(at: world.clock.now)
        let key = status(campaign)
        return VStack(alignment: .leading, spacing: 6) {
            Text(campaign.post_id == nil ? WorldText.placement(campaign.kind) : "Προώθηση ανάρτησης").font(.headline)
            if let budget = campaign.budget_cents, (1...10_000_000).contains(budget) {
                Text("Προϋπολογισμός · \(BusinessAmount.euros(budget))").font(.callout)
            }
            Text(campaign.copy)
            if campaign.kind == "ad" {
                Label(campaign.audience?.summary ?? "Χωρίς φίλτρα κοινού", systemImage: "person.3")
                    .font(.callout).fixedSize(horizontal: false, vertical: true)
            }
            let headline = campaign.metered && key == "quoted" ? "Σε αναμονή χρηματοδότησης" : WorldText.state(key)
            let awaitingApproval = campaign.funding_received == true && (key == "quoted" || key == "unfunded")
            let status = key == "paused" ? "Σε παύση από εσένα" : (awaitingApproval ? "Σε αναμονή έγκρισης" : headline)
            let duration = campaign.days == 1 ? "1 ημέρα" : "\(campaign.days) ημέρες"
            Text("\(status) · \(duration)").font(.subheadline).foregroundStyle(gold)
            funding(campaign, key: key)
            if let expiry = campaign.expires_at {
                Text("Λήξη · \(WorldText.date(expiry))").font(.footnote)
            }
            if key == "active" && (!campaign.sponsored || !world.deliveryCurrent) {
                Text("Η προβολή είναι προσωρινά εκτός δημοσίευσης.").font(.footnote)
            }
            if campaign.kind == "ad" {
                Button { store.destination = .ad(page.id, campaign.id, page.name) } label: {
                    Label("Απόδοση και διαχείριση", systemImage: "chart.bar.xaxis")
                        .frame(minHeight: 44)
                }.buttonStyle(.bordered)
            }
            // Keep the legacy withdrawal available when the paid entitlement has lapsed.
            if page.state == "approved" && open && (campaign.kind == "listing" || !world.canCreateBusiness) {
                Button(campaign.kind == "ad" ? "Οριστική διακοπή" : "Απόσυρση προβολής", role: .destructive) {
                    removal = Removal(id: campaign.id, revision: campaign.revision, target: "campaign",
                                      title: WorldText.placement(campaign.kind),
                                      cancelsMeetings: campaign.kind == "listing" && key == "active",
                                      metered: campaign.metered)
                }.buttonStyle(.borderless).frame(minHeight: 44)
            }
        }.padding(.vertical, 8)
    }

    var body: some View {
        Section {
            VStack(alignment: .leading, spacing: 4) {
                Text(page.name).font(.title3.bold())
                Text(page.address).font(.subheadline)
                Text(page.description)
                Text(WorldText.state(page.state)).foregroundStyle(gold)
            }
            if let available = page.available_cents, available >= 0 {
                PageAdCredit(cents: available, held: page.funds_held == true)
            } else if page.funds_held == true {
                Text("Η πίστωση της σελίδας δεν είναι διαθέσιμη μέχρι να ολοκληρωθεί ο έλεγχος.")
            }
            WalletButton { store.destination = .wallet(page.id, page.name) }
            Button { store.destination = .insights(page.id) } label: {
                Label("Στατιστικά σελίδας", systemImage: "chart.bar").frame(minHeight: 44)
            }
            if page.state == "approved" {
                Button { store.destination = .posts(page.id) } label: {
                    Label("Αναρτήσεις σελίδας", systemImage: "rectangle.stack").frame(minHeight: 44)
                }
            }
            ForEach(page.campaigns) { placement($0) }
            if page.state == "approved" && world.canCreateBusiness {
                NewWorldCampaign(store: store, world: world, page: page)
            }
            if ["approved", "pending"].contains(page.state) {
                Button("Απόσυρση σελίδας", role: .destructive) {
                    removal = Removal(id: page.id, revision: page.revision, target: "business",
                                      title: page.name, cancelsMeetings: true)
                }
            }
        } header: {
            Text("Δική μου σελίδα · \(page.kind)")
        }
        .alert(item: $removal) { change in
            let warning: String
            if change.metered {
                warning = "Η διακοπή είναι οριστική. Το αχρησιμοποίητο ποσό αποδεσμεύεται ως πίστωση διαφήμισης μόνο για την ίδια σελίδα. Δεν γίνεται επιστροφή χρημάτων."
            } else if change.cancelsMeetings {
                warning = "Η απόσυρση ακυρώνει και τις επόμενες συναντήσεις στον χώρο. Δεν γίνεται αυτόματη επιστροφή χρημάτων."
            } else {
                warning = "Η ενέργεια είναι οριστική. Δεν γίνεται αυτόματη επιστροφή χρημάτων."
            }
            return Alert(title: Text("Απόσυρση · \(change.title);"), message: Text(warning),
                         primaryButton: .destructive(Text("Απόσυρση")) { Task { await withdraw(change) } },
                         secondaryButton: .cancel(Text("Πίσω")))
        }
    }
}

private struct NewWorldCampaign: View {
    @ObservedObject var store: WorldStore
    let world: WorldSnapshot
    let page: WorldBusiness
    @State private var selection = ""
    @State private var days = 7
    @State private var copy = ""
    @State private var id = UUID()
    @State private var expanded = false

    private var kinds: [String] {
        ["listing", "ad"].filter { kind in
            world.supports(kind) && (kind != "ad" || page.funds_held != true) &&
                !page.campaigns.contains { $0.kind == kind && $0.open(at: world.clock.now) }
        }
    }

    private func send(_ ad: AdRequest? = nil) async {
        let kind = ad == nil ? "listing" : "ad"
        let success = ad == nil ? "Το αίτημα προσφοράς καταχωρίστηκε." : "Η διαφήμιση υποβλήθηκε για έγκριση."
        let done = await store.write(.campaign, success: success) { latest in
            guard selection == kind,
                  let owned = latest.businesses.first(where: { $0.id == page.id && $0.mine && $0.state == "approved" }),
                  latest.supports(kind), !owned.campaigns.contains(where: { $0.kind == kind && $0.open(at: latest.clock.now) }),
                  WorldText.valid(copy, 1, 200) else { return nil }
            if let ad {
                guard owned.funds_held != true, owned.available_cents == page.available_cents,
                      owned.unit_cost_cents == nil || owned.unit_cost_cents == ad.funding.unitCost else { return nil }
                return ad.body(token: store.token, business: owned.id, source: .copy(copy))
            }
            guard (1...90).contains(days) else { return nil }
            return ["id": id.uuidString.lowercased(), "business_id": page.id.uuidString.lowercased(),
                    "kind": kind, "copy": copy.trimmed, "days": days]
        }
        if done { copy = ""; days = 7; id = UUID(); selection = ""; expanded = false }
    }

    var body: some View {
        if !kinds.isEmpty {
            DisclosureGroup("Αίτημα προσφοράς", isExpanded: $expanded) {
                Picker("Προβολή", selection: $selection) {
                    Text("Επίλεξε").tag("")
                    ForEach(kinds, id: \.self) { key in Text(WorldText.placement(key)).tag(key) }
                }
                TextField("Κείμενο έως 200 χαρακτήρες", text: $copy, axis: .vertical).lineLimit(2...4)
                if selection == "ad", kinds.contains("ad") {
                    AdCampaignEditor(token: store.token, business: page.id, source: .copy(copy),
                                     pageCredit: page.available_cents, pageRate: page.unit_cost_cents) { ad in
                        Task { await send(ad) }
                    }
                } else if selection == "listing", kinds.contains("listing") {
                    Stepper("Ημέρες · \(days)", value: $days, in: 1...90)
                    Text("Το αίτημα δεν αποτελεί πληρωμή.").font(.footnote)
                    Button("Ζήτησε προσφορά") { Task { await send() } }
                        .disabled(!WorldText.valid(copy, 1, 200))
                }
            }
            .onChange(of: selection) { _, _ in id = UUID() }
            .onChange(of: days) { _, _ in id = UUID() }
            .onChange(of: copy) { _, _ in id = UUID() }
        }
    }
}
