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

    private func clear() {
        photos = []
        picked = []
        submission = UUID()
        consent = false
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
        let response = try await API.worldResponse(.scans, token: store.token)
        let result: WorldScanList = try WorldAPI.decode(response.data)
        guard result.valid else { throw ClientFailure.unavailable }
        guard active, !Task.isCancelled else { throw CancellationError() }
        access = result
        if result.items.contains(where: { $0.id == submission }) {
            clear()
            notice = "Η σάρωσή σου βρίσκεται σε αναμονή."
        } else if !result.accepts { clear() }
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
        run("Επιβεβαίωση πρόσβασης…") {
            try await refresh()
            // An ambiguous prior response may already be listed. Keep the same
            // nonce and ordered photos on retries, never issue a second scan.
            guard canSubmit, !Task.isCancelled, id == submission,
                  consent, photos.count == 3 else { return }
            progress = "Αποστολή τριών εικόνων…"
            let frames = photos.map { $0.jpeg.base64EncodedString() }
            guard canSubmit, !Task.isCancelled else { return }
            try await WorldAPI.post(.scans, token: store.token, body: [
                "id": id.uuidString.lowercased(), "site": "limassol-tsirion", "consent": true, "frames": frames
            ])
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
            Text("Φωτογράφισε την ίδια εξωτερική όψη του σταδίου από τρεις κοντινές θέσεις, με το ίδιο ύψος και ζουμ. Κράτησε πάνω από το μισό κάδρο κοινό από λήψη σε λήψη.")
            Text("Μόνο από ασφαλές δημόσιο σημείο, χωρίς πρόσωπα, πινακίδες οχημάτων ή ιδιωτικούς χώρους.")
            Text("Το κέντρο κάθε λήψης κόβεται σε 3840 × 2160 ή 2160 × 3840. Αφαιρούνται το GPS και τα μεταδεδομένα πριν από την αποστολή.")
                .font(.callout).foregroundStyle(.secondary)
        } footer: {
            Text("Πιλοτική συλλογή για τον χάρτη. Δεν γίνεται αυτόματη δημοσίευση ή δημιουργία μοντέλου. Έως δύο υποβολές ανά 24ωρο, ακόμη και μετά από απόσυρση.")
        }
    }

    @ViewBuilder private var editor: some View {
        Section("Επιλογή από τη συσκευή") {
            PhotosPicker(selection: $picked, maxSelectionCount: 3, selectionBehavior: .ordered,
                         matching: .images, preferredItemEncoding: .current) {
                Label(photos.isEmpty ? "Επίλεξε 3 φωτογραφίες" : "Αλλαγή φωτογραφιών", systemImage: "photo.on.rectangle")
                    .frame(minHeight: 44)
            }
            if photos.count == 3 {
                ForEach(photos.indices, id: \.self) { i in
                    Image(decorative: photos[i].preview, scale: 1)
                        .resizable().scaledToFit().frame(maxHeight: 245)
                        .accessibilityLabel("Προεπισκόπηση \(i + 1) από 3")
                }
                Toggle("Είμαι ενήλικος, έχω το δικαίωμα να μοιραστώ τις λήψεις και συναινώ στην ιδιωτική αποστολή τους για τον χάρτη Τσιρείου.", isOn: $consent)
                    .tint(gold)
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
                Section("Ιδιωτικές σαρώσεις σε αναμονή") {
                    if access.items.isEmpty { Text("Δεν υπάρχουν εκκρεμείς σαρώσεις.") }
                    ForEach(access.items) { item in
                        VStack(alignment: .leading, spacing: 5) {
                            Text(WorldText.date(item.created_at)).font(.headline)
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
        .onChange(of: picked) { _, value in prepare(value) }
        .onChange(of: store.snapshot?.fresh == true) { _, fresh in if !fresh { clear() } }
        .onDisappear {
            task?.cancel()
            task = nil
            clear()
            access = nil
            removal = nil
        }
        .confirmationDialog("Αποστολή των τριών εικόνων στο FootVers;", isPresented: $confirming, titleVisibility: .visible) {
            Button("Ιδιωτική αποστολή") { send() }
            Button("Ακύρωση", role: .cancel) {}
        } message: {
            Text("Η σάρωση μένει σε αναμονή έως 24 ώρες. Μπορείς να την αποσύρεις νωρίτερα.")
        }
        .alert(item: $removal) { item in
            Alert(title: Text("Απόσυρση σάρωσης;"),
                  message: Text("Η απόσυρση δεν επαναφέρει το όριο υποβολών."),
                  primaryButton: .destructive(Text("Απόσυρση")) { withdraw(item) },
                  secondaryButton: .cancel(Text("Ακύρωση")))
        }
    }
}
