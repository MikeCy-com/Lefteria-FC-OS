import Foundation

// An ad's commercial revision and the owner's pause/resume revision have
// different lifetimes. Every write and preview must carry both from one read.
struct AdReport: Decodable {
    struct Version: Hashable {
        let business, campaign: UUID
        let commercial, control: Int
        let state: String
    }

    let business_id, campaign_id: UUID
    let revision, control_revision: Int
    let kind, label, state: String
    let days, spend_cents: Int
    let expires_at: Date?
    let budget_cents, estimated_lower, estimated_upper: Int?
    let reach, interactions: Int
    let cost_per_interaction_cents: Decimal?
    let can_pause, can_resume, can_stop, can_change_budget: Bool
    let replacement_id: UUID?
    let reserved_cents, available_cents, funding_due_cents, unit_cost_cents: Int?
    let funds_held, funding_received: Bool?

    var metered: Bool { unit_cost_cents != nil }
    var awaitingApproval: Bool { metered && funding_received == true }
    var allowsBudget: Bool { can_change_budget && metered && !awaitingApproval && funds_held == false }
    var allowsResume: Bool { can_resume && (!metered || funds_held == false) }
    var held: Bool { metered && funds_held == true }

    var version: Version {
        Version(business: business_id, campaign: campaign_id, commercial: revision, control: control_revision, state: state)
    }
    private var terms: [String: Any] {
        ["business_id": business_id.uuidString.lowercased(), "campaign_id": campaign_id.uuidString.lowercased(),
         "revision": revision, "control_revision": control_revision]
    }

    var duration: String { days == 1 ? "1 ημέρα" : "\(days) ημέρες" }
    var status: String {
        if state == "paused" { return "Σε παύση από εσένα" }
        if held && state == "active" { return WorldText.state("held") }
        if awaitingApproval && (state == "quoted" || state == "unfunded") { return "Σε αναμονή έγκρισης" }
        if metered && state == "quoted" { return "Σε αναμονή χρηματοδότησης" }
        return WorldText.state(state)
    }
    var originalForecast: String? {
        guard let lower = estimated_lower, let upper = estimated_upper else { return nil }
        let format = IntegerFormatStyle<Int>.number.locale(Locale(identifier: "el_CY"))
        return "\(lower.formatted(format))–\(upper.formatted(format))"
    }
    var interactionCost: String? {
        guard spend_cents > 0, interactions > 0, let cents = cost_per_interaction_cents, cents > 0 else { return nil }
        if cents < 1 { return "< \(BusinessAmount.euros(1))" }
        return (cents / 100).formatted(.currency(code: "EUR").locale(Locale(identifier: "el_CY")))
    }

    private var valid: Bool {
        guard ["ad", "boost"].contains(kind), revision > 0, control_revision > 0, (1...90).contains(days),
              ["pending", "quoted", "active", "paused", "held", "expired", "stopped", "replaced", "rejected",
               "revoked", "reversed", "exhausted", "unfunded"].contains(state),
              reach >= 0, interactions >= 0, spend_cents >= 0, (cost_per_interaction_cents ?? 0) >= 0,
              replacement_id != campaign_id else { return false }
        if let budget_cents, !(1...10_000_000).contains(budget_cents) { return false }
        if metered {
            guard unit_cost_cents == 1, funds_held != nil, let available_cents, available_cents >= 0,
                  let budget_cents, spend_cents <= budget_cents,
                  let reserved_cents, (0...(budget_cents - spend_cents)).contains(reserved_cents),
                  let funding_due_cents, (0...budget_cents).contains(funding_due_cents) else { return false }
        }
        if let lower = estimated_lower, let upper = estimated_upper { return lower >= 0 && upper >= lower }
        return estimated_lower == nil && estimated_upper == nil
    }

    static func load(token: String, business: UUID, campaign: UUID) async throws -> PageSnapshot<Self> {
        guard !token.isEmpty else { throw ClientFailure.invalidSession }
        let start = ContinuousClock.now
        let response = try await API.worldResponse(.adReport, token: token, body: [
            "business_id": business.uuidString.lowercased(), "campaign_id": campaign.uuidString.lowercased()
        ])
        let result: Self = try WorldAPI.decode(response.data)
        guard result.business_id == business, result.campaign_id == campaign, result.valid
        else { throw ClientFailure.unavailable }
        var deadline = start.advanced(by: .seconds(60))
        if ["active", "held", "paused", "exhausted", "unfunded"].contains(result.state), let expiry = result.expires_at {
            let time = try WorldTime(response.date, started: start)
            deadline = min(deadline, time.deadline(expiry))
        }
        guard ContinuousClock.now < deadline else { throw ClientFailure.conflict }
        return PageSnapshot(value: result, until: deadline)
    }

    func budgetPreview(token: String, input: String) async throws -> AdBudgetPreview? {
        guard !token.isEmpty, allowsBudget, let amount = BusinessAmount.cents(input),
              amount >= spend_cents, amount != budget_cents
        else { throw ClientFailure.invalidInput }
        var body = terms
        body["budget_cents"] = amount
        let start = ContinuousClock.now
        let response = try await API.worldResponse(.adBudgetPreview, token: token, body: body)
        // The server holds the original creative, duration and audience. This
        // request cannot introduce a new source, change targeting or change days.
        guard let receipt = try AdReachReceipt.decode(response, started: start, broad: nil, cap: amount) else { return nil }
        guard receipt.funding.spent >= spend_cents else { throw ClientFailure.conflict }
        return AdBudgetPreview(version: version, token: token, input: input, cents: amount, receipt: receipt)
    }

    private struct Result: Decodable {
        let updated: Bool
        let campaign_id: UUID
    }

    func change(token: String, action: AdAction) async throws {
        guard !token.isEmpty, !Task.isCancelled else { throw CancellationError() }
        var body = terms
        switch action {
        case .pause:
            guard can_pause else { throw ClientFailure.conflict }
            body["action"] = "pause"
        case .resume:
            guard allowsResume else { throw ClientFailure.conflict }
            body["action"] = "resume"
        case .stop:
            guard can_stop else { throw ClientFailure.conflict }
            body["action"] = "stop"
        case .budget(let preview):
            guard preview.valid(for: self, token: token, input: preview.input) else { throw ClientFailure.conflict }
            body["action"] = "budget"
            body["budget_cents"] = preview.cents
            body["estimate_id"] = preview.receipt.estimate.uuidString.lowercased()
        }
        let response = try await API.worldResponse(.adChange, token: token, body: body)
        let result: Result = try WorldAPI.decode(response.data)
        guard result.updated, result.campaign_id == campaign_id else { throw ClientFailure.unavailable }
    }
}

struct AdBudgetPreview {
    fileprivate let version: AdReport.Version
    fileprivate let token, input: String
    let cents: Int
    let receipt: AdReachReceipt

    func valid(for report: AdReport, token: String, input: String) -> Bool {
        report.version == version && report.allowsBudget && report.budget_cents != cents &&
            report.spend_cents <= receipt.funding.spent && receipt.funding.spent <= cents &&
            self.token == token && self.input == input && BusinessAmount.cents(input) == cents &&
            ContinuousClock.now < receipt.deadline
    }
}

enum AdAction {
    case pause, resume, stop, budget(AdBudgetPreview)

    var confirmation: String {
        switch self {
        case .pause: return "Η διαφήμιση τέθηκε σε παύση. Η ημερομηνία λήξης παραμένει ίδια."
        case .resume: return "Η παύση σου άρθηκε."
        case .stop: return "Η διαφήμιση σταμάτησε οριστικά."
        case .budget(let preview): return "Το όριο της ίδιας διαφήμισης ενημερώθηκε σε \(BusinessAmount.euros(preview.cents))."
        }
    }
}
