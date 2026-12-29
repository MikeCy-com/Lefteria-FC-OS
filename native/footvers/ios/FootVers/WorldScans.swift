import SwiftUI
import PhotosUI

@MainActor
struct WorldScans: View {
    @ObservedObject var store: WorldStore
    @ObservedObject var camera: WorldScanCamera
    @ObservedObject var video: WorldLiveScanner
    @State private var videoConsent = false
    @State private var access: WorldScanList?
    @State private var labels = [UUID: ScanMapLabel]()
    @State private var labelRead = UUID()
    @State private var picked: [PhotosPickerItem] = []
    @State private var photos: [WorldScanPhoto] = []
    @State private var submission = UUID()
    @State private var consent = false
    @State private var reconstruct = false
    @State private var locationConsent = false
    @State private var attempted = false
    @State private var clock: WorldTime?
    @State private var confirming = false
    @State private var removal: WorldScanList.Pending?
    @State private var task: Task<Void, Never>?
    @State private var notice: String?
    @State private var progress = ""

    private var active: Bool {
        store.foreground && store.section == .scans &&
            !store.live.starting && !store.live.sharing
    }

    private var eligible: Bool { active && store.snapshot?.fresh == true }
    private var nextExpiry: ContinuousClock.Instant? { labels.values.map(\.until).min() }

    private func forgetLabels() {
        labelRead = UUID()
        labels.removeAll()
    }

    private var canSubmit: Bool {
        eligible && access?.accepts == true
    }

    private var pending: [WorldScanList.Pending] {
        guard let access else { return [] }
        guard let now = clock?.now else { return access.items }
        return access.items.filter { $0.created_at.addingTimeInterval(86_400) > now }
    }

    private var cameraCycle: UUID? {
        if video.running { return video.ticket }
        return camera.running ? camera.ticket : nil
    }

    private var waiting: Bool {
        cameraCycle == nil && pending.contains { $0.stage == .queued || $0.stage == .processing }
    }

    private func clear() {
        video.stop()
        camera.cancel()
        photos = []
        picked = []
        resetConsent()
    }

    private func resetConsent() {
        submission = UUID()
        videoConsent = false
        consent = false
        reconstruct = false
        locationConsent = false
        attempted = false
        confirming = false
    }

    private func run(_ label: String, operation: @escaping @MainActor () async throws -> Void) {
        guard active, task == nil else { return }
        notice = nil
        progress = label
        task = Task { @MainActor in
            defer { if !Task.isCancelled { task = nil } }
            do {
                guard !Task.isCancelled, active else { return }
                try await operation()
            } catch {
                guard active, !Task.isCancelled else { return }
                switch error {
                case ClientFailure.invalidSession: store.fail(error)
                case ClientFailure.unauthorised:
                    forgetLabels()
                    clear()
                    access = nil
                    notice = "Η πρόσβαση άλλαξε. Έλεγξε ξανά τις εκκρεμείς σαρώσεις σου."
                case ClientFailure.limited:
                    notice = "Έφτασες το όριο υποβολών ή προσπαθειών. Δοκίμασε αργότερα."
                case ClientFailure.conflict:
                    notice = "Η κατάσταση άλλαξε ή η φωτογραφία έχει ήδη υποβληθεί. Κάνε ανανέωση."
                case ClientFailure.invalidInput:
                    if camera.running {
                        clear()
                        notice = "Οι εικόνες ή η θέση δεν επιβεβαιώθηκαν. Ξεκίνησε νέα σάρωση στο Τσίρειο."
                        return
                    }
                    notice = "Χρειάζονται τρεις διαφορετικές φωτογραφίες JPEG, HEIC ή PNG με ανάλυση τουλάχιστον 4K. Κάθε τελική εικόνα πρέπει να χωρά σε 3 MiB."
                default:
                    if camera.reviewing {
                        notice = "Η αποστολή δεν επιβεβαιώθηκε. Η επανάληψη ελέγχει πρώτα αν η ίδια σάρωση έχει ήδη καταχωριστεί."
                    } else {
                        notice = (notice.map { $0 + " " } ?? "") + "Η ενέργεια δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα πριν ξαναδοκιμάσεις."
                    }
                }
            }
        }
    }

    private func refresh(checking ticket: UUID? = nil) async throws {
        guard active, !Task.isCancelled else { throw CancellationError() }
        forgetLabels()
        let read = labelRead
        let start = ContinuousClock.now
        let response = try await API.worldResponse(.scans, token: store.token)
        let result: WorldScanList = try WorldAPI.decode(response.data)
        guard result.valid else { throw ClientFailure.unavailable }
        guard active, !Task.isCancelled else { throw CancellationError() }
        // A foreground eligibility poll can finish after a retry, an upload
        // or a new session. It never replaces a newer direct response.
        if let ticket {
            guard ticket == cameraCycle, task == nil,
                  clock.map({ $0.started <= start }) ?? true else { return }
        }
        clock = try? WorldTime(response.date, started: start)
        access = result.statusOnly
        // The service can return an eligible owner's existing tile even
        // after their submission quota has been used up.
        if eligible, read == labelRead, result.enabled, let clock {
            for item in result.items {
                labels[item.id] = ScanMapLabel(item, server: clock.server, started: start, now: .now)
            }
        }
        if result.items.contains(where: { $0.id == submission }) {
            clear()
            notice = "Η υποβολή σου έχει καταχωριστεί."
        } else if !result.accepts || ((cameraCycle != nil || locationConsent || videoConsent) && !result.offersLocation) {
            if cameraCycle != nil { notice = "Η σάρωση με θέση δεν είναι πλέον διαθέσιμη. Τα τοπικά δεδομένα διαγράφηκαν." }
            clear()
        } else if cameraCycle != nil {
            guard canSubmit, let clock, abs(clock.now.timeIntervalSinceNow) <= 30, camera.permission == .ready else {
                clear()
                notice = "Έληξε η πρόσβαση στη σάρωση με θέση."
                return
            }
            if video.running { video.renew(clock) }
            else { camera.renew(clock) }
        } else if reconstruct && !result.offersReconstruction {
            if attempted { clear() }
            reconstruct = false
            consent = false
            notice = "Η ανακατασκευή δεν είναι διαθέσιμη πλέον. Έλεγξε ξανά την επιλογή σου πριν από την αποστολή."
        }
    }

    private func startVideo() {
        let id = submission
        run("Έλεγχος πρόσβασης στη ζωντανή σάρωση…") {
            try await refresh()
            guard canSubmit, access?.offersLocation == true, !Task.isCancelled, submission == id,
                  videoConsent, photos.isEmpty, picked.isEmpty, cameraCycle == nil else { return }
            guard let clock else { throw ClientFailure.unavailable }
            forgetLabels()
            camera.cancel()
            videoConsent = false
            consent = false
            reconstruct = false
            locationConsent = false
            video.begin(store, camera: camera, server: clock)
        }
    }

    private func startCamera() {
        let id = submission
        run("Έλεγχος πρόσβασης στη σάρωση με θέση…") {
            try await refresh()
            guard canSubmit, !Task.isCancelled, submission == id, consent, reconstruct, locationConsent,
                  access?.offersLocation == true, photos.isEmpty, picked.isEmpty, cameraCycle == nil else { return }
            guard let clock else { throw ClientFailure.unavailable }
            camera.begin(store, server: clock)
        }
    }

    private func prepare(_ items: [PhotosPickerItem]) {
        guard cameraCycle == nil, !items.isEmpty, canSubmit else { return }
        run("Προετοιμασία στη συσκευή…") {
            clear()
            guard items.count == 3 else { throw ClientFailure.invalidInput }
            var frames: [WorldScanPhoto] = []
            for item in items {
                guard active, !Task.isCancelled else { return }
                guard let frame = try await item.loadTransferable(type: WorldScanPhoto.self),
                      !frames.contains(where: { $0.jpeg == frame.jpeg }) else { throw ClientFailure.invalidInput }
                frames.append(frame)
            }
            guard canSubmit, !Task.isCancelled else { return }
            photos = frames
        }
    }

    private func send() {
        guard !video.running else { return }
        let id = submission
        let requested = reconstruct
        let live = camera.reviewing
        let cycle = camera.ticket
        run("Επιβεβαίωση πρόσβασης…") {
            try await refresh()
            // An ambiguous prior response may already be listed. Keep the same
            // nonce and ordered photos on retries, never issue a second scan.
            guard canSubmit, !video.running, !Task.isCancelled, id == submission, requested == reconstruct,
                  consent, let access, camera.ticket == cycle else { return }
            let body: [String: Any]
            if live {
                guard camera.canSend, photos.isEmpty,
                      let clock, let now = ScanExposureClock.milliseconds(clock.now.timeIntervalSince1970),
                      let payload = access.locatedUpload(id: id, shots: camera.shots.map(\.upload),
                          consent: consent, reconstruct: requested, locationConsent: locationConsent, now: now)
                else {
                    clear()
                    notice = "Η σάρωση με θέση έληξε. Χρειάζονται τρεις νέες λήψεις."
                    return
                }
                body = payload
            } else {
                guard !camera.running, !locationConsent, photos.count == 3,
                      let payload = access.upload(id: id, frames: photos.map { $0.jpeg.base64EncodedString() },
                                                  consent: consent, reconstruct: requested) else { return }
                body = payload
            }
            guard canSubmit, !Task.isCancelled, !live || camera.canSend else { return }
            attempted = true
            progress = "Αποστολή τριών εικόνων…"
            try await WorldAPI.post(.scans, token: store.token, body: body)
            guard active, !Task.isCancelled, submission == id, camera.ticket == cycle else { return }
            clear()
            forgetLabels()
            self.access = nil
            notice = "Η σάρωση υποβλήθηκε ιδιωτικά."
            try await refresh()
        }
    }

    private func withdraw(_ item: WorldScanList.Pending) {
        run("Απόσυρση…") {
            guard access?.items.contains(where: { $0.id == item.id }) == true else { throw ClientFailure.conflict }
            forgetLabels()
            try await WorldAPI.post(.withdrawScan, token: store.token, body: ["id": item.id.uuidString.lowercased()])
            guard active, !Task.isCancelled else { return }
            access = nil
            notice = "Η σάρωση αποσύρθηκε."
            try await refresh()
        }
    }

    private var guide: some View {
        Section {
            Label("Ιδιωτική υποβολή · 3 φωτογραφίες 4K", systemImage: "viewfinder")
                .font(.headline).foregroundStyle(gold)
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Text("1 · Αριστερά")
                    Spacer()
                    Text("2 · Κέντρο")
                    Spacer()
                    Text("3 · Δεξιά")
                }.font(.caption.bold()).foregroundStyle(gold)
                Text("Διάλεξε τρία ασφαλή σημεία σε απαλό τόξο γύρω από την ίδια εξωτερική όψη. Μην κοιτάζεις την οθόνη όταν περπατάς. Στάσου ακίνητος πριν από κάθε λήψη.")
                Text("Κράτησε σταθερό ύψος, προσανατολισμό και ζουμ. Φρόντισε πάνω από το μισό κάδρο να είναι κοινό στις διαδοχικές λήψεις.")
            }
            Text("Μόνο από ασφαλές δημόσιο σημείο, χωρίς πρόσωπα, πινακίδες οχημάτων ή ιδιωτικούς χώρους.")
            Text("Το κέντρο κάθε λήψης κόβεται σε 3840 × 2160 ή 2160 × 3840. Αφαιρούνται τα ενσωματωμένα στοιχεία θέσης και τα μεταδεδομένα. Οι φωτογραφίες της συλλογής υποβάλλονται πάντα χωρίς θέση.")
                .font(.callout).foregroundStyle(.secondary)
        } footer: {
            Text("Ιδιωτική πιλοτική συλλογή. Έως δύο υποβολές ανά 24ωρο, ακόμη και μετά από απόσυρση.")
        }
    }

    private var processingChoice: some View {
        VStack(alignment: .leading, spacing: 9) {
            Label("Προαιρετική ανακατασκευή 3D", systemImage: "cube.transparent")
                .font(.headline).foregroundStyle(gold)
            Toggle("Συναινώ στην αυτόματη επεξεργασία αυτών των τριών εικόνων για ιδιωτική ανακατασκευή 3D.",
                   isOn: $reconstruct)
                .tint(gold).disabled(attempted)
            Text("Αν οι λήψεις επαρκούν, δημιουργείται ένα αραιό νέφος σημείων σε σχετική κλίμακα. Οι εικόνες και το αποτέλεσμα μένουν ιδιωτικά για έως 24 ώρες από την υποβολή. Δεν δημοσιεύονται στον χάρτη.")
                .font(.footnote).foregroundStyle(.secondary)
        }.padding(.vertical, 4)
    }

    @ViewBuilder private var editor: some View {
        Section("Επιλογή από τη συσκευή") {
            PhotosPicker(selection: $picked, maxSelectionCount: 3, selectionBehavior: .ordered,
                         matching: .images, preferredItemEncoding: .current) {
                Label(photos.isEmpty ? "Επίλεξε 3 φωτογραφίες" : "Αλλαγή φωτογραφιών", systemImage: "photo.on.rectangle")
                    .frame(minHeight: 44)
            }
            if photos.count == 3 {
                ForEach(Array(photos.enumerated()), id: \.offset) { i, photo in
                    Image(decorative: photo.preview, scale: 1)
                        .resizable().scaledToFit().frame(maxHeight: 245)
                        .accessibilityLabel("Προεπισκόπηση \(i + 1) από 3")
                }
                Toggle("Είμαι ενήλικος, έχω το δικαίωμα να μοιραστώ τις λήψεις και συναινώ στην ιδιωτική αποστολή τους για τον χάρτη Τσιρείου.", isOn: $consent)
                    .tint(gold)
                if access?.offersReconstruction == true { processingChoice }
                Button("Υποβολή ιδιωτικής σάρωσης") { confirming = true }
                    .frame(minHeight: 44).disabled(!consent)
                Button("Εκκαθάριση επιλογής", role: .destructive) { clear() }
            }
        }
    }

    @ViewBuilder private var permissionActions: some View {
        switch camera.permission {
        case .camera:
            Button("Άδεια κάμερας", action: camera.requestPermission).frame(minHeight: 44)
        case .location:
            Button("Άδεια θέσης κατά τη χρήση", action: camera.requestPermission).frame(minHeight: 44)
        case .denied, .imprecise:
            Text("Στις Ρυθμίσεις επίτρεψε την κάμερα και την ακριβή θέση κατά τη χρήση. Έπειτα επέστρεψε εδώ.")
            Button("Ρυθμίσεις FootVers") {
                if let url = URL(string: UIApplication.openSettingsURLString) { UIApplication.shared.open(url) }
            }.frame(minHeight: 44)
        case .ready: EmptyView()
        }
    }

    private var videoChoice: some View {
        Section {
            Label("Ζωντανή σάρωση 3D", systemImage: "viewfinder.circle.fill")
                .font(.title3.bold()).foregroundStyle(gold)
            if WorldLiveScanner.supported {
                Text("Στόχευσε την όψη και δες το μοντέλο 3D να σχηματίζεται ζωντανά για έως 3 λεπτά. Η θέση δείχνει πού βρίσκεσαι στον χάρτη του Τσιρείου.")
                Label("Μόνο στη συσκευή · χωρίς εγγραφή, αποθήκευση ή αποστολή βίντεο, θέσης ή μοντέλου.",
                      systemImage: "lock.shield").font(.footnote).foregroundStyle(.secondary)
                if camera.permission == .ready {
                    Toggle("Είμαι ενήλικος και συναινώ στη ζωντανή χρήση της κάμερας και της ακριβούς θέσης μου για αυτή τη σάρωση.", isOn: $videoConsent)
                        .tint(gold)
                    Button(action: startVideo) {
                        Label("Έναρξη βίντεο 3D", systemImage: "video.fill")
                            .font(.headline).frame(maxWidth: .infinity, minHeight: 44)
                    }
                    .buttonStyle(.borderedProminent).tint(gold).foregroundStyle(.black)
                    .disabled(!videoConsent)
                } else {
                    permissionActions
                }
            } else {
                Text("Η συσκευή δεν υποστηρίζει ζωντανή παρακολούθηση 3D. Μπορείς να επιλέξεις την ιδιωτική υποβολή φωτογραφιών παρακάτω.")
            }
        } footer: {
            Text("Στάσου σε ασφαλές δημόσιο σημείο. Απόφυγε πρόσωπα, πινακίδες οχημάτων και ιδιωτικούς χώρους.")
        }
    }

    private var cameraChoice: some View {
        Section("Σάρωση με θέση") {
            Label("Κάμερα 4K · Ιδιωτική αντιστοίχιση 3D", systemImage: "camera.viewfinder")
                .font(.headline).foregroundStyle(gold)
            Text("Μόνο για ενήλικες στο Τσίρειο. Για κάθε λήψη χρησιμοποιείται μία πρόσφατη μέτρηση με ακρίβεια έως 10 μ. Η θέση στον χάρτη είναι εκτίμηση και δεν είναι πάντα εφικτή.")
            Text("Οι 3 εικόνες, οι θέσεις και το αποτέλεσμα μένουν ιδιωτικά για έως 24 ώρες. Δεν δημοσιεύονται ούτε χρησιμοποιούνται για φίλους ή διαφημίσεις.")
                .font(.footnote).foregroundStyle(.secondary)
            if camera.permission == .ready {
                Toggle("Είμαι ενήλικος, έχω δικαίωμα να μοιραστώ τις λήψεις και συναινώ στην ιδιωτική αποστολή τους.", isOn: $consent)
                    .tint(gold)
                Toggle("Συναινώ στην αυτόματη ιδιωτική ανακατασκευή 3D.", isOn: $reconstruct)
                    .tint(gold)
                Toggle("Συναινώ στη μέτρηση και αποστολή της ακριβούς θέσης για καθεμία από τις τρεις λήψεις.", isOn: $locationConsent)
                    .tint(gold)
                Button(action: startCamera) {
                    Label("Έναρξη με κάμερα και θέση", systemImage: "camera.fill")
                        .frame(minHeight: 44)
                }.disabled(!consent || !reconstruct || !locationConsent)
            } else if !WorldLiveScanner.supported {
                permissionActions
            } else {
                Text("Δώσε τις άδειες κάμερας και θέσης στην αρχή της οθόνης για να συνεχίσεις.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
        }
    }

    @ViewBuilder private var library: some View {
        if let access {
            if canSubmit {
                if access.offersLocation, photos.isEmpty, picked.isEmpty { videoChoice }
                guide
                if access.offersLocation, photos.isEmpty, picked.isEmpty { cameraChoice }
                editor
            } else {
                Text(access.enabled ?
                     "Νέα υποβολή δεν είναι διαθέσιμη. Χρειάζεσαι εγκεκριμένη πρόσβαση ενηλίκου και διαθέσιμο όριο." :
                     "Η πιλοτική συλλογή δεν είναι ενεργή.")
            }
            Section("Οι ιδιωτικές σαρώσεις μου") {
                if pending.isEmpty { Text("Δεν υπάρχουν εκκρεμείς σαρώσεις.") }
                ForEach(pending) { item in
                    VStack(alignment: .leading, spacing: 5) {
                        Text(WorldText.date(item.created_at)).font(.headline)
                        if eligible, let label = labels[item.id], ContinuousClock.now < label.until {
                            Label("Περιοχή χάρτη · κελί \(label.cell)/784", systemImage: "square.grid.3x3")
                                .font(.callout)
                            if let fit = label.fit {
                                Text(fit ? "Εκτίμηση θέσης 3D" : "Σχετικό 3D μόνο").font(.callout)
                            }
                        }
                        if let stage = item.stage {
                            WorldScanProgress(stage: stage)
                        } else {
                            Label("Ιδιωτική υποβολή", systemImage: "lock.fill").font(.callout)
                        }
                        Text("Λήξη · " + WorldText.date(item.created_at.addingTimeInterval(86_400))).font(.caption)
                        Button("Απόσυρση", role: .destructive) { removal = item }
                            .buttonStyle(.borderless).frame(minHeight: 44)
                    }
                }
            }
        }
        Button { run("Ανανέωση…") { try await refresh() } } label: {
            Label("Ανανέωση σαρώσεων", systemImage: "arrow.clockwise")
        }
    }

    private var scanForm: some View {
        Form {
            if let message = video.message { Text(message).foregroundStyle(gold) }
            if task != nil { ProgressView(progress) }
            if let notice { Text(notice).foregroundStyle(gold) }
            if camera.running {
                WorldScanViewfinder(camera: camera, attempted: attempted,
                                    confirm: { confirming = true }, cancel: clear)
            } else {
                if let message = camera.message { Text(message).foregroundStyle(gold) }
                library
            }
        }
    }

    var body: some View {
        ZStack {
            if video.running {
                WorldLiveScanView(display: video.display, stop: { video.stop() })
            } else {
                scanForm.disabled(task != nil || !active)
            }
        }
        .privacySensitive()
        .onAppear { run("Έλεγχος πρόσβασης…") { try await refresh() } }
        .task(id: nextExpiry) {
            guard let deadline = nextExpiry else { return }
            do { try await ContinuousClock().sleep(until: deadline) } catch { return }
            guard !Task.isCancelled else { return }
            let now = ContinuousClock.now
            labels = labels.filter { now < $0.value.until }
        }
        .task(id: cameraCycle) {
            // Keep the shutter and cancel controls available during checks.
            guard let cycle = cameraCycle else { return }
            while cameraCycle == cycle && !Task.isCancelled {
                do { try await Task.sleep(for: .seconds(10)) } catch { return }
                guard !Task.isCancelled, active, cameraCycle == cycle else { return }
                guard task == nil else { continue }
                do { try await refresh(checking: cycle) }
                catch {
                    guard !Task.isCancelled, active, cameraCycle == cycle else { return }
                    switch error {
                    case ClientFailure.invalidSession: store.fail(error)
                    case ClientFailure.unauthorised:
                        forgetLabels()
                        if video.running { video.stop("Η πρόσβαση στη σάρωση διακόπηκε.") }
                        else { camera.cancel("Η πρόσβαση στη σάρωση διακόπηκε.") }
                        access = nil
                    default: break // The camera expires independently after 25 seconds.
                    }
                }
            }
        }
        .onChange(of: video.running) { _, running in
            if !running { resetConsent() }
        }
        .onChange(of: camera.running) { _, running in
            if !running {
                if camera.message != nil {
                    task?.cancel()
                    task = nil
                }
                resetConsent()
            }
        }
        .task(id: waiting) {
            // Brief foreground follow-up. Never disturb a draft, confirmation
            // or withdrawal. A manual refresh remains available afterwards.
            guard waiting else { return }
            for _ in 0..<4 {
                do { try await Task.sleep(for: .seconds(15)) } catch { return }
                guard !Task.isCancelled, active, waiting else { return }
                if task == nil, !confirming, removal == nil, photos.isEmpty, picked.isEmpty {
                    run("Έλεγχος αποτελέσματος…") { try await refresh() }
                }
            }
        }
        .onChange(of: picked) { _, value in prepare(value) }
        .onChange(of: eligible) { _, fresh in
            if !fresh {
                forgetLabels()
                if camera.running {
                    task?.cancel()
                    task = nil
                }
                clear()
            } else if task == nil, cameraCycle == nil, removal == nil, picked.isEmpty, photos.isEmpty {
                run("Ανανέωση σαρώσεων…") { try await refresh() }
            }
        }
        .onDisappear {
            forgetLabels()
            task?.cancel()
            task = nil
            clear()
            access = nil
            clock = nil
            removal = nil
        }
        .confirmationDialog("Αποστολή των τριών εικόνων στο FootVers;", isPresented: $confirming, titleVisibility: .visible) {
            Button("Ιδιωτική αποστολή") { send() }
            Button("Ακύρωση", role: .cancel) {}
        } message: {
            Text(camera.reviewing ?
                 "Θα σταλούν οι τρεις εικόνες με την ακριβή θέση κάθε λήψης για ιδιωτική αντιστοίχιση 3D στο Τσίρειο. Μπορείς να τις αποσύρεις πριν λήξουν οι 24 ώρες." :
                 reconstruct ? "Ζητάς ιδιωτική αυτόματη ανακατασκευή 3D. Μπορείς να αποσύρεις τις εικόνες και το αποτέλεσμα πριν από τη λήξη των 24 ωρών." :
                 "Ιδιωτική φύλαξη έως 24 ώρες χωρίς ανακατασκευή. Μπορείς να αποσύρεις τις εικόνες νωρίτερα.")
        }
        .alert(item: $removal) { item in
            Alert(title: Text("Απόσυρση σάρωσης;"),
                  message: Text("Αποσύρονται οι εικόνες, τυχόν θέσεις και το αποτέλεσμα. Η απόσυρση δεν επαναφέρει το όριο υποβολών."),
                  primaryButton: .destructive(Text("Απόσυρση")) { withdraw(item) },
                  secondaryButton: .cancel(Text("Ακύρωση")))
        }
    }
}

private struct WorldScanProgress: View {
    let stage: WorldScanList.Stage

    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            switch stage {
            case .queued:
                Label("Ανακατασκευή 3D · Σε αναμονή", systemImage: "clock")
            case .processing:
                Label("Ανακατασκευή 3D · Σε επεξεργασία", systemImage: "gearshape.2")
            case .ready(let count):
                Label("Ιδιωτικό αποτέλεσμα · \(count) σημεία", systemImage: "checkmark.circle.fill")
                    .foregroundStyle(gold)
                Text("Τα σημεία δείχνουν σχετικό βάθος, χωρίς εγγύηση ακριβών διαστάσεων. Δεν δημοσιεύονται.")
                    .font(.footnote).foregroundStyle(.secondary)
            case .insufficient:
                Label("Οι λήψεις δεν επαρκούν", systemImage: "camera.viewfinder")
                Text("Επίλεξε τρία ασφαλή σημεία σε απαλό τόξο. Φρόντισε να φαίνονται καθαρά κοινές λεπτομέρειες και στις τρεις εικόνες.")
                    .font(.footnote).foregroundStyle(.secondary)
            case .failed:
                Label("Η επεξεργασία απέτυχε", systemImage: "exclamationmark.triangle")
            case .unavailable:
                Label("Η κατάσταση δεν είναι διαθέσιμη", systemImage: "questionmark.circle")
            }
        }.font(.callout)
    }
}
