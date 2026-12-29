import Foundation

enum BusinessAmount {
    // Money crosses the wire as integer cents. Accept either decimal separator,
    // never thousands separators, scientific notation or rounded fractions.
    static func cents(_ input: String) -> Int? {
        let amount = input.trimmed.replacingOccurrences(of: ",", with: ".")
        guard amount.range(of: #"\A[0-9]{1,6}(\.[0-9]{1,2})?\z"#, options: .regularExpression) != nil else { return nil }
        let parts = amount.split(separator: ".")
        guard let whole = Int(parts[0]) else { return nil }
        let fraction = parts.count == 2 ? String(parts[1]) : ""
        guard let minor = Int((fraction + "00").prefix(2)) else { return nil }
        let value = whole * 100 + minor
        return (1...10_000_000).contains(value) ? value : nil
    }

    static func euros(_ cents: Int) -> String {
        (Decimal(cents) / 100).formatted(.currency(code: "EUR").locale(Locale(identifier: "el_CY")))
    }
}

struct BusinessPostsResponse: Decodable {
    let business_id: UUID
    let name: String
    let owned, listed, eligible: Bool
    let items: [Post]
    let next_offset: Int?

    static func load(token: String, business: UUID, offset: Int, available: Bool) async throws -> PageSnapshot<Self> {
        let started = ContinuousClock.now
        let result = try await API.worldResponse(.pagePosts, token: token, body: [
            "business_id": business.uuidString.lowercased(), "offset": offset, "available": available
        ])
        let page: Self = try WorldAPI.decode(result.data)
        guard page.business_id == business, !page.name.trimmed.isEmpty, page.items.count <= 20,
              Set(page.items.map(\.id)).count == page.items.count,
              !available || (page.owned && page.eligible),
              page.items.allSatisfy({ $0.regularPost && $0.audience == "public" && $0.own == page.owned }),
              page.next_offset == nil || page.next_offset == offset + 20
        else { throw ClientFailure.unavailable }
        return PageSnapshot(value: page, until: started.advanced(by: .seconds(60)))
    }

    func contains(_ post: Post) -> Bool {
        items.contains { $0.id == post.id && $0.revision == post.revision }
    }
}

struct BusinessMetrics: Decodable {
    let visits, impressions, reach, clicks, likes, comments, saves, reposts, shares: Int
    let follows, unfollows, served, spend_cents: Int
    var valid: Bool {
        [visits, impressions, reach, clicks, likes, comments, saves, reposts, shares,
         follows, unfollows, served, spend_cents].allSatisfy { $0 >= 0 }
    }
    var clickRate: String {
        guard impressions > 0 else { return "—" }
        return (Double(clicks) / Double(impressions)).formatted(
            .percent.precision(.fractionLength(1)).locale(Locale(identifier: "el_CY")))
    }
}

struct BusinessReport: Decodable {
    struct Entry: Decodable, Identifiable {
        let id: UUID
        let label, kind, state: String
        let spend_cents: Int
        let metrics: BusinessMetrics
        var valid: Bool { spend_cents >= 0 && metrics.valid }
        var category: String {
            switch kind {
            case "post": return "Ανάρτηση"
            case "boost": return "Προώθηση ανάρτησης"
            case "listing": return "Καταχώριση στον χάρτη"
            default: return "Διαφήμιση"
            }
        }
        var status: String {
            switch state {
            case "published": return "Δημοσιευμένη"
            case "removed", "deleted": return "Αφαιρέθηκε"
            case "hidden", "private": return "Κρυφή"
            case "attached": return "Στη σελίδα"
            case "detached": return "Εκτός σελίδας"
            case "paused": return "Σε παύση"
            case "reversed": return "Αντιλογισμός"
            case "withdrawn": return "Αποσύρθηκε"
            default: return WorldText.state(state)
            }
        }
    }

    let business_id: UUID
    let name: String
    let days, followers: Int
    let totals: BusinessMetrics
    let posts, ads: [Entry]
    let next_offset: Int?

    static func load(token: String, business: UUID, days: Int, offset: Int) async throws -> PageSnapshot<Self> {
        guard [0, 7, 30, 90].contains(days), offset >= 0 else { throw ClientFailure.invalidInput }
        let started = ContinuousClock.now
        let result = try await API.worldResponse(.insights, token: token, body: [
            "business_id": business.uuidString.lowercased(), "days": days, "offset": offset
        ])
        let report: Self = try WorldAPI.decode(result.data)
        guard report.business_id == business, report.days == days, !report.name.trimmed.isEmpty,
              report.followers >= 0, report.totals.valid,
              report.posts.count <= 20, report.ads.count <= 20,
              Set(report.posts.map(\.id)).count == report.posts.count,
              Set(report.ads.map(\.id)).count == report.ads.count,
              report.posts.allSatisfy({ $0.valid && $0.kind == "post" }),
              report.ads.allSatisfy({ $0.valid && ["ad", "listing", "boost"].contains($0.kind) }),
              report.next_offset == nil || report.next_offset == offset + 20
        else { throw ClientFailure.unavailable }
        return PageSnapshot(value: report, until: started.advanced(by: .seconds(60)))
    }
}

struct SponsoredPlacement: Decodable {
    let business_id, campaign_id, delivery_id: UUID
    let name, copy: String
    let post: Post?
    let until: Date

    private struct Response: Decodable { let item: SponsoredPlacement? }

    static func load(token: String) async throws -> PageSnapshot<Self>? {
        let start = ContinuousClock.now
        let result = try await API.worldResponse(.sponsored, token: token, body: [:])
        let response: Response = try WorldAPI.decode(result.data)
        guard let item = response.item else { return nil }
        let clock = try WorldTime(result.date, started: start)
        let limit = min(start.advanced(by: .seconds(25)), clock.deadline(item.until))
        guard limit > ContinuousClock.now, !item.name.trimmed.isEmpty,
              item.post != nil || !item.copy.trimmed.isEmpty else { return nil }
        if let post = item.post {
            guard !post.own, post.regularPost, post.audience == "public" else { return nil }
        }
        return PageSnapshot(value: item, until: limit)
    }
}

// There is no client-supplied viewer, price, count or targeting information.
// A delivery is attributed by its server ID, never by an arbitrary post claim.
enum BusinessSignal: Equatable {
    case visit(UUID)
    case post(UUID, UUID)
    case promotion(UUID, UUID, delivery: UUID?)

    func record(token: String, click: Bool = false) async {
        guard !token.isEmpty, !Task.isCancelled else { return }
        var payload: [String: Any] = ["action": click ? "click" : "impression"]
        switch self {
        case .visit(let business):
            payload["action"] = "visit"
            payload["business_id"] = business.uuidString.lowercased()
        case .post(let business, let post):
            payload["business_id"] = business.uuidString.lowercased()
            payload["post_id"] = post.uuidString.lowercased()
        case .promotion(let business, let campaign, let delivery):
            payload["business_id"] = business.uuidString.lowercased()
            payload["campaign_id"] = campaign.uuidString.lowercased()
            if let delivery { payload["delivery_id"] = delivery.uuidString.lowercased() }
        }
        // No retries or durable outbox. Interaction failure must not block reading.
        try? await WorldAPI.post(.interaction, token: token, body: payload)
    }
}
