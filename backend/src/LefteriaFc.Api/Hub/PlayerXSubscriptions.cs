using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Payabl;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class PlayerXSubscriptions
{
    private const string Academy = "lefteria_fc_academy";
    public sealed record Subscription(string Status, DateTimeOffset? ExpiresAt,
        long? MonthlyPriceCents, string Currency, string[] Methods);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record FinishLesson(Guid ContentId, Guid RevisionId);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record PaymentChange(int ExpectedRevision, bool PayablEnabled);
    public sealed record PaymentSettings(int Revision, bool PayablEnabled, bool SandboxReady);

    public static IEndpointRouteBuilder MapPlayerXSubscriptions(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/playerx").WithTags("PlayerX").RequireAuthorization(PlayerXIdentity.Policy);
        group.MapGet("/subscription", (HttpContext http, MobileFanPayablStore billing, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(() => ReadSubscription(Fan(http), billing, ct), http))
            .WithName("PlayerXSubscription").Produces<Subscription>().WithMobileErrors();
        group.MapGet("/lessons/next", (HttpContext http, MobileFanLearningStore lessons, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(() => lessons.NextAsync(Fan(http), Academy, "player", ct), http))
            .WithName("PlayerXNextLesson").Produces<MobileFanNextPage>().WithMobileErrors();
        group.MapPost("/lessons/complete", (FinishLesson body, HttpContext http, MobileFanLearningStore lessons, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(() => lessons.CompleteAsync(Fan(http), Academy, "player",
                body.ContentId, body.RevisionId, ct), http))
            .WithName("PlayerXCompleteLesson").Produces<MobileFanLessonCompletion>().WithMobileErrors();

        var controls = app.MapGroup("/api/admin/settings/providers/playerx")
            .WithTags("Club payment settings").RequireAuthorization(WebAdminServices.Policy);
        controls.MapGet("", (HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets, PayablGateway gateway,
            CancellationToken ct) => Settings(http, db, secrets, gateway, null, ct))
            .WithName("GetPlayerXPaymentSettings").Produces<PaymentSettings>();
        controls.MapPut("", (HttpContext http, PaymentChange body, WebAdminConnections db, IWebAdminSecrets secrets,
            PayablGateway gateway, CancellationToken ct) => Settings(http, db, secrets, gateway, body, ct))
            .WithName("SetPlayerXPaymentSettings").Produces<PaymentSettings>().Produces(409);
        PlayerXMembershipEndpoints.Map(group, controls);
        return app;
    }

    private static MobileSession Fan(HttpContext http)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var session = MobilePrincipal.Read(http.User);
        if (session.Role != MobileRole.Fan || http.Request.Query.Count != 0)
            throw new MobileAuthException(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.RoleUnavailable,
                "This request requires an external learner.");
        return session;
    }

    private static async Task<Subscription> ReadSubscription(MobileSession user, MobileFanPayablStore billing,
        CancellationToken ct)
    {
        // The ledger reconciles signed captures, refunds, age review and expiry.
        // Never send a hosted URL, payer fields or the parent's plan to a learner.
        var receipt = await billing.StatusAsync(user, Academy, ct);
        var status = receipt.Status == "active" && !receipt.AudiencePlayer ? "parent_only" : receipt.Status;
        if (status != "none")
            return new(status, status == "active" ? receipt.ExpiresAt : null, null, "EUR", []);
        var plans = await billing.PlansAsync(user, Academy, ct);
        var price = plans.Plans.SingleOrDefault(plan => plan.Track == "player")?.MonthlyPriceCents;
        var available = price is not null && await billing.PlayerXCheckoutAvailableAsync(ct);
        return new(status, null, price, "EUR", available ? ["payabl_sandbox"] : []);
    }

    private static async Task<IResult> Settings(HttpContext http, WebAdminConnections db, IWebAdminSecrets secrets,
        PayablGateway gateway, PaymentChange? change, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var session = http.Items[typeof(WebAdminSessionDto)] as WebAdminSessionDto;
        var cookie = http.Request.Cookies[WebAdminServices.CookieName];
        if (session?.User.Role != "super_admin" || !session.User.Organizations.Any(o => o.Id == Academy)
            || string.IsNullOrEmpty(cookie) || http.Request.Query.Count != 0)
            return Results.StatusCode(403);
        if (change?.ExpectedRevision < 0) return Results.StatusCode(422);
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT hub.admin_playerx_payments(@digest,@revision,@enabled)::text", connection) { CommandTimeout = 10 };
            command.Parameters.AddWithValue("digest", secrets.TokenDigest(cookie));
            command.Parameters.Add("revision", NpgsqlDbType.Integer).Value = (object?)change?.ExpectedRevision ?? DBNull.Value;
            command.Parameters.Add("enabled", NpgsqlDbType.Boolean).Value = (object?)change?.PayablEnabled ?? DBNull.Value;
            using var json = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
            var result = json.RootElement;
            return Results.Ok(new PaymentSettings(result.GetProperty("revision").GetInt32(),
                result.GetProperty("payabl_enabled").GetBoolean(), gateway.Available));
        }
        catch (PostgresException ex) when (ex.SqlState == "42501") { return Results.StatusCode(403); }
        catch (PostgresException ex) when (ex.SqlState == "40001") { return Results.StatusCode(409); }
        catch (NpgsqlException) { return Results.StatusCode(503); }
    }
}
