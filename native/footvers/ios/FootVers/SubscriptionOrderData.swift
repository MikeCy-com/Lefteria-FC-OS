import Foundation

enum OrderMethod: String, Decodable, CaseIterable {
    case bank_transfer, card
    var title: String { self == .card ? "Κάρτα" : "Τραπεζική μεταφορά" }
}

enum OrderStatus: String, Decodable {
    case pending, cancelled, expired, verifying, active, expiring, ended, reversed

    var current: Bool {
        switch self {
        case .pending, .verifying, .active, .expiring: return true
        default: return false
        }
    }

    var settled: Bool {
        switch self {
        case .pending, .cancelled, .expired: return false
        default: return true
        }
    }
}

// A quote remains linked to its original terms even after the offer disappears.
struct SubscriptionOrder: Decodable, Identifiable, Equatable {
    let order_id, plan_id, name: String
    let revision, duration_days, amount_cents: Int
    let method: OrderMethod
    let status: OrderStatus
    let created_at, expires_at: Date
    let paid_until: Date?
    let unread: Bool

    var id: String { order_id }
    var terms: SubscriptionPlan {
        SubscriptionPlan(plan_id: plan_id, revision: revision, name: name,
                         duration_days: duration_days, amount_cents: amount_cents, interested: false)
    }

    var transition: Date? {
        switch status {
        case .pending: return expires_at
        case .active: return paid_until?.addingTimeInterval(-3 * 86_400)
        case .expiring, .verifying: return paid_until
        default: return nil
        }
    }

    func valid(now: Date) -> Bool {
        guard UUID(uuidString: id)?.uuidString.lowercased() == id,
              id != "00000000-0000-0000-0000-000000000000", terms.valid,
              created_at <= now, abs(expires_at.timeIntervalSince(created_at) - 86_400) < 0.001,
              status.settled == (paid_until != nil), paid_until.map({ $0 > created_at }) ?? true,
              transition.map({ $0 > now }) ?? true else { return false }
        switch status {
        case .expired: return expires_at <= now
        case .ended: return paid_until.map { $0 <= now } ?? false
        case .expiring: return paid_until.map { $0.timeIntervalSince(now) <= 3 * 86_400 } ?? false
        default: return true
        }
    }
}

struct SubscriptionOrderHistory: Decodable {
    let can_request, bank_transfer, card: Bool
    let unread_count: Int
    let orders: [SubscriptionOrder]

    static func decode(_ data: Data, now: Date) throws -> Self {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .custom { input in
            let field = try input.singleValueContainer()
            let raw = try field.decode(String.self)
            let format = ISO8601DateFormatter()
            if raw.contains(".") { format.formatOptions = [.withInternetDateTime, .withFractionalSeconds] }
            guard (20...35).contains(raw.utf8.count), raw.hasSuffix("Z") || raw.hasSuffix("+00:00"),
                  let date = format.date(from: raw) else {
                throw DecodingError.dataCorruptedError(in: field, debugDescription: "UTC timestamp required")
            }
            return date
        }
        let history = try decoder.decode(Self.self, from: data)
        guard history.valid(now: now) else {
            throw DecodingError.dataCorrupted(.init(codingPath: [], debugDescription: "Inconsistent order history"))
        }
        return history
    }

    // Keep the current order outside history filters so pending actions stay reachable.
    enum HistoryFilter: String, CaseIterable {
        case unread = "Αδιάβαστες ενημερώσεις"
        case all = "Όλο το ιστορικό"
        case reversed = "Ανακλήσεις πληρωμών"
        case cancelled = "Ακυρωμένα αιτήματα"
        case finished = "Λήξεις"
    }
    var currentOrder: SubscriptionOrder? { orders.first { $0.status.current } }
    func history(_ filter: HistoryFilter) -> [SubscriptionOrder] {
        orders.filter { row in
            guard !row.status.current else { return false }
            switch filter {
            case .unread: return row.unread
            case .all: return true
            case .reversed: return row.status == .reversed
            case .cancelled: return row.status == .cancelled
            case .finished: return row.status == .expired || row.status == .ended
            }
        }
    }

    var transition: Date? { orders.compactMap(\.transition).min() }
    var methods: [OrderMethod] {
        guard can_request else { return [] }
        return OrderMethod.allCases.filter { $0 == .card ? card : bank_transfer }
    }

    func valid(now: Date) -> Bool {
        let current = orders.filter { $0.status.current }.count
        return orders.count <= 20 && Set(orders.map(\.id)).count == orders.count &&
            orders.allSatisfy { $0.valid(now: now) } && orders.filter(\.unread).count == unread_count &&
            current <= 1 && (!can_request || current == 0 && (bank_transfer || card))
    }

    func allows(_ change: SubscriptionOrderChange, catalog: SubscriptionCatalog?) -> Bool {
        if let row = change.previous {
            guard orders.contains(row) else { return false }
            switch change.action {
            case .read: return row.unread
            case .cancel: return row.status == .pending
            case .request: return false
            }
        }
        return change.action == .request && methods.contains(change.method) &&
            catalog?.plans.contains(change.terms) == true
    }
}

struct SubscriptionOrderChange: Equatable {
    enum Action: String { case request, cancel, read }
    let action: Action
    let id: String
    let terms: SubscriptionPlan
    let method: OrderMethod
    let previous: SubscriptionOrder?

    init(plan: SubscriptionPlan, method: OrderMethod) {
        action = .request
        id = UUID().uuidString.lowercased()
        terms = plan
        self.method = method
        previous = nil
    }

    init(order: SubscriptionOrder, action: Action) {
        self.action = action
        id = order.id
        terms = order.terms
        method = order.method
        previous = order
    }

    var body: [String: Any] {
        ["action": action.rawValue, "order_id": id, "status": previous?.status.rawValue ?? "new",
         "plan_id": terms.id, "revision": terms.revision, "amount_cents": terms.amount_cents,
         "duration_days": terms.duration_days, "method": method.rawValue]
    }

    func confirms(_ receipt: SubscriptionOrderHistory) -> Bool {
        guard let row = receipt.orders.first(where: { $0.id == id }),
              terms.sameTerms(row.terms), method == row.method else { return false }
        guard let previous else { return action == .request && row.status == .pending }
        guard row.created_at == previous.created_at, row.expires_at == previous.expires_at,
              row.paid_until == previous.paid_until else { return false }
        switch action {
        case .read: return row.status == previous.status && !row.unread
        case .cancel: return row.status == .cancelled
        case .request: return false
        }
    }
}
