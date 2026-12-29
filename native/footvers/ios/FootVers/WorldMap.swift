import SwiftUI

struct WorldMap: View {
    @ObservedObject var store: WorldStore
    @ObservedObject var live: WorldPresence
    let world: WorldSnapshot
    @State private var selected: UUID?
    @State private var filter = ""
    @State private var query = ""
    @State private var blocking: WorldFriend?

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
        let visible = venues
        let current = visible.first { $0.id == selected } ?? visible.first
        return List {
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
                    VenuePlot(venues: visible, selected: Binding(
                        get: { current.id },
                        set: { selected = $0 }
                    ))
                    .listRowInsets(EdgeInsets())
                    .listRowBackground(Color.clear)
                    .listRowSeparator(.hidden)
                    Section {
                        VStack(alignment: .leading, spacing: 8) {
                            Text("Χορηγούμενη καταχώριση · \(current.kind)").font(.caption).foregroundStyle(gold)
                            Text(current.name).font(.title2.bold())
                            Text(current.address).font(.subheadline)
                            Text(current.description)
                            if let ad = current.live("listing", at: world.clock.now) {
                                Text(ad.copy).font(.callout.bold())
                            }
                            Text(String(format: "%.5f°, %.5f°", current.latitude, current.longitude))
                                .font(.caption.monospacedDigit()).foregroundStyle(.secondary)
                        }
                        .modifier(BusinessExposure(token: store.token,
                            signal: current.live("listing", at: world.clock.now).flatMap { current.exposure($0) },
                            until: current.live("listing", at: world.clock.now).map { world.exposureDeadline($0) }))
                        if let campaign = current.live("listing", at: world.clock.now) {
                            WorldPageLink(store: store, page: current, campaign: campaign)
                        }
                        if world.meetingsEnabled {
                            Button { store.select(.meet, venue: current.id) } label: {
                                Label("Συνάντηση εδώ", systemImage: "calendar.badge.plus")
                                    .frame(maxWidth: .infinity, minHeight: 44)
                            }.buttonStyle(.borderedProminent).tint(gold).foregroundStyle(Color.black)
                        }
                    }
                    Section("Χώροι στον χάρτη · \(visible.count)") {
                        ForEach(visible) { venue in
                            Button { selected = venue.id } label: {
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
