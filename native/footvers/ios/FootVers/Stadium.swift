import SwiftUI

// This view takes no location, identity, club feed or map inputs.
struct Stadium: View {
    private let views = ["Στάδιο", "Γήπεδο", "Πόλη"]
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @State private var preset = 0
    @State private var yaw: CGFloat = -0.45
    @GestureState private var turn: CGFloat = 0

    private func cycle() { preset = (preset + 1) % views.count }

    private func orbit(_ size: CGSize) -> some Gesture {
        DragGesture(minimumDistance: 12)
            .updating($turn) { value, angle, _ in
                let d = value.translation
                if !reduceMotion && abs(d.width) > abs(d.height) {
                    angle = .pi * d.width / max(size.width, 1)
                }
            }
            .onEnded { value in
                let d = value.translation
                guard abs(d.width) > abs(d.height) else { return }
                if reduceMotion { yaw += d.width < 0 ? -.pi / 6 : .pi / 6 }
                else { yaw += .pi * d.width / max(size.width, 1) }
            }
    }

    var body: some View {
        VStack(spacing: 0) {
            Text("Εικονικό γήπεδο · 3D").font(.headline)
                .frame(maxWidth: .infinity, alignment: .leading).padding(12)
                .accessibilityAddTraits(.isHeader)
            GeometryReader { area in
                Canvas { context, size in
                    guard size.width > 0, size.height > 0 else { return }
                    StadiumFrame(context, size: size, angle: yaw + turn, preset: preset).draw()
                }
                .contentShape(Rectangle())
                .simultaneousGesture(orbit(area.size))
                .onTapGesture { cycle() }
                .accessibilityHidden(true)
            }.frame(height: 250).clipped()
            HStack {
                Button { yaw -= .pi / 6 } label: {
                    Image(systemName: "arrow.counterclockwise").frame(width: 48, height: 48)
                }.accessibilityLabel("Περιστροφή αριστερά")
                Button(action: cycle) {
                    HStack { Text(views[preset]); Image(systemName: "chevron.right") }
                        .frame(maxWidth: .infinity, minHeight: 48)
                }.accessibilityLabel("Αλλαγή οπτικής").accessibilityValue(views[preset])
                Button { yaw += .pi / 6 } label: {
                    Image(systemName: "arrow.clockwise").frame(width: 48, height: 48)
                }.accessibilityLabel("Περιστροφή δεξιά")
            }.buttonStyle(.borderless)
        }
        .background(Color(white: 18 / 255))
        .clipShape(RoundedRectangle(cornerRadius: 16))
    }
}

// Metres in a right-handed coordinate system. Project only when the camera or
// viewport changes, with no background animation or persistent scene buffer.
private final class StadiumFrame {
    private var context: GraphicsContext
    private let width, height, sine, cosine, incline, horizontal, scale, cx, cy: CGFloat
    private let preset: Int
    private let signs: [CGFloat] = [-1, 1]
    private let light = Color(red: 0.86, green: 1, blue: 0.92)
    private let lime = Color(red: 0.44, green: 1, blue: 0.16)

    init(_ context: GraphicsContext, size: CGSize, angle: CGFloat, preset: Int) {
        self.context = context
        self.preset = preset
        width = size.width; height = size.height
        sine = sin(angle); cosine = cos(angle)
        incline = preset == 1 ? 0.46 : preset == 2 ? 0.63 : 0.73
        horizontal = sqrt(1 - incline * incline)
        cx = width / 2; cy = height * (preset == 1 ? 0.62 : 0.52)
        scale = preset == 1 ? min(width / 141, height / 106)
            : preset == 2 ? min(width / 302, height / 187) : min(width / 209, height / 175)
    }

    private func point(_ x: CGFloat, _ y: CGFloat, _ z: CGFloat = 0) -> CGPoint {
        let near = x * sine - y * cosine
        let k = scale * 300 / (300 - near * horizontal - z * incline)
        return CGPoint(x: cx + (x * cosine + y * sine) * k,
                       y: cy + (near * incline - z * horizontal) * k)
    }

    private func mix(_ a: CGPoint, _ b: CGPoint, _ t: CGFloat) -> CGPoint {
        CGPoint(x: a.x + (b.x - a.x) * t, y: a.y + (b.y - a.y) * t)
    }

    private func polygon(_ color: Color, _ points: [CGPoint]) {
        var path = Path()
        path.addLines(points); path.closeSubpath()
        context.fill(path, with: .color(color))
    }

    private func line(_ color: Color, _ thickness: CGFloat, _ a: CGPoint, _ b: CGPoint) {
        var path = Path()
        path.move(to: a); path.addLine(to: b)
        context.stroke(path, with: .color(color), lineWidth: max(0.5, thickness * scale))
    }

    private func dot(_ p: CGPoint, _ radius: CGFloat, _ shading: GraphicsContext.Shading) {
        let rect = CGRect(x: p.x - radius, y: p.y - radius, width: radius * 2, height: radius * 2)
        context.fill(Path(ellipseIn: rect), with: shading)
    }

    private func rim(_ level: CGFloat, _ z: CGFloat) -> [CGPoint] {
        let x = 58 + 20 * level, y = 40 + 18 * level, cut = 7 + 7 * level
        return [point(-x + cut, y, z), point(x - cut, y, z), point(x, y - cut, z), point(x, -y + cut, z),
                point(x - cut, -y, z), point(-x + cut, -y, z), point(-x, -y + cut, z), point(-x, y - cut, z)]
    }

    func draw() {
        let sky = Gradient(stops: [
            .init(color: Color(red: 0.02, green: 0.04, blue: 0.09), location: 0),
            .init(color: Color(red: 0.09, green: 0.32, blue: 0.30), location: 0.28),
            .init(color: Color(red: 0.03, green: 0.09, blue: 0.11), location: 0.52),
            .init(color: .black, location: 1)
        ])
        context.fill(Path(CGRect(x: 0, y: 0, width: width, height: height)),
                     with: .linearGradient(sky, startPoint: .zero, endPoint: CGPoint(x: 0, y: height)))
        for i in 0..<80 {
            let star = CGPoint(x: CGFloat(i * 43 % 101) * width / 101, y: CGFloat(i * 37 % 83) * height / 316)
            dot(star, 0.35 + CGFloat(i % 3) * 0.2, .color(.white.opacity(0.5)))
        }
        city(front: false)
        let base = rim(1, 0), roof = rim(1, 16)
        polygon(Color(red: 0.04, green: 0.14, blue: 0.13), base)
        for side in 0..<8 {
            let next = (side + 1) % 8
            polygon(Color(red: 0.10, green: 0.15, blue: 0.20), [base[side], base[next], roof[next], roof[side]])
            line(gold, 0.65, base[side], base[next])
            for i in 0..<12 {
                let t = CGFloat(i) / 12
                line(.white.opacity(0.3), 0.6, mix(base[side], base[next], t), mix(roof[side], roof[next], t))
            }
        }
        field()
        stands()
        for x in signs {
            for y in signs {
                let lamp = point(x * 66, y * 42, 34)
                line(.white.opacity(0.6), 1.1, point(x * 66, y * 42, 15), lamp)
                let glow = Gradient(colors: [light.opacity(0.8), light.opacity(0)])
                dot(lamp, 23 * scale, .radialGradient(glow, center: lamp, startRadius: 0, endRadius: 23 * scale))
                for i in -4...4 {
                    dot(CGPoint(x: lamp.x + CGFloat(i) * scale, y: lamp.y), 0.86 * scale, .color(light))
                }
            }
        }
        if preset == 2 { city(front: true) }
    }

    private func stands() {
        var bottom = rim(0, 0)
        for tier in 1...10 {
            let top = rim(CGFloat(tier) * 0.1, CGFloat(tier) * 1.6)
            let shade = tier.isMultiple(of: 2) ? Color(red: 0.14, green: 0.21, blue: 0.26)
                : Color(red: 0.08, green: 0.13, blue: 0.17)
            for side in 0..<8 {
                let next = (side + 1) % 8
                polygon(shade, [bottom[side], bottom[next], top[next], top[side]])
                if tier == 1 || tier == 5 || tier == 10 {
                    line(tier == 5 ? gold : lime, 1, top[side], top[next])
                } else {
                    let count = side.isMultiple(of: 2) ? 48 : 9
                    for i in 1..<count {
                        let seat = mix(top[side], top[next], CGFloat(i) / CGFloat(count))
                        let color = (i * 7 + tier * 3 + side) % 11 < 3 ? gold : light.opacity(0.55)
                        dot(seat, scale * 0.48, .color(color))
                    }
                }
            }
            bottom = top
        }
    }

    private func field() {
        for i in 0..<14 {
            let x = -52.5 + CGFloat(i) * 7.5
            let grass = Color(red: 0.10, green: i.isMultiple(of: 2) ? 0.51 : 0.60, blue: 0.32)
            polygon(grass, [point(x, -34), point(x, 34), point(x + 7.5, 34), point(x + 7.5, -34)])
        }
        line(light, 0.55, point(0, -34), point(0, 34))
        for sign in signs {
            let end = sign * 52.5
            line(light, 0.65, point(end, -34), point(end, 34))
            line(light, 0.65, point(-52.5, sign * 34), point(52.5, sign * 34))
            for box in 0..<2 {
                let x = sign * (box == 0 ? 36 : 47)
                let span: CGFloat = box == 0 ? 20.16 : 9.16
                line(light, 0.5, point(x, -span), point(x, span))
                for side in signs { line(light, 0.5, point(end, side * span), point(x, side * span)) }
            }
            line(light, 0.85, point(end, -3.66, 2.44), point(end, 3.66, 2.44))
            for side in signs { line(light, 0.7, point(end, side * 3.66), point(end, side * 3.66, 2.44)) }
        }
        var previous = point(9.15, 0)
        for i in 1...36 {
            let angle = CGFloat(i) * .pi / 18
            let next = point(9.15 * cos(angle), 9.15 * sin(angle))
            line(light, 0.6, previous, next)
            previous = next
        }
    }

    private func city(front: Bool) {
        for i in 0..<48 {
            let a = CGFloat(i) * .pi / 24
            let x = cos(a) * 145, y = sin(a) * 123
            guard (x * sine - y * cosine > 0) == front else { continue }
            let h = CGFloat(14 + i * 37 % 41)
            polygon(Color(red: 0.09, green: 0.18, blue: 0.22),
                    [point(x - 6, y), point(x + 6, y), point(x + 6, y, h), point(x - 6, y, h)])
            for j in stride(from: 3, to: Int(h), by: 5) {
                let windows = (i + j) % 4 == 0 ? gold.opacity(0.8) : light.opacity(0.3)
                line(windows, 1, point(x - 5, y, CGFloat(j)), point(x + 5, y, CGFloat(j)))
            }
            let side: CGFloat = cosine >= 0 ? -10 : 10, edge: CGFloat = sine >= 0 ? 6 : -6
            polygon(Color(red: 0.05, green: 0.12, blue: 0.16),
                    [point(x + edge, y), point(x + edge, y + side), point(x + edge, y + side, h), point(x + edge, y, h)])
        }
    }
}
