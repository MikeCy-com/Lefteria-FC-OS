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
                        width: min(2200, max(150, span * 1.65 * ratio)), elevation: 68)
    }
}

private struct CityPin: Identifiable {
    let id: UUID
    let name: String
    let point: CGPoint
    let selected: Bool
}

@MainActor
struct WorldCityMap: View {
    @ObservedObject var city = CityGeometry.shared
    @Binding var lens: CityLens
    var venues: [WorldBusiness] = []
    var selected: UUID?
    var pair: CityPair?
    var select: (UUID) -> Void = { _ in }

    private func pins(_ size: CGSize) -> [CityPin] {
        let bounds = CGRect(origin: .zero, size: size)
        var occupied: [CGRect] = []
        var result: [CityPin] = []
        let ordered = venues.filter { $0.id == selected } + venues.filter { $0.id != selected }
        for venue in ordered {
            guard let source = venue.point?.city, let center = lens.project(source, in: size) else { continue }
            let frame = CGRect(x: center.x - 64, y: center.y - 61, width: 128, height: 61)
            guard bounds.contains(frame), !occupied.contains(where: { $0.intersects(frame) }) else { continue }
            occupied.append(frame)
            result.append(CityPin(id: venue.id, name: venue.name, point: center, selected: venue.id == selected))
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

    private func billboard(_ pin: CityPin) -> some View {
        Button { select(pin.id) } label: {
            VStack(spacing: 0) {
                VStack(spacing: 1) {
                    Text("Χορηγούμενο").font(.caption2.weight(.medium))
                    Text(pin.name).font(.caption.bold())
                }
                .lineLimit(1).padding(.horizontal, 4)
                .frame(width: 122, height: 44)
                .foregroundStyle(pin.selected ? Color.black : Color.white)
                .background(pin.selected ? gold : Color.black.opacity(0.91), in: RoundedRectangle(cornerRadius: 8))
                .overlay { RoundedRectangle(cornerRadius: 8).stroke(gold) }
                Rectangle().fill(gold).frame(width: 2, height: 10)
                Circle().fill(gold).frame(width: 6, height: 6)
            }
            .shadow(color: .black.opacity(0.5), radius: 3)
        }
        .buttonStyle(.plain)
        .accessibilityLabel("Χορηγούμενος χώρος · " + pin.name)
        .accessibilityHint("Εμφάνιση κάρτας χώρου")
        .position(x: pin.point.x, y: pin.point.y - 27)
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
                    WorldCityScene(model: mesh, lens: $lens)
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
                        ForEach(pins(area.size)) { billboard($0) }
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
    }
}
