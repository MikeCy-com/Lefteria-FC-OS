import Foundation

enum WorldRoute: String {
    case read = ""
    case scans = "/scans"
    case withdrawScan = "/scans/withdraw"
    case business = "/businesses"
    case campaign = "/campaigns"
    case pagePosts = "/page-posts"
    case pagePost = "/page-post"
    case boost = "/boost"
    case reach = "/reach"
    case adWallet = "/ad-wallet"
    case adTopUp = "/ad-top-up"
    case cancelTopUp = "/ad-top-up/cancel"
    case adReport = "/ad-report"
    case adBudgetPreview = "/ad-budget-preview"
    case adChange = "/ad-change"
    case adPreferences = "/ad-preferences"
    case updateAdPreferences = "/ad-preferences/update"
    case insights = "/insights"
    case sponsored = "/sponsored"
    case interaction = "/interaction"
    case withdraw = "/withdraw"
    case invite = "/meetups"
    case reply = "/meetups/respond"
    case begin = "/presence/start"
    case sample = "/presence/update"
    case stop = "/presence/stop"
}

struct WorldUpdate: Decodable { let updated: Bool }
struct WorldGrant: Decodable { let id: UUID; let expires_at: Date }

struct WorldPoint: Equatable {
    let latitude: Double
    let longitude: Double

    init?(_ latitude: Double?, _ longitude: Double?) {
        guard let latitude, let longitude, (-90...90).contains(latitude),
              (-180...180).contains(longitude) else { return nil }
        self.latitude = latitude
        self.longitude = longitude
    }
}

struct WorldCampaign: Decodable, Identifiable {
    let id: UUID
    let kind, copy, state: String
    let revision, days: Int
    let amount_cents, budget_cents, post_revision: Int?
    let post_id: UUID?
    let audience: AdAudience?
    let expires_at: Date?
    let sponsored: Bool
    let owner_paused: Bool?
    let delivery_id: UUID?
    let funding_due_cents, reserved_cents, spend_cents, unit_cost_cents: Int?
    let funding_received: Bool?

    var metered: Bool {
        kind == "ad" && (spend_cents != nil || reserved_cents != nil || funding_due_cents != nil || funding_received == true)
    }

    var paused: Bool { kind == "ad" && owner_paused == true }

    func open(at time: Date) -> Bool {
        state == "pending" || state == "quoted" || (state == "active" && (expires_at ?? .distantPast) > time)
    }
    func shown(_ placement: String, at time: Date) -> Bool {
        guard kind == placement, sponsored, !paused, state == "active", (expires_at ?? .distantPast) > time
        else { return false }
        guard metered else { return true }
        guard let rate = unit_cost_cents, AdPricing.valid(rate), let reserve = reserved_cents else { return false }
        return reserve >= rate
    }
}

struct WorldBusiness: Decodable, Identifiable {
    let id: UUID
    let name, address, description, category, state: String
    let latitude, longitude: Double
    let revision: Int
    let mine: Bool
    let campaigns: [WorldCampaign]
    let available_cents, unit_cost_cents: Int?
    let funds_held: Bool?

    var point: WorldPoint? { WorldPoint(latitude, longitude) }
    var kind: String { WorldText.categories[category] ?? "Άλλο" }

    func live(_ placement: String, at time: Date) -> WorldCampaign? {
        guard state == "approved", revision > 0 else { return nil }
        return campaigns.first { $0.revision > 0 && $0.shown(placement, at: time) }
    }
}

struct WorldFriend: Decodable, Identifiable, Equatable {
    let member_id: UUID
    let display_name: String
    var id: UUID { member_id }
    var label: String { display_name + " · " + member_id.uuidString.prefix(8).lowercased() }
}

struct WorldMeetup: Decodable, Identifiable, Equatable {
    let id, business_id, member_id: UUID
    let business_name, address, display_name, state: String
    let starts_at: Date
    let incoming: Bool
    var contact: String { WorldFriend(member_id: member_id, display_name: display_name).label }
    var replies: [String] {
        if state == "pending" { return incoming ? ["accept", "decline"] : ["cancel"] }
        return state == "accepted" ? ["cancel"] : []
    }
}

// Only the server can project a held invitation. There is deliberately no
// venue field and no conversion from an expired paid snapshot.
struct WorldHeldMeetup: Decodable, Identifiable, Equatable {
    let id, member_id: UUID
    let display_name, state: String
    let starts_at: Date
    let incoming: Bool
    var contact: String { WorldFriend(member_id: member_id, display_name: display_name).label }
    var withdrawal: String? {
        if state == "pending" { return incoming ? "decline" : "cancel" }
        return state == "accepted" ? "cancel" : nil
    }
}

// Decode on demand. A WorldSnapshot deliberately has no presence array.
struct WorldPeer: Decodable {
    let id, member_id: UUID
    let display_name: String
    let expires_at: Date
    let latitude, longitude, speed_kph: Double?
    let observed_at: Date?
}

struct WorldResponse: Decodable {
    let businesses: [WorldBusiness]
    let friends: [WorldFriend]
    let meetups: [WorldMeetup]
    let held_meetups: [WorldHeldMeetup]?
    let paid_delivery_until: Date?
    let presence: [WorldPeer]
    let paid_listings, ads, meetups_enabled, presence_enabled: Bool
    let can_create_business: Bool?
}

enum WorldText {
    static let categories = ["cafe":"Καφέ", "restaurant":"Εστιατόριο", "sport":"Αθλητισμός", "other":"Άλλο"]
    static func placement(_ kind: String) -> String {
        kind == "listing" ? "Καταχώριση στον χάρτη" : "Διαφήμιση"
    }
    static func state(_ key: String) -> String {
        ["pending":"Σε αναμονή", "approved":"Εγκεκριμένη", "rejected":"Απορρίφθηκε",
         "revoked":"Αποσύρθηκε", "quoted":"Προσφορά σε αναμονή πληρωμής", "active":"Ενεργή",
         "expired":"Έληξε", "paused":"Σε παύση", "held":"Προσωρινά εκτός προβολής",
         "exhausted":"Το όριο δεν καλύπτει άλλη εμφάνιση", "unfunded":"Χρειάζεται χρηματοδότηση",
         "stopped":"Διακόπηκε οριστικά", "replaced":"Αντικαταστάθηκε", "reversed":"Αντιλογισμός",
         "accepted":"Επιβεβαιώθηκε", "cancelled":"Ακυρώθηκε",
         "declined":"Δεν έγινε δεκτή"][key] ?? "Μη διαθέσιμη"
    }
    static func date(_ date: Date) -> String {
        date.formatted(Date.FormatStyle(date: .abbreviated, time: .shortened).locale(Locale(identifier: "el_CY")))
    }
    static func valid(_ text: String, _ min: Int, _ max: Int) -> Bool {
        (min...max).contains(text.trimmed.utf16.count) && text.trimmed.unicodeScalars.allSatisfy {
            !CharacterSet.controlCharacters.contains($0) &&
            !(0x202A...0x202E).contains($0.value) && !(0x2066...0x2069).contains($0.value)
        }
    }
}

// The API has no server_time property here. Use the same HTTPS response's Date,
// charge the entire round trip and its one-second resolution against each deadline.
// A wall-clock edit cannot extend a grant, point, invitation or advertisement.
struct WorldTime {
    let started: ContinuousClock.Instant
    let server: Date

    init(_ date: String?, started: ContinuousClock.Instant) throws {
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.timeZone = TimeZone(secondsFromGMT: 0)
        format.dateFormat = "EEE, dd MMM yyyy HH:mm:ss 'GMT'"
        guard let date, let stamp = format.date(from: date), format.string(from: stamp) == date
        else { throw ClientFailure.unavailable }
        self.started = started
        self.server = stamp.addingTimeInterval(1)
    }
    var now: Date {
        let elapsed = started.duration(to: ContinuousClock().now).components
        return server.addingTimeInterval(Double(elapsed.seconds) + Double(elapsed.attoseconds) / 1e18)
    }
    func deadline(_ date: Date) -> ContinuousClock.Instant {
        started.advanced(by: .seconds(date.timeIntervalSince(server)))
    }
}

struct WorldSnapshot {
    let clock: WorldTime
    let businesses: [WorldBusiness]
    let friends: [WorldFriend]
    let paidUntil: Date?
    private let invitations: [WorldMeetup]
    private let held: [WorldHeldMeetup]
    let listings, ads, meetingsEnabled, sharingEnabled, canCreateBusiness: Bool

    init(_ result: WorldResponse, clock: WorldTime) throws {
        let withdrawals = result.held_meetups ?? []
        guard result.businesses.count <= 200, result.friends.count <= 200,
              result.meetups.count <= 100, result.presence.count <= 5,
              withdrawals.count <= 100, Set(withdrawals.map(\.id)).count == withdrawals.count,
              withdrawals.allSatisfy({ $0.withdrawal != nil && WorldText.valid($0.display_name, 1, 60) }),
              Set(withdrawals.map(\.id)).isDisjoint(with: result.meetups.map(\.id)),
              Set(result.businesses.map(\.id)).count == result.businesses.count,
              Set(result.meetups.map(\.id)).count == result.meetups.count,
              Set(result.friends.map(\.id)).count == result.friends.count,
              result.businesses.allSatisfy({ $0.point != nil && $0.campaigns.count <= 30 &&
                  Set($0.campaigns.map(\.id)).count == $0.campaigns.count }),
              result.friends.allSatisfy({ WorldText.valid($0.display_name, 1, 60) })
        else { throw ClientFailure.unavailable }
        self.clock = clock
        businesses = result.businesses
        friends = result.friends
        // A server deadline may be shorter than the snapshot. It governs
        // delivery right now, not the commercial end date of a listing.
        if let end = result.paid_delivery_until, end > clock.now,
           end.timeIntervalSince(clock.server) <= 300 {
            paidUntil = end
            invitations = result.meetups
        } else {
            paidUntil = nil
            invitations = []
        }
        held = withdrawals
        canCreateBusiness = result.can_create_business == true
        listings = result.paid_listings
        ads = result.ads
        meetingsEnabled = result.paid_listings && result.meetups_enabled
        sharingEnabled = result.presence_enabled
    }

    var fresh: Bool { ContinuousClock().now < clock.started.advanced(by: .seconds(25)) }
    var deliveryCurrent: Bool { fresh && (paidUntil ?? .distantPast) > clock.now }
    func exposureDeadline(_ item: WorldCampaign) -> ContinuousClock.Instant {
        min(clock.started.advanced(by: .seconds(25)), clock.deadline(min(paidUntil ?? clock.server,
                                                                        item.expires_at ?? clock.server)))
    }
    var meetings: [WorldMeetup] {
        guard meetingsEnabled, deliveryCurrent else { return [] }
        let now = clock.now
        return invitations.filter { $0.starts_at > now }
    }
    var heldMeetings: [WorldHeldMeetup] {
        guard meetingsEnabled, fresh else { return [] }
        let now = clock.now
        return held.filter { $0.starts_at > now }
    }
    func venues(at time: Date) -> [WorldBusiness] {
        guard deliveryCurrent, listings else { return [] }
        return businesses.filter { $0.live("listing", at: time) != nil }
    }
    func adverts(at time: Date) -> [WorldBusiness] {
        guard deliveryCurrent, ads else { return [] }
        return businesses.filter { $0.live("ad", at: time) != nil }
    }
    func supports(_ kind: String) -> Bool {
        fresh && canCreateBusiness && ((kind == "listing" && listings) || (kind == "ad" && ads))
    }

    func canInvite(_ venue: UUID, _ friend: UUID, at time: Date) -> Bool {
        let now = clock.now
        return deliveryCurrent && meetingsEnabled && time > now && time <= now.addingTimeInterval(30 * 86_400) &&
            friends.contains { $0.id == friend } &&
            businesses.contains { $0.id == venue && $0.live("listing", at: time) != nil }
    }
}

enum WorldAPI {
    static func decode<T: Decodable>(_ data: Data) throws -> T {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .custom { input in
            let raw = try input.singleValueContainer().decode(String.self)
            guard let date = raw.instant else { throw ClientFailure.unavailable }
            return date
        }
        return try decoder.decode(T.self, from: data)
    }

    static func post(_ route: WorldRoute, token: String, body: [String: Any]) async throws {
        let response = try await API.worldResponse(route, token: token, body: body)
        let receipt: WorldUpdate = try decode(response.data)
        guard receipt.updated else { throw ClientFailure.conflict }
    }
}
