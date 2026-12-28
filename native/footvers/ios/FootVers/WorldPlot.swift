import SwiftUI

// A local, north-up equirectangular plot. Longitude wraps at the date line.
// The metric scale is approximate at the centre latitude. No tiles or geocoding.
private struct WorldPlane {
    private let longitude: Double
    private let latitude: Double
    private let correction: Double
    private let originX: Double
    private let size: CGSize
    private let factor: Double
    let perspective: Bool
    private static let meters = 111_195.0

    private static func offset(_ value: Double, from origin: Double) -> Double {
        var difference = value - origin
        if difference > 180 { difference -= 360 }
        if difference < -180 { difference += 360 }
        return difference
    }

    init(_ points: [WorldPoint], size: CGSize, focus: WorldPoint?, zoom: Double, minimum: Double,
         perspective: Bool = false) {
        self.size = size
        self.perspective = perspective
        let reference = focus?.longitude ?? points.first?.longitude ?? 0
        let latitudes = points.map(\.latitude)
        let south = latitudes.min() ?? 0
        let north = latitudes.max() ?? 0
        let centre = focus?.latitude ?? (north + south) / 2
        let ratio = max(0.001, cos(centre * .pi / 180))
        let offsets = points.map { Self.offset($0.longitude, from: reference) }
        let west = offsets.min() ?? 0
        let east = offsets.max() ?? 0
        let width = max(minimum, (east - west) * Self.meters * ratio)
        let height = max(minimum, (north - south) * Self.meters)
        longitude = reference
        latitude = centre
        correction = ratio
        originX = focus == nil ? (west + east) / 2 : 0
        let fit = min(max(Double(size.width) - 78, 1) / width,
                      max(Double(size.height) - 105, 1) / height)
        factor = min(3, fit * zoom)
    }

    func project(_ point: WorldPoint) -> CGPoint {
        let east = (Self.offset(point.longitude, from: longitude) - originX) * Self.meters * correction
        let north = (point.latitude - latitude) * Self.meters
        return surface(x: size.width / 2 + CGFloat(east * factor),
                       y: size.height / 2 - CGFloat(north * factor))
    }

    // Keep north up in both views. The near clip prevents offscreen points
    // behind the eye from wrapping back into the visible plane.
    func surface(x: CGFloat, y: CGFloat) -> CGPoint {
        guard perspective, size.height > 0 else { return CGPoint(x: x, y: y) }
        let depth = 1 / max(0.45, 1 - 0.5 * (y / size.height - 0.5))
        return CGPoint(x: size.width / 2 + (x - size.width / 2) * 0.76 * depth,
                       y: size.height * 0.54 + (y - size.height / 2) * 0.66 * depth)
    }

    var step: Double {
        let reference = 90 / factor
        let unit = pow(10, floor(log10(reference)))
        return reference >= 5 * unit ? 5 * unit : reference >= 2 * unit ? 2 * unit : unit
    }
    var pixels: CGFloat { CGFloat(factor * step) }
    var caption: String {
        if step >= 1_000 { return "≈ \(Int(step / 1_000)) χλμ." }
        return "≈ \(Int(step)) μ."
    }
}

// Grid, orientation and a dynamic metric scale only. No fictional roads or places.
private struct WorldGrid: View {
    let plane: WorldPlane
    var body: some View {
        ZStack {
            Canvas { context, size in
                var path = Path()
                let step = max(plane.pixels, 16)
                let edge = plane.perspective ? -size.width / 2 : 0
                let far = plane.perspective ? -0.38 * size.height : 0
                let near = plane.perspective ? 1.1 * size.height : size.height
                let x = edge + (size.width / 2 - edge).truncatingRemainder(dividingBy: step)
                let y = far + (size.height / 2 - far).truncatingRemainder(dividingBy: step)
                for col in stride(from: x, through: size.width - edge, by: step) {
                    path.move(to: plane.surface(x: col, y: far))
                    path.addLine(to: plane.surface(x: col, y: near))
                }
                for row in stride(from: y, through: near, by: step) {
                    path.move(to: plane.surface(x: edge, y: row))
                    path.addLine(to: plane.surface(x: size.width - edge, y: row))
                }
                context.stroke(path, with: .color(.white.opacity(plane.perspective ? 0.28 : 0.13)), lineWidth: 0.6)
            }
            VStack(alignment: .leading) {
                HStack(spacing: 4) {
                    Image(systemName: "arrow.up")
                    Text("Βορράς")
                    Spacer()
                }
                Spacer()
                if !plane.perspective {
                    HStack(spacing: 8) {
                        Rectangle().frame(width: plane.pixels, height: 2)
                        Text(plane.caption)
                    }
                }
            }.font(.caption.weight(.medium)).padding(12)
        }
        .background {
            if plane.perspective {
                LinearGradient(colors: [.black, Color(red: 0.13, green: 0.32, blue: 0.28),
                                        Color(red: 0.06, green: 0.18, blue: 0.16), .black],
                               startPoint: .top, endPoint: .bottom)
            } else { Color(white: 18 / 255) }
        }
        .accessibilityHidden(true)
    }
}

struct VenuePlot: View {
    let venues: [WorldBusiness]
    @Binding var selected: UUID?
    @State private var zoom: Double = 1
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var tilted: Bool?
    private var perspective: Bool { tilted ?? !reduceMotion }

    private var maximumZoom: Double {
        let span = WorldPlane(venues.compactMap(\.point), size: CGSize(width: 350, height: 265),
                              focus: nil, zoom: 1, minimum: 800)
        return min(262_144, pow(2, ceil(log2(max(1, span.step / 40)))))
    }

    private var focused: WorldPoint? {
        venues.first { $0.id == selected }?.point ?? venues.first?.point
    }

    var body: some View {
        VStack(spacing: 0) {
            GeometryReader { area in
                let plane = WorldPlane(venues.compactMap(\.point), size: area.size,
                                       focus: zoom == 1 ? nil : focused, zoom: min(zoom, maximumZoom), minimum: 800,
                                       perspective: perspective)
                ZStack {
                    WorldGrid(plane: plane)
                    ForEach(venues) { venue in
                        if let point = venue.point {
                            let position = plane.project(point)
                            if CGRect(origin: .zero, size: area.size).contains(position) {
                                if perspective {
                                    Ellipse().fill(gold.opacity(0.7)).frame(width: 14, height: 5)
                                        .position(position).accessibilityHidden(true)
                                }
                                Button { selected = venue.id } label: {
                                    Image(systemName: venue.id == selected ? "mappin.circle.fill" : "mappin.circle")
                                        .font(.system(size: 30, weight: .semibold))
                                        .foregroundStyle(venue.id == selected ? Color.black : gold)
                                        .frame(width: 38, height: 38)
                                        .background(venue.id == selected ? gold : Color.black, in: Circle())
                                        .frame(width: 44, height: 44)
                                }
                                .accessibilityLabel("Χορηγούμενος χώρος · \(venue.name), \(venue.address)")
                                .accessibilityAddTraits(venue.id == selected ? .isSelected : [])
                                .buttonStyle(.plain)
                                .position(x: position.x, y: position.y - (perspective ? 18 : 0))
                                .zIndex(venue.id == selected ? 1 : 0)
                            }
                        }
                    }
                }
            }.frame(height: 265).clipped()
            HStack {
                Button { tilted = !perspective } label: {
                    Text(perspective ? "2D" : "3D").frame(minWidth: 44, minHeight: 44)
                }.accessibilityLabel(perspective ? "Επίπεδος χάρτης" : "Τρισδιάστατος χάρτης")
                Button { zoom = 1 } label: {
                    Label("Όλοι οι χώροι", systemImage: "viewfinder").font(.callout)
                }.disabled(zoom == 1)
                Spacer()
                Button { zoom = max(1, zoom / 2) } label: {
                    Image(systemName: "minus").frame(width: 44, height: 44)
                }.disabled(zoom == 1).accessibilityLabel("Σμίκρυνση")
                Button { zoom = min(maximumZoom, zoom * 2) } label: {
                    Image(systemName: "plus").frame(width: 44, height: 44)
                }.disabled(zoom >= maximumZoom).accessibilityLabel("Μεγέθυνση")
            }
            .buttonStyle(.borderless)
            .padding(.horizontal, 12).background(Color.white.opacity(0.09))
        }
        .clipShape(RoundedRectangle(cornerRadius: 16))
        .onChange(of: maximumZoom) { _, value in zoom = min(value, zoom) }
    }
}

struct WorldPairPlot: View {
    let pair: WorldPair
    @Environment(\.verticalSizeClass) private var vertical
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var tilted: Bool?
    private var perspective: Bool { tilted ?? !reduceMotion }

    private var separation: Int {
        let lat = (pair.peer.latitude - pair.me.latitude) * .pi / 180
        let lon = (pair.peer.longitude - pair.me.longitude) * .pi / 180
        let scale = cos(pair.me.latitude * .pi / 180) * cos(pair.peer.latitude * .pi / 180)
        let a = pow(sin(lat / 2), 2) + scale * pow(sin(lon / 2), 2)
        return Int((12_742_000 * asin(sqrt(min(1, max(a, 0))))).rounded())
    }

    var body: some View {
        let stack = vertical == .compact ? AnyLayout(HStackLayout(spacing: 12)) : AnyLayout(VStackLayout(alignment: .leading, spacing: 10))
        return stack {
            GeometryReader { area in
                let plane = WorldPlane([pair.me, pair.peer], size: area.size, focus: nil, zoom: 1, minimum: 120,
                                       perspective: perspective)
                let me = plane.project(pair.me)
                let peer = plane.project(pair.peer)
                ZStack {
                    WorldGrid(plane: plane)
                    if pair.until > ContinuousClock().now {
                        Path { path in
                            path.move(to: me)
                            path.addLine(to: peer)
                        }.stroke(gold, style: StrokeStyle(lineWidth: 2, dash: [4, 6]))
                        Circle().stroke(.white, lineWidth: 4)
                            .frame(width: 36, height: 36).position(me)
                        Image(systemName: "person.fill").font(.caption.bold()).foregroundStyle(.black)
                            .frame(width: 24, height: 24).background(gold, in: Circle()).position(peer)
                    }
                }
            }.clipShape(RoundedRectangle(cornerRadius: 16)).accessibilityHidden(true)
            .overlay(alignment: .topTrailing) {
                Button { tilted = !perspective } label: {
                    Text(perspective ? "2D" : "3D").frame(width: 44, height: 44)
                }.accessibilityLabel(perspective ? "Επίπεδος χάρτης" : "Τρισδιάστατος χάρτης")
            }
            VStack(alignment: .leading, spacing: 4) {
                Label("Εσύ", systemImage: "circle")
                Label(pair.name, systemImage: "person.circle.fill").foregroundStyle(gold)
                Text("Ευθεία απόσταση περίπου \(separation) μ.").font(.caption)
                if let speed = pair.speed {
                    Text("Ταχύτητα φίλου · \(speed) χλμ./ώρα").font(.callout)
                }
            }
        }.privacySensitive()
    }
}
