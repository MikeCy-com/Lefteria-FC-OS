import Foundation

// Shared catalogue for a fan's optional choices and an advertiser's filters.
struct AdChoice: Identifiable {
    let id, title: String

    private init(_ id: String, _ title: String) {
        self.id = id
        self.title = title
    }

    static let districts = [
        Self("nicosia", "Λευκωσία"), Self("limassol", "Λεμεσός"), Self("larnaca", "Λάρνακα"),
        Self("paphos", "Πάφος"), Self("famagusta", "Αμμόχωστος"), Self("kyrenia", "Κερύνεια")
    ]
    static let ages = [
        Self("18_24", "18–24"), Self("25_34", "25–34"), Self("35_44", "35–44"),
        Self("45_54", "45–54"), Self("55_plus", "55+")
    ]
    static let interests = [
        Self("matches", "Αγώνες"), Self("local", "Κυπριακό ποδόσφαιρο"),
        Self("international", "Διεθνές ποδόσφαιρο"), Self("transfers", "Μεταγραφές"),
        Self("training", "Προπόνηση"), Self("tactics", "Τακτική"),
        Self("goalkeeping", "Τερματοφύλακες"), Self("equipment", "Εξοπλισμός")
    ]

    static func valid(_ selected: [String], in options: [Self]) -> Bool {
        selected.count == Set(selected).count && Set(selected).isSubset(of: options.map(\.id))
    }

    static func titles(_ selected: [String], in options: [Self]) -> String {
        options.filter { selected.contains($0.id) }.map(\.title).joined(separator: ", ")
    }
}

struct AdAudience: Decodable, Equatable {
    var districts: [String] = []
    var age_bands: [String] = []
    var interests: [String] = []

    var broad: Bool { districts.isEmpty && age_bands.isEmpty && interests.isEmpty }
    var valid: Bool {
        AdChoice.valid(districts, in: AdChoice.districts) && AdChoice.valid(age_bands, in: AdChoice.ages)
            && AdChoice.valid(interests, in: AdChoice.interests)
    }
    var body: [String: [String]] {
        ["districts": districts, "age_bands": age_bands, "interests": interests]
    }
    var summary: String {
        guard valid else { return "Μη διαθέσιμες επιλογές κοινού" }
        if broad { return "Ενήλικοι χωρίς πρόσθετα φίλτρα" }
        return [
            districts.isEmpty ? "Όλες οι επαρχίες" : AdChoice.titles(districts, in: AdChoice.districts),
            age_bands.isEmpty ? "Όλες οι ηλικίες από 18 ετών" : AdChoice.titles(age_bands, in: AdChoice.ages),
            interests.isEmpty ? "Όλα τα ενδιαφέροντα" : AdChoice.titles(interests, in: AdChoice.interests)
        ].joined(separator: " · ")
    }
}

struct AdPreferences: Decodable, Hashable {
    let revision: Int
    let eligible: Bool
    var enabled: Bool
    var district: String?
    var interests: [String]

    mutating func disable() {
        enabled = false
        district = nil
        interests = []
    }

    private var valid: Bool {
        revision >= 0 && (enabled || (district == nil && interests.isEmpty))
            && (district == nil || AdChoice.districts.contains { $0.id == district })
            && AdChoice.valid(interests, in: AdChoice.interests)
    }

    static func fetch(token: String, edit: Self? = nil) async throws -> PageSnapshot<Self> {
        guard !token.isEmpty else { throw ClientFailure.invalidSession }
        let started = ContinuousClock.now
        var body: [String: Any] = [:]
        if let edit {
            guard edit.valid, !edit.enabled || edit.eligible else { throw ClientFailure.invalidInput }
            // An explicit JSON null removes the optional district. Never send a fan-supplied age.
            body = ["revision": edit.revision, "enabled": edit.enabled,
                    "district": (edit.district as Any?) ?? NSNull(), "interests": edit.interests]
        }
        let response = try await API.worldResponse(edit == nil ? .adPreferences : .updateAdPreferences,
                                                   token: token, body: body)
        let saved: Self = try WorldAPI.decode(response.data)
        guard saved.valid else { throw ClientFailure.unavailable }
        if let edit {
            guard saved.revision > edit.revision, saved.enabled == edit.enabled,
                  saved.district == edit.district, Set(saved.interests) == Set(edit.interests),
                  !saved.enabled || saved.eligible else { throw ClientFailure.conflict }
        }
        return PageSnapshot(value: saved, until: started.advanced(by: .seconds(60)))
    }
}

struct AdDraft: Equatable {
    enum Source: Equatable {
        case post(UUID, Int)
        case copy(String)
    }

    let business: UUID
    let source: Source
    let days: Int
    let budget: String
    let audience: AdAudience

    // Exactly the same fields go to preview and submission, including the
    // immutable post revision. Never derive an audience from the member profile.
    var body: [String: Any]? {
        guard (1...90).contains(days), let cents = BusinessAmount.cents(budget), audience.valid else { return nil }
        var result: [String: Any] = [
            "business_id": business.uuidString.lowercased(), "days": days,
            "budget_cents": cents, "audience": audience.body
        ]
        switch source {
        case .post(let id, let revision):
            guard revision > 0 else { return nil }
            result["post_id"] = id.uuidString.lowercased()
            result["revision"] = revision
        case .copy(let text):
            guard WorldText.valid(text, 1, 200) else { return nil }
            result["copy"] = text.trimmed
        }
        return result
    }
}

enum AdPricing {
    static func valid(_ unit: Int) -> Bool { (1...10_000_000).contains(unit) }

    static func meetsMinimum(cap: Int, spent: Int, unit: Int, running: Bool) -> Bool {
        guard valid(unit), (1...10_000_000).contains(cap), (0...cap).contains(spent) else { return false }
        return (running && cap == spent) || cap - spent >= unit
    }

    // Only the sub-impression remainder of a fully funded run is released.
    // Pending credit and unfunded limits are not reusable funds.
    static func remainder(cap: Int?, spent: Int?, reserve: Int?, due: Int?, unit: Int?) -> Int? {
        guard let cap, let spent, let unit, valid(unit), reserve == 0, due == 0,
              spent > 0, cap > spent, cap - spent < unit else { return nil }
        return cap - spent
    }
}

// Values shown to the advertiser come from a single server preview. Only
// the estimate ID and requested cap are sent back, never these balances.
struct AdFundingPlan {
    let spent, credit, due, unitCost: Int
    var viewLimit: Int { (credit + due) / unitCost }
    var remainder: Int { (credit + due) % unitCost }
    var explanation: String {
        if due > 0 {
            return "Η προσφορά αφορά μόνο τη διαφορά των \(BusinessAmount.euros(due)). Μέχρι να επαληθευτεί και να εγκριθεί η πληρωμή, η δαπάνη περιορίζεται στο χρηματοδοτημένο ποσό."
        }
        return "Δεν απαιτείται επιπλέον πληρωμή για αυτό το όριο."
    }
}

// A reach receipt is shared by the two submission forms and budget changes.
// Only its owner-specific wrapper can build a request using this receipt.
struct AdReachReceipt {
    let range: String?
    let expires: Date
    let deadline: ContinuousClock.Instant
    let estimate: UUID
    let funding: AdFundingPlan

    private struct Response: Decodable {
        let status: String
        let lower, upper: Int?
        let estimate_id: UUID?
        let valid_until: Date?
        let credit_cents, funding_due_cents, unit_cost_cents, spend_cents: Int?
    }

    // nil means a deliberately suppressed targeted cohort. An unrestricted
    // preview without enough data has a real, expiring receipt and no range.
    static func decode(_ response: (data: Data, date: String?), started: ContinuousClock.Instant,
                       broad: Bool?, cap: Int) throws -> Self? {
        let result: Response = try WorldAPI.decode(response.data)
        let range: String?
        switch result.status {
        case "too_small":
            guard broad != true, result.lower == nil, result.upper == nil,
                  result.estimate_id == nil, result.valid_until == nil else { throw ClientFailure.unavailable }
            return nil
        case "insufficient_data":
            guard broad != false, result.lower == nil, result.upper == nil else { throw ClientFailure.unavailable }
            range = nil
        case "estimated":
            guard let lower = result.lower, let upper = result.upper,
                  lower >= 0, upper >= lower else { throw ClientFailure.unavailable }
            let format = IntegerFormatStyle<Int>.number.locale(Locale(identifier: "el_CY"))
            range = "\(lower.formatted(format))–\(upper.formatted(format))"
        default: throw ClientFailure.unavailable
        }
        guard let estimate = result.estimate_id, estimate.uuidString != "00000000-0000-0000-0000-000000000000",
              let expires = result.valid_until else { throw ClientFailure.unavailable }
        // The spend to date is already inside the cap. A new request has
        // no previous spend. Never present an incomplete financing split.
        guard (1...10_000_000).contains(cap),
              let spent = result.spend_cents, (0...cap).contains(spent),
              let credit = result.credit_cents, (0...(cap - spent)).contains(credit),
              let due = result.funding_due_cents, due == cap - spent - credit,
              let unit = result.unit_cost_cents, AdPricing.valid(unit) else { throw ClientFailure.unavailable }
        let funding = AdFundingPlan(spent: spent, credit: credit, due: due, unitCost: unit)
        let clock = try WorldTime(response.date, started: started)
        let deadline = min(clock.deadline(expires), started.advanced(by: .seconds(300)))
        guard deadline > ContinuousClock.now, expires.timeIntervalSince(clock.server) <= 300 else {
            throw ClientFailure.conflict
        }
        return Self(range: range, expires: expires, deadline: deadline, estimate: estimate, funding: funding)
    }
}

struct AdRequest {
    let draft: AdDraft
    private let receipt: AdReachReceipt
    private let token: String
    private let id = UUID()

    var range: String? { receipt.range }
    var funding: AdFundingPlan { receipt.funding }
    var expires: Date { receipt.expires }
    var deadline: ContinuousClock.Instant { receipt.deadline }

    static func forecast(token: String, draft: AdDraft) async throws -> Self? {
        guard !token.isEmpty, let body = draft.body, let cap = BusinessAmount.cents(draft.budget)
        else { throw ClientFailure.invalidInput }
        let started = ContinuousClock.now
        let response = try await API.worldResponse(.reach, token: token, body: body)
        guard let receipt = try AdReachReceipt.decode(response, started: started, broad: draft.audience.broad, cap: cap)
        else { return nil }
        guard receipt.funding.spent == 0, cap >= receipt.funding.unitCost else { throw ClientFailure.unavailable }
        return Self(draft: draft, receipt: receipt, token: token)
    }

    func valid(for token: String, draft: AdDraft) -> Bool {
        self.token == token && self.draft == draft && ContinuousClock.now < deadline
    }

    func body(token: String, business: UUID, source: AdDraft.Source) -> [String: Any]? {
        guard valid(for: token, draft: draft), draft.business == business, draft.source == source,
              var payload = draft.body else { return nil }
        payload["id"] = id.uuidString.lowercased()
        payload["estimate_id"] = receipt.estimate.uuidString.lowercased()
        if case .copy = source { payload["kind"] = "ad" }
        return payload
    }
}
