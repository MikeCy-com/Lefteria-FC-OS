import SwiftUI

@MainActor
struct WorldMap: View {
    @ObservedObject var store: WorldStore
    @ObservedObject var live: WorldPresence
    let world: WorldSnapshot
    @State private var selected: UUID?
    @State private var filter = ""
    @State private var query = ""
    @State private var blocking: WorldFriend?
    @State private var lens = CityLens()
    @State private var overview = false
    @State private var watching: UUID?

    private var venues: [WorldBusiness] {
        world.venues(at: world.clock.now).filter { venue in
            (filter.isEmpty || filter == venue.category) &&
            (query.trimmed.isEmpty || venue.name.localizedCaseInsensitiveContains(query.trimmed) ||
                venue.address.localizedCaseInsensitiveContains(query.trimmed))
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            if live.starting || live.sharing {
                ActiveWorldMap(live: live) { friend in
                    // Privacy takes effect on the first tap, before any network round trip.
                    live.end("Η κοινοποίηση σταμάτησε στη συσκευή.")
                    blocking = friend
                }
            } else {
                directory
            }
        }
        .onDisappear { live.end() }
        .alert(item: $blocking) { friend in
            Alert(title: Text("Αποκλεισμός χρήστη;"),
                  message: Text("\(friend.label)\nΗ κοινοποίηση έχει ήδη σταματήσει. Ο αποκλεισμός θα διακόψει και την επικοινωνία."),
                  primaryButton: .destructive(Text("Αποκλεισμός")) { Task { await store.block(friend) } },
                  secondaryButton: .cancel(Text("Πίσω")))
        }
    }

    private var directory: some View {
        ScrollViewReader { proxy in listings(proxy) }
    }

    private func view(_ id: UUID, using proxy: ScrollViewProxy) {
        guard store.foreground, !live.sharing, !live.starting, let latest = store.snapshot,
              let venue = latest.venues(at: latest.clock.now).first(where: { $0.id == id }),
              venues.contains(where: { $0.id == id && $0.revision == venue.revision }) else { return }
        selected = id
        if let source = venue.point?.city {
            lens.east = source.east
            lens.north = source.north
        }
        proxy.scrollTo("selected-venue", anchor: .top)
    }

    private func city(_ visible: [WorldBusiness], proxy: ScrollViewProxy) -> some View {
        Section {
            WorldCityMap(lens: $lens, venues: visible, selected: selected, select: { view($0, using: proxy) })
                .frame(height: 440).id("city")
                .listRowInsets(EdgeInsets())
                .listRowBackground(Color.clear)
                .listRowSeparator(.hidden)
        } header: {
            Label("Λεμεσός · Τσίρειο", systemImage: "view.3d")
                .font(.headline).foregroundStyle(gold).textCase(nil)
        } footer: {
            Text("Περιοχή 1,4 × 1,4 χλμ. · Ενδεικτικά ύψη κτιρίων. Σύρε για μετακίνηση. Με δύο δάχτυλα άλλαξε κλίμακα ή περίστρεψε τον χάρτη.")
        }
    }

    private func listings(_ proxy: ScrollViewProxy) -> some View {
        let visible = venues
        let current = visible.first { $0.id == selected } ?? visible.first
        return List {
            city(visible, proxy: proxy)
            if let note = live.note {
                Text(note).foregroundStyle(gold).font(.callout)
            }
            if world.sharingEnabled {
                WorldConsentForm(live: live, friends: world.friends)
            }
            if world.listings && world.deliveryCurrent {
                Section {
                    TextField("Όνομα ή διεύθυνση", text: $query)
                    Picker("Κατηγορία", selection: $filter) {
                        Text("Όλες").tag("")
                        WorldCategoryOptions()
                    }
                } header: {
                    Text("Χορηγούμενοι χώροι").foregroundStyle(gold)
                }
                if let current {
                    Section {
                        venueCard(current, proxy: proxy)
                    }
                    DisclosureGroup("Όλοι οι χώροι · 2D", isExpanded: $overview) {
                        if overview {
                            VenuePlot(venues: visible, selected: Binding(
                                get: { current.id },
                                set: { if let id = $0 { view(id, using: proxy) } }
                            ))
                        }
                    }
                    Section("Χώροι στον χάρτη · \(visible.count)") {
                        ForEach(visible) { venue in
                            Button { view(venue.id, using: proxy) } label: {
                                HStack {
                                    VStack(alignment: .leading, spacing: 4) {
                                        Text(venue.name).font(.headline)
                                        Text(venue.address).font(.subheadline).foregroundStyle(.secondary)
                                    }
                                    Spacer()
                                    if current.id == venue.id { Image(systemName: "checkmark.circle.fill") }
                                }.frame(minHeight: 44)
                            }
                            .accessibilityAddTraits(current.id == venue.id ? .isSelected : [])
                        }
                    }
                } else {
                    Text("Δεν βρέθηκαν ενεργές καταχωρίσεις.")
                }
            } else if world.listings {
                Text("Οι χορηγούμενοι χώροι δεν είναι διαθέσιμοι αυτή τη στιγμή.")
            } else {
                Text("Η προβολή χώρων δεν είναι ενεργή.")
            }
            Button { store.select(.scans) } label: {
                Label("Ιδιωτική σάρωση Τσιρείου · 4K", systemImage: "viewfinder")
            }
            Button("Επιχειρήσεις και διαφημίσεις") { store.select(.pages) }
        }
        .businessViewport()
        .pickerStyle(.menu)
        .onChange(of: visible.map(\.id)) { _, ids in
            if let selected, !ids.contains(selected) { self.selected = nil }
        }
        .scrollDismissesKeyboard(.interactively)
        .refreshable { await store.refresh() }
    }

    @ViewBuilder private func venueCard(_ current: WorldBusiness, proxy: ScrollViewProxy) -> some View {
        if let listing = current.live("listing", at: world.clock.now) {
            VStack(alignment: .leading, spacing: 8) {
                Text("Χορηγούμενη καταχώριση · \(current.kind)").font(.caption).foregroundStyle(gold)
                Text(current.name).font(.title2.bold())
                Text(current.address).font(.subheadline)
                Text(current.description)
                Text(listing.copy).font(.callout.bold())
                Text(String(format: "%.5f°, %.5f°", current.latitude, current.longitude))
                    .font(.caption.monospacedDigit()).foregroundStyle(.secondary)
                if current.point?.city == nil {
                    Text("Εκτός χάρτη Τσιρείου · Δες όλους τους χώρους σε 2D.").font(.caption)
                }
            }
            .modifier(BusinessExposure(token: store.token, signal: watching == nil ? current.exposure(listing) : nil,
                                       until: world.exposureDeadline(listing)))
            .id("selected-venue")
            WorldPageLink(store: store, page: current, campaign: listing)
            WorldReels(store: store, venue: current, listing: listing, watching: $watching)
                .id("\(current.id)-\(current.revision)-\(listing.id)-\(listing.revision)")
            if selected == current.id, world.ads, world.deliveryCurrent,
               let ad = current.live("ad", at: world.clock.now), ad.delivery_id != nil {
                VStack(alignment: .leading, spacing: 8) {
                    Label("Διαφήμιση · \(current.name)", systemImage: "megaphone.fill")
                        .foregroundStyle(gold).font(.caption.bold())
                    Text(ad.copy)
                    WorldPageLink(store: store, page: current, campaign: ad)
                }
                .modifier(BusinessExposure(token: store.token, signal: watching == nil ? current.exposure(ad) : nil,
                                           until: world.exposureDeadline(ad)))
            }
            if world.meetingsEnabled {
                Button { store.select(.meet, venue: current.id) } label: {
                    Label("Συνάντηση εδώ", systemImage: "calendar.badge.plus")
                        .frame(maxWidth: .infinity, minHeight: 44)
                }.buttonStyle(.borderedProminent).tint(gold).foregroundStyle(Color.black)
            }
            if let source = current.point?.city {
                Button {
                    lens.east = source.east
                    lens.north = source.north
                    lens.width = 300
                    selected = current.id
                    proxy.scrollTo("city", anchor: .top)
                } label: { Label("Εστίαση στον χάρτη", systemImage: "scope") }
            }
        }
    }
}

struct WorldCategoryOptions: View {
    var body: some View {
        ForEach(["cafe", "restaurant", "sport", "other"], id: \.self) { key in
            Text(WorldText.categories[key] ?? "Άλλο").tag(key)
        }
    }
}

struct WorldFriendOptions: View {
    let friends: [WorldFriend]
    var body: some View {
        Text("Επίλεξε φίλο").tag(nil as UUID?)
        ForEach(friends) { friend in
            Text(friend.label).tag(Optional(friend.id))
        }
    }
}

private struct WorldConsentForm: View {
    @ObservedObject var live: WorldPresence
    let friends: [WorldFriend]
    @State private var member: UUID?
    @State private var minutes = 5
    @State private var speed = false
    @State private var confirm: WorldConsent?
    @State private var showing = false


    var body: some View {
        Section {
            DisclosureGroup(isExpanded: $showing) {
                Text("Η θέση εμφανίζεται μόνο αν επιλέξετε ο ένας τον άλλο. Η κοινοποίηση σταματά μόλις φύγεις από τον χάρτη. Η τελευταία θέση λήγει σε έως 30 δευτερόλεπτα.")
                    .font(.footnote)
                if friends.isEmpty {
                    Text("Χρειάζεται αμοιβαία ακολούθηση και συναίνεση επικοινωνίας.")
                } else {
                    Picker("Προς", selection: $member) { WorldFriendOptions(friends: friends) }
                    Picker("Διάρκεια", selection: $minutes) {
                        ForEach([5, 15, 30, 60], id: \.self) { value in Text("\(value) λεπτά").tag(value) }
                    }
                    Toggle("Κοινοποίηση και της ταχύτητάς μου", isOn: $speed).tint(gold)
                    Button("Έναρξη κοινοποίησης") {
                        if let person = friends.first(where: { $0.id == member }) {
                            confirm = WorldConsent(friend: person, minutes: minutes, speed: speed)
                            speed = false
                        }
                    }.disabled(!friends.contains { $0.id == member })
                }
            } label: {
                Label("Τοποθεσία με φίλο", systemImage: "location.circle")
                    .font(.headline).frame(minHeight: 44)
            }
            .onChange(of: showing) { _, open in if !open { speed = false; member = nil } }
            .onChange(of: member) { _, _ in speed = false }
            .alert(item: $confirm) { choice in
                let subject = choice.speed ? "θέση και ταχύτητα" : "μόνο θέση"
                return Alert(title: Text("Κοινοποίηση για \(choice.minutes) λεπτά;"),
                             message: Text("Προς «\(choice.friend.label)» · \(subject), μόνο όσο ο χάρτης είναι ανοιχτός."),
                             primaryButton: .default(Text("Επιβεβαίωση")) { Task { await live.begin(choice) } },
                             secondaryButton: .cancel(Text("Ακύρωση")))
            }
        }
    }
}

private struct ActiveWorldMap: View {
    @ObservedObject var live: WorldPresence
    let block: (WorldFriend) -> Void
    @Environment(\.verticalSizeClass) private var vertical

    var body: some View {
        VStack(spacing: vertical == .compact ? 4 : 10) {
            HStack(spacing: 12) {
                Button { live.end("Η κοινοποίηση σταμάτησε στη συσκευή.") } label: {
                    Label("Διακοπή", systemImage: "stop.circle.fill")
                        .frame(maxWidth: .infinity, minHeight: 44)
                }.buttonStyle(.borderedProminent).tint(gold).foregroundStyle(.black)
                if let lease = live.lease {
                    Button("Αποκλεισμός", role: .destructive) { block(lease.consent.friend) }
                        .frame(minHeight: 44)
                }
            }.layoutPriority(1)
            if let lease = live.lease {
                let remaining = ContinuousClock().now.duration(to: lease.until).components.seconds
                let what = lease.consent.speed ? "Θέση και ταχύτητα" : "Μόνο θέση"
                Text("Προς \(lease.consent.friend.label)").font(.headline)
                Text("\(what) · \(max(0, remaining) / 60)′ \(max(0, remaining) % 60)″")
                    .font(.subheadline.monospacedDigit())
                if let pair = live.pair, pair.until > ContinuousClock().now {
                    WorldPairPlot(pair: pair)
                } else {
                    Spacer()
                    Label("Αναμονή αμοιβαίας κοινοποίησης και πρόσφατης θέσης.", systemImage: "location.circle")
                        .foregroundStyle(.secondary).multilineTextAlignment(.center)
                    Spacer()
                }
            } else {
                Spacer()
                ProgressView("Επιβεβαίωση πρόσβασης…")
                Spacer()
            }
        }
        .padding(.horizontal)
        .padding(.vertical, vertical == .compact ? 0 : 12)
        .interactiveDismissDisabled()
        .privacySensitive()
    }
}
