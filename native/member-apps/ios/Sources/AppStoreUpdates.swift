#if !PLAYER_X
import SwiftUI
import StoreKit
import UIKit

@MainActor
final class AppStoreUpdates: ObservableObject {
    @Published private(set) var version: String?
    @Published private(set) var message: String?
    @Published private(set) var checking = false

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
        message = nil
        version = nil
        work = Task {
            defer {
                if operation == ticket { operation = nil; checking = false; work = nil }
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

@MainActor
struct AppStoreUpdatePanel: View {
    @ObservedObject var updates: AppStoreUpdates
    let name: String
    let accent: Color

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let version = updates.version {
                Label("Νέα έκδοση · \(name) \(version)", systemImage: "arrow.down.app")
                    .font(.headline).foregroundStyle(accent)
                Button("Ενημέρωση στο App Store") { updates.openStore() }
                    .buttonStyle(.borderedProminent).tint(accent).foregroundStyle(.black)
                    .frame(minHeight: 44)
                Button("Υπενθύμιση σε 24 ώρες") { updates.dismiss(remind: true) }.frame(minHeight: 44)
                Button("Παράλειψη αυτής της έκδοσης") { updates.dismiss(remind: false) }.frame(minHeight: 44)
            } else {
                Button { updates.check(manual: true) } label: {
                    Label(updates.checking ? "Έλεγχος ενημερώσεων…" : "Έλεγχος για ενημέρωση",
                          systemImage: "arrow.triangle.2.circlepath")
                        .font(.subheadline).frame(minHeight: 44)
                }
                .accessibilityHint("Έλεγχος της έκδοσης του \(name) στο App Store")
            }
            if let message = updates.message {
                Text(message).font(.footnote).fixedSize(horizontal: false, vertical: true)
            }
        }
        .multilineTextAlignment(.leading)
        .disabled(updates.checking)
        .frame(maxWidth: .infinity, alignment: .leading)
        .onAppear { updates.check() }
        .task { await updates.observeStorefront() }
        .onDisappear { updates.reset() }
        .onChange(of: updates.version) { _, version in
            if let version {
                UIAccessibility.post(notification: .announcement, argument: "Νέα έκδοση \(name) \(version)")
            }
        }
        .onChange(of: updates.message) { _, message in
            if let message { UIAccessibility.post(notification: .announcement, argument: message) }
        }
    }
}
#endif
