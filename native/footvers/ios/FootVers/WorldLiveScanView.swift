import ARKit
import SwiftUI

@MainActor
private struct LiveScanPreview: UIViewRepresentable {
    let view: ARSCNView
    func makeUIView(context: Context) -> ARSCNView { view }
    func updateUIView(_ uiView: ARSCNView, context: Context) {}
}

private struct ScanCellIndicator: View {
    let marker: LiveScanMarker

    var body: some View {
        HStack(spacing: 8) {
            Canvas { context, size in
                var grid = Path()
                for index in 0...4 {
                    let step = CGFloat(index) / 4
                    grid.move(to: CGPoint(x: size.width * step, y: 0))
                    grid.addLine(to: CGPoint(x: size.width * step, y: size.height))
                    grid.move(to: CGPoint(x: 0, y: size.height * step))
                    grid.addLine(to: CGPoint(x: size.width, y: size.height * step))
                }
                context.stroke(grid, with: .color(.white.opacity(0.38)), lineWidth: 0.75)
                let x = size.width * CGFloat(marker.x), y = size.height * CGFloat(marker.y)
                context.fill(Path(ellipseIn: CGRect(x: x - 4, y: y - 4, width: 8, height: 8)), with: .color(gold))
            }.frame(width: 26, height: 26)
            VStack(alignment: .leading, spacing: 2) {
                Text("Κελί χάρτη \(marker.cell)/784").fontWeight(.semibold)
                Text("Θέση συσκευής · ±\(marker.accuracy) μ.")
            }
            .font(.caption).monospacedDigit()
        }
        .padding(.horizontal, 12).padding(.vertical, 7)
        .background(.black.opacity(0.8), in: RoundedRectangle(cornerRadius: 12))
        .accessibilityElement(children: .combine)
    }
}

private struct LiveModelView: View {
    let points: [SIMD3<Float>]
    let hasDepth: Bool
    @State private var yaw: Float = -0.35
    @State private var pitch: Float = 0.16
    @GestureState private var drag = CGSize.zero

    private var cloud: some View {
        Canvas { context, size in
            let angle = yaw + Float(drag.width) * 0.012
            let tilt = max(-1.4, min(1.4, pitch + Float(drag.height) * 0.012))
            guard let projection = LiveScanProjection(points, yaw: angle, pitch: tilt) else { return }
            let scale = min(size.width, size.height) * 0.47
            var layers = [Path](repeating: Path(), count: 4)
            for point in points {
                let p = projection.project(point)
                let layer = min(3, max(0, Int((p.z + 1) * 2)))
                let r = 0.95 + CGFloat(layer) * 0.37
                layers[layer].addEllipse(in: CGRect(x: size.width / 2 + CGFloat(p.x) * scale - r,
                                                     y: size.height / 2 - CGFloat(p.y) * scale - r,
                                                     width: r * 2, height: r * 2))
            }
            let shades: [Color] = [.cyan.opacity(0.45), .mint.opacity(0.8), gold, .white]
            for i in layers.indices { context.fill(layers[i], with: .color(shades[i])) }
        }
        .contentShape(Rectangle())
        .gesture(DragGesture(minimumDistance: 3)
            .updating($drag) { value, state, _ in state = value.translation }
            .onEnded { value in
                yaw += Float(value.translation.width) * 0.012
                pitch = max(-1.4, min(1.4, pitch + Float(value.translation.height) * 0.012))
            })
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Περιστροφή μοντέλου 3D")
        .accessibilityValue("\(points.count) σημεία")
        .accessibilityAdjustableAction { direction in
            switch direction {
            case .increment: yaw += .pi / 8
            case .decrement: yaw -= .pi / 8
            @unknown default: break
            }
        }
    }

    var body: some View {
        ZStack {
            RadialGradient(colors: [Color.cyan.opacity(0.10), Color.white.opacity(0.035)],
                           center: .center, startRadius: 0, endRadius: 175)
            if points.isEmpty {
                Label("Αναζήτηση σημείων 3D", systemImage: "cube.transparent")
                    .foregroundStyle(.secondary).font(.callout).padding()
            } else {
                cloud.padding(.vertical, 16)
                VStack {
                    HStack {
                        Text("\(points.count) σημεία").monospacedDigit().foregroundStyle(gold)
                        Spacer()
                        if hasDepth { Text("LiDAR") }
                    }
                    Spacer()
                    Label("Σύρε για περιστροφή", systemImage: "rotate.3d")
                        .foregroundStyle(.secondary)
                }.font(.caption.bold()).padding(10).allowsHitTesting(false)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: 16))
        .overlay(RoundedRectangle(cornerRadius: 16).stroke(Color.white.opacity(0.12)))
    }
}

@MainActor
struct WorldLiveScanView: View {
    @ObservedObject var display: LiveScanDisplay
    let stop: () -> Void

    private var preview: some View {
        ZStack {
            Color.white.opacity(0.06)
            if let view = display.preview {
                LiveScanPreview(view: view).accessibilityLabel("Ζωντανή κάμερα με σημεία 3D")
            } else {
                ProgressView().tint(gold)
            }
        }
        .overlay(alignment: .topLeading) {
            if let marker = display.marker { ScanCellIndicator(marker: marker).padding(10) }
        }
        .overlay(alignment: .bottom) {
            if !display.hint.isEmpty {
                Text(display.hint).font(.callout).multilineTextAlignment(.center)
                    .padding(9).frame(maxWidth: .infinity)
                    .background(.black.opacity(0.78))
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: 16))
    }

    var body: some View {
        VStack(spacing: 10) {
            GeometryReader { proxy in
                let wide = proxy.size.width > proxy.size.height
                let layout = wide ? AnyLayout(HStackLayout(spacing: 10)) : AnyLayout(VStackLayout(spacing: 10))
                layout {
                    preview.frame(maxWidth: .infinity, maxHeight: .infinity)
                    if display.preview != nil {
                        LiveModelView(points: display.points, hasDepth: display.hasDepth)
                            .frame(width: wide ? proxy.size.width * 0.41 : nil,
                                   height: wide ? nil : proxy.size.height * 0.39)
                    }
                }
            }
            Button(action: stop) {
                Label("Διακοπή και εκκαθάριση", systemImage: "stop.circle.fill")
                    .font(.headline).frame(maxWidth: .infinity, minHeight: 44)
            }.buttonStyle(.borderedProminent).tint(gold).foregroundStyle(.black)
        }
        .padding(.horizontal, 12).padding(.bottom, 8)
        .foregroundStyle(.white).privacySensitive()
    }
}
