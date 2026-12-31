import Foundation

@main
struct SubscriptionOrderChecks {
    typealias Wire = [String: Any]
    static let planID = "3a7d6ae4-0640-4e31-b492-73aac71a9da0"
    static let other = "30fa443b-6105-464d-b019-44db8227659b"
    static let now = ISO8601DateFormatter().date(from: "2026-12-29T12:00:00Z")!
    static let term = "2027-01-28T11:10:00Z"
    static var checked = 0

    static func check(_ ok: Bool) {
        precondition(ok, "Check \(checked)")
        checked += 1
    }

    static func row(_ key: String, _ status: String, _ paid: String? = nil, unread: Bool = true) -> Wire {
        var order: Wire = ["order_id": key, "plan_id": planID, "revision": 2, "name": "Ακαδημία FC",
                           "amount_cents": 1999, "duration_days": 30, "method": "card", "unread": unread,
                           "status": status, "created_at": "2026-12-29T11:00:00.123456Z",
                           "expires_at": "2026-12-30T11:00:00.123456+00:00"]
        order["paid_until"] = paid.map { $0 as Any } ?? NSNull()
        return order
    }

    static func parse(_ rows: [Wire], _ count: Int = 1, allowed: Bool = false, card: Bool = false,
                      at time: Date = now) -> SubscriptionOrderHistory? {
        let wire: Wire = ["can_request": allowed, "bank_transfer": false, "card": card,
                          "unread_count": count, "orders": rows]
        return try? .decode(JSONSerialization.data(withJSONObject: wire), now: time)
    }

    static func main() {
        let plan = SubscriptionPlan(plan_id: planID, revision: 2, name: "Ακαδημία FC",
                                    duration_days: 30, amount_cents: 1999, interested: false)
        let catalog = SubscriptionCatalog(can_express_interest: false, plans: [plan])
        let empty = parse([], 0, allowed: true, card: true)!
        let request = SubscriptionOrderChange(plan: plan, method: .card)
        check(empty.allows(request, catalog: catalog))
        check(!empty.allows(request, catalog: nil))
        check(!empty.allows(.init(plan: plan, method: .bank_transfer), catalog: catalog))
        check(empty.methods == [.card] && request.id != SubscriptionOrderChange(plan: plan, method: .card).id)
        check(!request.confirms(empty))
        check(Set(request.body.keys) == ["action", "order_id", "plan_id", "revision", "duration_days",
                                         "amount_cents", "method", "status"])
        check(request.body["status"] as? String == "new" && request.body["action"] as? String == "request")
        check(request.body["order_id"] as? String == request.id && request.body["method"] as? String == "card")
        check(request.body["plan_id"] as? String == planID && request.body["revision"] as? Int == 2)
        check(request.body["duration_days"] as? Int == 30 && request.body["amount_cents"] as? Int == 1999)

        let pending = row(request.id, "pending")
        let current = parse([pending])!
        let order = current.orders[0]
        let earlier = row(other,"reversed",term,unread:false)
        let mixed = parse([earlier,pending])!
        check(mixed.currentOrder == order && mixed.history(.all).count == 1)
        check(mixed.history(.reversed).first?.id == other && mixed.history(.unread).isEmpty)
        check(mixed.history(.finished).isEmpty && mixed.history(.cancelled).isEmpty)
        check(mixed.unread_count == 1 && mixed.allows(.init(order:order,action:.cancel),catalog:nil))
        let cancelled = parse([row(other,"cancelled")])!
        check(cancelled.currentOrder == nil && cancelled.history(.unread) == cancelled.history(.cancelled))
        check(cancelled.history(.all).count == 1 && cancelled.history(.reversed).isEmpty)
        for status in ["active","verifying","expiring"] {
            let until = status == "expiring" ? "2026-12-30T12:00:00Z" : term
            let inbox = parse([row(other,status,until,unread:false)],0)!
            check(inbox.currentOrder?.id == other && inbox.history(.all).isEmpty)
        }
        check(request.confirms(current) && current.methods.isEmpty && current.transition == order.expires_at)
        check(!current.allows(request, catalog: catalog))
        let edits: Wire = ["order_id": other, "plan_id": other, "name": "Ακαδημία Α", "revision": 3,
                           "duration_days": 29, "amount_cents": 2000, "method": "bank_transfer", "status": "cancelled"]
        for (key, value) in edits {
            var changed = pending
            changed[key] = value
            check(!request.confirms(parse([changed])!))
        }
        let cancel = SubscriptionOrderChange(order: order, action: .cancel)
        let read = SubscriptionOrderChange(order: order, action: .read)
        check(current.allows(cancel, catalog: nil) && current.allows(read, catalog: nil))
        check(cancel.body["status"] as? String == "pending" && read.body["status"] as? String == "pending")
        check(!read.confirms(current) && !cancel.confirms(current))
        let closed = parse([row(request.id, "cancelled", unread: false)], 0)!
        check(cancel.confirms(closed) && !read.confirms(closed))
        check(!closed.allows(cancel, catalog: catalog) && !closed.allows(read, catalog: nil))
        check(!closed.allows(.init(order: closed.orders[0], action: .read), catalog: nil))
        check(!closed.allows(.init(order: closed.orders[0], action: .cancel), catalog: nil))
        let seen = row(request.id, "pending", unread: false)
        check(read.confirms(parse([seen], 0)!))
        var moved = seen
        moved["created_at"] = "2026-12-29T11:01:00Z"
        moved["expires_at"] = "2026-12-30T11:01:00Z"
        check(!read.confirms(parse([moved], 0)!))
        let active = row(other, "active", term)
        let paid = parse([active])!
        let end = ISO8601DateFormatter().date(from: term)!
        let boundary = end.addingTimeInterval(-3 * 86_400)
        check(paid.transition == boundary && !paid.allows(.init(order: paid.orders[0], action: .cancel), catalog: nil))
        let readPaid = SubscriptionOrderChange(order: paid.orders[0], action: .read)
        check(!readPaid.confirms(parse([row(other, "reversed", term, unread: false)], 0)!))
        check(parse([row(other, "verifying", term)])?.transition == end)
        check(parse([row(other, "expiring", term)], at: boundary)?.transition == end)
        check(parse([row(other, "ended", term)], at: end)!.transition == nil)
        check(parse([row(other, "reversed", term)], at: end)!.transition == nil)
        check(parse([row(other, "expired")], at: order.expires_at)!.transition == nil)
        check(parse([pending], at: order.expires_at) == nil)
        check(parse([active], at: boundary) == nil)
        check(parse([row(other, "verifying", term)], at: end) == nil)
        for invalid in [row(other, "expired"), row(other, "ended", term), row(other, "expiring", term),
                        row(other, "paid", term), row(other, "active"), row(other, "pending", term),
                        row("bad-id", "pending")] { check(parse([invalid]) == nil) }
        let invalid: Wire = ["method": "cash", "unread": 1, "revision": 0, "amount_cents": 1_000_001,
                             "name": "Λάθος  όνομα", "expires_at": term, "created_at": "2026-12-29T13:00:00.123456+02:00"]
        for (key, value) in invalid {
            var broken = pending
            broken[key] = value
            check(parse([broken]) == nil)
        }
        check(parse([], 0, allowed: true) == nil)
        check(parse([pending], allowed: true, card: true) == nil)
        check(parse([pending], 0) == nil)
        check(parse([pending, active], 2) == nil)
        check(parse([row(other, "cancelled"), row(other, "cancelled")], 2) == nil)
        let tooMany = (1...21).map { _ in row(UUID().uuidString.lowercased(), "cancelled") }
        check(parse(tooMany, 21) == nil)
        print("Subscription order checks passed: \(checked)")
    }
}
