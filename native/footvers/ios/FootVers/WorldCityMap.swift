import SwiftUI

extension WorldPoint {
    var city: CityPoint? { CityPoint(latitude: latitude, longitude: longitude) }
}

struct CityPair {
    let me, peer: CityPoint
    let until: ContinuousClock.Instant

    init?(_ pair: WorldPair) {
        guard pair.until > ContinuousClock.now, let first = pair.me.city, let second = pair.peer.city else { return nil }
        me = first
        peer = second
        until = pair.until
    }

    func centered(in size: CGSize) -> CityLens {
        let span = hypot(peer.east - me.east, peer.north - me.north)
        let ratio = max(1, Double(size.width) / max(1, Double(size.height) - 100))
        return CityLens(east: (me.east + peer.east) / 2, north: (me.north + peer.north) / 2,
                        width: min(2200, max(150, span * 1.65 * ratio)), bearing: 0, elevation: 68)
    }
}

@MainActor
struct WorldCityMap: View {
    @ObservedObject var city = CityGeometry.shared
    @Binding var lens: CityLens
    var signs: [CitySign] = []
    var selected: UUID?
    var pair: CityPair?
    var select: (CitySelection) -> Void = { _ in }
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
            control("Μεγέθυνση", "plus") { lens.zoom(1.43) }.disabled(lens.width <= 72)
        }
        .background(Color.white.opacity(0.08))
    }

    private func dot(_ at: CityPoint, me: Bool, size: CGSize) -> some View {
        let location = lens.project(at, in: size)
        return Group {
            if let location, CGRect(origin: .zero, size: size).contains(location) {
                Image(systemName: me ? "location.fill" : "person.fill")
                    .foregroundStyle(Color.black).font(.system(size: 14, weight: .bold))
                    .frame(width: 30, height: 30)
                    .background(me ? Color.white : gold, in: Circle())
                    .overlay { Circle().stroke(Color.black, lineWidth: 2) }
                    .shadow(radius: 3).position(location)
                    .accessibilityLabel(me ? "Η θέση σου" : "Θέση φίλου")
            }
        }
        .allowsHitTesting(false)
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
                            dot(pair.me, me: true, size: area.size)
                            dot(pair.peer, me: false, size: area.size)
                        }
                    } else {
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
                            if let pair {
                                control("Εστίαση και στις δύο θέσεις", "scope") { lens = pair.centered(in: area.size) }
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
            .onAppear { if let pair { lens = pair.centered(in: area.size) } }
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            canvas.clipped()
            if pair == nil {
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
        .onDisappear { navigating = false }
    }
}
