import SwiftUI
import UIKit

@MainActor
struct WorldScreen: View {
    @ObservedObject private var account: StreamModel
    @StateObject private var store: WorldStore
    @StateObject private var scanCamera = WorldScanCamera()
    @StateObject private var liveScanner = WorldLiveScanner()
    @Environment(\.scenePhase) private var phase
    @Environment(\.dismiss) private var close

    init(account: StreamModel, token: String, initialSection: WorldSection = .map) {
        self.account = account
        _store = StateObject(wrappedValue: WorldStore(account: account, token: token, initialSection: initialSection))
    }

    private func resume() {
        guard phase == .active else { return }
        store.show()
    }

    private func hide() {
        if liveScanner.running { liveScanner.stop() }
        if scanCamera.running { scanCamera.cancel() }
        store.hide()
    }

    var body: some View {
        VStack(spacing: 0) {
            if store.enabled, phase == .active {
                WorldTabs(store: store)
                if store.section != .scans, let message = store.notice {
                    Text(message).font(.callout).foregroundStyle(gold)
                        .padding(.horizontal).padding(.bottom, 8).accessibilityAddTraits(.isStaticText)
                }
                // Access to one's pending submissions and withdrawal survives
                // loss of World eligibility. No upload without both live gates.
                if store.section == .scans {
                    WorldScans(store: store, camera: scanCamera, video: liveScanner)
                } else if let current = store.snapshot {
                    // A monotonic guard in the model also expires stalled reads even
                    // while a request is in flight or this timeline is throttled.
                    TimelineView(.periodic(from: .now, by: 1)) { _ in
                        if current.fresh {
                            switch store.section {
                            case .map:
                                WorldMap(store: store, live: store.live, world: current)
                            case .scans:
                                EmptyView()
                            case .meet:
                                WorldMeetings(store: store, world: current)
                            case .pages:
                                WorldPages(store: store, world: current)
                            }
                        } else { ProgressView("Ανανέωση…") }
                    }
                } else if store.notice == nil {
                    Spacer()
                    ProgressView("Φόρτωση…")
                    Spacer()
                } else {
                    Button("Δοκίμασε ξανά") { Task { await store.refresh() } }.frame(minHeight: 44)
                    Spacer()
                }
            } else if phase == .active {
                ContentUnavailableView("Η προβολή διακόπηκε", systemImage: "lock.shield",
                    description: Text("Κλείσε την καταγραφή ή τη μετάδοση οθόνης για να συνεχίσεις."))
            }
        }
        .navigationDestination(item: $store.destination) { target in target.screen(token: store.token) }
        .background(Color.black.ignoresSafeArea())
        .background(WorldPrivacyShield().frame(width: 0, height: 0))
        .toolbar {
            ToolbarItem(placement: .cancellationAction) {
                Button("Κλείσιμο") { hide(); close() }
            }
            ToolbarItem(placement: .confirmationAction) {
                Button { Task { await store.refresh() } } label: {
                    Label("Ανανέωση", systemImage: "arrow.clockwise")
                }.disabled(!store.enabled || store.busy)
            }
        }
        .onAppear { resume() }
        .onDisappear { hide() }
        .onChange(of: account.token) { _, _ in hide(); close() }
        .onChange(of: phase) { _, value in
            if value == .active { resume() } else { hide() }
        }
        .onReceive(NotificationCenter.default.publisher(for: UIApplication.willResignActiveNotification)) { _ in
            hide()
        }
        .onReceive(NotificationCenter.default.publisher(for: UIApplication.didBecomeActiveNotification)) { _ in
            resume()
        }
        .onReceive(NotificationCenter.default.publisher(for: UIScreen.capturedDidChangeNotification)) { _ in
            if UIScreen.main.isCaptured { hide() } else { resume() }
        }
        .onReceive(NotificationCenter.default.publisher(for: UIApplication.userDidTakeScreenshotNotification)) { _ in
            store.live.end("Η κοινοποίηση σταμάτησε.")
        }
    }
}

private struct WorldTabs: View {
    @ObservedObject var store: WorldStore

    var body: some View {
        ViewThatFits(in: .horizontal) {
            tabs
            ScrollView(.horizontal, showsIndicators: false) { tabs }
        }
        .padding(.horizontal, 12).padding(.vertical, 8)
        .disabled(store.busy)
    }

    private var tabs: some View {
        HStack(spacing: 4) {
            ForEach(WorldSection.allCases, id: \.self) { tab in
                let current = store.section == tab
                Button { store.select(tab) } label: {
                    Text(tab.rawValue).font(.subheadline.weight(.semibold))
                        .padding(.horizontal, 10).frame(minHeight: 44)
                        .foregroundStyle(current ? Color.black : Color.white)
                        .background(current ? gold : Color.white.opacity(0.09), in: Capsule())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(current ? .isSelected : [])
            }
        }.fixedSize(horizontal: true, vertical: false)
    }
}

// Install the cover synchronously on the actual window before an app-switcher
// snapshot, in addition to the SwiftUI scene handler which clears private state.
private struct WorldPrivacyShield: UIViewRepresentable {
    final class GuardView: UIView {
        private let cover = UIView()

        override func didMoveToWindow() {
            super.didMoveToWindow()
            let center = NotificationCenter.default
            center.removeObserver(self)
            cover.removeFromSuperview()
            guard let window else { return }
            cover.backgroundColor = .black
            cover.autoresizingMask = [.flexibleWidth, .flexibleHeight]
            center.addObserver(self, selector: #selector(obscure),
                               name: UIApplication.willResignActiveNotification, object: nil)
            center.addObserver(self, selector: #selector(obscure),
                               name: UIScene.willDeactivateNotification, object: window.windowScene)
            center.addObserver(self, selector: #selector(reveal),
                               name: UIApplication.didBecomeActiveNotification, object: nil)
            center.addObserver(self, selector: #selector(reveal),
                               name: UIScene.didActivateNotification, object: window.windowScene)
        }

        @objc private func obscure(_ notification: Notification) {
            guard let window else { return }
            cover.frame = window.bounds
            window.addSubview(cover)
        }
        @objc private func reveal(_ notification: Notification) { cover.removeFromSuperview() }
    }

    func makeUIView(context: Context) -> GuardView { GuardView() }
    func updateUIView(_ uiView: GuardView, context: Context) {}
}
