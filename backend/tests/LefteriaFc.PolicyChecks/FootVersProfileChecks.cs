using System.Text.Json;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;

namespace LefteriaFc.PolicyChecks;

// No API, database or external provider. Use the same application service as both phones.
internal static class FootVersProfileChecks
{
    internal static void Run()
    {
        var clock = TimeProvider.System;
        var registry = new FootVersRegistry("https://club.example", "https://native.example", true);
        using var samples = new FootVersSamples(clock);
        var store = new PageStore();
        var service = new FootVersWorldService(store, store, samples, registry, clock);
        var fan = new MobileSession(Guid.NewGuid(), Guid.NewGuid(), "35799000000", MobileRole.Fan,
            clock.GetUtcNow().AddHours(1)) { IsFootVers = true, TrainingGeneration = 1 };
        var ct = CancellationToken.None;
        var edit = new FootVersProfileEdit(0, false, "midfield", "left", 8, "gold");
        var member = Guid.NewGuid();
        var post = Guid.NewGuid();
        var page = Guid.NewGuid();
        var boost = new FootVersBoost(Guid.NewGuid(), page, post, 1, 3, 6000);
        var audience = new FootVersAdAudience(["limassol", "paphos"], ["18_24", "55_plus"], ["local", "matches"]);
        var preview = new FootVersReachRequest(page, 3, 6000, audience, post, 1);
        var ad = new FootVersCampaignRequest(boost.Id, page, "ad", "Match", 3, 6000, audience);
        var proof = Guid.NewGuid();
        var detail = new FootVersAdReportRequest(page, boost.Id);
        var pricing = new FootVersAdBudgetPreview(page, boost.Id, 3, 5, 8000);
        var pause = new FootVersAdChange(page, boost.Id, 3, 5, "pause");
        var budget = pause with { Action = "budget", BudgetCents = 8000, EstimateId = proof };
        foreach (var invalid in new[] { fan with { IsFootVers = false }, fan with { TrainingGeneration = 0 },
            fan with { Role = MobileRole.Player }, fan with { Role = MobileRole.Parent },
            fan with { ExpiresAt = clock.GetUtcNow().AddMinutes(-1) } })
        {
            Reject(() => service.ProfileAsync(invalid, null, null, ct), FootVersFailure.Denied);
            Reject(() => service.PagesAsync(invalid, null, ct), FootVersFailure.Denied);
            Reject(() => service.BusinessChangeAsync(invalid, boost, ct), FootVersFailure.Denied);
            Reject(() => service.InsightsAsync(invalid, new(page, 30, 0), ct), FootVersFailure.Denied);
            Reject(() => service.PagePostsAsync<object>(invalid, new(page, 0, false), ct), FootVersFailure.Denied);
            Reject(() => service.SponsoredAsync<object>(invalid, new(), ct), FootVersFailure.Denied);
            Reject(() => service.PreferencesAsync(invalid, null, ct), FootVersFailure.Denied);
            Reject(() => service.PreferencesAsync(invalid, new(1, true, "paphos", []), ct), FootVersFailure.Denied);
            Reject(() => service.AdReportAsync(invalid, detail, ct), FootVersFailure.Denied);
            Reject(() => service.AdBudgetPreviewAsync(invalid, pricing, ct), FootVersFailure.Denied);
            Reject(() => service.AdChangeAsync(invalid, pause, ct), FootVersFailure.Denied);
            Reject(() => service.AdChangeAsync(invalid, budget, ct), FootVersFailure.Denied);
            Reject(() => service.ReachAsync(invalid, preview, ct), FootVersFailure.Denied);
        }
        Reject(() => service.ProfileAsync(fan, member, edit, ct));
        Reject(() => service.ProfileAsync(fan, Guid.Empty, null, ct));
        Reject(() => service.ProfileAsync(fan, null, edit with { Number = 100 }, ct));
        Reject(() => service.ProfileAsync(fan, null, edit with { WithdrawOnly = true, Visible = true }, ct));
        Reject(() => service.ProfileAsync(fan, null, edit with { Position = "verified_player" }, ct));
        Reject(() => service.PagesAsync(fan, new(OrganizationIds.Club, "list"), ct));
        Reject(() => service.PagesAsync(fan, new(OrganizationIds.Academy, "unlist"), ct));
        Reject(() => service.PagesAsync(fan, new("foreign_club", "follow"), ct));
        Reject(() => service.OfficialPagesAsync("synthetic", new("foreign_club", "game", true, 1), ct));
        Reject(() => service.FinanceAsync("synthetic", new(0, true, true), ct));
        Reject(() => service.BusinessVerificationAsync("synthetic", member, new(page, 1, 0, true), ct));
        Reject(() => service.BusinessVerificationAsync("synthetic", member, new(member, 0, 0, true), ct));
        Reject(() => service.BusinessVerificationAsync("synthetic", member, new(member, 1, -1, false), ct));
        Reject(() => service.InsightsAsync(fan, new(page, 31, 0), ct));
        Reject(() => service.InsightsAsync(fan, new(Guid.Empty, 0, 0), ct));
        Reject(() => service.InsightsAsync(fan, new(page, 30, 19), ct));
        Reject(() => service.PagePostsAsync<object>(fan, new(page, -20, true), ct));
        Reject(() => service.SaveAsync(fan, new FootVersCampaignRequest(boost.Id, page, "ad", "Match", 3), ct));
        Reject(() => service.SaveAsync(fan, new FootVersCampaignRequest(boost.Id, page, "listing", "Match", 3, 5), ct));
        foreach (var invalid in new object[] {
            boost with { Id = Guid.Empty }, boost with { BusinessId = Guid.Empty }, boost with { PostId = Guid.Empty },
            boost with { BudgetCents = 0 }, boost with { BudgetCents = 10_000_001 }, boost with { Revision = 0 },
            boost with { Days = 0 }, boost with { Days = 91 }, new FootVersPagePost(page, post, 0, true),
            new FootVersInteraction(page, "click"), new FootVersInteraction(page, "served", null, boost.Id),
            new FootVersInteraction(page, "visit", post), new FootVersInteraction(page, "like", post),
            new FootVersInteraction(page, "impression", post, boost.Id),
            new FootVersInteraction(page, "click", post, null, Guid.NewGuid()),
            new FootVersInteraction(page, "click", null, boost.Id, Guid.Empty) })
            Reject(() => service.BusinessChangeAsync(fan, invalid, ct));
        foreach (var unsupported in new[] {
            audience with { Districts = ["35.1,33.2"] }, audience with { Districts = ["nicosia", "nicosia"] },
            audience with { AgeBands = ["13_17"] }, audience with { AgeBands = ["all"] },
            audience with { Interests = ["#arbitrary"] }, audience with { Interests = ["training", "training"] },
            audience with { Interests = null! }, audience with { AgeBands = [null!] } })
        {
            Reject(() => service.ReachAsync(fan, preview with { Audience = unsupported }, ct));
            Reject(() => service.BusinessChangeAsync(fan, boost with { Audience = unsupported, EstimateId = proof }, ct));
            Reject(() => service.SaveAsync(fan, ad with { Audience = unsupported, EstimateId = proof }, ct));
        }
        foreach (var invalid in new[] {
            preview with { Days = 91 }, preview with { BudgetCents = 0 }, preview with { Copy = "new" },
            preview with { PostId = null }, preview with { Revision = 0 }, preview with { Revision = null },
            preview with { PostId = null, Revision = null, Copy = " " }, preview with { BusinessId = Guid.Empty } })
            Reject(() => service.ReachAsync(fan, invalid, ct));
        Reject(() => service.SaveAsync(fan, ad, ct));
        Reject(() => service.SaveAsync(fan, ad with { EstimateId = Guid.Empty }, ct));
        Reject(() => service.SaveAsync(fan, ad with { Kind = "listing", BudgetCents = null, EstimateId = proof }, ct));
        Reject(() => service.BusinessChangeAsync(fan, boost with { Audience = audience }, ct));
        Reject(() => service.BusinessChangeAsync(fan, boost with { EstimateId = proof }, ct));
        Reject(() => service.PreferencesAsync(fan, new(0, true, "country", []), ct));
        Reject(() => service.PreferencesAsync(fan, new(0, false, "limassol", []), ct));
        Reject(() => service.PreferencesAsync(fan, new(0, false, null, ["local"]), ct));
        Reject(() => service.PreferencesAsync(fan, new(-1, true, null, []), ct));
        Reject(() => service.AdReportAsync(fan, detail with { BusinessId = Guid.Empty }, ct));
        Reject(() => service.AdReportAsync(fan, detail with { CampaignId = Guid.Empty }, ct));
        foreach (var bad in new[] { pricing with { Revision = 0 }, pricing with { ControlRevision = 0 },
            pricing with { BudgetCents = -100 }, pricing with { BudgetCents = 10_000_001 } })
            Reject(() => service.AdBudgetPreviewAsync(fan, bad, ct));
        foreach (var bad in new[] { pause with { Revision = 0 }, pause with { ControlRevision = 0 },
            pause with { Action = "settle" }, pause with { BusinessId = Guid.Empty }, pause with { CampaignId = Guid.Empty },
            pause with { BudgetCents = 1 }, pause with { EstimateId = proof }, budget with { Action = "stop" },
            budget with { Action = "replace" },
            budget with { EstimateId = null }, budget with { EstimateId = Guid.Empty }, budget with { BudgetCents = null },
            budget with { BudgetCents = 0 }, budget with { BudgetCents = 10_000_001 } })
            Reject(() => service.AdChangeAsync(fan, bad, ct));
        if (store.Calls != 0) throw new InvalidOperationException("Rejected request reached persistence.");

        var basic = service.ProfileAsync(fan, null, null, ct).GetAwaiter().GetResult();
        var peer = service.ProfileAsync(fan, member, null, ct).GetAwaiter().GetResult();
        if (basic.Source != "basic" || peer.Source != "private" || store.Peer != member ||
            store.Fan != fan.IdentityId || store.Calls != 2) throw new InvalidOperationException("Unexpected account scope.");
        foreach (var official in OrganizationIds.All)
            service.PagesAsync(fan, new(official, "follow"), ct).GetAwaiter().GetResult();
        if (store.Calls != 4) throw new InvalidOperationException("Both official sources must be followable.");

        foreach (var change in new object[] { boost, new FootVersPagePost(page, post, 1, true),
            new FootVersInteraction(page, "visit"), new FootVersInteraction(page, "impression", post),
            new FootVersInteraction(page, "click", null, boost.Id, Guid.NewGuid()) })
            if (!service.BusinessChangeAsync(fan, change, ct).GetAwaiter().GetResult().Updated)
                throw new InvalidOperationException("Valid business change was rejected.");
        if (service.SponsoredAsync<object>(fan, new(), ct).GetAwaiter().GetResult().Item is not null ||
            store.Calls != 10 || store.Fan != fan.IdentityId || store.Peer is not null)
            throw new InvalidOperationException("Unexpected business session scope.");

        var read = service.PreferencesAsync(fan, null, ct).GetAwaiter().GetResult();
        var optIn = service.PreferencesAsync(fan, new(0, true, "limassol", ["training"]), ct).GetAwaiter().GetResult();
        var optOut = service.PreferencesAsync(fan, new(1, false, null, []), ct).GetAwaiter().GetResult();
        if (read.Enabled || !optIn.Enabled || optOut.Enabled || optOut.District is not null || optOut.Interests.Length != 0)
            throw new InvalidOperationException("Ad preference scope changed.");
        foreach (var draft in new[] { preview, preview with { PostId = null, Revision = null, Copy = "Match" },
            preview with { Audience = new([], [], []), Days = 90, BudgetCents = 10_000_000 } })
            service.ReachAsync(fan, draft, ct).GetAwaiter().GetResult();
        service.BusinessChangeAsync(fan, boost with { Audience = audience, EstimateId = proof }, ct).GetAwaiter().GetResult();
        if (store.Calls != 17 || store.Fan != fan.IdentityId || store.Peer is not null)
            throw new InvalidOperationException("Unexpected reach requester.");

        var report = service.AdReportAsync(fan, detail, ct).GetAwaiter().GetResult();
        var estimate = service.AdBudgetPreviewAsync(fan, pricing, ct).GetAwaiter().GetResult();
        if (report.BusinessId != page || report.CampaignId != boost.Id || report.ControlRevision != 5 ||
            report.CostPerInteractionCents != 1.25m || estimate.Status != "estimated")
            throw new InvalidOperationException("Unexpected campaign report or estimate.");
        foreach (var change in new[] { pause, pause with { Action = "resume" }, pause with { Action = "stop" }, budget })
        {
            var result = service.AdChangeAsync(fan, change, ct).GetAwaiter().GetResult();
            if (!result.Updated || result.CampaignId != boost.Id ||
                store.Fan != fan.IdentityId || store.Peer is not null)
                throw new InvalidOperationException("Unexpected campaign action or owner scope.");
        }

        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        foreach (var input in new object[] { detail, pricing, pause, budget, audience, preview, new FootVersSetPreferences(1, false, null, []),
            boost, new FootVersInteraction(page, "visit"), new FootVersInsightsRequest(page, 7, 0) })
        foreach (var extra in new[] { "verified", "can_create_business", "owner_id", "amount_cents", "weight", "clicks", "spend_cents",
            "reserved_cents", "available_cents", "funding_due_cents", "unit_cost_cents", "credit_cents", "estimated_lower", "owner_paused", "viewer", "birth_date", "gps", "reach", "age" })
        {
            var body = JsonSerializer.Serialize(input, json).TrimEnd('}') + ",\"" + extra + "\":true}";
            try { JsonSerializer.Deserialize(body, input.GetType(), json); }
            catch (JsonException) { continue; }
            throw new InvalidOperationException("Accepted privileged business property.");
        }
        foreach (var extra in new[] { "tier", "source", "paid_until", "phone", "fan_id", "club_id", "member_id" })
        {
            var body = JsonSerializer.Serialize(edit, json).TrimEnd('}') + ",\"" + extra + "\":\"invalid\"}";
            try { JsonSerializer.Deserialize<FootVersProfileEdit>(body, json); }
            catch (JsonException) { continue; }
            throw new InvalidOperationException("Accepted privileged property.");
        }
    }

    private static void Reject(Func<Task> operation, FootVersFailure failure = FootVersFailure.Invalid)
    {
        try { operation().GetAwaiter().GetResult(); }
        catch (FootVersWorldException e) when (e.Failure == failure) { return; }
        throw new InvalidOperationException("Expected FootVers rejection.");
    }

    private sealed class PageStore : IFootVersPageStore, IFootVersWorldStore
    {
        public int Calls { get; private set; }
        public Guid? Peer { get; private set; }
        public Guid Fan { get; private set; }

        public Task<T> MemberAsync<T>(MobileSession session, string clubId, string operation, Guid? peer,
            object? change, CancellationToken ct)
        {
            if (clubId != OrganizationIds.Club) throw new InvalidOperationException("Wrong issuer.");
            Calls++;
            Fan = session.IdentityId;
            Peer = peer;
            object result = operation switch
            {
                "profile" => new FootVersProfilePage("basic", peer is null ? "basic" : "private",
                    null, 0, false, "fan", "none", 0, "gold"),
                "pages" when change is FootVersPageAction { Action: "follow" } => new FootVersPages([]),
                "ad-preferences" when change is FootVersReadPreferences => new FootVersAdPreferences(0, true, false, null, []),
                "set-preferences" when change is FootVersSetPreferences prefs => new FootVersAdPreferences(
                    prefs.Revision + 1, true, prefs.Enabled, prefs.District, prefs.Interests),
                "reach" when change is FootVersReachRequest => new FootVersReachEstimate("too_small", null, null, null, null),
                "ad-report" when change is FootVersAdReportRequest row => new FootVersAdReport(
                    row.BusinessId, row.CampaignId, 3, 5, "ad", "Match", 3, "active", DateTimeOffset.UtcNow.AddDays(1),
                    100, 100, 50, 90, 60, 80, 1.25m, true, false, true, true, null),
                "ad-budget-preview" when change is FootVersAdBudgetPreview =>
                    new FootVersReachEstimate("estimated", 50, 90, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(2)),
                "ad-change" when change is FootVersAdChange command =>
                    new FootVersAdChanged(true, command.CampaignId),
                "page-post" when change is FootVersPagePost => new FootVersWorldUpdate(true),
                "boost" when change is FootVersBoost => new FootVersWorldUpdate(true),
                "interaction" when change is FootVersInteraction => new FootVersWorldUpdate(true),
                "sponsored" when change is FootVersSponsoredRequest => new FootVersSponsored<object>(null),
                _ => throw new InvalidOperationException("Unexpected operation.")
            };
            return Task.FromResult((T)result);
        }

        public Task<T> OperatorAsync<T>(string digest, string clubId, FootVersStaffOperation operation, object? change,
            CancellationToken ct) => throw new InvalidOperationException("Unexpected staff request.");
        public Task<T> FanAsync<T>(MobileSession session, string clubId, string action, object? request,
            CancellationToken ct) => throw new InvalidOperationException("Unexpected World write.");
        public Task<T> StaffAsync<T>(string digest, string clubId, FootVersReviewRequest? review,
            CancellationToken ct) => throw new InvalidOperationException("Unexpected World review.");
    }
}
