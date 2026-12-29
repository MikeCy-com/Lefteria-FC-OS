using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersSettings(
    [property: JsonRequired] int Revision,
    [property: JsonRequired] bool Registration,
    [property: JsonRequired] bool Posts,
    [property: JsonRequired] bool Stories,
    [property: JsonRequired] bool Messages,
    [property: JsonRequired] bool PaidListings,
    [property: JsonRequired] bool Ads,
    [property: JsonRequired] bool Meetups,
    [property: JsonRequired] bool Presence,
    [property: JsonRequired] bool Alerts);

public static class FootVersControlEndpoints
{
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static void MapFootVersControls(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/footvers/settings", async (HttpContext http, FootVersRegistry registry,
            LefteriaDbContext db, CancellationToken ct) =>
        {
            if (!registry.Enabled || http.Request.Query.Count != 0) return Results.NotFound();
            try
            {
                var value = await db.Database.SqlQuery<string>($"""
                    SELECT club.footvers_public_settings({OrganizationIds.Club})::text AS "Value"
                    """).SingleAsync(ct);
                return Results.Ok(JsonSerializer.Deserialize<FootVersSettings>(value, Wire));
            }
            catch (DbException) { return Results.StatusCode(503); }
        }).WithTags("FootVers").WithName("FootVersPublicSettings").Produces<FootVersSettings>().Produces(404).Produces(503);

        var group = endpoints.MapGroup("/api/admin/footvers").WithTags("FootVers operations")
            .RequireAuthorization(WebAdminServices.Policy);

        group.MapGet("/settings", (string organization_id, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            Settings(http, service, secrets, db, organization_id, null, ct))
            .WithName("ReadFootVersControls").Produces<FootVersSettings>().Produces(401).Produces(403).Produces(503);
        group.MapPut("/settings", (string organization_id, FootVersSettings input, HttpContext http,
            WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
            Settings(http, service, secrets, db, organization_id, input, ct))
            .WithName("ChangeFootVersControls").Produces<FootVersSettings>().Produces(401).Produces(403)
            .Produces(409).Produces(422).Produces(503);
    }

    // The session digest flows only to security-definer procedures, which lock
    // and repeat the account, role, session and current organization checks.
    public static async Task<string> OperatorDigest(HttpContext http, WebAdminService service,
        IWebAdminSecrets secrets, string organizationId, CancellationToken ct)
    {
        var cookie = http.Request.Cookies[WebAdminServices.CookieName];
        var session = await service.CurrentAsync(cookie, ct);
        if (cookie is null || session is null) throw new WebAdminException(401, "not_authenticated", "Συνδέσου ξανά.");
        if (session.User.Role is not ("super_admin" or "footvers_manager") || organizationId != OrganizationIds.Club ||
            (http.Request.Query.TryGetValue("organization_id", out var requested) &&
             (requested.Count != 1 || requested[0] != organizationId)) || !session.User.Organizations.Any(o => o.Id == organizationId))
            throw Denied();
        return secrets.TokenDigest(cookie);
    }

    private static async Task<IResult> Settings(HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        WebAdminConnections db, string organizationId, FootVersSettings? input, CancellationToken ct)
    {
        var digest = await OperatorDigest(http, service, secrets, organizationId, ct);
        if (http.Request.Query.Count != 1 || input is { Revision: < 1 }) throw Invalid();
        await using var connection = await db.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT club.footvers_manage_settings(@digest,@club,@update)::text", connection);
        cmd.Parameters.AddWithValue("digest", digest);
        cmd.Parameters.AddWithValue("club", organizationId);
        cmd.Parameters.AddWithValue("update", NpgsqlDbType.Jsonb,
            input is null ? DBNull.Value : JsonSerializer.Serialize(input, Wire));
        try
        {
            var value = await cmd.ExecuteScalarAsync(ct);
            return value is string json && JsonSerializer.Deserialize<FootVersSettings>(json, Wire) is { } result
                ? Results.Ok(result) : Results.StatusCode(503);
        }
        catch (PostgresException e) when (e.SqlState == "42501") { throw Denied(); }
        catch (PostgresException e) when (e.SqlState is "23514" or "22023") { throw Invalid(); }
        catch (PostgresException e) when (e.SqlState == "40001")
        {
            throw new WebAdminException(409, "footvers_changed", "Οι ρυθμίσεις άλλαξαν. Φόρτωσε την τελευταία έκδοση.");
        }
    }

    private static WebAdminException Denied() => new(403, "footvers_denied", "Δεν έχεις πρόσβαση στο FootVers.");
    private static WebAdminException Invalid() => new(422, "footvers_invalid", "Έλεγξε τις ρυθμίσεις του FootVers.");
}
