using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Crm;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanFeedRules(
    [property: JsonRequired] int Reels, [property: JsonRequired] int Stories, [property: JsonRequired] int Photos,
    [property: JsonRequired] int Events, [property: JsonRequired] int Products, [property: JsonRequired] int Fixtures,
    [property: JsonRequired] int Polls, [property: JsonRequired] int Freshness, [property: JsonRequired] int Variety,
    [property: JsonRequired] int ClubShare, [property: JsonRequired] int AdGap, [property: JsonRequired] bool AdsEnabled)
{
    internal static readonly FanFeedRules Standard = new(9, 5, 6, 4, 3, 7, 2, 6, 7, 5, 3, true);
    internal bool IsValid() => AdGap is >= 3 and <= 20 &&
        new[] { Reels, Stories, Photos, Events, Products, Fixtures, Polls, Freshness, Variety, ClubShare }
            .All(value => value is >= 0 and <= 10);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanMixSave([property: JsonRequired] int ExpectedRevision, [property: JsonRequired] FanFeedRules Draft);
public sealed record FanMixStatus(string OrganizationId, int Revision, FanFeedRules? Draft, FanFeedRules? Published,
    int? PublishedRevision, DateTimeOffset? PublishedAt)
{
    public FanFeedRules Defaults => FanFeedRules.Standard;
}
public sealed record FanMixScope(string OrganizationId, int Revision, FanFeedRules Rules);
public sealed record FanMixPage(DateTimeOffset ServerTime, FanMixScope[] Items)
{
    public FanFeedRules Defaults => FanFeedRules.Standard;
}

public static partial class FanFeedPlacementEndpoints
{
    private static void MapMix(IEndpointRouteBuilder app, RouteGroupBuilder group)
    {
        group.MapGet("/mix", (string? organization_id, HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
            WebAdminConnections db, CancellationToken ct) => RunMix(http, service, secrets, db, organization_id, "read", ct))
            .WithName("ReadFanMix").Produces<FanMixStatus>().Produces(401).Produces(403).Produces(422).Produces(503);
        group.MapPut("/mix", (string? organization_id, FanMixSave input, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
                RunMix(http, service, secrets, db, organization_id, "save", ct, input.ExpectedRevision, input.Draft))
            .WithName("SaveFanMix").Produces<FanMixStatus>().Produces(401).Produces(403).Produces(409).Produces(422).Produces(503);
        group.MapPost("/mix/publication", (string? organization_id, FanAdPublication input, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
                RunMix(http, service, secrets, db, organization_id, input.Publish ? "publish" : "withdraw", ct, input.ExpectedRevision))
            .WithName("PublishFanMix").Produces<FanMixStatus>().Produces(401).Produces(403).Produces(409).Produces(422).Produces(503);

        app.MapGet("/api/public/fan-feed-mix", ReadPublishedMix).AllowAnonymous().WithTags("Public content")
            .WithName("PublishedFanMix").Produces<FanMixPage>().Produces(503);
    }

    private static async Task<IResult> ReadPublishedMix(HttpContext http, LefteriaDbContext db, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        try
        {
            var json = await db.Database.SqlQuery<string>($"SELECT club.fan_feed_mix()::text AS \"Value\"").SingleAsync(ct);
            if (JsonSerializer.Deserialize<FanMixPage>(json, Json) is { Items: not null } page)
                return Results.Ok(page);
        }
        catch (Exception ex) when (ex is DbException or JsonException or TimeoutException)
        {
            return Results.StatusCode(503);
        }
        return Results.StatusCode(503);
    }

    private static async Task<IResult> RunMix(HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        WebAdminConnections db, string? owner, string action, CancellationToken ct, int? version = null, FanFeedRules? draft = null)
    {
        var digest = await Authorize(http, service, secrets, owner, action != "read", action is "publish" or "withdraw", ct);
        if (action != "read" && (version is null or < 0 or > 2147483646 ||
            (action == "save" ? draft?.IsValid() != true : version == 0))) throw Invalid();
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand(
                "SELECT marketing.fan_feed_mix_admin(@digest,@owner,@action,@expected,@draft)::text", connection);
            cmd.Parameters.AddWithValue("digest", NpgsqlDbType.Text, digest);
            cmd.Parameters.AddWithValue("owner", NpgsqlDbType.Text, owner!);
            cmd.Parameters.AddWithValue("action", NpgsqlDbType.Text, action);
            cmd.Parameters.AddWithValue("expected", NpgsqlDbType.Integer, (object?)version ?? DBNull.Value);
            cmd.Parameters.AddWithValue("draft", NpgsqlDbType.Jsonb, draft is null ? DBNull.Value : JsonSerializer.Serialize(draft, Json));
            return Result<FanMixStatus>(await cmd.ExecuteScalarAsync(ct));
        }
        catch (PostgresException e) { throw DatabaseError(e); }
        catch (DbException) { throw Unavailable(); }
    }
}
