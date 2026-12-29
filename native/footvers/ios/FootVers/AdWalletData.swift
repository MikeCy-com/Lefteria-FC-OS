import Foundation

enum AdWalletFilter: String, CaseIterable {
    case all, payments, spending

    var title: String {
        switch self {
        case .all: return "Όλα"
        case .payments: return "Πληρωμές"
        case .spending: return "Δαπάνες"
        }
    }
}

enum AdPaymentMethod: String, Decodable {
    case transfer = "bank_transfer"
    case card, unknown

    var title: String {
        switch self {
        case .transfer: return "Τραπεζική μεταφορά"
        case .card: return "Κάρτα"
        case .unknown: return "Χωρίς καταγεγραμμένο τρόπο"
        }
    }
}

struct AdDeposit: Decodable, Equatable {
    enum Status: String, Decodable { case awaiting, received }
    let request_id, business_id: UUID
    let business_name: String
    let amount_cents: Int
    let method: AdPaymentMethod
    let status: Status
    let requested_at: Date
    let paid_at: Date?
}

struct AdWalletEntry: Decodable, Hashable {
    enum Kind: String, Decodable {
        case topUp = "top_up"
        case campaign = "campaign_payment"
        case reversal, spend
        case legacy = "legacy_spend"

        var title: String {
            switch self {
            case .topUp: return "Αίτημα προσθήκης πίστωσης"
            case .campaign: return "Χρηματοδότηση διαφήμισης"
            case .reversal: return "Αντιλογισμός πληρωμής"
            case .spend: return "Ημερήσια δαπάνη"
            case .legacy: return "Δαπάνη σταθερής τιμής"
            }
        }
        var spending: Bool { self == .spend || self == .legacy }
    }

    enum Status: String, Decodable {
        case awaiting, received, verified, reversed, cancelled, spent
        case refundPending = "refund_pending"

        var title: String {
            switch self {
            case .awaiting: return "Αναμονή πληρωμής"
            case .received: return "Αναμονή έγκρισης"
            case .verified: return "Επαληθεύτηκε"
            case .reversed: return "Αντιλογίστηκε"
            case .refundPending: return "Πληρωμή μετά την ακύρωση · αναμονή επιστροφής"
            case .cancelled: return "Ακυρώθηκε"
            case .spent: return "Δαπανήθηκε"
            }
        }
    }

    let kind: Kind
    let status: Status
    let amount_cents: Int
    let occurred_at: Date
    let method: AdPaymentMethod
    let campaign_id, request_id: UUID?
    let quote_revision, impressions, unit_cost_cents: Int?
    let verified_at: Date?

    func valid(filter: AdWalletFilter) -> Bool {
        guard amount_cents > 0, kind.spending == (status == .spent),
              kind != .reversal || status == .reversed,
              status != .refundPending || kind == .topUp,
              filter == .all || (filter == .spending) == kind.spending else { return false }
        if kind == .spend {
            guard let count = impressions, let unit = unit_cost_cents,
                  count > 0, AdPricing.valid(unit), amount_cents % unit == 0,
                  count == amount_cents / unit else { return false }
        }
        return true
    }
}

enum WalletDate {
    // Spend rows are Cyprus calendar-day aggregates, never a point in time.
    static func text(_ date: Date, dayOnly: Bool = false) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "el_CY")
        formatter.timeZone = TimeZone(identifier: "Asia/Nicosia")
        formatter.dateFormat = dayOnly ? "d MMMM yyyy" : "dd/MM/yyyy · HH:mm:ss XXX"
        return formatter.string(from: date)
    }
}

struct AdWallet: Decodable {
    let business_id: UUID
    let available_cents, reserved_cents, spend_cents, shortfall_cents, unit_cost_cents: Int
    let funds_held, can_top_up, bank_transfer, card: Bool
    let pending: AdDeposit?
    let entries: [AdWalletEntry]
    let next_before: String?

    var shortfallNotice: String? {
        guard shortfall_cents > 0 else { return nil }
        return "Κάθε νέα πίστωση καλύπτει πρώτα το έλλειμμα των \(BusinessAmount.euros(shortfall_cents)). Η προβολή διαφημίσεων παραμένει σε αναστολή μέχρι να καλυφθεί ολόκληρο το έλλειμμα."
    }

    var methods: [AdPaymentMethod] {
        var result = [AdPaymentMethod]()
        if bank_transfer { result.append(.transfer) }
        if card { result.append(.card) }
        return result
    }

    static func load(token: String, business: UUID, filter: AdWalletFilter = .all,
                     before: String? = nil) async throws -> PageSnapshot<Self> {
        guard !token.isEmpty else { throw ClientFailure.invalidSession }
        let start = ContinuousClock.now
        var body: [String: Any] = ["business_id": business.uuidString.lowercased(), "filter": filter.rawValue]
        if let before { body["before"] = before }
        let response = try await API.worldResponse(.adWallet, token: token, body: body)
        let result: Self = try WorldAPI.decode(response.data)
        guard result.business_id == business, result.shortfall_cents >= 0,
              min(result.available_cents, result.reserved_cents, result.spend_cents) >= 0,
              AdPricing.valid(result.unit_cost_cents), result.entries.count <= 25,
              result.entries.allSatisfy({ $0.valid(filter: filter) }) else { throw ClientFailure.unavailable }
        if let next = result.next_before, next.isEmpty || next == before { throw ClientFailure.unavailable }
        if let pending = result.pending {
            guard pending.business_id == business, !pending.business_name.trimmed.isEmpty,
                  (1...10_000_000).contains(pending.amount_cents), pending.method != .unknown
            else { throw ClientFailure.unavailable }
        }
        return PageSnapshot(value: result, until: start.advanced(by: .seconds(60)))
    }
}

struct AdTopUp: Equatable {
    let business: UUID
    let cents: Int
    let method: AdPaymentMethod
    let requestID: UUID

    func accepted(by wallet: AdWallet) -> Bool {
        wallet.business_id == business && wallet.pending == nil && wallet.can_top_up &&
            wallet.methods.contains(method) && (1...10_000_000).contains(cents)
    }
}

enum AdWalletChange {
    case create(AdTopUp)
    case cancel(AdDeposit)

    func send(token: String, wallet: AdWallet) async throws {
        guard !token.isEmpty, !Task.isCancelled else { throw CancellationError() }
        var body: [String: Any] = ["business_id": wallet.business_id.uuidString.lowercased()]
        switch self {
        case .create(let order):
            guard order.accepted(by: wallet) else { throw ClientFailure.conflict }
            body["request_id"] = order.requestID.uuidString.lowercased()
            body["amount_cents"] = order.cents
            body["method"] = order.method.rawValue
            try await WorldAPI.post(.adTopUp, token: token, body: body)
        case .cancel(let order):
            guard wallet.pending == order, order.status == .awaiting else { throw ClientFailure.conflict }
            body["request_id"] = order.request_id.uuidString.lowercased()
            try await WorldAPI.post(.cancelTopUp, token: token, body: body)
        }
    }
}
