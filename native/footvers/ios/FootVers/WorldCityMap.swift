import SwiftUI

extension WorldPoint {
    var city: CityPoint? { CityPoint(latitude: latitude, longitude: longitude) }
}

struct CityPair: Equatable {
    let me, peer: CityPoint
    let until: ContinuousClock.Instant
    let initials: String
    let focus: PairFocus

    init?(_ pair: WorldPair, focus: PairFocus) {
        guard pair.until > ContinuousClock.now, let first = pair.me.city, let second = pair.peer.city else { return nil }
        me = first
        peer = second
        until = pair.until
        initials = pair.initials
        self.focus = focus
    }
}

struct WorldPairPins: View {
    let markers: PairMarkers
    let initials: String

    private var me: some View {
        Image(systemName: "location.north.fill").font(.system(size: 17, weight: .bold))
            .foregroundStyle(.black).frame(width: 34, height: 34)
            .background(.white, in: Circle())
            .overlay { Circle().strokeBorder(.black, lineWidth: 2) }
            .accessibilityLabel("Η θέση σου")
    }

    private var peer: some View {
        Text(initials).font(.system(size: 15, weight: .bold, design: .rounded))
            .lineLimit(1).minimumScaleFactor(0.7)
            .foregroundStyle(.black).frame(width: 36, height: 36)
            .background(gold, in: RoundedRectangle(cornerRadius: 10))
            .overlay { RoundedRectangle(cornerRadius: 10).strokeBorder(.black, lineWidth: 2) }
            .accessibilityLabel("Θέση φίλου")
    }

    var body: some View {
        ZStack {
            if let joint = markers.together {
                HStack(spacing: -4) { me; peer }
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel("Οι δύο θέσεις είναι κοντά στον χάρτη")
                    .position(joint)
            } else {
                if let location = markers.me { me.position(location) }
                if let location = markers.peer { peer.position(location) }
            }
        }.shadow(color: .black, radius: 3).allowsHitTesting(false)
    }
}

@MainActor
struct WorldCityMap: View {
    @ObservedObject var city = CityGeometry.shared
    @Binding var lens: CityLens
    var signs: [CitySign] = []
    var selected: UUID?
    var pair: CityPair?
    var select: (CitySign) -> Void = { _ in }
    var preview: CityBoardPreview?
    var viewport: CGFloat?
    var expanded = false
    var resize: (() -> Void)?
    @State private var navigating = false

    private func placements(_ size: CGSize) -> [CitySignPosition] {
        guard pair == nil else { return [] }
        var layout = CitySignLayout(size)
        var result: [CitySignPosition] = []
        let focused = signs.filter { $0.id.venue.id == selected }
        let rest = signs.filter { $0.id.venue.id != selected }
        let ordered = focused + rest.filter { $0.copy != nil } + rest.filter { $0.copy == nil }
        for sign in ordered {
            guard let base = lens.project(sign.anchor, in: size),
                  let rect = layout.place(at: base, advert: sign.copy != nil) else { continue }
            result.append(.init(sign: sign, frame: rect, selected: sign.id.venue.id == selected))
        }
        return result
    }

    private func control(_ label: String, _ symbol: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: symbol).frame(width: 44, height: 44).contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(label)
    }

    private var controls: some View {
        HStack(spacing: 0) {
            Button {
                lens.flat.toggle()
            } label: {
                Text(lens.flat ? "3D" : "2D").font(.callout.bold())
                    .frame(minWidth: 44, minHeight: 44).foregroundStyle(gold)
            }
            .buttonStyle(.plain)
            .accessibilityLabel(lens.flat ? "Τρισδιάστατος χάρτης" : "Κάτοψη")
            control("Επιστροφή στο Τσίρειο", "scope") { lens = CityLens() }
            control("Περιστροφή αριστερά", "rotate.left") { lens.rotate(-.pi / 8) }
            control("Περιστροφή δεξιά", "rotate.right") { lens.rotate(.pi / 8) }
            control("Αλλαγή κλίσης", "view.3d") {
                lens.flat = false
                lens.elevation = lens.elevation < 40 ? 47 : lens.elevation < 60 ? 72 : 32
            }
            Spacer(minLength: 0)
            control("Σμίκρυνση", "minus") { lens.zoom(0.7) }.disabled(lens.width >= 2200)
            control("Μεγέθυνση", "plus") { lens.zoom(1.43) }.disabled(lens.width <= lens.minimumWidth)
        }
        .background(Color.white.opacity(0.08))
    }

    private func position(_ size: CGSize) {
        guard let pair, pair.until > ContinuousClock.now else { return }
        lens = pair.focus.lens(me: pair.me, peer: pair.peer, in: size)
    }

    private var canvas: some View {
        GeometryReader { area in
            ZStack {
                if let mesh = city.model {
                    WorldCityScene(model: mesh, lens: $lens, navigating: $navigating)
                        .accessibilityElement(children: .ignore)
                        .accessibilityLabel("Χάρτης Τσιρείου")
                        .accessibilityHint("Σύρε για μετακίνηση. Με δύο δάχτυλα κάνε μεγέθυνση ή περιστροφή.")
                        .accessibilityAction(named: "Αριστερά") { lens.pan(right: -lens.width / 4, forward: 0) }
                        .accessibilityAction(named: "Δεξιά") { lens.pan(right: lens.width / 4, forward: 0) }
                        .accessibilityAction(named: "Εμπρός") { lens.pan(right: 0, forward: lens.width / 4) }
                        .accessibilityAction(named: "Πίσω") { lens.pan(right: 0, forward: -lens.width / 4) }
                    if let pair {
                        if pair.until > ContinuousClock.now {
                            WorldPairPins(markers: PairMarkers(
                                me: lens.project(pair.me, in: area.size),
                                peer: lens.project(pair.peer, in: area.size), in: area.size),
                                initials: pair.initials)
                        }
                    } else {
                        if let preview, let at = lens.project(preview.deck.selected.anchor, in: area.size) {
                            Circle().strokeBorder(gold, lineWidth: 3)
                                .frame(width: 20, height: 20)
                                .background(.black.opacity(0.6), in: Circle()).position(at)
                                .allowsHitTesting(false).accessibilityHidden(true)
                        }
                        ForEach(placements(area.size)) { marker in
                            WorldCitySign(placement: marker, select: select)
                                .allowsHitTesting(!navigating)
                                .accessibilityHidden(navigating)
                        }
                    }
                    VStack(spacing: 0) {
                        HStack {
                            Image(systemName: "location.north.fill")
                                .rotationEffect(.radians(-lens.bearing))
                                .frame(width: 32, height: 32)
                                .background(.black.opacity(0.8), in: Circle())
                                .accessibilityLabel("Βορράς")
                            Spacer()
                            if pair != nil {
                                control("Επαναφορά εστίασης", "scope") { position(area.size) }
                                    .background(.black.opacity(0.8), in: Circle())
                            } else if let resize {
                                control(expanded ? "Σύμπτυξη χάρτη" : "Μεγάλος χάρτης",
                                        expanded ? "arrow.down.right.and.arrow.up.left" : "arrow.up.left.and.arrow.down.right",
                                        action: resize)
                                    .background(.black.opacity(0.82), in: Circle())
                            }
                        }
                        Spacer()
                    }.padding(9)
                } else if city.failed {
                    ContentUnavailableView("Ο χάρτης δεν φορτώθηκε", systemImage: "map",
                                           description: Text("Δες τη λίστα των χώρων."))
                } else {
                    ProgressView("Φόρτωση χάρτη…")
                }
            }
            .frame(width: area.size.width, height: area.size.height)
            .onAppear { position(area.size) }
            .onChange(of: area.size) { _, size in position(size) }
            .onChange(of: pair) { old, current in
                if old?.me != current?.me || old?.peer != current?.peer || old?.focus != current?.focus {
                    position(area.size)
                }
            }
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            canvas.frame(height: viewport).clipped()
            if pair == nil {
                if let preview {
                    preview.fixedSize(horizontal: false, vertical: true).disabled(navigating)
                } else if city.model != nil {
                    Button { lens = .touchline } label: {
                        Label("Θέα από το γήπεδο", systemImage: "sportscourt")
                            .font(.subheadline.bold()).frame(maxWidth: .infinity, minHeight: 44)
                    }.buttonStyle(.plain).foregroundStyle(gold).disabled(navigating)
                }
                ViewThatFits(in: .horizontal) {
                    controls
                    ScrollView(.horizontal) { controls }
                }
            }
            HStack(spacing: 5) {
                if pair == nil, let copyright = URL(string: "https://www.openstreetmap.org/copyright") {
                    Link("© OpenStreetMap contributors · ODbL", destination: copyright)
                        .accessibilityHint("Άδεια και πηγές του χάρτη")
                } else {
                    Text("© OpenStreetMap contributors · ODbL")
                }
                Spacer(minLength: 0)
            }
            .font(.caption2).padding(.horizontal, 10).frame(minHeight: pair == nil ? 44 : 24)
            .background(Color.black.opacity(0.86))
        }
        .background(Color.white.opacity(0.05))
        .clipShape(RoundedRectangle(cornerRadius: 16))
        .task { await city.prepare() }
        .onDisappear {
            navigating = false
            if pair != nil { lens = CityLens() }
        }
    }
}
