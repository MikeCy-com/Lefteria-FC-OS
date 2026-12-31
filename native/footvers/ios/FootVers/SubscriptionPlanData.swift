import Foundation

// Private catalogue data is independent of the current profile entitlement.
// No plan response can switch Basic, complimentary player or paid access.
struct SubscriptionPlan: Decodable, Equatable, Identifiable {
    let plan_id: String
    let revision: Int
    let name: String
    let duration_days, amount_cents: Int
    let interested: Bool

    var id: String { plan_id }
    var duration: String { duration_days == 1 ? "1 ημέρα" : "\(duration_days) ημέρες" }
    var price: String {
        (Decimal(amount_cents) / 100).formatted(.currency(code: "EUR").locale(Locale(identifier: "el_CY")))
    }

    private static let alphabet = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyzΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩαβγδεζηθικλμνξοπρςστυφχψωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ0123456789 +-")

    var valid: Bool {
        guard UUID(uuidString: plan_id)?.uuidString.lowercased() == plan_id,
              plan_id != "00000000-0000-0000-0000-000000000000",
              (2...Int(Int32.max)).contains(revision), (1...366).contains(duration_days),
              (1...1_000_000).contains(amount_cents), (2...48).contains(name.unicodeScalars.count),
              !name.hasPrefix(" "), !name.hasSuffix(" "), !name.contains("  "),
              name.utf8.elementsEqual(name.precomposedStringWithCanonicalMapping.utf8),
              name.unicodeScalars.allSatisfy(Self.alphabet.contains),
              name.rangeOfCharacter(from: .letters) != nil else { return false }
        return true
    }

    func sameTerms(_ other: Self) -> Bool {
        id == other.id && revision == other.revision && duration_days == other.duration_days &&
            amount_cents == other.amount_cents && name == other.name
    }
}

struct SubscriptionCatalog: Decodable {
    static func deadline(started: ContinuousClock.Instant = .now,
                         earlier: ContinuousClock.Instant? = nil) -> ContinuousClock.Instant {
        let end = started.advanced(by: .seconds(25))
        return min(end, earlier ?? end)
    }

    let can_express_interest: Bool
    let plans: [SubscriptionPlan]

    var valid: Bool {
        guard plans.count <= 25, Set(plans.map(\.id)).count == plans.count,
              plans.allSatisfy(\.valid) else { return false }
        return zip(plans, plans.dropFirst()).allSatisfy { a, b in
            a.duration_days < b.duration_days || a.duration_days == b.duration_days && a.amount_cents <= b.amount_cents
        }
    }

    func change(_ row: SubscriptionPlan) -> [String: Any]? {
        guard valid, can_express_interest || row.interested, plans.contains(row) else { return nil }
        return ["plan_id": row.id, "revision": row.revision, "interested": !row.interested]
    }

    func confirms(_ previous: SubscriptionPlan, receipt: Self) -> Bool {
        guard change(previous) != nil, receipt.valid else { return false }
        return receipt.plans.contains { previous.sameTerms($0) && $0.interested != previous.interested }
    }
}

enum SubscriptionAccess: Equatable {
    case basic, player, paid(Date)

    var title: String {
        switch self {
        case .basic: return "Βασικό · Δωρεάν"
        case .player: return "Ενισχυμένο · Δωρεάν όσο είσαι ενεργός παίκτης"
        case .paid(let date):
            let when = Date.FormatStyle(date: .abbreviated, time: .shortened, locale: Locale(identifier: "el_CY"),
                                        timeZone: TimeZone(identifier: "Asia/Nicosia") ?? .current)
            return "Ενισχυμένο · Πληρωμένο έως \(date.formatted(when)) ώρα Κύπρου"
        }
    }

    init?(tier: String, source: String, until: Date?) {
        switch (tier, source, until) {
        case ("basic", "basic", nil): self = .basic
        case ("dedicated", "player", nil): self = .player
        case ("dedicated", "paid", let end?): self = .paid(end)
        default: return nil
        }
    }
}
