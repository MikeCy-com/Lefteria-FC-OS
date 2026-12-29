import ImageIO
import SwiftUI
import UIKit

struct FootVersLoader: View {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Environment(\.scenePhase) private var phase

    var body: some View {
        ZStack {
            Color.black
            Group {
                if reduceMotion || phase != .active {
                    Image("LoaderPoster").resizable().scaledToFit()
                } else {
                    Supporters()
                }
            }
            .frame(maxWidth: 330, maxHeight: 330)
        }
        .ignoresSafeArea()
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("Το FootVers ανοίγει…")
    }
}

private struct Supporters: UIViewRepresentable {
    func makeUIView(context: Context) -> UIImageView {
        let view = UIImageView(image: UIImage(named: "LoaderPoster"))
        view.contentMode = .scaleAspectFit
        view.setContentCompressionResistancePriority(.defaultLow, for: .horizontal)
        view.setContentCompressionResistancePriority(.defaultLow, for: .vertical)
        guard let url = Bundle.main.url(forResource: "loader", withExtension: "gif") else { return view }

        // Image I/O delivers timed frames on the main queue. Keep only the current frame.
        _ = CGAnimateImageAtURLWithBlock(url as CFURL, nil) { [weak view] _, frame, stop in
            guard let view, view.image != nil else {
                stop.pointee = true
                return
            }
            view.image = UIImage(cgImage: frame, scale: 2, orientation: .up)
        }
        return view
    }

    func updateUIView(_ uiView: UIImageView, context: Context) {}

    static func dismantleUIView(_ uiView: UIImageView, coordinator: ()) {
        uiView.image = nil
    }
}
