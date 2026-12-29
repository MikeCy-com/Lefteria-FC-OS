using System.Data.Common;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Crm;

public static partial class FanFeedPlacementEndpoints
{
    private const string Path = "/api/admin/marketing/fan-feed-placements";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static IEndpointRouteBuilder MapFanFeedPlacements(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Path).RequireAuthorization(WebAdminServices.Policy).WithTags("Fan feed advertising");
        group.MapGet("", (string? organization_id, HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
            WebAdminConnections db, CancellationToken ct) => Run<FanAdPlacementPage>(http, service, secrets, db, organization_id, "list", ct: ct))
            .WithName("ListFanFeedPlacements").Produces<FanAdPlacementPage>().Produces(401).Produces(403).Produces(422).Produces(503);
        group.MapGet("/sources", (string? organization_id, HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
            WebAdminConnections db, CancellationToken ct) => Run<FanAdCreativePage>(http, service, secrets, db, organization_id, "sources", ct: ct))
            .WithName("ListFanFeedCreativeSources").Produces<FanAdCreativePage>().Produces(401).Produces(403).Produces(422).Produces(503);
        group.MapPut("/{id:guid}", (Guid id, string? organization_id, FanAdSave input, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
        {
            if (input.Draft is not { } draft || draft.SourceKind is not ("sponsor" or "product" or "reel") ||
                draft.SourceId is not { Length: > 0 and <= 128 } || draft.SourceId.Any(char.IsControl) ||
                draft.StartsAt < new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero) ||
                draft.EndsAt >= new DateTimeOffset(2101, 1, 1, 0, 0, 0, TimeSpan.Zero) || draft.EndsAt <= draft.StartsAt ||
                draft.EndsAt - draft.StartsAt > TimeSpan.FromDays(366) || draft.EveryN is < 3 or > 20 || draft.Priority is < 0 or > 100)
                throw Invalid();
            return Run<FanAdPlacement>(http, service, secrets, db, organization_id, "save", id, input.ExpectedRevision,
                draft with { StartsAt = draft.StartsAt.ToUniversalTime(), EndsAt = draft.EndsAt.ToUniversalTime() }, ct: ct);
        }).WithName("SaveFanFeedPlacement").Produces<FanAdPlacement>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(429).Produces(503);
        group.MapPost("/{id:guid}/publication", (Guid id, string? organization_id, FanAdPublication input, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            Run<FanAdPlacement>(http, service, secrets, db, organization_id, input.Publish ? "publish" : "withdraw", id, input.ExpectedRevision, ct: ct))
            .WithName("PublishFanFeedPlacement").Produces<FanAdPlacement>().Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
        MapImages(group);
        MapMix(app, group);
        return app;
    }

    private static async Task<IResult> Run<T>(HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        WebAdminConnections db, string? owner, string action, Guid? id = null, int? version = null, FanAdDraft? draft = null,
        byte[]? image = null, CancellationToken ct = default)
    {
        var digest = await Authorize(http, service, secrets, owner, action is not ("list" or "sources"),
            action is "publish" or "withdraw", ct);
        if (action is not ("list" or "sources") && (id is null || id == Guid.Empty || version is null or < 0 or > 2147483646 ||
            action != "save" && version == 0)) throw Invalid();
        var result = await Command(db, digest, owner!, action, id, version, draft, image, ct);
        return Result<T>(result);
    }

    private static async Task<string> Authorize(HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        string? owner, bool write, bool publish, CancellationToken ct, bool imageQuery = false)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.Pragma = "no-cache";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        if (owner is not ("lefteria_fc" or "lefteria_fc_academy") || http.Request.Query["organization_id"].Count != 1 ||
            http.Request.Query.Any(q => q.Value.Count != 1 || q.Key != "organization_id" && (!imageQuery || q.Key != "version")))
            throw Invalid();
        var cookie = http.Request.Cookies[WebAdminServices.CookieName];
        var session = await service.CurrentAsync(cookie, ct);
        if (session is null || cookie is null) throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (!AdminPermissions.Has(session.User.Role, write ? "marketing:write" : "marketing:read") ||
            !session.User.Organizations.Any(o => o.Id == owner) || publish && session.User.Role is not ("super_admin" or "manager"))
            throw new WebAdminException(403, "fan_ad_forbidden", "This placement is outside your publishing permissions.");
        return secrets.TokenDigest(cookie);
    }

    private static async Task<object?> Command(WebAdminConnections db, string digest, string owner, string action,
        Guid? id, int? version, FanAdDraft? draft, byte[]? image, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT marketing.fan_ad_admin(@digest,@owner,@action,@id,@version,@draft,@image)::text", connection);
            cmd.Parameters.AddWithValue("digest", digest); cmd.Parameters.AddWithValue("owner", owner); cmd.Parameters.AddWithValue("action", action);
            cmd.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, (object?)id ?? DBNull.Value);
            cmd.Parameters.AddWithValue("version", NpgsqlDbType.Integer, (object?)version ?? DBNull.Value);
            cmd.Parameters.AddWithValue("draft", NpgsqlDbType.Jsonb, draft is null ? DBNull.Value : JsonSerializer.Serialize(draft, Json));
            cmd.Parameters.AddWithValue("image", NpgsqlDbType.Bytea, (object?)image ?? DBNull.Value);
            return await cmd.ExecuteScalarAsync(ct);
        }
        catch (PostgresException e) { throw DatabaseError(e); }
        catch (DbException) { throw Unavailable(); }
    }

    private static IResult Result<T>(object? result) => result is null or DBNull ? throw Missing() :
        result is string json && JsonSerializer.Deserialize<T>(json, Json) is { } value ? Results.Ok(value) : throw Unavailable();
    private static WebAdminException DatabaseError(PostgresException e) => e.SqlState switch
    {
        "42501" => new(403, "fan_ad_forbidden", "Placement authority changed. Sign in again."),
        "40001" or "23505" => new(409, "fan_ad_conflict", "This placement changed. Reload before saving."),
        "22023" or "23514" or "22P02" => Invalid(),
        "54000" => new(429, "fan_ad_limit", "The organization placement limit has been reached."),
        _ => Unavailable()
    };
    private static WebAdminException Invalid() => new(422, "fan_ad_invalid", "Check the current source, date window, frequency and version.");
    private static WebAdminException Missing() => new(404, "fan_ad_unavailable", "This placement or image is unavailable.");
    private static WebAdminException Unavailable() => new(503, "fan_ad_service_unavailable", "Fan advertising is temporarily unavailable.");
}
