import AVFoundation
import CoreLocation
import SwiftUI

// Only this rear-camera path can produce a timestamped frame. The camera
// queue never receives a member ID, bearer, position or gallery reference.
private final class ScanCameraSession: NSObject, AVCapturePhotoCaptureDelegate {
    struct Result {
        let photo: WorldScanPhoto
        let captured: Int64
    }

    private struct Request {
        let id: Int64
        let requested: Double
        let clock: ScanExposureClock
        let completion: @MainActor (Result?) -> Void
    }

    let session = AVCaptureSession()
    private let output = AVCapturePhotoOutput()
    private let queue = DispatchQueue(label: "cy.lefteria.footvers.scan.camera", qos: .userInitiated)
    // A caller can dismiss the view while configuration is still queued.
    // Revoke synchronously before enqueuing the potentially blocking stop.
    private let lock = NSLock()
    private var cancelled = false
    private var active: Bool { lock.withLock { !cancelled } }
    private var request: Request?
    private var processed: Result?
    static var hostTime: Double { CMClockGetTime(CMClockGetHostTimeClock()).seconds }

    private func configure() -> Bool {
        guard AVCaptureDevice.authorizationStatus(for: .video) == .authorized,
              let camera = AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: .back),
              let input = try? AVCaptureDeviceInput(device: camera) else { return false }
        session.beginConfiguration()
        defer { session.commitConfiguration() }
        guard session.canSetSessionPreset(.photo), session.canAddInput(input) else { return false }
        session.sessionPreset = .photo
        session.addInput(input)
        guard session.canAddOutput(output) else { return false }
        session.addOutput(output)
        let sizes = camera.activeFormat.supportedMaxPhotoDimensions.filter {
            ScanCrop(Int($0.width), Int($0.height)) != nil
        }
        guard let size = sizes.min(by: { Int($0.width) * Int($0.height) < Int($1.width) * Int($1.height) }),
              output.availablePhotoCodecTypes.contains(.jpeg) else { return false }
        output.maxPhotoDimensions = size
        if output.isZeroShutterLagSupported { output.isZeroShutterLagEnabled = false }
        return true
    }

    func start(completion: @escaping @MainActor (Bool) -> Void) {
        queue.async { [self] in
            if active, configure(), active { session.startRunning() }
            let ready = active && session.isRunning && session.synchronizationClock != nil
            DispatchQueue.main.async { completion(ready) }
        }
    }

    func capture(angle: CGFloat, clock: ScanExposureClock,
                 completion: @escaping @MainActor (Result?) -> Void) {
        queue.async { [self] in
            guard active, request == nil, session.isRunning, !session.isInterrupted,
                  let connection = output.connection(with: .video), connection.isActive,
                  connection.isVideoRotationAngleSupported(angle) else {
                DispatchQueue.main.async { completion(nil) }
                return
            }
            connection.videoRotationAngle = angle
            let settings = AVCapturePhotoSettings(format: [AVVideoCodecKey: AVVideoCodecType.jpeg])
            settings.maxPhotoDimensions = output.maxPhotoDimensions
            request = Request(id: settings.uniqueID, requested: Self.hostTime, clock: clock, completion: completion)
            output.capturePhoto(with: settings, delegate: self)
        }
    }

    func photoOutput(_ output: AVCapturePhotoOutput, didFinishProcessingPhoto photo: AVCapturePhoto,
                     error: Error?) {
        queue.async { [self] in
            guard active, error == nil, let request, photo.resolvedSettings.uniqueID == request.id,
                  session.isRunning, !session.isInterrupted, let sync = session.synchronizationClock,
                  photo.timestamp.isNumeric else { return }
            // AVCapturePhoto.timestamp is the image exposure in the session
            // clock. The callback can arrive considerably later.
            let exposure = CMSyncConvertTime(photo.timestamp, from: sync, to: CMClockGetHostTimeClock())
            guard exposure.isNumeric,
                  let ms = request.clock.exposure(at: exposure.seconds, requested: request.requested,
                                                   returned: Self.hostTime, wall: Date().timeIntervalSince1970),
                  let bytes = photo.fileDataRepresentation(),
                  let cleaned = try? WorldScanPhoto.camera(bytes), active else { return }
            processed = Result(photo: cleaned, captured: ms)
        }
    }

    func photoOutput(_ output: AVCapturePhotoOutput, didFinishCaptureFor resolvedSettings: AVCaptureResolvedPhotoSettings,
                     error: Error?) {
        queue.async { [self] in
            guard let current = request, current.id == resolvedSettings.uniqueID else { return }
            let result = active && error == nil && session.isRunning && !session.isInterrupted ? processed : nil
            request = nil
            processed = nil
            DispatchQueue.main.async { current.completion(result) }
        }
    }

    func stop() {
        lock.withLock { cancelled = true }
        queue.async { [self] in
            request = nil
            processed = nil
            if session.isRunning { session.stopRunning() }
        }
    }
}

@MainActor
final class WorldScanCamera: NSObject, ObservableObject, CLLocationManagerDelegate {
    enum Phase { case idle, starting, ready, shutter, review }
    enum Permission { case camera, location, denied, imprecise, ready }

    struct Shot {
        let photo: WorldScanPhoto
        let fix: ScanFix
        var upload: LocatedFrame { LocatedFrame(jpeg: photo.jpeg, fix: fix) }
    }

    @Published private(set) var phase: Phase = .idle
    @Published private(set) var shots = [Shot]()
    @Published private(set) var observation: ScanObservation?
    @Published private(set) var message: String?
    @Published private(set) var angle: CGFloat?
    @Published private(set) var ticket = UUID()
    private lazy var prompt = CLLocationManager()
    private weak var store: WorldStore?
    private var pipeline: ScanCameraSession?
    private var source: CLLocationManager?
    private var pendingObservation: ScanObservation?
    private var timer: Task<Void, Never>?
    private var clock: ScanExposureClock?
    private var started: Int64 = 0
    private var cameraDeadline = ContinuousClock.now
    private var allowedUntil = ContinuousClock.now
    private var fixedAngle: CGFloat?
    private var shotDeadline: ContinuousClock.Instant?

    var session: AVCaptureSession? { pipeline?.session }
    var running: Bool { phase != .idle }
    var reviewing: Bool { phase == .review }
    var canSend: Bool { reviewing && allowed && ContinuousClock.now < cameraDeadline }

    var permission: Permission {
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .notDetermined: return .camera
        case .authorized: break
        default: return .denied
        }
        switch prompt.authorizationStatus {
        case .notDetermined: return .location
        case .authorizedAlways, .authorizedWhenInUse: break
        default: return .denied
        }
        return prompt.accuracyAuthorization == .fullAccuracy ? .ready : .imprecise
    }

    // System prompts are separate user actions. No callback starts a sensor.
    func requestPermission() {
        guard !running else { return }
        switch permission {
        case .camera:
            AVCaptureDevice.requestAccess(for: .video) { [weak self] _ in
                DispatchQueue.main.async { self?.objectWillChange.send() }
            }
        case .location:
            prompt.delegate = self
            prompt.requestWhenInUseAuthorization()
        default: objectWillChange.send()
        }
    }

    private var allowed: Bool {
        guard let store else { return false }
        guard store.foreground, store.section == .scans, store.snapshot?.fresh == true,
              !store.live.sharing, !store.live.starting, permission == .ready,
              ContinuousClock.now < allowedUntil else { return false }
        guard let clock else { return phase == .idle }
        return abs(clock.epoch + (ScanCameraSession.hostTime - clock.host) - Date().timeIntervalSince1970) <= 0.5
    }

    func renew(_ server: WorldTime) {
        allowedUntil = server.started.advanced(by: .seconds(25))
    }

    func begin(_ store: WorldStore, server: WorldTime) {
        guard !running else { return }
        self.store = store
        renew(server)
        let instant = ScanExposureClock(host: ScanCameraSession.hostTime, epoch: Date().timeIntervalSince1970)
        guard allowed, abs(server.now.timeIntervalSince1970 - instant.epoch) <= 30,
              let start = ScanExposureClock.milliseconds(instant.epoch) else {
            cancel("Έλεγξε τις άδειες, την ώρα και την πρόσβασή σου.")
            return
        }
        started = start
        clock = instant
        phase = .starting
        message = nil
        cameraDeadline = ContinuousClock.now.advanced(by: .seconds(180))
        shotDeadline = ContinuousClock.now.advanced(by: .seconds(20))
        let cycle = ticket
        let camera = ScanCameraSession()
        pipeline = camera
        camera.start { [weak self] ready in
            guard let self, self.ticket == cycle, self.phase == .starting else { return }
            guard ready, self.allowed else {
                self.cancel("Δεν άνοιξε η πίσω κάμερα 4K. Έλεγξε τη συσκευή και τις άδειες.")
                return
            }
            self.shotDeadline = nil
            self.phase = .ready
            self.locate()
        }
        timer = Task { @MainActor [weak self] in
            while !Task.isCancelled {
                do { try await Task.sleep(for: .milliseconds(500)) } catch { return }
                guard let self, self.ticket == cycle else { return }
                self.check()
            }
        }
    }

    private func check() {
        let now = ContinuousClock.now
        guard allowed, now < cameraDeadline, shotDeadline.map({ now < $0 }) ?? true else {
            cancel("Η σάρωση έληξε ή διακόπηκε η πρόσβαση. Ξεκίνησε ξανά.")
            return
        }
        if phase == .ready || phase == .shutter {
            guard session?.isRunning == true, session?.isInterrupted == false else {
                cancel("Η κάμερα διακόπηκε. Ξεκίνησε ξανά.")
                return
            }
        }
        if let observation, !fresh(observation) {
            self.observation = nil
            message = "Αναμονή νέου σήματος θέσης…"
        }
    }

    private func locate() {
        guard allowed, phase == .ready else { cancel(); return }
        let manager = CLLocationManager()
        source = manager
        manager.delegate = self
        manager.desiredAccuracy = kCLLocationAccuracyBest
        manager.distanceFilter = kCLDistanceFilterNone
        manager.pausesLocationUpdatesAutomatically = false
        manager.allowsBackgroundLocationUpdates = false
        manager.startUpdatingLocation()
    }

    private func stopLocation() {
        source?.stopUpdatingLocation()
        source?.delegate = nil
        source = nil
        observation = nil
    }

    private func fresh(_ data: ScanObservation) -> Bool {
        guard let now = ScanExposureClock.milliseconds(Date().timeIntervalSince1970) else { return false }
        return data.usable(started: started, at: now) && data.observed > (shots.last?.fix.captured ?? 0)
    }

    func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        guard manager === source || manager === prompt else { return }
        if running && permission != .ready { cancel("Η πρόσβαση στην ακριβή θέση διακόπηκε.") }
        objectWillChange.send()
    }

    func locationManager(_ manager: CLLocationManager, didFailWithError error: Error) {
        guard manager === source else { return }
        observation = nil
        if (error as? CLError)?.code == .locationUnknown { message = "Αναμονή σήματος θέσης…" }
        else { cancel("Η θέση δεν είναι διαθέσιμη. Έλεγξε τις άδειες και δοκίμασε ξανά.") }
    }

    func locationManager(_ manager: CLLocationManager, didUpdateLocations locations: [CLLocation]) {
        guard manager === source, phase == .ready else { return }
        guard allowed, manager.accuracyAuthorization == .fullAccuracy else { cancel(); return }
        guard let last = locations.last, last.sourceInformation?.isSimulatedBySoftware != true,
              let ms = ScanExposureClock.milliseconds(last.timestamp.timeIntervalSince1970) else {
            observation = nil
            message = "Αναμονή νέου σήματος θέσης…"
            return
        }
        guard ms >= (observation?.observed ?? started) else { return }
        observation = nil
        let data = ScanObservation(latitude: last.coordinate.latitude, longitude: last.coordinate.longitude,
                                   accuracy: last.horizontalAccuracy, observed: ms)
        if !(data.accuracy > 0 && data.accuracy <= 10) {
            message = "Περίμενε ακρίβεια θέσης 10 μ. ή καλύτερη."
        } else if !data.precise {
            message = "Χρειάζεται θέση εντός του χάρτη Τσιρείου, μαζί με το περιθώριο σφάλματος."
        } else if !fresh(data) {
            message = "Αναμονή νέου σήματος θέσης…"
        } else if !shots.allSatisfy({ data.close(to: $0.fix.observation) }) {
            message = "Οι τρεις λήψεις πρέπει να απέχουν έως 100 μ. μεταξύ τους."
        } else {
            observation = data
            message = nil
        }
    }

    func rotate(_ degrees: CGFloat?) {
        guard phase == .ready || phase == .shutter, angle != degrees else { return }
        angle = degrees
    }

    var oriented: Bool { angle != nil && (fixedAngle == nil || angle == fixedAngle) }
    var canCapture: Bool {
        phase == .ready && oriented && observation.map(fresh) == true && allowed && ContinuousClock.now < cameraDeadline
    }

    func shoot() {
        guard canCapture, let current = observation, let pipeline, let clock, let angle else { return }
        phase = .shutter
        // Freeze just the latest observation and stop the location source.
        // Never replace it with a reading collected after the image was taken.
        // Keep it out of the camera queue, so cancellation can purge it now.
        pendingObservation = current
        stopLocation()
        shotDeadline = ContinuousClock.now.advanced(by: .seconds(20))
        let cycle = ticket
        pipeline.capture(angle: angle, clock: clock) { [weak self] result in
            guard let self, self.ticket == cycle, self.phase == .shutter else { return }
            guard self.allowed, self.angle == angle, let result, let current = self.pendingObservation,
                  ContinuousClock.now < self.cameraDeadline else {
                self.cancel("Η λήψη 4K δεν επιβεβαιώθηκε. Κράτησε σταθερή τη συσκευή και ξεκίνησε ξανά.")
                return
            }
            self.shotDeadline = nil
            self.pendingObservation = nil
            guard let fix = ScanFix(current, started: self.started, captured: result.captured,
                                    previous: self.shots.map(\.fix)),
                  !self.shots.contains(where: { $0.photo.jpeg == result.photo.jpeg }) else {
                self.phase = .ready
                self.locate()
                self.message = "Η λήψη χρειάζεται νέο σήμα θέσης και διαφορετική οπτική γωνία."
                return
            }
            self.fixedAngle = angle
            self.shots.append(Shot(photo: result.photo, fix: fix))
            if self.shots.count == 3 {
                self.phase = .review
                self.pipeline?.stop()
                self.pipeline = nil
                self.cameraDeadline = ContinuousClock.now.advanced(by: .milliseconds(
                    max(0, 600_000 - (Int64(Date().timeIntervalSince1970 * 1000) - self.shots[0].fix.observation.observed))))
            } else {
                self.phase = .ready
                self.locate()
            }
        }
    }

    func cancel(_ reason: String? = nil) {
        ticket = UUID()
        timer?.cancel()
        timer = nil
        stopLocation()
        pipeline?.stop()
        pipeline = nil
        store = nil
        shots = []
        pendingObservation = nil
        clock = nil
        started = 0
        angle = nil
        fixedAngle = nil
        shotDeadline = nil
        phase = .idle
        message = reason
    }
}
