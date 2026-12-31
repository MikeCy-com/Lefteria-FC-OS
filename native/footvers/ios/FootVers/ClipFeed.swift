import SwiftUI
import AVFoundation

private final class ClipSurface: UIView {
    override class var layerClass: AnyClass { AVPlayerLayer.self }
    var movie: AVPlayerLayer { layer as! AVPlayerLayer }
}

private struct ClipPicture: UIViewRepresentable {
    let player: AVQueuePlayer

    func makeUIView(context: Context) -> ClipSurface {
        let surface = ClipSurface()
        surface.movie.videoGravity = .resizeAspect
        surface.movie.player = player
        return surface
    }
    func updateUIView(_ surface: ClipSurface, context: Context) {
        surface.movie.player = player
    }
    static func dismantleUIView(_ surface: ClipSurface, coordinator: ()) {
        surface.movie.player = nil
    }
}

// Each looper replica gets a new identity. A drag belongs only to the item
// on which it began, and previews update the label without repeated seeks.
private struct ClipTransport: View {
    let elapsed, duration: Double
    let enabled: Bool
    let seek, skip: (Double) -> Void
    @State private var editing = false
    @State private var preview: Double?

    private var end: Double { ClipTime.seek(duration, duration: duration) ?? 0 }
    private var ready: Bool { enabled && elapsed.isFinite && elapsed >= 0 && end > 0 }
    private var current: Double { preview ?? elapsed }
    private var from: String { ClipTime.label(current) }
    private var total: String { duration > 0 ? ClipTime.label(duration) : "--:--" }

    private func step(_ delta: Double, _ symbol: String, _ label: String) -> some View {
        Button { skip(delta) } label: {
            Image(systemName: symbol).font(.system(size: 21, weight: .semibold))
                .foregroundStyle(gold).frame(width: 44, height: 44).contentShape(Rectangle())
        }
        .disabled(!ready || editing || (delta < 0 ? elapsed <= 0 : elapsed >= end))
        .accessibilityLabel(label)
    }

    private var slider: some View {
        let binding = Binding<Double>(get: { ready ? min(current, end) : 0 }, set: { value in
            guard ready else { return }
            if editing { preview = value }
            else { seek(value) } // Keyboard adjustments outside a drag.
        })
        return Slider(value: binding, in: 0...(end > 0 ? end : 1), onEditingChanged: { dragging in
            editing = dragging
            if !dragging {
                if ready, let preview { seek(preview) }
                preview = nil
            }
        })
        .tint(gold).frame(minHeight: 44)
        .accessibilityLabel("Θέση στο βίντεο")
        .accessibilityValue("\(from) από \(total)")
        .accessibilityAdjustableAction { direction in
            guard ready, !editing else { return }
            switch direction {
            case .increment: skip(5)
            case .decrement: skip(-5)
            @unknown default: break
            }
        }
        .disabled(!ready)
    }

    private func stamp(_ value: String) -> some View {
        Text(value).font(.footnote.weight(.semibold).monospacedDigit())
            .lineLimit(1).minimumScaleFactor(0.7).accessibilityHidden(true)
    }

    var body: some View {
        HStack(spacing: 4) {
            step(-5, "gobackward.5", "5 δευτερόλεπτα πίσω")
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 6) {
                    stamp(from).fixedSize()
                    slider.frame(minWidth: 88)
                    stamp(total).fixedSize()
                }
                VStack(spacing: 0) {
                    HStack { stamp(from); Spacer(); stamp(total) }
                    slider
                }.padding(.top, 6)
            }
            step(5, "goforward.5", "5 δευτερόλεπτα μπροστά")
        }
        .background(.black.opacity(0.72), in: RoundedRectangle(cornerRadius: 18))
        .onChange(of: ready) { _, available in
            if !available { editing = false; preview = nil }
        }
    }
}

@MainActor
struct ClipFeed: View {
    @ObservedObject var model: StreamModel
    let token: String
    private let feedID: UUID
    @Environment(\.dynamicTypeSize) private var typeSize
    @Environment(\.dismiss) private var close
    @Environment(\.scenePhase) private var phase
    @State private var channel = Channel.community
    @State private var pages = ClipPages()
    @State private var position = 0
    @State private var generation = UUID()
    @State private var shown = false
    @State private var loading = false
    @State private var failed = false
    @State private var changing = false
    @State private var notice: String?
    @State private var post: Post?
    @State private var lease: UUID?
    @State private var player: AVQueuePlayer?
    @State private var loop: AVPlayerLooper?
    @State private var file: URL?
    @State private var muted = true
    @State private var paused = false
    @State private var panel: MemberPanel?
    @State private var reporting = false
    @GestureState private var drag: CGFloat = 0

    init(model: StreamModel, token: String, launch: ClipLaunch) {
        self.model = model
        self.token = token
        feedID = launch.feedID
        _channel = State(initialValue: launch.channel)
        _pages = State(initialValue: launch.pages)
        _position = State(initialValue: launch.position)
    }

    private var active: Bool {
        shown && phase == .active && panel == nil && model.token == token && !token.isEmpty && model.feedID == feedID
    }
    private func live(_ request: UUID) -> Bool {
        request == generation && active && PlaybackLease.shared.owns(lease) && !Task.isCancelled
    }
    private var selected: ClipReference? {
        pages.references.indices.contains(position) ? pages.references[position] : nil
    }
    private var hasNext: Bool { position + 1 < pages.references.count || pages.next != nil }

    private func clearPlayback() {
        lease = nil
        player?.pause()
        player?.currentItem?.cancelPendingSeeks()
        loop?.disableLooping()
        player?.removeAllItems()
        player = nil; loop = nil; post = nil
        if let file { try? FileManager.default.removeItem(at: file) }
        file = nil
    }

    private func reset() {
        generation = UUID()
        PlaybackLease.shared.release(lease)
        paused = false; changing = false; failed = false; loading = false; reporting = false; notice = nil
    }

    private func dismiss() {
        shown = false; reset(); close()
    }

    private func move(_ step: Int) {
        guard active, !reporting, !changing else { return }
        if step < 0 {
            guard position > 0 else { return }
            position -= 1
        } else {
            guard hasNext, selected != nil else { return }
            position += 1
        }
        reset()
    }

    private func present(_ destination: MemberPanel) {
        guard active, !changing else { return }
        panel = destination
        reset()
    }

    private func verify(_ ref: ClipReference, _ request: UUID) async throws -> Post {
        guard live(request), selected == ref else { throw CancellationError() }
        let source: Post = try await API.request(API.social + ref.detail, token: token)
        guard live(request), selected == ref else { throw CancellationError() }
        guard ref.matches(source) else { throw ClientFailure.unauthorised }
        return source
    }

    // Disk I/O stays off the main actor. No reusable cache or media URL
    // survives a cancelled transfer.
    private nonisolated static func stage(_ bytes: Data) async throws -> URL {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("fv-\(UUID()).mp4")
        do {
            try Task.checkCancellation()
            try bytes.write(to: url, options: [.atomic, .completeFileProtection])
            try Task.checkCancellation()
            return url
        } catch {
            try? FileManager.default.removeItem(at: url)
            throw error
        }
    }

    private func prepare(_ ref: ClipReference, _ request: UUID) async throws {
        _ = try await verify(ref, request)
        let bytes = try await API.playback(API.social + ref.content, token: token)
        guard live(request), selected == ref else { throw CancellationError() }
        let url = try await Self.stage(bytes)
        guard live(request), selected == ref else {
            try? FileManager.default.removeItem(at: url)
            throw CancellationError()
        }
        file = url
        let asset = AVURLAsset(url: url)
        guard try await asset.load(.isPlayable) else { throw ClientFailure.unavailable }
        let source = try await verify(ref, request)
        guard live(request), selected == ref, file == url else { throw CancellationError() }
        let queue = AVQueuePlayer()
        queue.allowsExternalPlayback = false
        queue.isMuted = muted
        loop = AVPlayerLooper(player: queue, templateItem: AVPlayerItem(asset: asset))
        player = queue
        post = source
        loading = false
        queue.play()
    }

    // Only the selected clip may download bytes. Every switch cancels the
    // old task and invalidates its generation before starting another one.
    private func load(_ request: UUID) async {
        guard live(request) else { return }
        loading = true
        defer { if generation == request { loading = false } }
        do {
            for _ in 0..<ClipPages.scanLimit {
                guard selected == nil, let offset = pages.next else { break }
                guard let path = channel.path(offset: offset) else { throw ClientFailure.invalidInput }
                let page: SocialFeed = try await API.request(API.social + path, token: token)
                guard live(request) else { return }
                guard pages.append(page, offset: offset) else { throw ClientFailure.unavailable }
            }
            guard let ref = selected else { return }
            try await prepare(ref, request)
            // Long loops or a paused clip must not retain an old grant.
            while live(request) {
                try await Task.sleep(for: .seconds(45))
                _ = try await verify(ref, request)
            }
        } catch {
            if live(request) { reject(error) }
        }
    }

    private func reject(_ error: Error) {
        reset()
        if case ClientFailure.invalidSession = error {
            model.failure(error); dismiss()
        } else {
            failed = true
        }
    }

    private enum Change { case heart, save(Bool), report(PostReportReason) }

    private func apply(_ action: Change, to original: Post, _ request: UUID) async {
        guard live(request), !changing, let ref = selected, ref.matches(original),
              let current = post, ref.matches(current), current.liked == original.liked,
              current.signals?.saved == original.signals?.saved else { return }
        changing = true; notice = nil
        defer { if generation == request { changing = false } }
        do {
            switch action {
            case .heart:
                guard model.features?.posts == true else { return }
                let result: Like = try await API.request(API.social + ref.detail + "/like", "PUT",
                    token: token, body: ["liked": !original.liked])
                guard live(request), selected == ref else { return }
                guard result.liked != original.liked, result.likes_count >= 0 else { throw ClientFailure.conflict }
                let updated = try await verify(ref, request)
                guard live(request), selected == ref else { return }
                guard updated.liked == result.liked else { throw ClientFailure.conflict }
                post = updated
            case .save(let enabled):
                guard FeedMark.save.change(for: original, canPost: false) == enabled else { return }
                let receipt: Post = try await API.request(API.social + ref.detail + "/save", "PUT", token: token,
                    body: ["enabled": enabled, "expected_revision": ref.version])
                guard live(request), selected == ref else { return }
                guard ref.matches(receipt), FeedMark.save.confirms(receipt, for: original, enabled: enabled)
                else { throw ClientFailure.conflict }
                post = receipt
            case .report(let reason):
                try await API.report(original, reason: reason, token: token)
                guard live(request), selected == ref else { return }
                notice = "Λάβαμε την αναφορά σου."
            }
        } catch {
            guard live(request) else { return }
            if case ClientFailure.limited = error { notice = communityNotice(error) }
            else { reject(error) }
        }
    }

    private func change(_ action: Change, _ source: Post) {
        let request = generation
        Task { await apply(action, to: source, request) }
    }

    private func seek(_ seconds: Double, relative: Bool, in queue: AVQueuePlayer, item: AVPlayerItem?,
                      ref: ClipReference, request: UUID) {
        guard live(request), !changing, !reporting, player === queue, let item, item === queue.currentItem,
              item.status == .readyToPlay, selected == ref, let post, ref.matches(post) else { return }
        let now = item.currentTime().seconds
        guard now.isFinite, now >= 0,
              let target = ClipTime.seek(relative ? now + seconds : seconds, duration: item.duration.seconds),
              !relative || seconds < 0 || target > now else { return }
        // The current rate and mute setting stay with the same queue.
        queue.seek(to: CMTime(seconds: target, preferredTimescale: 1_000),
                   toleranceBefore: .zero, toleranceAfter: .zero)
    }

    private func transport(_ queue: AVQueuePlayer, ref: ClipReference, request: UUID) -> some View {
        // This schedule belongs to the mounted controls only. It never renews
        // access or retains a player observer across a lease handoff.
        TimelineView(.periodic(from: .now, by: 0.25)) { _ in
            let item = queue.currentItem
            let broken = queue.status == .failed || item?.status == .failed || loop?.status == .failed
            ClipTransport(elapsed: item?.currentTime().seconds ?? .nan, duration: item?.duration.seconds ?? .nan,
                          enabled: live(request) && !changing && !reporting && item?.status == .readyToPlay,
                          seek: { seek($0, relative: false, in: queue, item: item, ref: ref, request: request) },
                          skip: { seek($0, relative: true, in: queue, item: item, ref: ref, request: request) })
                .id(item.map { ObjectIdentifier($0) })
                .onChange(of: broken, initial: true) { _, unavailable in
                    guard unavailable, live(request), player === queue, item === queue.currentItem else { return }
                    reject(ClientFailure.unavailable)
                }
        }
    }

    private func toggle() {
        guard active, let player else { return }
        paused.toggle()
        if paused { player.pause() } else { player.play() }
    }

    private func control(_ title: String, _ symbol: String, on: Bool = false,
                         perform: @escaping () -> Void) -> some View {
        Button(action: perform) {
            Image(systemName: symbol).font(.system(size: 21, weight: .semibold))
                .foregroundStyle(on ? gold : Color.white)
                .frame(width: 44, height: 44).background(.black.opacity(0.45), in: Circle())
        }.accessibilityLabel(title)
    }

    private var channels: some View {
        Picker("Βίντεο", selection: $channel) {
            ForEach(ClipPages.channels, id: \.self) { Text($0.rawValue).tag($0) }
        }.disabled(changing)
    }

    private func header(compact: Bool) -> some View {
        HStack(spacing: 6) {
            control("Κλείσιμο", "xmark") { dismiss() }
            if compact {
                Menu { channels.pickerStyle(.inline) } label: {
                    ViewThatFits(in: .horizontal) {
                        Label(channel.rawValue, systemImage: "chevron.down").font(.headline).fixedSize()
                        Image(systemName: "line.3.horizontal.decrease.circle").font(.system(size: 23))
                    }.frame(maxWidth: .infinity, minHeight: 44)
                }.accessibilityLabel("Ροή βίντεο").accessibilityValue(channel.rawValue)
            } else {
                channels.pickerStyle(.segmented)
            }
            control(muted ? "Ενεργοποίηση ήχου" : "Σίγαση", muted ? "speaker.slash.fill" : "speaker.wave.2.fill") {
                muted.toggle(); player?.isMuted = muted
            }
        }
    }

    private func caption(_ source: Post, compact: Bool) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Button {
                if source.own { present(.profile) }
                else if let member = source.author.member_id { present(.author(member)) }
            } label: {
                Label(source.author.display_name, systemImage: "person.crop.circle.fill")
                    .font(.headline).foregroundStyle(gold).lineLimit(1).frame(minHeight: 44)
            }.disabled(!source.own && source.author.member_id == nil)
            if !source.body.isEmpty {
                Text(source.body).font(.callout).lineLimit(compact ? 1 : 3)
                    .accessibilityLabel(source.body)
            }
            if let notice { Text(notice).font(.footnote).foregroundStyle(gold).lineLimit(2) }
        }.disabled(changing)
            .frame(maxWidth: .infinity, alignment: .leading)
            .shadow(color: .black, radius: 3)
    }

    @ViewBuilder private func action(_ title: String, _ symbol: String, compact: Bool, selected: Bool = false,
                                     perform: @escaping () -> Void) -> some View {
        if compact {
            Button(action: perform) { Label(title, systemImage: symbol) }
        } else {
            control(title, symbol, on: selected, perform: perform)
        }
    }

    @ViewBuilder private func actions(_ source: Post, compact: Bool) -> some View {
        action(source.liked ? "Αφαίρεση Μου αρέσει" : "Μου αρέσει",
               source.liked ? "heart.fill" : "heart", compact: compact,
               selected: source.liked) { change(.heart, source) }
            .disabled(model.features?.posts != true).accessibilityValue("\(source.likes_count)")
        if !compact {
            Text(source.likes_count, format: .number.notation(.compactName))
                .font(.caption.bold().monospacedDigit()).lineLimit(1)
                .minimumScaleFactor(0.75).accessibilityHidden(true)
        }
        action("Σχόλια", "bubble.left.fill", compact: compact) { present(.comments(source.id)) }
        if let enabled = FeedMark.save.change(for: source, canPost: false) {
            action(enabled ? "Αποθήκευση" : "Αφαίρεση από τα αποθηκευμένα",
                   enabled ? "bookmark" : "bookmark.fill", compact: compact, selected: !enabled) {
                change(.save(enabled), source)
            }
        }
        if source.audience == "public", source.signals?.can_share == true, model.features?.messages == true {
            action("Αποστολή σε φίλο", "paperplane.fill", compact: compact) { present(.share(source)) }
        }
        if source.reportable {
            action("Αναφορά", "flag", compact: compact) {
                if !paused { toggle() }
                reporting = true
            }
        }
    }

    private var navigation: some View {
        HStack(spacing: 6) {
            control("Προηγούμενο βίντεο", "chevron.up") { move(-1) }.disabled(position == 0)
            if player != nil {
                control(paused ? "Συνέχεια" : "Παύση", paused ? "play.fill" : "pause.fill") { toggle() }
            }
            control("Επόμενο βίντεο", "chevron.down") { move(1) }.disabled(!hasNext || selected == nil)
        }.disabled(changing)
    }

    private func controls(_ source: Post, portrait: Bool) -> some View {
        HStack(alignment: .bottom, spacing: 10) {
            VStack(alignment: .leading, spacing: 10) {
                caption(source, compact: !portrait || typeSize.isAccessibilitySize)
                navigation
            }
            if portrait {
                VStack(spacing: 8) { actions(source, compact: false) }
                    .frame(width: 56).disabled(changing)
            } else {
                Menu { actions(source, compact: true) } label: {
                    Image(systemName: "ellipsis").font(.system(size: 22, weight: .bold))
                        .frame(width: 44, height: 44).background(.black.opacity(0.5), in: Circle())
                }.disabled(changing).accessibilityLabel("Ενέργειες βίντεο")
            }
        }
    }

    private func metadata(_ source: Post, portrait: Bool) -> some View {
        ViewThatFits(in: .vertical) {
            controls(source, portrait: portrait).fixedSize(horizontal: false, vertical: true)
            ScrollView { controls(source, portrait: false) }
        }
        .confirmationDialog("Αναφορά ανάρτησης", isPresented: $reporting, titleVisibility: .visible) {
            ForEach(PostReportReason.allCases, id: \.self) { reason in
                Button(reason.title) { change(.report(reason), source) }
            }
            Button("Ακύρωση", role: .cancel) {}
        } message: { Text("Επίλεξε λόγο για να στείλεις την αναφορά στην ομάδα ελέγχου.") }
    }

    private var overlay: some View {
        GeometryReader { frame in
            let portrait = frame.size.height >= 440 && frame.size.height > frame.size.width
            VStack(spacing: 8) {
                header(compact: frame.size.width < 380 || typeSize >= .xLarge)
                if let post {
                    Spacer(minLength: 0)
                    metadata(post, portrait: portrait)
                    if active, let player, let ref = selected {
                        transport(player, ref: ref, request: generation).layoutPriority(1)
                    }
                } else {
                    Spacer(minLength: 0)
                    ViewThatFits(in: .vertical) {
                        status.fixedSize(horizontal: false, vertical: true)
                        ScrollView { status }
                    }.multilineTextAlignment(.center).padding(.horizontal)
                    Spacer(minLength: 0)
                    navigation
                }
            }.frame(maxWidth: .infinity, maxHeight: .infinity)
                .padding(.horizontal, 12).padding(.vertical, 8)
        }
    }

    @ViewBuilder private var status: some View {
        if loading { ProgressView("Αναζήτηση βίντεο…") }
        else if failed {
            VStack {
                Text("Το βίντεο δεν είναι διαθέσιμο.")
                Button("Δοκίμασε ξανά") { reset() }.buttonStyle(.borderedProminent)
            }
        } else if selected == nil && active {
            VStack(spacing: 14) {
                Image(systemName: "play.rectangle").font(.largeTitle)
                Text(position == 0 ? "Δεν βρέθηκαν βίντεο εδώ." : "Δεν υπάρχουν άλλα βίντεο σε αυτή τη σελίδα.")
                if pages.next != nil {
                    Button("Αναζήτηση στις επόμενες αναρτήσεις") { reset() }
                } else {
                    Button("Ανανέωση") { pages = ClipPages(); position = 0; reset() }
                }
            }.buttonStyle(.borderedProminent)
        }
    }

    // Keep the swipe recognizer behind the controls. Vertical movement on
    // the thumb or within scrollable metadata cannot change clips.
    private var picture: some View {
        ZStack {
            Color.black.ignoresSafeArea()
            if let player, active {
                ClipPicture(player: player).ignoresSafeArea().allowsHitTesting(false)
                    .offset(y: drag).animation(.snappy(duration: 0.22), value: drag == 0)
                LinearGradient(colors: [.black.opacity(0.6), .clear, .clear, .black.opacity(0.85)],
                               startPoint: .top, endPoint: .bottom).ignoresSafeArea()
                    .contentShape(Rectangle()).onTapGesture { toggle() }
            }
        }
        .contentShape(Rectangle())
        .simultaneousGesture(DragGesture(minimumDistance: 30)
            .updating($drag) { value, distance, _ in
                let dy = value.translation.height
                guard !changing, !reporting, abs(dy) > 1.5 * abs(value.translation.width) else { return }
                distance = min(110, max(-110, dy * 0.6))
            }.onEnded { value in
                let dy = value.translation.height
                guard abs(dy) > 42, abs(dy) > 1.5 * abs(value.translation.width) else { return }
                move(dy < 0 ? 1 : -1)
            })
    }

    var body: some View {
        ZStack {
            picture
            overlay
            if !active { Color.black.ignoresSafeArea() }
        }
        .foregroundStyle(.white).preferredColorScheme(.dark).privacySensitive()
        .onReceive(NotificationCenter.default.publisher(for: AVPlayerItem.failedToPlayToEndTimeNotification)) { event in
            guard active, let item = event.object as? AVPlayerItem, item === player?.currentItem else { return }
            reject(ClientFailure.unavailable)
        }
        .onAppear { shown = true; reset() }
        .task(id: generation) { [generation] in
            guard !failed, active, self.generation == generation, !Task.isCancelled else { return }
            lease = PlaybackLease.shared.claim {
                clearPlayback()
                // An external handoff invalidates this task. Wait for explicit
                // retry instead of automatically reclaiming another player's lease.
                if self.generation == generation {
                    reset()
                    failed = true
                }
            }
            await load(generation)
        }
        .onChange(of: channel) { _, _ in pages = ClipPages(); position = 0; reset() }
        .onChange(of: model.token) { _, next in if next != token { dismiss() } }
        .onChange(of: phase) { _, next in
            if next == .background { dismiss() }
            else { reset() }
        }
        .sheet(item: $panel, onDismiss: { reset() }) { destination in
            MemberScreen(model: model, token: token, destination: destination)
        }
        .onDisappear { shown = false; reset() }
    }
}
