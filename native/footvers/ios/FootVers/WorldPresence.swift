import SwiftUI
import CoreLocation

struct WorldConsent: Identifiable {
    let id = UUID()
    let friend: WorldFriend
    let minutes: Int
    let speed: Bool
}

struct WorldLease {
    let id: UUID
    let consent: WorldConsent
    let clock: WorldTime
    let until: ContinuousClock.Instant
}

struct WorldPair {
    let id = UUID()
    let lease: UUID
    let me, peer: WorldPoint
    let initials: String
    let speed: Int?
    let freshness: PairFreshness
    var until: ContinuousClock.Instant { freshness.until }
}

@MainActor
final class WorldPresence: NSObject, ObservableObject, CLLocationManagerDelegate {
    weak var owner: WorldStore?
    @Published private(set) var starting = false
    @Published private(set) var lease: WorldLease?
    @Published private(set) var pair: WorldPair?
    @Published var note: String?
    var sharing: Bool { lease != nil }

    private var prompt: CLLocationManager?
    private var manager: CLLocationManager?
    private var cycle = UUID()
    private var sending: Task<Void, Never>?
    private var consentExpiry: Task<Void, Never>?
    private var sampleExpiry: Task<Void, Never>?
    private var pointExpiry: Task<Void, Never>?
    private var lastSent: ContinuousClock.Instant?
    private var watchingSince: Date?
    private var verified: UUID?
    private var own: (point: WorldPoint, until: ContinuousClock.Instant)?
    private var revoking = Set<UUID>()

    private var visible: Bool {
        owner?.foreground == true && owner?.section == .map
    }

    private func allowed(_ source: CLLocationManager) -> Bool {
        source.authorizationStatus == .authorizedWhenInUse || source.authorizationStatus == .authorizedAlways
    }

    // Only the explicit, named confirmation calls this method. A system permission
    // grant is deliberately NOT a start event. It can deactivate the entire scene.
    func begin(_ consent: WorldConsent) async {
        guard let owner, visible, !owner.busy, !starting, lease == nil, prompt == nil,
              let world = owner.snapshot, world.fresh, world.sharingEnabled,
              world.friends.contains(consent.friend), [5, 15, 30, 60].contains(consent.minutes) else { return }
        let source = CLLocationManager()
        if source.authorizationStatus == .notDetermined {
            prompt = source
            source.delegate = self
            source.requestWhenInUseAuthorization()
            note = "Αφού δώσεις άδεια, επίλεξε ξανά με ποιον θα μοιραστείς τη θέση σου."
            return
        }
        guard allowed(source) else {
            note = "Η πρόσβαση στην τοποθεσία είναι κλειστή. Μπορείς να δεις τους χώρους χωρίς άδεια."
            return
        }
        owner.invalidateRead()
        cycle = UUID()
        let ticket = cycle
        starting = true
        note = nil
        let sent = ContinuousClock().now
        do {
            // Let a delayed start finish so we can revoke its exact ID even after dismissal.
            let response = try await API.worldResponse(.begin, token: owner.token, body: [
                "member_id": consent.friend.id.uuidString, "minutes": consent.minutes
            ])
            let grant: WorldGrant = try WorldAPI.decode(response.data)
            guard ticket == cycle, visible, allowed(source), !Task.isCancelled,
                  let time = try? WorldTime(response.date, started: sent) else {
                revoke(grant.id, token: owner.token)
                if cycle == ticket { end("Η κοινοποίηση δεν ξεκίνησε.") }
                return
            }
            let limit = min(time.deadline(grant.expires_at), sent.advanced(by: .seconds(consent.minutes * 60)))
            guard limit > ContinuousClock().now else {
                revoke(grant.id, token: owner.token)
                end("Η άδεια έληξε.")
                return
            }
            let active = WorldLease(id: grant.id, consent: consent, clock: time, until: limit)
            lease = active
            starting = false
            consentExpiry = watchdog(limit, ticket: ticket, message: "Η διάρκεια κοινοποίησης ολοκληρώθηκε.")
            // Check the device-bound row and current friendship before obtaining even one fix.
            await owner.refresh()
            guard ticket == cycle else { return }
            guard usable(active), verified == grant.id, allowed(source) else {
                end("Δεν επιβεβαιώθηκε η πρόσβαση. Η κοινοποίηση σταμάτησε.")
                return
            }
            manager = source
            source.delegate = self
            source.desiredAccuracy = kCLLocationAccuracyNearestTenMeters
            source.distanceFilter = kCLDistanceFilterNone
            source.pausesLocationUpdatesAutomatically = false
            source.allowsBackgroundLocationUpdates = false
            watchingSince = Date()
            sampleExpiry = watchdog(ContinuousClock().now.advanced(by: .seconds(25)), ticket: ticket,
                                    message: "Δεν βρέθηκε πρόσφατη θέση. Η κοινοποίηση σταμάτησε.")
            source.startUpdatingLocation()
        } catch {
            if ticket == cycle { failed(error) }
        }
    }

    private func usable(_ active: WorldLease) -> Bool {
        visible && lease?.id == active.id && ContinuousClock().now < active.until
            && owner?.snapshot?.fresh == true && owner?.snapshot?.sharingEnabled == true
            && owner?.snapshot?.friends.contains(active.consent.friend) == true
    }

    func current(_ displayed: WorldPair) -> Bool {
        guard let lease, lease.id == displayed.lease, verified == lease.id, usable(lease),
              let manager, allowed(manager), let own, own.until > ContinuousClock.now,
              let pair, pair.id == displayed.id else { return false }
        return pair.freshness.age() != nil
    }

    private func watchdog(_ expiry: ContinuousClock.Instant, ticket: UUID,
                          message: String) -> Task<Void, Never> {
        Task { @MainActor [weak self] in
            do { try await ContinuousClock().sleep(until: expiry) } catch { return }
            guard !Task.isCancelled, self?.cycle == ticket else { return }
            self?.end(message)
        }
    }

    private func failed(_ error: Error) {
        switch error {
        case ClientFailure.invalidSession, ClientFailure.unauthorised:
            owner?.fail(error)
        default:
            end("Η κοινοποίηση σταμάτησε. Έλεγξε το σήμα, την ώρα και την πρόσβαση στη θέση σου.")
        }
    }

    func locationManagerDidChangeAuthorization(_ source: CLLocationManager) {
        if source === prompt, source.authorizationStatus != .notDetermined {
            if visible {
                note = allowed(source) ? "Η άδεια δόθηκε. Επιβεβαίωσε ξανά για κοινοποίηση." : "Η τοποθεσία παραμένει κλειστή."
            }
            source.delegate = nil
            prompt = nil
            // No re-entry into begin, including after a foreground transition.
            return
        }
        if source === manager, !allowed(source) { end("Η άδεια τοποθεσίας ανακλήθηκε.") }
    }

    func locationManager(_ source: CLLocationManager, didFailWithError error: Error) {
        guard source === manager else { return }
        failed(error)
    }

    func locationManagerDidPauseLocationUpdates(_ source: CLLocationManager) {
        if source === manager { end("Η λήψη θέσης σταμάτησε.") }
    }

    func locationManager(_ source: CLLocationManager, didUpdateLocations locations: [CLLocation]) {
        guard source === manager else { return }
        guard let active = lease, usable(active), allowed(source), let started = watchingSince,
              let fix = locations.last, fix.horizontalAccuracy.isFinite, fix.horizontalAccuracy >= 0,
              CLLocationCoordinate2DIsValid(fix.coordinate) else { end("Η κοινοποίηση σταμάτησε."); return }
        // iOS can deliver an old cached reading immediately after the user opts in.
        guard fix.timestamp >= started else { return }
        let now = ContinuousClock().now
        guard sending == nil, lastSent.map({ now >= $0.advanced(by: .seconds(9)) }) ?? true else { return }
        let age = active.clock.now.timeIntervalSince(fix.timestamp)
        guard (-2...20).contains(age),
              let point = WorldPoint((fix.coordinate.latitude * 10_000).rounded() / 10_000,
                                     (fix.coordinate.longitude * 10_000).rounded() / 10_000)
        else { end("Δεν υπάρχει πρόσφατη θέση."); return }
        let time = ISO8601DateFormatter()
        time.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        var payload: [String: Any] = [
            "id": active.id.uuidString, "latitude": point.latitude, "longitude": point.longitude,
            "observed_at": time.string(from: fix.timestamp)
        ]
        if active.consent.speed, fix.speedAccuracy >= 0, fix.speed.isFinite, (0...400).contains(fix.speed * 3.6) {
            payload["speed_kph"] = Int((fix.speed * 3.6).rounded())
        }
        // A slightly future-dated fix cannot extend the local display window.
        let until = min(active.until, now.advanced(by: .seconds(30)),
                        active.clock.deadline(fix.timestamp.addingTimeInterval(30)))
        let ticket = cycle
        lastSent = now
        sending = Task { @MainActor [weak self] in
            guard let self else { return }
            guard ticket == self.cycle, let owner = self.owner, !Task.isCancelled else { return }
            guard self.usable(active), self.allowed(source), until > ContinuousClock().now else {
                self.end("Η θέση έληξε.")
                return
            }
            do {
                try await WorldAPI.post(.sample, token: owner.token, body: payload)
                guard ticket == cycle, !Task.isCancelled else { return }
                sending = nil
                guard usable(active), until > ContinuousClock().now else { end("Η θέση έληξε."); return }
                own = (point, until)
                sampleExpiry?.cancel()
                sampleExpiry = watchdog(until, ticket: ticket, message: "Η θέση έληξε. Η κοινοποίηση σταμάτησε.")
                await owner.refresh()
            } catch {
                if ticket == cycle { failed(error) }
            }
        }
    }

    func reconcile(_ rows: [WorldPeer], in snapshot: WorldSnapshot) {
        guard let owner else { return }
        // The server exposes only this session's own outgoing IDs. Orphaned
        // consents are revoked, never used to open a location manager.
        for id in Set(rows.map(\.id)) where id != lease?.id {
            revoke(id, token: owner.token)
        }
        guard let active = lease else { clearPoint(); return }
        let friend = active.consent.friend
        guard visible, snapshot.sharingEnabled, snapshot.friends.contains(friend),
              active.until > ContinuousClock().now, rows.filter({ $0.id == active.id }).count == 1,
              let row = rows.first(where: { $0.id == active.id }),
              row.member_id == friend.id, row.display_name == friend.display_name,
              row.expires_at > snapshot.clock.now else {
            end("Η άδεια ή η σύνδεση με τον φίλο δεν ισχύει πια.")
            return
        }
        verified = active.id
        clearPoint()
        if row.latitude == nil && row.longitude == nil && row.observed_at == nil && row.speed_kph == nil {
            return // Waiting for reciprocal consent and two fresh contributions.
        }
        // A poll can race the first sample acknowledgement. Never display a
        // counterpart until this client has personally received confirmation.
        if own == nil && sending != nil { return }
        guard let own, let point = WorldPoint(row.latitude, row.longitude),
              let seen = row.observed_at, seen <= snapshot.clock.now.addingTimeInterval(3),
              row.speed_kph.map({ (0...400).contains($0) }) ?? true else {
            end("Η θέση δεν επαληθεύτηκε.")
            return
        }
        // Do not infer the sender's full consent deadline from the projection.
        guard let freshness = PairFreshness(
            observed: min(active.clock.deadline(seen), snapshot.clock.deadline(seen)),
            own: own.until, lease: active.until,
            peer: min(active.clock.deadline(row.expires_at), snapshot.clock.deadline(row.expires_at)),
            snapshot: snapshot.clock.started.advanced(by: .seconds(25))) else { return }
        let deadline = freshness.until
        pair = WorldPair(lease: active.id, me: own.point, peer: point,
                         initials: PairMarkers.initials(friend.display_name),
                         speed: row.speed_kph.map { Int($0.rounded()) }, freshness: freshness)
        let ticket = cycle
        pointExpiry = Task { @MainActor [weak self] in
            do { try await ContinuousClock().sleep(until: deadline) } catch { return }
            guard !Task.isCancelled, self?.cycle == ticket else { return }
            self?.clearPoint()
        }
    }

    private func clearPoint() {
        pointExpiry?.cancel()
        pointExpiry = nil
        pair = nil
    }

    func end(_ message: String? = nil) {
        let revokeID = lease?.id
        if starting || sharing { owner?.invalidateRead() }
        cycle = UUID()
        starting = false
        lease = nil
        verified = nil
        clearPoint()
        own = nil
        watchingSince = nil
        lastSent = nil
        manager?.delegate = nil
        manager?.stopUpdatingLocation()
        manager = nil
        consentExpiry?.cancel()
        sampleExpiry?.cancel()
        sending?.cancel()
        consentExpiry = nil
        sampleExpiry = nil
        sending = nil
        note = message
        if let revokeID, let owner { revoke(revokeID, token: owner.token) }
    }

    private func revoke(_ id: UUID, token: String) {
        guard revoking.insert(id).inserted else { return }
        let ticket = cycle
        // No location data is retained for retries. Only the lease ID is sent.
        Task { @MainActor [weak self] in
            defer { self?.revoking.remove(id) }
            do { try await WorldAPI.post(.stop, token: token, body: ["id": id.uuidString]) }
            catch {
                guard let self, ticket == self.cycle, self.visible else { return }
                note = "Η ανάκληση δεν επιβεβαιώθηκε. Ανανέωσε για νέα προσπάθεια."
            }
        }
    }
}
