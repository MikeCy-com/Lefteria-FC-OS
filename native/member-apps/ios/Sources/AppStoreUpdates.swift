#if !PLAYER_X
import SwiftUI
import StoreKit
import UIKit

@MainActor
final class AppStoreUpdates: ObservableObject {
    @Published private(set) var version: String?
    @Published private(set) var message: String?
    @Published private(set) var checking = false
    @Published private(set) var manualProgress = false
    var hasNotice: Bool { version != nil || message != nil || manualProgress }

    private struct Check {
        let storefront: String
        let result: AppStoreRelease.Availability?
        let time: ContinuousClock.Instant

        var retryAfter: TimeInterval {
            if case .newer = result { return 300 }
            return result == nil ? 600 : 21_600
        }
        func reusable(manual: Bool) -> Bool {
            ContinuousClock.now < time.advanced(by: .seconds(manual ? 10 : retryAfter))
        }
    }

    private let release: AppStoreRelease?
    private var cache: Check?
    private var operation: UUID?
    private var work: Task<Void, Never>?

    init(bundleID: String, key: String) {
        let bundle = Bundle.main
        release = AppStoreRelease(expected: bundleID, identifier: bundle.bundleIdentifier,
                                  storeID: bundle.object(forInfoDictionaryKey: key) as? String,
                                  installedVersion: bundle.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String)
    }

    func reset() {
        operation = nil
        work?.cancel()
        work = nil
        checking = false
        manualProgress = false
        version = nil
        message = nil
    }

    func observeStorefront() async {
        guard release != nil else { return }
        for await storefront in Storefront.updates {
            guard !Task.isCancelled else { return }
            if cache?.storefront == storefront.countryCode { continue }
            reset()
            cache = nil
            check(storefrontChanged: true)
        }
    }

    // Only the visible scene can publish a result. The public lookup is
    // independent of login, notification permission and account state.
    func check(manual: Bool = false, storefrontChanged: Bool = false) {
        guard operation == nil, UIApplication.shared.applicationState == .active else { return }
        guard let release else {
            if manual { message = "Ο έλεγχος δεν είναι διαθέσιμος για αυτή την εγκατάσταση." }
            return
        }
        if !manual && !storefrontChanged && cache == nil && StoreReminder.waiting { return }
        let ticket = UUID()
        operation = ticket
        checking = true
        manualProgress = manual
        message = nil
        version = nil
        work = Task {
            defer {
                if operation == ticket {
                    operation = nil
                    checking = false
                    manualProgress = false
                    work = nil
                }
            }
            guard let region = await Storefront.current?.countryCode,
                  AppStoreRelease.country(region) != nil else {
                if operation == ticket && manual { message = "Δεν βρέθηκε η περιοχή του App Store. Δοκίμασε ξανά αργότερα." }
                return
            }
            guard !Task.isCancelled, operation == ticket else { return }
            if let cache, cache.storefront == region, cache.reusable(manual: manual) {
                present(cache.result, manual: manual)
                return
            }
            let result = try? await release.lookup(storefront: region)
            let current = await Storefront.current?.countryCode
            guard !Task.isCancelled, operation == ticket, current == region,
                  UIApplication.shared.applicationState == .active else { return }
            let checked = Check(storefront: region, result: result, time: .now)
            cache = checked
            StoreReminder.delayAutomaticCheck(checked.retryAfter)
            present(result, manual: manual)
        }
    }

    private func present(_ result: AppStoreRelease.Availability?, manual: Bool) {
        switch result {
        case .newer(let latest):
            if manual || !StoreReminder.muted(latest) { version = latest }
        case .current:
            if manual { message = "Έχεις ήδη την πιο πρόσφατη έκδοση." }
        case .incompatible(let minimum):
            if manual { message = "Η νέα έκδοση απαιτεί iOS \(minimum) ή νεότερο." }
        case .unlisted:
            if manual { message = "Η εφαρμογή δεν βρέθηκε στο App Store της περιοχής σου." }
        case nil:
            if manual { message = "Ο έλεγχος δεν ολοκληρώθηκε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά." }
        }
    }

    func clearMessage() { message = nil }

    func dismiss(remind: Bool) {
        guard let version else { return }
        StoreReminder(version: version, until: remind ? Date().addingTimeInterval(86_400) : nil).save()
        reset()
    }

    func openStore() {
        guard let release, let version, let cache, operation == nil else { return }
        let ticket = UUID()
        operation = ticket
        checking = true
        work = Task {
            defer {
                if operation == ticket { operation = nil; checking = false; work = nil }
            }
            let region = await Storefront.current?.countryCode
            guard operation == ticket, !Task.isCancelled,
                  UIApplication.shared.applicationState == .active else { return }
            guard region == cache.storefront, cache.reusable(manual: false) else {
                self.version = nil
                message = "Έλεγξε ξανά τη διαθεσιμότητα της ενημέρωσης."
                return
            }
            // Avoid an immediate repeat when the user returns without updating.
            let opened = await UIApplication.shared.open(release.storeURL)
            if opened { StoreReminder(version: version, until: Date().addingTimeInterval(86_400)).save() }
            guard operation == ticket, !Task.isCancelled else { return }
            if opened { self.version = nil }
            else { message = "Το App Store δεν άνοιξε. Δοκίμασε ξανά." }
        }
    }
}

// The observer belongs to the screen, independent of the menu and notice.
// Closing the menu leaves a requested check running on the same screen.
@MainActor
struct AppStoreUpdateLifecycle: ViewModifier {
    @ObservedObject var updates: AppStoreUpdates
    let name: String
    let enabled: Bool

    func body(content: Content) -> some View {
        content
            .task(id: enabled) {
                guard enabled, !Task.isCancelled else { return }
                updates.check()
                await updates.observeStorefront()
            }
            .onChange(of: enabled) { _, visible in
                if !visible { updates.reset() }
            }
            .onChange(of: updates.version) { _, version in
                if enabled, let version {
                    UIAccessibility.post(notification: .announcement, argument: "Νέα έκδοση \(name) \(version)")
                }
            }
            .onChange(of: updates.message) { _, message in
                if enabled, let message { UIAccessibility.post(notification: .announcement, argument: message) }
            }
    }
}

@MainActor
struct AppStoreUpdateAction: View {
    @ObservedObject var updates: AppStoreUpdates
    let name: String

    var body: some View {
        Button { updates.check(manual: true) } label: {
            Label(updates.checking ? "Έλεγχος ενημερώσεων…" : "Έλεγχος για ενημέρωση",
                  systemImage: "arrow.triangle.2.circlepath")
                .frame(minHeight: 44)
        }
        .disabled(updates.checking)
        .accessibilityHint("Έλεγχος της έκδοσης του \(name) στο App Store")
    }
}

@MainActor
struct AppStoreUpdatePanel: View {
    @ObservedObject var updates: AppStoreUpdates
    let name: String
    let accent: Color

    @ViewBuilder private var choices: some View {
        Button("Ενημέρωση") { updates.openStore() }
            .buttonStyle(.borderedProminent).controlSize(.large).tint(accent).foregroundStyle(.black)
            .frame(minHeight: 44)
            .accessibilityLabel("Ενημέρωση στο App Store")
        Button { updates.dismiss(remind: true) } label: {
            Text("Σε 24 ώρες").frame(minHeight: 44).contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .accessibilityLabel("Υπενθύμιση σε 24 ώρες")
        Button { updates.dismiss(remind: false) } label: {
            Text("Παράλειψη").frame(minHeight: 44).contentShape(Rectangle())
        }
        .buttonStyle(.borderless)
        .accessibilityLabel("Παράλειψη αυτής της έκδοσης")
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let version = updates.version {
                Label("Νέα έκδοση · \(name) \(version)", systemImage: "arrow.down.app")
                    .font(.headline).foregroundStyle(accent)
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: 14) { choices }.fixedSize(horizontal: true, vertical: false)
                    VStack(alignment: .leading, spacing: 2) { choices }
                }
            }
            if updates.manualProgress { ProgressView("Έλεγχος ενημερώσεων…").frame(minHeight: 44) }
            if let message = updates.message {
                HStack {
                    Text(message).font(.callout).fixedSize(horizontal: false, vertical: true)
                    Spacer(minLength: 0)
                    Button { updates.clearMessage() } label: {
                        Image(systemName: "xmark.circle").frame(width: 44, height: 44)
                    }.buttonStyle(.borderless).accessibilityLabel("Κλείσιμο μηνύματος")
                }
            }
        }
        .buttonStyle(.borderless)
        .multilineTextAlignment(.leading)
        .disabled(updates.checking)
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}
#endif
