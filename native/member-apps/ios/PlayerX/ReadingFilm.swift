import AVFoundation
import SwiftUI
import UniformTypeIdentifiers

/// The URL grant, player item and markers live only for this foreground exercise.
@MainActor
final class ReadingFilm: ObservableObject {
    static let stages = ["Πριν","Απόφαση","Μετά"]
    @Published var picking = false
    @Published private(set) var points: FilmPoints?
    @Published private(set) var playing = false
    @Published private(set) var selected = 0
    @Published private(set) var clock = 0.0
    @Published private(set) var slow = false
    @Published private(set) var message = ""
    let player = AVPlayer()
    private var file: URL?
    var hasClip: Bool { file != nil }
    private var itemStatus: NSKeyValueObservation?
    private var clockObserver: Any?
    private var ownsAudio = false
    private var preparation: Task<Void,Never>?
    private var generation = 0
    private var seekNumber = 0
    private var untilDecision = false

    init() {
        player.allowsExternalPlayback = false
        player.actionAtItemEnd = .pause
    }

    func choose() {
        close()
        picking = true
    }

    func open(_ url: URL) {
        close()
        guard UIApplication.shared.applicationState == .active, url.isFileURL,
              url.pathExtension.lowercased() == "mp4", url.startAccessingSecurityScopedResource()
        else { fail(); return }
        file = url
        do {
            let metadata = try url.resourceValues(forKeys:[.isRegularFileKey,.isSymbolicLinkKey,.fileSizeKey,.isUbiquitousItemKey])
            guard metadata.isRegularFile == true, metadata.isSymbolicLink != true, metadata.isUbiquitousItem != true,
                  let bytes = metadata.fileSize, bytes <= FilmPoints.maxBytes else { fail(); return }
            let handle = try FileHandle(forReadingFrom:url)
            defer { try? handle.close() }
            guard let prefix = try handle.read(upToCount:12), FilmPoints.mp4(bytes:bytes,lead:prefix) else { fail(); return }
        } catch { fail(); return }
        let current = generation
        message = "Έλεγχος βίντεο…"
        let asset = AVURLAsset(url:url, options:[
            AVURLAssetReferenceRestrictionsKey:AVAssetReferenceRestrictions.forbidAll.rawValue,
            AVURLAssetAllowsCellularAccessKey:false, AVURLAssetAllowsExpensiveNetworkAccessKey:false,
            AVURLAssetAllowsConstrainedNetworkAccessKey:false
        ])
        preparation = Task { [weak self] in
            do {
                let duration = try await asset.load(.duration)
                let tracks = try await asset.loadTracks(withMediaType:.video)
                guard let self, generation == current, !Task.isCancelled else { return }
                guard !tracks.isEmpty, let stops = FilmPoints(duration.seconds) else { fail(); return }
                attach(AVPlayerItem(asset:asset),stops,current)
            } catch {
                if self?.generation == current { self?.fail() }
            }
        }
        DispatchQueue.main.asyncAfter(deadline:.now()+12) { [weak self] in
            if let self, generation == current, points == nil { fail() }
        }
    }

    private func attach(_ item: AVPlayerItem,_ stops: FilmPoints,_ current: Int) {
        player.replaceCurrentItem(with:item)
        itemStatus = item.observe(\.status,options:[.initial,.new]) { [weak self] item,_ in
            Task { @MainActor [weak self] in
                guard let self, current == generation, player.currentItem === item else { return }
                if item.status == .failed { fail(); return }
                guard item.status == .readyToPlay, points == nil else { return }
                points = stops
                message = ""
                clockObserver = player.addPeriodicTimeObserver(forInterval:CMTime(value:1,timescale:15),
                                                              queue:.main) { [weak self] now in
                    Task { @MainActor [weak self] in
                        guard let self, current == generation, playing, now.seconds.isFinite,
                              let marks = points else { return }
                        clock = min(marks.duration,max(0,now.seconds))
                        if untilDecision && clock >= marks.stops[1] { visit(1) }
                    }
                }
                visit(0)
            }
        }
    }

    func pause() {
        seekNumber += 1
        untilDecision = false
        player.pause()
        playing = false
        if ownsAudio {
            ownsAudio = false
            try? AVAudioSession.sharedInstance().setActive(false)
        }
    }

    private func play(_ replay: Bool) {
        guard points != nil, UIApplication.shared.applicationState == .active else { return }
        do {
            let session = AVAudioSession.sharedInstance()
            try session.setCategory(.playback,options:.mixWithOthers)
            try session.setActive(true)
            ownsAudio = true
            playing = true
            untilDecision = replay
            player.playImmediately(atRate:slow ? 0.5 : 1)
        } catch { fail() }
    }

    func toggle() {
        guard let stops = points else { return }
        if playing { pause() }
        else if clock >= stops.duration { seek(0,thenPlay:true) }
        else { play(false) }
    }
    func speed() { pause(); slow.toggle() }
    func replay() {
        guard let marks = points else { return }
        selected = 0
        seek(marks.stops[0],thenPlay:true,replay:true)
    }
    func visit(_ index: Int) {
        guard let marks = points, marks.stops.indices.contains(index) else { return }
        selected = index
        seek(marks.stops[index])
    }
    func seek(_ seconds: Double,thenPlay: Bool = false,replay: Bool = false) {
        guard let marks = points else { return }
        pause()
        let number = seekNumber
        clock = min(marks.duration,max(0,seconds))
        message = ""
        player.seek(to:CMTime(seconds:clock,preferredTimescale:600),
                    toleranceBefore:.zero,toleranceAfter:.zero) { [weak self] finished in
            Task { @MainActor [weak self] in
                guard let self, seekNumber == number, finished, thenPlay else { return }
                play(replay)
            }
        }
    }

    func mark() {
        pause()
        message = points?.mark(selected,at:clock) == true
            ? "Το σημείο ορίστηκε." : "Διατήρησε τη σειρά Πριν, Απόφαση, Μετά."
    }

    func finish(_ item: AVPlayerItem?) {
        guard let item, item === player.currentItem else { return }
        pause()
        clock = points?.duration ?? 0
    }

    func fail() {
        close()
        message = "Το βίντεο δεν είναι διαθέσιμο. Επίλεξε τοπικό MP4 έως 100 MiB και 3 λεπτά."
    }

    func close() {
        generation += 1
        preparation?.cancel()
        preparation = nil
        itemStatus = nil
        if let clockObserver { player.removeTimeObserver(clockObserver) }
        clockObserver = nil
        pause()
        player.currentItem?.cancelPendingSeeks()
        player.replaceCurrentItem(with:nil)
        file?.stopAccessingSecurityScopedResource()
        file = nil
        points = nil
        picking = false
        selected = 0
        clock = 0
        slow = false
        message = ""
    }
}

/// Keep the picker on the stable root, outside the view hidden during app switching.
struct ReadingFilmPicker: ViewModifier {
    @ObservedObject var model: MemberSession
    @ObservedObject var film: ReadingFilm
    @Environment(\.scenePhase) private var lifecycle

    func body(content: Content) -> some View {
        content
            .fileImporter(isPresented:$film.picking,allowedContentTypes:[.mpeg4Movie]) { result in
                model.pickedFilm(result)
            }
            .onChange(of:lifecycle) { _,phase in
                if phase != .active && film.hasClip { film.close() }
            }
            .onDisappear {
                // A compact device can temporarily cover the presenting window
                // with its document picker. There is no clip open during selection.
                if !film.picking || film.hasClip { film.close() }
            }
            .onReceive(NotificationCenter.default.publisher(for:AVPlayerItem.didPlayToEndTimeNotification)) { event in
                film.finish(event.object as? AVPlayerItem)
            }
            .onReceive(NotificationCenter.default.publisher(for:AVPlayerItem.failedToPlayToEndTimeNotification)) { event in
                if let item = event.object as? AVPlayerItem, item === film.player.currentItem { film.fail() }
            }
            .onReceive(NotificationCenter.default.publisher(for:AVPlayerItem.playbackStalledNotification)) { event in
                if let item = event.object as? AVPlayerItem, item === film.player.currentItem { film.fail() }
            }
            .onReceive(NotificationCenter.default.publisher(for:AVAudioSession.interruptionNotification)) { _ in
                if film.hasClip { film.close() }
            }
            .onReceive(NotificationCenter.default.publisher(for:AVAudioSession.routeChangeNotification)) { note in
                if (note.userInfo?[AVAudioSessionRouteChangeReasonKey] as? UInt)
                    == AVAudioSession.RouteChangeReason.oldDeviceUnavailable.rawValue { film.pause() }
            }
    }
}
