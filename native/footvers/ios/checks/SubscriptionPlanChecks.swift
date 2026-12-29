import Foundation

@main
struct SubscriptionPlanChecks {
    static let first = "f027b929-5a3b-4fcc-96fa-68a5ba29b43d"
    static let second = "20c4c853-9f4f-4bef-9c6c-17691b392620"

    static func plan(_ id: String = first, _ interested: Bool = false, revision: Int = 2,
                     name: String = "Πλάνο FC +", days: Int = 30, cents: Int = 1499) -> SubscriptionPlan {
        SubscriptionPlan(plan_id: id, revision: revision, name: name,
                         duration_days: days, amount_cents: cents, interested: interested)
    }

    static func main() throws {
        let wire = """
        {"can_express_interest":true,"plans":[
        {"plan_id":"\(first)","name":"Πλάνο FC +","revision":2,"amount_cents":1499,"duration_days":30,"interested":false},
        {"plan_id":"\(second)","name":"ΜΑΤΣ-Α","revision":3,"amount_cents":1999,"duration_days":90,"interested":true}]}
        """
        let data = Data(wire.utf8)
        let decoder = JSONDecoder()
        let current = try decoder.decode(SubscriptionCatalog.self, from: data)
        precondition(current.valid && current.plans.count == 2 && current.can_express_interest)
        let a = current.plans[0], b = current.plans[1]
        precondition(a == plan() && a.duration == "30 ημέρες" && a.price.contains("€"))
        let body = current.change(a)!
        precondition(Set(body.keys) == ["plan_id", "revision", "interested"])
        precondition(body["plan_id"] as? String == first && body["revision"] as? Int == 2)
        precondition(body["interested"] as? Bool == true)
        let disabled = SubscriptionCatalog(can_express_interest: false, plans: [a, b])
        precondition(disabled.change(a) == nil && disabled.change(b)?["interested"] as? Bool == false)
        let both = SubscriptionCatalog(can_express_interest: true, plans: [plan(first, true), b])
        precondition(current.confirms(a, receipt: both) && current.confirms(a, receipt: both))
        precondition(!current.confirms(a, receipt: current) && !disabled.confirms(a, receipt: both))
        let withdrawn = SubscriptionCatalog(can_express_interest: false, plans: [
            a, plan(second, revision: 3, name: "ΜΑΤΣ-Α", days: 90, cents: 1999)
        ])
        precondition(disabled.confirms(b, receipt: withdrawn))
        precondition(current.change(plan(first, revision: 3)) == nil)
        for response in [plan(second, true), plan(first, true, revision: 3), plan(first, true, name: "Νέο"),
                         plan(first, true, days: 31), plan(first, true, cents: 1500)] {
            precondition(!current.confirms(a, receipt: .init(can_express_interest: true, plans: [response])))
        }
        let empty = SubscriptionCatalog(can_express_interest: true, plans: [])
        precondition(empty.valid && !current.confirms(a, receipt: empty))
        precondition(!SubscriptionCatalog(can_express_interest: true, plans: [a, a]).valid)
        precondition(!SubscriptionCatalog(can_express_interest: true, plans: [b, a]).valid)
        precondition(!SubscriptionCatalog(can_express_interest: true, plans: [a, plan(second, cents: 599)]).valid)
        let many = (1...25).map { _ in plan(UUID().uuidString.lowercased()) }
        precondition(SubscriptionCatalog(can_express_interest: false, plans: many).valid)
        precondition(!SubscriptionCatalog(can_express_interest: false, plans: many + [a]).valid)
        for name in ["", "A", "A  B", " A", "FC ", "ABC\n", "GH#", "123", "+-", "Δοκ€",
                     "Α\u{301}λφα", "A\u{202e}B", String(repeating: "a", count: 49), "сlub", "Α\u{03a2}"] {
            precondition(!plan(name: name).valid)
        }
        precondition(plan(name: "ΰΐ ΊΆ", days: 366, cents: 1_000_000).valid)
        precondition(plan(days: 1, cents: 1).duration == "1 ημέρα" && plan(days: 1, cents: 1).valid)
        for id in ["bad", first.uppercased(), "00000000-0000-0000-0000-000000000000"] {
            precondition(!plan(id).valid)
        }
        for bad in [plan(revision: 1), plan(revision: Int.max), plan(days: 0), plan(days: 367),
                    plan(cents: 0), plan(cents: 1_000_001)] { precondition(!bad.valid) }
        for broken in [wire.replacingOccurrences(of: "true", with: "\"true\""),
                       wire.replacingOccurrences(of: "1499", with: "14.99"),
                       wire.replacingOccurrences(of: "interested", with: "other")] {
            precondition((try? decoder.decode(SubscriptionCatalog.self, from: Data(broken.utf8))) == nil)
        }
        let now = ContinuousClock.now
        precondition(SubscriptionCatalog.deadline(started: now) == now.advanced(by: .seconds(25)))
        let earlier = now.advanced(by: .seconds(3))
        precondition(SubscriptionCatalog.deadline(started: now, earlier: earlier) == earlier)
        let end = Date(timeIntervalSince1970: 1_900_000_000)
        precondition(SubscriptionAccess(tier: "basic", source: "basic", until: nil) == .basic)
        precondition(SubscriptionAccess(tier: "dedicated", source: "player", until: nil) == .player)
        precondition(SubscriptionAccess(tier: "dedicated", source: "paid", until: end) == .paid(end))
        precondition(SubscriptionAccess.paid(end).title.contains("ώρα Κύπρου"))
        for bad in [SubscriptionAccess(tier: "dedicated", source: "private", until: nil),
                    SubscriptionAccess(tier: "basic", source: "paid", until: end),
                    SubscriptionAccess(tier: "dedicated", source: "paid", until: nil),
                    SubscriptionAccess(tier: "dedicated", source: "player", until: end)] {
            precondition(bad == nil)
        }
        print("FootVers · subscription plans, owner status, expiry, consent, receipt and withdrawal passed")
    }
}
