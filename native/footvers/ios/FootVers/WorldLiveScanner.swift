import ARKit
import CoreLocation
import CoreMedia
import SceneKit
import SwiftUI

@MainActor
final class LiveScanDisplay: ObservableObject {
    @Published var preview: ARSCNView?
    @Published var marker: LiveScanMarker?
    @Published var points = [SIMD3<Float>]()
    @Published var hasDepth = false
    @Published var hint = ""
}

// ARSCNView owns the session delegate. Its view delegate forwards session
// failures without retaining the camera or any frame in the main queue.
private final class LiveScanObserver: NSObject, ARSCNViewDelegate {
    let interrupt: @MainActor () -> Void
    @MainActor private var tracked = false
    init(_ interrupt: @escaping @MainActor () -> Void) { self.interrupt = interrupt }

    func sessionWasInterrupted(_ session: ARSession) {
        DispatchQueue.main.async { [interrupt] in interrupt() }
    }

    func session(_ session: ARSession, didFailWithError error: Error) {
        DispatchQueue.main.async { [interrupt] in interrupt() }
    }

    // Also catch a tracking loss shorter than the sampling interval.
    func session(_ session: ARSession, cameraDidChangeTrackingState camera: ARCamera) {
        let normal: Bool
        if case .normal = camera.trackingState { normal = true } else { normal = false }
        DispatchQueue.main.async { [weak self] in
            guard let self else { return }
            if normal { self.tracked = true }
            else if self.tracked { self.interrupt() }
        }
    }

    func sessionShouldAttemptRelocalization(_ session: ARSession) -> Bool { false }
}

// This mode is local and transient. The owner provides access deadlines
// from the existing scans read. It has no upload, photo or recording path.
@MainActor
final class WorldLiveScanner: NSObject, ObservableObject, CLLocationManagerDelegate {
    static var supported: Bool { ARWorldTrackingConfiguration.isSupported }
    @Published private(set) var running = false
    @Published private(set) var message: String?
    let display = LiveScanDisplay()
    private weak var store: WorldStore?
    private weak var camera: WorldScanCamera?
    private var location: CLLocationManager?
    private var observer: LiveScanObserver?
    private var overlay: SCNNode?
    private var surface: SCNNode?
    private var cloud = LiveScanCloud()
    private var timing: LiveScanTiming?
    private var measuredAt: Double?
    private var permissionEnd = ContinuousClock.now
    private var timer: Task<Void, Never>?

    var ticket: UUID? { timing?.ticket }
    private var host: Double { CMClockGetTime(CMClockGetHostTimeClock()).seconds }
    private var wall: Double { Date().timeIntervalSince1970 }

    private var eligible: Bool {
        guard let store, let camera else { return false }
        return store.foreground && store.section == .scans && store.snapshot?.fresh == true &&
            !store.live.sharing && !store.live.starting && !camera.running && camera.permission == .ready &&
            ContinuousClock.now < permissionEnd && timing?.active(host: host, wall: wall) == true
    }

    func renew(_ server: WorldTime) {
        // A late response cannot revive an expired running session.
        guard !running || eligible else {
            stop("Έληξε η πρόσβαση στη ζωντανή σάρωση. Ξεκίνησε ξανά.")
            return
        }
        permissionEnd = server.started.advanced(by: .seconds(25))
    }

    func begin(_ store: WorldStore, camera: WorldScanCamera, server: WorldTime) {
        guard !running else { return }
        self.store = store
        self.camera = camera
        renew(server)
        timing = LiveScanTiming(host: host, wall: wall)
        guard Self.supported, eligible, abs(server.now.timeIntervalSinceNow) <= 30, let cycle = ticket else {
            stop("Έλεγξε τη συσκευή, την ώρα και τις άδειες κάμερας και ακριβούς θέσης.")
            return
        }
        message = nil
        display.hint = "Περιμένουμε ακρίβεια έως 10 μ. στην περιοχή του Τσιρείου."
        running = true
        let manager = CLLocationManager()
        location = manager
        manager.delegate = self
        manager.desiredAccuracy = kCLLocationAccuracyBest
        manager.distanceFilter = kCLDistanceFilterNone
        manager.pausesLocationUpdatesAutomatically = false
        manager.allowsBackgroundLocationUpdates = false
        manager.startUpdatingLocation()
        // Poll only the latest exposure, with no pending frame queue. The
        // watchdog also runs when the camera or location callbacks stall.
        timer = Task { @MainActor [weak self] in
            while !Task.isCancelled {
                do { try await Task.sleep(for: .milliseconds(100)) } catch { return }
                guard let self, self.ticket == cycle else { return }
                self.tick(cycle)
            }
        }
    }

    private func startVideo(_ cycle: UUID) {
        guard ticket == cycle, eligible, display.preview == nil, timing?.position != nil else { return }
        let view = ARSCNView(frame: .zero, options: nil)
        view.scene = SCNScene()
        view.automaticallyUpdatesLighting = false
        let node = SCNNode(), patches = SCNNode()
        view.scene.rootNode.addChildNode(patches)
        view.scene.rootNode.addChildNode(node)
        surface = patches
        overlay = node
        observer = LiveScanObserver { [weak self] in
            guard let self, self.ticket == cycle else { return }
            self.stop("Η κάμερα διακόπηκε. Ξεκίνησε νέα σάρωση.")
        }
        view.delegate = observer
        let config = ARWorldTrackingConfiguration()
        config.worldAlignment = .gravity
        config.providesAudioData = false
        config.isCollaborationEnabled = false
        config.isLightEstimationEnabled = false
        if ARWorldTrackingConfiguration.supportsFrameSemantics(.sceneDepth) {
            config.frameSemantics = [.sceneDepth]
        }
        display.hint = "Στάσου σε ασφαλές σημείο. Κίνησε αργά το κινητό λίγο στο πλάι."
        display.preview = view
        view.session.run(config, options: [.resetTracking, .removeExistingAnchors])
    }

    private func tick(_ cycle: UUID) {
        guard eligible else {
            stop("Έληξε η πρόσβαση, η θέση ή η ροή της κάμερας. Έλεγξε το σήμα και ξεκίνησε ξανά.")
            return
        }
        let now = host
        if let measuredAt, now - measuredAt >= 0.5 { surface?.geometry = nil }
        if let measuredAt, now - measuredAt >= 1.5 {
            clearModel()
            display.hint = "Δεν βλέπουμε αρκετές λεπτομέρειες. Στόχευσε μια φωτισμένη επιφάνεια με υφή."
        }
        guard let frame = display.preview?.session.currentFrame else { return }
        let normal: Bool
        switch frame.camera.trackingState {
        case .normal: normal = true
        default:
            if timing?.tracking == true {
                stop("Χάθηκε η παρακολούθηση 3D. Στάσου σταθερά σε φωτεινό σημείο και ξεκίνησε ξανά.")
                return
            }
            normal = false
        }
        let stamp = frame.timestamp
        let time = host
        guard timing?.accept(stamp, ticket: cycle, host: time, wall: Date().timeIntervalSince1970,
                             normal: normal) == true else { return }
        let result = cloud.integrate(frame)
        guard result.measured else {
            surface?.geometry = nil
            return
        }
        guard ticket == cycle, eligible, host - stamp < 0.5 else {
            stop("Η λήψη καθυστέρησε. Ξεκίνησε ξανά.")
            return
        }
        measuredAt = stamp
        surface?.geometry = result.surface?.overlay()
        overlay?.geometry = cloud.overlay()
        display.points = cloud.vertices
        if display.hasDepth != result.depth { display.hasDepth = result.depth }
        if !display.hint.isEmpty { display.hint = "" }
    }

    func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        guard manager === location else { return }
        if !eligible || manager.accuracyAuthorization != .fullAccuracy {
            stop("Η άδεια ακριβούς θέσης άλλαξε. Έλεγξε τις Ρυθμίσεις.")
        }
    }

    func locationManager(_ manager: CLLocationManager, didFailWithError error: Error) {
        guard manager === location else { return }
        if timing?.position == nil && (error as? CLError)?.code == .locationUnknown { return }
        stop("Χάθηκε το σήμα θέσης. Δοκίμασε ξανά από ασφαλές σημείο.")
    }

    func locationManager(_ manager: CLLocationManager, didUpdateLocations locations: [CLLocation]) {
        guard manager === location, let cycle = ticket else { return }
        guard eligible, manager.accuracyAuthorization == .fullAccuracy, let last = locations.last,
              last.sourceInformation?.isSimulatedBySoftware != true,
              let ms = ScanExposureClock.milliseconds(last.timestamp.timeIntervalSince1970) else {
            stop("Δεν επιβεβαιώθηκε η ακριβής θέση. Ξεκίνησε ξανά.")
            return
        }
        let fix = ScanObservation(latitude: last.coordinate.latitude, longitude: last.coordinate.longitude,
                                  accuracy: last.horizontalAccuracy, observed: ms)
        if let prior = timing?.position, prior.observed >= ms { return }
        let now = host, utc = wall
        guard timing?.update(fix, host: now, wall: utc) == true else {
            if timing?.position != nil { stop("Η θέση βγήκε από την περιοχή ή έχασε την ακρίβειά της.") }
            else if fix.accuracy > 0 && fix.accuracy <= 10 && !fix.precise {
                display.hint = "Η σάρωση λειτουργεί μόνο εντός του χάρτη Τσιρείου."
            }
            return
        }
        display.marker = LiveScanMarker(fix)
        startVideo(cycle)
    }

    private func clearModel() {
        surface?.geometry = nil
        overlay?.geometry = nil
        cloud = LiveScanCloud()
        measuredAt = nil
        display.points = []
        display.hasDepth = false
    }

    func stop(_ reason: String? = nil) {
        timing = nil
        timer?.cancel()
        timer = nil
        location?.delegate = nil
        location?.stopUpdatingLocation()
        location = nil
        let view = display.preview
        view?.isHidden = true
        view?.delegate = nil
        view?.session.pause()
        view?.isPlaying = false
        view?.scene.background.contents = nil
        clearModel()
        overlay?.removeFromParentNode()
        overlay = nil
        surface?.removeFromParentNode()
        surface = nil
        observer = nil
        display.preview = nil
        display.marker = nil
        display.hint = ""
        camera = nil
        store = nil
        message = reason
        running = false
    }
}
