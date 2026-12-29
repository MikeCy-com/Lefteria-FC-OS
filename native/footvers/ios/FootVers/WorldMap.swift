import SwiftUI

@MainActor
struct WorldMap: View {
    @ObservedObject var store: WorldStore
    @ObservedObject var live: WorldPresence
    let world: WorldSnapshot
    @State private var selected: UUID?
    @State private var activated: CitySelection?
    @State private var preview: CitySign?
    @State private var expanded = false
    @State private var filter = ""
    @State private var query = ""
    @State private var blocking: WorldFriend?
    @State private var consentChoice: WorldConsent?
    @State private var lens = CityLens()
    @State private var overview = false
    @State private var watching: UUID?

    private var mapAvailable: Bool {
        store.foreground && store.section == .map && store.destination == nil && !store.busy &&
            !live.sharing && !live.starting && blocking == nil && consentChoice == nil
    }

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
        .onDisappear { live.end(); activated = nil; preview = nil; consentChoice = nil }
        .onChange(of: world.clock.started) { _, _ in preview = nil }
        .onChange(of: mapAvailable) { _, available in
            if !available { activated = nil; preview = nil }
        }
        .alert(item: $blocking) { friend in
            Alert(title: Text("Αποκλεισμός χρήστη;"),
                  message: Text("\(friend.label)\nΗ κοινοποίηση έχει ήδη σταματήσει. Ο αποκλεισμός θα διακόψει και την επικοινωνία."),
                  primaryButton: .destructive(Text("Αποκλεισμός")) { Task { await store.block(friend) } },
                  secondaryButton: .cancel(Text("Πίσω")))
        }
    }

    private var directory: some View {
        GeometryReader { area in
            ScrollViewReader { proxy in listings(proxy, height: area.size.height) }
        }
    }

    private func view(_ id: UUID, expected: CitySelection? = nil, using proxy: ScrollViewProxy) {
        guard mapAvailable, let latest = store.snapshot,
              let venue = latest.venues(at: latest.clock.now).first(where: { $0.id == id }),
              let shown = venues.first(where: { $0.id == id }),
              let current = latest.selection(for: venue), world.selection(for: shown) == current,
              expected == nil || expected == current else { return }
        preview = nil
        selected = id
        activated = current
        watching = nil
        if let source = venue.point?.city {
            lens.east = source.east
            lens.north = source.north
        }
        proxy.scrollTo("selected-venue", anchor: .top)
    }

    private func currentBoards(_ sign: CitySign) -> CityBoards? {
        guard mapAvailable, let latest = store.snapshot, latest.clock.started == sign.issued,
              world.clock.started == sign.issued else { return nil }
        let signs = venues.compactMap { latest.sign(for: $0) }
        return CityBoards(sign, in: signs)
    }

    private func inspect(_ sign: CitySign) {
        guard let deck = currentBoards(sign) else { return }
        preview = deck.selected
        watching = nil
        lens.east = sign.anchor.east
        lens.north = sign.anchor.north
        lens.width = 300
    }

    private func panel(_ deck: CityBoards, proxy: ScrollViewProxy) -> CityBoardPreview {
        let source = deck.selected
        return CityBoardPreview(deck: deck, shift: { delta in
            guard preview == source, let next = currentBoards(source)?.step(delta) else { return }
            inspect(next)
        }, focus: {
            if preview == source { inspect(source) }
        }, open: {
            guard preview == source, currentBoards(source) != nil else { return }
            view(source.id.venue.id, expected: source.id, using: proxy)
        }, close: {
            if preview == source { preview = nil }
        })
    }

    private func city(_ visible: [WorldBusiness], proxy: ScrollViewProxy, height: CGFloat) -> some View {
        let signs = mapAvailable ? visible.compactMap { world.sign(for: $0) } : []
        let deck = preview.flatMap { CityBoards($0, in: signs) }
        let frame = expanded ? max(440, height - 12) : 440
        let resize: (() -> Void)? = height > 470 ? {
            expanded.toggle()
            proxy.scrollTo("city", anchor: .top)
        } : nil
        return Section {
            WorldCityMap(lens: $lens, signs: signs, selected: deck?.selected.id.venue.id ?? selected, select: { sign in
                guard sign.issued == store.snapshot?.clock.started, sign.until > ContinuousClock.now else { return }
                if sign.id.offer != nil { inspect(sign) }
                else { view(sign.id.venue.id, expected: sign.id, using: proxy) }
            }, preview: deck.map { panel($0, proxy: proxy) },
                viewport: max(280, frame - 88 - (deck == nil ? 0 : 140)), expanded: expanded, resize: resize)
                .id("city")
                .listRowInsets(EdgeInsets())
                .listRowBackground(Color.clear)
                .listRowSeparator(.hidden)
                .onDisappear { preview = nil }
                .onChange(of: signs) { _, current in
                    if let preview, !current.contains(preview) { self.preview = nil }
                }
        } header: {
            HStack {
                Label("Λεμεσός · Τσίρειο", systemImage: "view.3d")
                    .font(.headline).foregroundStyle(gold)
                Spacer(minLength: 0)
                if deck == nil, let first = signs.first(where: { $0.delivered(at: .now) }) {
                    Button {
                        inspect(first)
                        proxy.scrollTo("city", anchor: .top)
                    } label: {
                        ViewThatFits(in: .horizontal) {
                            Label("Διαφημίσεις", systemImage: "megaphone.fill").fixedSize()
                            Image(systemName: "megaphone.fill")
                        }.frame(minWidth: 44, minHeight: 44)
                    }.buttonStyle(.borderless)
                        .accessibilityLabel("Προεπισκόπηση διαφημίσεων στον χάρτη")
                }
            }.textCase(nil)
        } footer: {
            Text("Περιοχή 1,4 × 1,4 χλμ. · Ενδεικτικά ύψη, προσόψεις και οχήματα. Σύρε για μετακίνηση. Με δύο δάχτυλα άλλαξε κλίμακα ή περίστρεψε τον χάρτη.")
        }
    }

    private func listings(_ proxy: ScrollViewProxy, height: CGFloat) -> some View {
        let visible = venues
        let current = visible.first { $0.id == selected } ?? visible.first
        return List {
            city(visible, proxy: proxy, height: height)
            if let note = live.note {
                Text(note).foregroundStyle(gold).font(.callout)
            }
            if world.sharingEnabled {
                WorldConsentForm(live: live, friends: world.friends, confirm: $consentChoice)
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
                        venueCard(current, proxy: proxy).disabled(preview != nil)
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
            if let selected, !ids.contains(selected) { self.selected = nil; activated = nil }
        }
        .scrollDismissesKeyboard(.interactively)
        .refreshable { await store.refresh() }
    }

    @ViewBuilder private func venueCard(_ current: WorldBusiness, proxy: ScrollViewProxy) -> some View {
        if let listing = current.live("listing", at: world.clock.now),
           let target = world.selection(for: current) {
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
            .modifier(BusinessExposure(token: store.token, signal: mapAvailable && preview == nil && watching == nil ? current.exposure(listing) : nil,
                                       until: world.exposureDeadline(listing)))
            .id("selected-venue")
            WorldPageLink(store: store, page: current, campaign: listing, requiredSelection: target)
            if selected == current.id, activated == target, let offer = target.offer,
               let ad = current.live("ad", at: world.clock.now), ad.id == offer.campaign.id,
               ad.revision == offer.campaign.revision, ad.delivery_id == offer.delivery {
                VStack(alignment: .leading, spacing: 8) {
                    Label("Διαφήμιση · \(current.name)", systemImage: "megaphone.fill")
                        .foregroundStyle(gold).font(.caption.bold())
                    Text(ad.copy)
                    WorldPageLink(store: store, page: current, campaign: ad, requiredSelection: target)
                }
                .modifier(BusinessExposure(token: store.token, signal: mapAvailable && preview == nil && watching == nil ? current.exposure(ad) : nil,
                                           until: min(world.exposureDeadline(listing), world.exposureDeadline(ad))))
            }
            WorldReels(store: store, venue: current, listing: listing, watching: $watching)
                .id("\(current.id)-\(current.revision)-\(listing.id)-\(listing.revision)")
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
                    activated = nil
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
    @Binding var confirm: WorldConsent?
    @State private var member: UUID?
    @State private var minutes = 5
    @State private var speed = false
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
            .onDisappear { confirm = nil }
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
        TimelineView(.periodic(from: .now, by: 1)) { _ in
            content(at: ContinuousClock.now)
        }
    }

    private func content(at now: ContinuousClock.Instant) -> some View {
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
            if let lease = live.lease, lease.until > now {
                let remaining = now.duration(to: lease.until).components.seconds
                let what = lease.consent.speed ? "Θέση και ταχύτητα" : "Μόνο θέση"
                Text("Προς \(lease.consent.friend.label)").font(.headline).lineLimit(1)
                Text("\(what) · Απομένουν \(max(0, remaining) / 60)′ \(max(0, remaining) % 60)″")
                    .font(.subheadline.monospacedDigit())
                if let pair = live.pair, live.current(pair), let age = pair.freshness.age(at: now) {
                    WorldPairPlot(live: live, pair: pair, age: age).id(lease.id)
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
