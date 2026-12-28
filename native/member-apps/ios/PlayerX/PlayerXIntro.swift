import AVFoundation
import SwiftUI

/// A window may be recreated or restored. Only the first window can show the local film.
@MainActor
final class PlayerXIntro: ObservableObject {
    private static var firstWindow = true
    @Published private(set) var presented: Bool
    @Published private(set) var audible = false
    @Published private(set) var ready = false
    let player = AVPlayer()
    private var status: NSKeyValueObservation?

    init() {
        presented = Self.firstWindow && !UIAccessibility.isReduceMotionEnabled
        Self.firstWindow = false
        player.isMuted = true
        player.allowsExternalPlayback = false
    }

    func play() async {
        guard presented, player.currentItem == nil else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.8) { [weak self] in
            if let self, !self.ready { self.dismiss() }
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 6) { [weak self] in self?.dismiss() }
        // Give a cold-start Universal Link the first opportunity to consume this presentation.
        await Task.yield()
        guard presented, !Task.isCancelled, UIApplication.shared.applicationState == .active,
              !UIAccessibility.isReduceMotionEnabled,
              let url = Bundle.main.url(forResource: "intro", withExtension: "mp4")
        else { dismiss(); return }

        // Ambient sound respects silent mode and leaves other audio playing.
        do { try AVAudioSession.sharedInstance().setCategory(.ambient) }
        catch { dismiss(); return }
        let item = AVPlayerItem(url: url)
        status = item.observe(\.status, options: [.new]) { [weak self] item, _ in
            Task { @MainActor in
                guard let self, self.presented, self.player.currentItem === item else { return }
                if item.status == .failed { self.dismiss() }
                if item.status == .readyToPlay { self.ready = true }
            }
        }
        player.replaceCurrentItem(with: item)
        player.play()
    }

    func toggleSound() {
        guard presented else { return }
        audible.toggle()
        player.isMuted = !audible
    }

    func finish(_ note: Notification) {
        if let item = note.object as? AVPlayerItem, item === player.currentItem { dismiss() }
    }

    func dismiss() {
        guard presented else { return }
        status?.invalidate()
        status = nil
        player.isMuted = true
        player.pause()
        player.replaceCurrentItem(with: nil)
        presented = false
    }
}

@MainActor
struct PlayerXIntroLayer: ViewModifier {
    @ObservedObject var intro: PlayerXIntro
    @SceneStorage("playerx.intro.presented") private var restored = false
    @Environment(\.scenePhase) private var phase
    @Environment(\.accessibilityReduceMotion) private var reduced

    func body(content: Content) -> some View {
        content.disabled(intro.presented)
            .allowsHitTesting(!intro.presented)
            .accessibilityHidden(intro.presented)
            .overlay {
                if intro.presented && phase == .active && !reduced {
                    overlay.accessibilityAddTraits(.isModal)
                        .task { await intro.play() }
                        .onReceive(NotificationCenter.default.publisher(for: AVPlayerItem.didPlayToEndTimeNotification),
                                   perform: intro.finish)
                        .onReceive(NotificationCenter.default.publisher(for: AVPlayerItem.failedToPlayToEndTimeNotification),
                                   perform: intro.finish)
                        .onReceive(NotificationCenter.default.publisher(for: AVPlayerItem.playbackStalledNotification),
                                   perform: intro.finish)
                        .onReceive(NotificationCenter.default.publisher(for: AVAudioSession.interruptionNotification)) { _ in
                            intro.dismiss()
                        }
                        .onReceive(NotificationCenter.default.publisher(for: AVAudioSession.routeChangeNotification)) { note in
                            let reason = note.userInfo?[AVAudioSessionRouteChangeReasonKey] as? UInt
                            if reason == AVAudioSession.RouteChangeReason.oldDeviceUnavailable.rawValue { intro.dismiss() }
                        }
                        .onDisappear { intro.dismiss() }
                }
            }
            .onAppear {
                if restored { intro.dismiss() }
                restored = true
            }
            .onChange(of: reduced, initial: true) { _, value in if value { intro.dismiss() } }
            .onChange(of: phase) { _, value in if value != .active { intro.dismiss() } }
    }

    private var overlay: some View {
        ZStack(alignment: .bottom) {
            Color.black.ignoresSafeArea()
            IntroSurface(player: intro.player).ignoresSafeArea().accessibilityHidden(true)
            if !intro.ready {
                Image("PlayerXWordmark").resizable().scaledToFit().frame(height: 144)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .background(Color.black).accessibilityHidden(true)
            }
            HStack(spacing: 12) {
                Button(action: intro.toggleSound) {
                    Group {
                        if intro.audible { Image(systemName: "speaker.wave.2.fill").foregroundStyle(.tint) }
                        else { Image(systemName: "speaker.slash.fill") }
                    }.frame(minWidth: 48, minHeight: 48)
                }
                .accessibilityLabel(intro.audible ? "Σίγαση" : "Ενεργοποίηση ήχου")
                Spacer(minLength: 0)
                Button(action: intro.dismiss) {
                    HStack(spacing: 6) {
                        Text("Παράλειψη")
                        Image(systemName: "chevron.right").foregroundStyle(.tint).accessibilityHidden(true)
                    }.padding(.horizontal, 14).frame(minHeight: 48)
                }
            }
            .font(.headline)
            .buttonStyle(IntroButton())
            .padding(20)
        }
    }
}

private struct IntroButton: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.foregroundStyle(.white)
            .background(Color(white: 0.06, opacity: 0.9), in: Capsule())
            .overlay { Capsule().stroke(.tint.opacity(configuration.isPressed ? 1 : 0.5), lineWidth: 1) }
            .contentShape(Capsule())
    }
}

private struct IntroSurface: UIViewRepresentable {
    let player: AVPlayer

    final class Surface: UIView {
        override class var layerClass: AnyClass { AVPlayerLayer.self }
    }

    func makeUIView(context: Context) -> Surface {
        let surface = Surface()
        let layer = surface.layer as? AVPlayerLayer
        layer?.videoGravity = .resizeAspect
        layer?.player = player
        return surface
    }

    func updateUIView(_ uiView: Surface, context: Context) {}
    static func dismantleUIView(_ uiView: Surface, coordinator: ()) {
        (uiView.layer as? AVPlayerLayer)?.player = nil
    }
}
