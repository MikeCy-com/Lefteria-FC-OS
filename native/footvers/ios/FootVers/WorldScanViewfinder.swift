import AVFoundation
import SwiftUI

// This view only attaches a preview to the private session. Opening this
// screen, rotating it or granting permission never takes a photograph.
private struct ScanPreview: UIViewRepresentable {
    let camera: WorldScanCamera

    final class Surface: UIView {
        override class var layerClass: AnyClass { AVCaptureVideoPreviewLayer.self }
        var preview: AVCaptureVideoPreviewLayer { layer as! AVCaptureVideoPreviewLayer }
        weak var camera: WorldScanCamera?

        override func layoutSubviews() {
            super.layoutSubviews()
            guard let connection = preview.connection, let camera else { return }
            let degrees: CGFloat?
            switch window?.windowScene?.interfaceOrientation {
            case .portrait: degrees = 90
            case .portraitUpsideDown: degrees = 270
            case .landscapeLeft: degrees = 180
            case .landscapeRight: degrees = 0
            default: degrees = nil
            }
            let supported = degrees.flatMap { connection.isVideoRotationAngleSupported($0) ? $0 : nil }
            if let supported, connection.videoRotationAngle != supported {
                connection.videoRotationAngle = supported
            }
            let cycle = camera.ticket
            DispatchQueue.main.async { [weak self] in
                guard let self, self.camera?.ticket == cycle else { return }
                self.camera?.rotate(supported)
            }
        }
    }

    func makeUIView(context: Context) -> Surface {
        let surface = Surface()
        surface.preview.videoGravity = .resizeAspectFill
        surface.camera = camera
        surface.preview.session = camera.session
        return surface
    }

    func updateUIView(_ surface: Surface, context: Context) {
        surface.setNeedsLayout()
    }

    static func dismantleUIView(_ surface: Surface, coordinator: ()) {
        surface.camera = nil
        surface.preview.session = nil
    }
}

@MainActor
struct WorldScanViewfinder: View {
    @ObservedObject var camera: WorldScanCamera
    let attempted: Bool
    let confirm, cancel: () -> Void
    @Environment(\.verticalSizeClass) private var vertical

    var body: some View {
        Section {
            if camera.reviewing {
                review
            } else if camera.phase == .starting {
                ProgressView("Εκκίνηση κάμερας 4K…")
            } else {
                let compact = vertical == .compact
                let layout = compact ? AnyLayout(HStackLayout(spacing: 12)) : AnyLayout(VStackLayout(spacing: 10))
                layout {
                    ScanPreview(camera: camera)
                        .aspectRatio(camera.angle == 0 || camera.angle == 180 ? 16.0 / 9 : 9.0 / 16, contentMode: .fit)
                        .frame(maxWidth: .infinity, maxHeight: compact ? 145 : 310)
                        .background(Color.black, in: RoundedRectangle(cornerRadius: 12))
                        .clipShape(RoundedRectangle(cornerRadius: 12))
                        .accessibilityLabel("Σκόπευτρο πίσω κάμερας")
                    controls
                }
                Text("Επίλεξε τρία ασφαλή σημεία σε απαλό τόξο. Στάσου πριν κοιτάξεις την οθόνη. Κράτησε ίδιο ύψος και γωνία με πάνω από το μισό κάδρο κοινό. Χρόνος έως 3 λεπτά.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
            Button("Ακύρωση και διαγραφή λήψεων", role: .destructive, action: cancel)
                .buttonStyle(.borderless).frame(minHeight: 44)
        } header: {
            Label("Σάρωση με θέση · Τσίρειο", systemImage: "location.viewfinder")
        }
    }

    private var controls: some View {
        VStack(spacing: 8) {
            if camera.phase == .shutter {
                ProgressView("Έλεγχος λήψης…")
            } else {
                if !camera.oriented {
                    Text("Κράτησε τη συσκευή στον αρχικό προσανατολισμό.")
                } else if let fix = camera.observation {
                    Label("Ακρίβεια ±\(Int(ceil(fix.accuracy))) μ.", systemImage: "location.fill")
                        .foregroundStyle(gold)
                    if let hint = ScanPlacementHint.assess(camera.shots.map(\.fix.observation) + [fix]) {
                        Text(guidance(hint)).font(.footnote).fixedSize(horizontal: false, vertical: true)
                    }
                } else {
                    Text(camera.message ?? "Αναμονή ακριβούς θέσης…")
                }
                Button(action: camera.shoot) {
                    Label("Λήψη \(min(3, camera.shots.count + 1)) από 3", systemImage: "camera.fill")
                        .font(.headline).frame(maxWidth: .infinity, minHeight: 44)
                }
                .buttonStyle(.borderedProminent).tint(gold).foregroundStyle(.black)
                .disabled(!camera.canCapture)
            }
        }
        .font(.callout).multilineTextAlignment(.center)
    }

    private func guidance(_ hint: ScanPlacementHint) -> String {
        switch hint {
        case .close:
            return "Οι θέσεις είναι πολύ κοντά για την τωρινή ακρίβεια. Πιθανό μόνο σχετικό 3D. Άλλαξε σημείο μόνο αν είναι ασφαλές."
        case .aligned:
            return "Οι θέσεις είναι σχεδόν σε ευθεία. Πιθανό μόνο σχετικό 3D. Διάλεξε άλλο σημείο στο τόξο μόνο αν είναι ασφαλές."
        case .spaced:
            return "Η απόσταση βοηθά. Κράτησε πάνω από το μισό κάδρο κοινό."
        case .triangle:
            return "Η διάταξη των θέσεων βοηθά την εκτίμηση θέσης 3D."
        }
    }

    @ViewBuilder private var review: some View {
        Label("Έλεγχος 3 λήψεων", systemImage: "checkmark.shield").font(.headline)
        ForEach(Array(camera.shots.enumerated()), id: \.offset) { i, shot in
            VStack(alignment: .leading) {
                Image(decorative: shot.photo.preview, scale: 1)
                    .resizable().scaledToFit().frame(maxHeight: 220)
                Text("Λήψη \(i + 1) · Ακρίβεια ±\(Int(ceil(shot.fix.observation.accuracy))) μ.")
                    .font(.caption)
            }
        }
        Text("Βεβαιώσου ότι δεν φαίνονται πρόσωπα, πινακίδες οχημάτων ή ιδιωτικοί χώροι. Η κάμερα και η μέτρηση θέσης σταμάτησαν.")
            .font(.footnote)
        Button(attempted ? "Επανάληψη της ίδιας υποβολής" : "Ιδιωτική αποστολή με θέση", action: confirm)
            .frame(minHeight: 44).buttonStyle(.borderless).disabled(!camera.canSend)
    }
}
