import SwiftUI

enum WorldSection: String, CaseIterable {
    case map = "Χάρτης 3D"
    case scans = "Σάρωση"
    case meet = "Συναντήσεις"
    case pages = "Επιχειρήσεις"
}

@MainActor
final class WorldStore: ObservableObject {
    @Published private(set) var snapshot: WorldSnapshot?
    @Published private(set) var section: WorldSection
    @Published private(set) var busy = false
    @Published private(set) var enabled = false
    @Published var venue: UUID?
    @Published var destination: BusinessDestination?
    @Published var notice: String?

    private weak var account: StreamModel?
    let token: String
    let live = WorldPresence()
    private var generation = UUID()
    private var readID: UUID?
    private var refreshLoop: Task<Void, Never>?
    private var expiry: Task<Void, Never>?
    private var boundary: Task<Void, Never>?
    private var accessDenied = false

    init(account: StreamModel, token: String, initialSection: WorldSection = .map) {
        self.account = account
        self.token = token
        section = initialSection
        live.owner = self
    }

    var foreground: Bool {
        enabled && account?.token == token && UIApplication.shared.applicationState == .active
            && !UIScreen.main.isCaptured
    }

    func show() {
        guard !enabled, account?.token == token,
              UIApplication.shared.applicationState == .active, !UIScreen.main.isCaptured else { return }
        enabled = true
        accessDenied = false
        let cycle = generation
        refreshLoop = Task { @MainActor [weak self] in
            while !Task.isCancelled, self?.generation == cycle {
                if self?.accessDenied == false { await self?.refresh() }
                do { try await Task.sleep(for: .seconds(7)) } catch { return }
            }
        }
    }

    func hide() {
        enabled = false
        generation = UUID()
        refreshLoop?.cancel()
        refreshLoop = nil
        expiry?.cancel()
        expiry = nil
        boundary?.cancel()
        boundary = nil
        live.end()
        readID = nil
        busy = false
        snapshot = nil
        notice = nil
        venue = nil
    }

    func select(_ tab: WorldSection, venue: UUID? = nil) {
        guard !busy, foreground else { return }
        if let venue {
            guard let current = snapshot, current.meetingsEnabled,
                  current.venues(at: current.clock.now).contains(where: { $0.id == venue }) else { return }
        }
        if tab != .map { live.end() }
        section = tab
        notice = nil
        self.venue = venue
        Task { await refresh() }
    }

    func invalidateRead() { readID = nil }

    func refresh(afterChange: Bool = false) async {
        guard foreground, (!busy || afterChange), !live.starting, readID == nil else { return }
        let ticket = UUID()
        readID = ticket
        defer { if readID == ticket { readID = nil } }
        let started = ContinuousClock().now
        do {
            let response = try await API.worldResponse(.read, token: token)
            guard foreground, ticket == readID, !Task.isCancelled else { return }
            let payload: WorldResponse = try WorldAPI.decode(response.data)
            let clock = try WorldTime(response.date, started: started)
            let current = try WorldSnapshot(payload, clock: clock)
            guard current.fresh else { throw ClientFailure.unavailable }
            if snapshot == nil { notice = nil }
            accessDenied = false
            // Do not carry private samples into the published directory or a retry.
            live.reconcile(payload.presence, in: current)
            snapshot = current
            clearInvalidVenue(in: current)
            expireSnapshot(started)
            updateBoundaries(current)
        } catch {
            guard ticket == readID, foreground else { return }
            fail(error)
        }
    }

    private func clearInvalidVenue(in current: WorldSnapshot) {
        guard let venue else { return }
        if !current.meetingsEnabled || !current.venues(at: current.clock.now).contains(where: { $0.id == venue }) {
            self.venue = nil
        }
    }

    // Do not wait for the next poll (or a coalesced UI frame) to remove
    // a paid placement, meeting or action that crossed its time boundary.
    private func updateBoundaries(_ current: WorldSnapshot) {
        boundary?.cancel()
        let clock = current.clock
        let now = clock.now
        var times = current.businesses.flatMap { $0.campaigns.compactMap(\.expires_at) }
        times.append(contentsOf: current.meetings.map(\.starts_at))
        times.append(contentsOf: current.heldMeetings.map(\.starts_at))
        if let end = current.paidUntil { times.append(end) }
        let upcoming = Set(times.filter { $0 > now && $0.timeIntervalSince(now) < 25 }).sorted()
        boundary = Task { @MainActor [weak self] in
            for date in upcoming {
                do { try await ContinuousClock().sleep(until: clock.deadline(date)) }
                catch { return }
                guard !Task.isCancelled, let self, let active = self.snapshot,
                      active.clock.started == clock.started else { return }
                self.clearInvalidVenue(in: active)
                self.objectWillChange.send()
            }
        }
    }

    private func expireSnapshot(_ started: ContinuousClock.Instant) {
        expiry?.cancel()
        expiry = Task { @MainActor [weak self] in
            do { try await ContinuousClock().sleep(until: started.advanced(by: .seconds(25))) }
            catch { return }
            guard self?.snapshot?.clock.started == started else { return }
            self?.fail(ClientFailure.unavailable)
        }
    }

    // A confirmed POST is authoritative. Never optimistically approve a page,
    // start a placement, or change an invitation locally.
    func write(_ route: WorldRoute, success: String,
               makeBody: (WorldSnapshot) -> [String: Any]?) async -> Bool {
        guard foreground, !busy, !live.sharing, !live.starting else { return false }
        guard let current = snapshot, current.fresh, let body = makeBody(current) else {
            notice = "Τα στοιχεία άλλαξαν. Έλεγξε ξανά την επιλογή σου."
            await refresh()
            return false
        }
        return await commit(success) {
            try await WorldAPI.post(route, token: token, body: body)
        }
    }

    func block(_ friend: WorldFriend) async {
        guard foreground, !busy else { return }
        live.end()
        _ = await commit("Ο αποκλεισμός επιβεβαιώθηκε.") {
            let path = API.network + "/members/\(friend.id)/relationships"
            let receipt: RelationshipChange = try await API.request(path, "POST", token: token, body: ["action": "block"])
            guard receipt.updated else { throw ClientFailure.conflict }
        }
    }

    private func commit(_ success: String, send: @MainActor () async throws -> Void) async -> Bool {
        let cycle = generation
        invalidateRead()
        notice = nil
        busy = true
        defer { if cycle == generation { busy = false } }
        do {
            try await send()
            guard cycle == generation, foreground else { return false }
            notice = success
            await refresh(afterChange: true)
            if cycle == generation, snapshot == nil, !accessDenied {
                notice = success + " Η ανανέωση δεν ολοκληρώθηκε."
            }
            return cycle == generation
        } catch {
            guard cycle == generation, foreground else { return false }
            switch error {
            case ClientFailure.invalidSession, ClientFailure.unauthorised:
                fail(error)
            case ClientFailure.conflict:
                notice = "Η εγγραφή άλλαξε. Έλεγξε την τρέχουσα κατάσταση πριν συνεχίσεις."
                await refresh(afterChange: true)
            default:
                notice = communityNotice(error)
            }
            return false
        }
    }

    func fail(_ error: Error) {
        live.end()
        invalidateRead()
        expiry?.cancel()
        expiry = nil
        boundary?.cancel()
        boundary = nil
        snapshot = nil
        venue = nil
        switch error {
        case ClientFailure.invalidSession:
            guard account?.token == token else { return }
            hide()
            NotificationCenter.default.post(name: lostSession, object: nil)
        case ClientFailure.unauthorised:
            accessDenied = true
            notice = "Χρειάζεται εγκεκριμένο προφίλ ενήλικου μέλους με πρόσβαση στην κοινότητα. Έλεγξε την ορατότητα στο προφίλ σου."
        default:
            notice = communityNotice(error)
        }
    }
}
