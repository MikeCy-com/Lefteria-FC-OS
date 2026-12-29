import SwiftUI
import UIKit
import UserNotifications

private enum DeviceRequestFailure: Error { case waitingForApple }

// UIKit does not attach a request ID to registration callbacks. Only one
// explicit request may be outstanding. Drain a late callback after cancellation
// without handing it to a new session. Ignore unsolicited token refreshes.
@MainActor
final class FootVersAlertDelegate: NSObject, UIApplicationDelegate {
    private var outstanding = false
    private var owner: UUID?
    private var pending: CheckedContinuation<Data, Error>?
    private var timeout: Task<Void, Never>?

    func requestDevice(for id: UUID) async throws -> Data {
        guard !outstanding else { throw DeviceRequestFailure.waitingForApple }
        guard !Task.isCancelled,
              UIApplication.shared.applicationState == .active else { throw ClientFailure.unavailable }
        return try await withCheckedThrowingContinuation { continuation in
            outstanding = true
            owner = id
            pending = continuation
            timeout = Task { [weak self] in
                do { try await Task.sleep(for: .seconds(12)) } catch { return }
                self?.cancel(id)
            }
            UIApplication.shared.registerForRemoteNotifications()
        }
    }

    func cancel(_ id: UUID) {
        guard owner == id else { return }
        finish(nil)
    }

    private func finish(_ bytes: Data?) {
        timeout?.cancel()
        timeout = nil
        owner = nil
        let request = pending
        pending = nil
        if let bytes { request?.resume(returning: bytes) }
        else if outstanding { request?.resume(throwing: DeviceRequestFailure.waitingForApple) }
        else { request?.resume(throwing: ClientFailure.unavailable) }
    }

    func application(_ application: UIApplication, didRegisterForRemoteNotificationsWithDeviceToken deviceToken: Data) {
        outstanding = false
        finish(deviceToken)
    }

    func application(_ application: UIApplication, didFailToRegisterForRemoteNotificationsWithError error: Error) {
        outstanding = false
        finish(nil)
    }

    static func disableLocally() {
        UIApplication.shared.unregisterForRemoteNotifications()
        UNUserNotificationCenter.current().removeAllDeliveredNotifications()
    }
}

@MainActor
struct NativeAlertPreferences: View {
    @ObservedObject var model: StreamModel
    let token: String
    let notifications: FootVersAlertDelegate
    @Environment(\.dismiss) private var dismiss
    @Environment(\.scenePhase) private var phase
    @State private var messages = false
    @State private var meetups = false
    @State private var choices: AlertChoices?
    @State private var destination: MemberPanel?
    @State private var notice: String?
    @State private var denied = false
    @State private var permission: String?
    @State private var registered: Bool?
    @State private var job: Task<Void, Never>?
    @State private var operation = UUID()

    private enum Action { case refresh, save, disable }
    private var editing: Bool { messages || meetups }

    var body: some View {
        NavigationStack {
            Form {
                Section("Κοινότητα") {
                    Button("Δραστηριότητα κοινότητας") {
                        if current(operation) { destination = .activity }
                    }
                    if model.features?.messages == true {
                        Button("Άνοιγμα μηνυμάτων") {
                            if current(operation) && model.features?.messages == true { destination = .inbox }
                        }
                    }
                }.disabled(editing || job != nil)
                Section("Αυτή η συσκευή") {
                    Text("Θα εμφανίζεται μόνο μια γενική ειδοποίηση του FootVers, χωρίς ονόματα, κείμενο μηνύματος ή τοποθεσία.")
                    if let permission {
                        LabeledContent("Άδεια iOS", value: permission)
                    }
                    if let registered {
                        LabeledContent("Εγγραφή στην Apple", value: registered ? "Υπάρχει" : "Δεν επιβεβαιώθηκε")
                    }
                    if job == nil {
                        LabeledContent("Υπηρεσία FootVers", value: choices.map { $0.available ? "Διαθέσιμη" : "Μη διαθέσιμη" } ?? "Άγνωστη")
                    }
                    if let choices, job == nil {
                        if choices.subscribed {
                            Text("Αποθηκευμένες επιλογές σύνδεσης")
                            if choices.messages { Label("Μηνύματα", systemImage: "message") }
                            if choices.meetups { Label("Προσκλήσεις σε συναντήσεις", systemImage: "calendar") }
                        } else { Text("Δεν υπάρχουν αποθηκευμένες επιλογές.") }
                    }
                    Text("Η εγγραφή στην Apple και οι επιλογές του λογαριασμού δεν επιβεβαιώνουν παράδοση σε αυτή τη συσκευή.")
                        .font(.footnote)
                    if let notice { Text(notice).foregroundStyle(gold) }
                    if job != nil { ProgressView("Επικοινωνία…") }
                    if denied && job == nil {
                        Button("Ρυθμίσεις ειδοποιήσεων iOS") {
                            guard current(operation) else { return }
                            if let url = URL(string: UIApplication.openNotificationSettingsURLString) {
                                UIApplication.shared.open(url)
                            }
                        }
                    }
                    Button("Ανανέωση") { run(.refresh) }.disabled(job != nil || editing)
                }
                if choices?.available == true {
                    Section {
                        Toggle("Μηνύματα", isOn: $messages)
                        Toggle("Προσκλήσεις σε συναντήσεις", isOn: $meetups)
                        if editing {
                            Text("Δεν αποθηκεύτηκαν ακόμη · \(messages && meetups ? 2 : 1) από 2 κατηγορίες")
                                .font(.footnote)
                            Button("Αναίρεση επιλογών") { messages = false; meetups = false }
                        }
                        Button("Αποθήκευση σε αυτή τη συσκευή") { run(.save) }
                            .disabled(!editing)
                    } header: {
                        Text("Νέες επιλογές")
                    } footer: {
                        Text("Με την αποθήκευση αντικαθιστάς τις προηγούμενες επιλογές και δίνεις άδεια στο FootVers να συνδέσει αυτή τη συσκευή με τον λογαριασμό σου. Η αναίρεση καθαρίζει μόνο τις νέες επιλογές.")
                    }.disabled(job != nil)
                }
                Section {
                    Button("Διακοπή όλων των ειδοποιήσεων", role: .destructive) { run(.disable) }
                        .disabled(job != nil)
                } footer: {
                    Text("Η διακοπή αφορά μόνο το FootVers σε αυτή τη συσκευή.")
                }
            }
            .navigationTitle("Ειδοποιήσεις FootVers")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar { Button("Κλείσιμο") { dismiss() } }
        }
        .tint(gold)
        .sheet(item: $destination) { panel in
            if model.token == token {
                MemberScreen(model: model, token: token, destination: panel)
            }
        }
        .onAppear { run(.refresh) }
        .onDisappear { invalidate() }
        .onChange(of: model.token) { _, _ in invalidate(); dismiss() }
        .onChange(of: phase) { _, newPhase in
            if newPhase == .background { invalidate(); dismiss() }
        }
        .overlay { if phase != .active { Color.black.ignoresSafeArea() } }
    }

    private func invalidate() {
        job?.cancel()
        notifications.cancel(operation)
        operation = UUID()
        job = nil
    }

    private func current(_ id: UUID) -> Bool {
        guard !Task.isCancelled, id == operation, model.token == token, !token.isEmpty else { return false }
        let stored: String? = try? Vault.get("session")
        return stored == token
    }

    private func inspectDevice(_ settings: UNNotificationSettings) {
        registered = UIApplication.shared.isRegisteredForRemoteNotifications
        denied = false
        switch settings.authorizationStatus {
        case .notDetermined:
            permission = "Δεν ζητήθηκε ακόμη"
        case .denied:
            permission = "Αποκλεισμένη"
            denied = true
        case .authorized where settings.alertSetting == .enabled:
            permission = "Επιτρέπεται η εμφάνιση"
        default:
            permission = "Περιορισμένη"
            denied = true
        }
    }

    private func run(_ action: Action) {
        guard job == nil else { return }
        let id = UUID()
        operation = id
        notice = nil
        permission = nil
        registered = nil
        denied = false
        job = Task { @MainActor in
            defer { if operation == id { job = nil } }
            guard current(id) else { dismiss(); return }
            do {
                let updated: AlertChoices
                switch action {
                case .refresh:
                    updated = try await API.alertChoices(token: token)
                case .disable:
                    // Stop display immediately. Always attempt server removal,
                    // including after failed status reads or permission denial.
                    FootVersAlertDelegate.disableLocally()
                    updated = try await API.removeAlerts(token: token)
                case .save:
                    guard let prior = choices, prior.available, messages || meetups,
                          UIApplication.shared.applicationState == .active else { return }
                    let center = UNUserNotificationCenter.current()
                    let allowed = try await center.requestAuthorization(options: [.alert])
                    let settings = await center.notificationSettings()
                    guard current(id) else { return }
                    guard allowed, settings.authorizationStatus == .authorized, settings.alertSetting == .enabled else {
                        inspectDevice(settings)
                        denied = true
                        notice = "Το iOS δεν επιτρέπει ειδοποιήσεις. Άλλαξε τις ρυθμίσεις και αποθήκευσε ξανά."
                        return
                    }
                    // The system permission sheet may briefly leave iOS inactive.
                    for _ in 0..<20 {
                        if UIApplication.shared.applicationState != .inactive { break }
                        try await Task.sleep(for: .milliseconds(100))
                    }
                    guard current(id) else { return }
                    let bytes = try await notifications.requestDevice(for: id)
                    guard current(id), UIApplication.shared.applicationState == .active else { return }
                    updated = try await API.saveAlerts(token: token, device: bytes, revision: prior.revision,
                                                       messages: messages, meetups: meetups)
                }
                guard current(id) else { return }
                choices = updated
                messages = false
                meetups = false
                if action == .save { notice = "Οι επιλογές σου αποθηκεύτηκαν." }
                if action == .disable { notice = "Η διακοπή επιβεβαιώθηκε." }
            } catch {
                guard current(id) else { return }
                choices = nil
                messages = false
                meetups = false
                switch error {
                case ClientFailure.invalidSession:
                    model.failure(error)
                    dismiss()
                    return
                case ClientFailure.conflict:
                    notice = "Οι επιλογές άλλαξαν ή η συσκευή συνδέεται ήδη με άλλο λογαριασμό. Κάνε ανανέωση."
                case DeviceRequestFailure.waitingForApple:
                    notice = "Εκκρεμεί απάντηση από την Apple. Δοκίμασε αργότερα ή κλείσε και άνοιξε ξανά το FootVers."
                default:
                    notice = action == .disable
                        ? "Η διακοπή στον διακομιστή δεν επιβεβαιώθηκε. Δοκίμασε ξανά."
                        : "Η υπηρεσία ή η συσκευή δεν ανταποκρίθηκε. Κάνε ανανέωση και δοκίμασε ξανά."
                }
            }
            // Read-only, including during an outage. Only Save requests authorization.
            let settings = await UNUserNotificationCenter.current().notificationSettings()
            guard current(id) else { return }
            inspectDevice(settings)
        }
    }
}
