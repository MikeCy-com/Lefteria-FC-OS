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
        foreach (var invalid in new[] { fan with { IsFootVers = false }, fan with { TrainingGeneration = 0 },
            fan with { Role = MobileRole.Player }, fan with { Role = MobileRole.Parent },
            fan with { ExpiresAt = clock.GetUtcNow().AddMinutes(-1) } })
        {
            Reject(() => service.ProfileAsync(invalid, null, null, ct), FootVersFailure.Denied);
            Reject(() => service.PagesAsync(invalid, null, ct), FootVersFailure.Denied);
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
        if (store.Calls != 0) throw new InvalidOperationException("Rejected request reached persistence.");

        var basic = service.ProfileAsync(fan, null, null, ct).GetAwaiter().GetResult();
        var peer = service.ProfileAsync(fan, member, null, ct).GetAwaiter().GetResult();
        if (basic.Source != "basic" || peer.Source != "private" || store.Peer != member ||
            store.Fan != fan.IdentityId || store.Calls != 2) throw new InvalidOperationException("Unexpected account scope.");
        foreach (var page in OrganizationIds.All)
            service.PagesAsync(fan, new(page, "follow"), ct).GetAwaiter().GetResult();
        if (store.Calls != 4) throw new InvalidOperationException("Both official sources must be followable.");

        var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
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
                _ => throw new InvalidOperationException("Unexpected operation.")
            };
            return Task.FromResult((T)result);
        }

        public Task<T> OperatorAsync<T>(string digest, string clubId, bool finance, object? change,
            CancellationToken ct) => throw new InvalidOperationException("Unexpected staff request.");
        public Task<T> FanAsync<T>(MobileSession session, string clubId, string action, object? request,
            CancellationToken ct) => throw new InvalidOperationException("Unexpected World write.");
        public Task<T> StaffAsync<T>(string digest, string clubId, FootVersReviewRequest? review,
            CancellationToken ct) => throw new InvalidOperationException("Unexpected World review.");
    }
}
