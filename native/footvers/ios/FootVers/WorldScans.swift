import SwiftUI
import PhotosUI

@MainActor
struct WorldScans: View {
    @ObservedObject var store: WorldStore
    @State private var access: WorldScanList?
    @State private var picked: [PhotosPickerItem] = []
    @State private var photos: [WorldScanPhoto] = []
    @State private var submission = UUID()
    @State private var consent = false
    @State private var reconstruct = false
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

    private var canSubmit: Bool {
        active && store.snapshot?.fresh == true && access?.accepts == true
    }

    private var pending: [WorldScanList.Pending] {
        guard let access else { return [] }
        guard let now = clock?.now else { return access.items }
        return access.items.filter { $0.created_at.addingTimeInterval(86_400) > now }
    }

    private var waiting: Bool {
        pending.contains { $0.stage == .queued || $0.stage == .processing }
    }

    private func clear() {
        photos = []
        picked = []
        submission = UUID()
        consent = false
        reconstruct = false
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
                    clear()
                    access = nil
                    notice = "Η πρόσβαση άλλαξε. Έλεγξε ξανά τις εκκρεμείς σαρώσεις σου."
                case ClientFailure.limited:
                    notice = "Έφτασες το όριο υποβολών ή προσπαθειών. Δοκίμασε αργότερα."
                case ClientFailure.conflict:
                    notice = "Η κατάσταση άλλαξε ή η φωτογραφία έχει ήδη υποβληθεί. Κάνε ανανέωση."
                case ClientFailure.invalidInput:
                    notice = "Χρειάζονται τρεις διαφορετικές φωτογραφίες JPEG, HEIC ή PNG με ανάλυση τουλάχιστον 4K. Κάθε τελική εικόνα πρέπει να χωρά σε 3 MiB."
                default:
                    notice = (notice.map { $0 + " " } ?? "") + "Η ενέργεια δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα πριν ξαναδοκιμάσεις."
                }
            }
        }
    }

    private func refresh() async throws {
        guard active, !Task.isCancelled else { throw CancellationError() }
        let start = ContinuousClock.now
        let response = try await API.worldResponse(.scans, token: store.token)
        let result: WorldScanList = try WorldAPI.decode(response.data)
        guard result.valid else { throw ClientFailure.unavailable }
        guard active, !Task.isCancelled else { throw CancellationError() }
        clock = try? WorldTime(response.date, started: start)
        access = result
        if result.items.contains(where: { $0.id == submission }) {
            clear()
            notice = "Η υποβολή σου έχει καταχωριστεί."
        } else if !result.accepts {
            clear()
        } else if reconstruct && !result.offersReconstruction {
            if attempted { clear() }
            reconstruct = false
            consent = false
            notice = "Η ανακατασκευή δεν είναι διαθέσιμη πλέον. Έλεγξε ξανά την επιλογή σου πριν από την αποστολή."
        }
    }

    private func prepare(_ items: [PhotosPickerItem]) {
        guard !items.isEmpty, canSubmit else { return }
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
        let id = submission
        let requested = reconstruct
        run("Επιβεβαίωση πρόσβασης…") {
            try await refresh()
            // An ambiguous prior response may already be listed. Keep the same
            // nonce and ordered photos on retries, never issue a second scan.
            guard canSubmit, !Task.isCancelled, id == submission, requested == reconstruct,
                  consent, photos.count == 3 else { return }
            progress = "Αποστολή τριών εικόνων…"
            let frames = photos.map { $0.jpeg.base64EncodedString() }
            guard canSubmit, !Task.isCancelled,
                  let body = access?.upload(id: id, frames: frames, consent: consent, reconstruct: requested)
            else { return }
            attempted = true
            try await WorldAPI.post(.scans, token: store.token, body: body)
            guard active, !Task.isCancelled else { return }
            clear()
            access = nil
            notice = "Η σάρωση υποβλήθηκε ιδιωτικά."
            try await refresh()
        }
    }

    private func withdraw(_ item: WorldScanList.Pending) {
        run("Απόσυρση…") {
            guard access?.items.contains(where: { $0.id == item.id }) == true else { throw ClientFailure.conflict }
            try await WorldAPI.post(.withdrawScan, token: store.token, body: ["id": item.id.uuidString.lowercased()])
            guard active, !Task.isCancelled else { return }
            access = nil
            notice = "Η σάρωση αποσύρθηκε."
            try await refresh()
        }
    }

    private var guide: some View {
        Section {
            Label("Τσίρειο · Ιδιωτική σάρωση 4K", systemImage: "viewfinder")
                .font(.headline).foregroundStyle(gold)
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Text("1 · Αριστερά")
                    Spacer()
                    Text("2 · Κέντρο")
                    Spacer()
                    Text("3 · Δεξιά")
                }.font(.caption.bold()).foregroundStyle(gold)
                Text("Φωτογράφισε την ίδια εξωτερική όψη από τρεις θέσεις. Κάνε πλάγια βήματα ανάμεσα στις λήψεις για να φανεί το βάθος.")
                Text("Κράτησε σταθερό ύψος, προσανατολισμό και ζουμ. Φρόντισε πάνω από το μισό κάδρο να είναι κοινό στις διαδοχικές λήψεις.")
            }
            Text("Μόνο από ασφαλές δημόσιο σημείο, χωρίς πρόσωπα, πινακίδες οχημάτων ή ιδιωτικούς χώρους.")
            Text("Το κέντρο κάθε λήψης κόβεται σε 3840 × 2160 ή 2160 × 3840. Αφαιρούνται το GPS και τα μεταδεδομένα πριν από την αποστολή.")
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

    var body: some View {
        Form {
            if task != nil { ProgressView(progress) }
            if let notice { Text(notice).foregroundStyle(gold) }
            if let access {
                if canSubmit {
                    guide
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
        .privacySensitive()
        .disabled(task != nil || !active)
        .onAppear { run("Έλεγχος πρόσβασης…") { try await refresh() } }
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
        .onChange(of: store.snapshot?.fresh == true) { _, fresh in if !fresh { clear() } }
        .onDisappear {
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
            Text(reconstruct ?
                 "Ζητάς ιδιωτική αυτόματη ανακατασκευή 3D. Μπορείς να αποσύρεις τις εικόνες και το αποτέλεσμα πριν από τη λήξη των 24 ωρών." :
                 "Ιδιωτική φύλαξη έως 24 ώρες χωρίς ανακατασκευή. Μπορείς να αποσύρεις τις εικόνες νωρίτερα.")
        }
        .alert(item: $removal) { item in
            Alert(title: Text("Απόσυρση σάρωσης;"),
                  message: Text("Αποσύρονται οι εικόνες και τυχόν αποτέλεσμα. Η απόσυρση δεν επαναφέρει το όριο υποβολών."),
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
                Text("Τα σημεία δείχνουν σχετικό βάθος, χωρίς ακριβείς διαστάσεις ή γεωγραφική θέση.")
                    .font(.footnote).foregroundStyle(.secondary)
            case .insufficient:
                Label("Οι λήψεις δεν επαρκούν", systemImage: "camera.viewfinder")
                Text("Για την επόμενη σάρωση μετακινήσου πλάγια. Φρόντισε να φαίνονται καθαρά κοινές λεπτομέρειες και στις τρεις εικόνες.")
                    .font(.footnote).foregroundStyle(.secondary)
            case .failed:
                Label("Η επεξεργασία απέτυχε", systemImage: "exclamationmark.triangle")
            case .unavailable:
                Label("Η κατάσταση δεν είναι διαθέσιμη", systemImage: "questionmark.circle")
            }
        }.font(.callout)
    }
}
