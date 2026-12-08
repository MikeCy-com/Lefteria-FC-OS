using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Football;

/// <summary>
/// Private football catalog administration. The independently credentialed
/// database function revalidates exact city/location/team grants on every
/// read and write, rather than trusting the UI's organization filter.
/// </summary>
public static class AdminFootballTerritoryEndpoints
{
    public sealed record FootballCreate(
        [property: JsonPropertyName("kind")] string? Kind,
        [property: JsonPropertyName("data")] JsonElement Data);

    public static IEndpointRouteBuilder MapAdminFootballTerritories(
        this IEndpointRouteBuilder endpoints)
    {
        var routes = endpoints.MapGroup("/api/admin/football/territories")
            .RequireAuthorization(WebAdminServices.Policy)
            .WithTags("Football territories");

        routes.MapGet("", async (
            string? organization_id, string? match_settings_group_id, WebAdminService auth, WebAdminConnections connections,
            IWebAdminSecrets secrets, HttpContext context, CancellationToken ct) =>
        {
            var cookie = await Verify(auth, organization_id, context, false, ct);
            await using var connection = await connections.OpenAsync(ct);
            if(context.Request.Query.ContainsKey("match_settings_group_id"))
            {
                if(context.Request.Query["match_settings_group_id"].Count!=1 || !ValidHost(match_settings_group_id))
                    throw new WebAdminException(422,"match_timing_invalid","Select exactly one group or team.");
                await using var timing=new NpgsqlCommand(
                    "SELECT club.read_admin_group_match_timing(@digest,@owner,@host)::text",connection);
                timing.Parameters.AddWithValue("digest",secrets.TokenDigest(cookie));
                timing.Parameters.AddWithValue("owner",organization_id!);
                timing.Parameters.AddWithValue("host",match_settings_group_id!);
                return await Execute(timing,ct);
            }
            await using var command = new NpgsqlCommand(
                "SELECT club.read_admin_football_directory(@digest,@owner)::text", connection);
            command.Parameters.AddWithValue("digest", secrets.TokenDigest(cookie));
            command.Parameters.AddWithValue("owner", organization_id!);
            return await Execute(command, ct);
        }).WithName("ReadAdminFootballTerritories")
          .ExcludeFromDescription();

        routes.MapPost("", async (
            string? organization_id, FootballCreate body,
            WebAdminService auth, WebAdminConnections connections,
            IWebAdminSecrets secrets, HttpContext context, CancellationToken ct) =>
        {
            var cookie = await Verify(auth, organization_id, context, true, ct);
            if(body.Kind=="match_publication")
            {
                var data=body.Data;
                if(data.ValueKind!=JsonValueKind.Object||data.EnumerateObject().Count()!=6||
                    !data.TryGetProperty("draft_id",out var draft)||draft.ValueKind!=JsonValueKind.String||!draft.TryGetGuid(out var draftId)||draftId==Guid.Empty||
                    !data.TryGetProperty("expected_version",out var revision)||revision.ValueKind!=JsonValueKind.Number||!revision.TryGetInt32(out var expectedRevision)||expectedRevision is <0 or >999999||
                    !data.TryGetProperty("action",out var action)||action.ValueKind!=JsonValueKind.String||action.GetString() is not ("publish" or "score" or "cancel" or "stage_score" or "clear_private" or "publish_result")||
                    !data.TryGetProperty("home_score",out var home)||!data.TryGetProperty("away_score",out var away)||
                    !data.TryGetProperty("confirm",out var confirm)||confirm.ValueKind!=JsonValueKind.True)
                    throw new WebAdminException(422,"match_publication_invalid","Confirm the match action and its current version.");
                int? homeScore=null,awayScore=null;
                if(action.GetString() is "score" or "stage_score")
                {
                    if(home.ValueKind!=JsonValueKind.Number||!home.TryGetInt32(out var h)||h is <0 or >99||
                       away.ValueKind!=JsonValueKind.Number||!away.TryGetInt32(out var a)||a is <0 or >99)
                        throw new WebAdminException(422,"match_score_invalid","Enter both scores between zero and 99.");
                    homeScore=h;awayScore=a;
                }
                else if(home.ValueKind!=JsonValueKind.Null||away.ValueKind!=JsonValueKind.Null)
                    throw new WebAdminException(422,"match_publication_invalid","Scores are only accepted for a result.");
                await using var publicationConnection=await connections.OpenAsync(ct);
                await using var publication=new NpgsqlCommand(
                    "SELECT club.write_admin_match_publication(@digest,@owner,@id,@expected,@action,@home,@away,@confirm)::text",publicationConnection);
                publication.Parameters.AddWithValue("digest",secrets.TokenDigest(cookie));
                publication.Parameters.AddWithValue("owner",organization_id!);
                publication.Parameters.AddWithValue("id",draftId);
                publication.Parameters.AddWithValue("expected",expectedRevision);
                publication.Parameters.AddWithValue("action",action.GetString()!);
                publication.Parameters.AddWithValue("home",NpgsqlDbType.Integer,(object?)homeScore??DBNull.Value);
                publication.Parameters.AddWithValue("away",NpgsqlDbType.Integer,(object?)awayScore??DBNull.Value);
                publication.Parameters.AddWithValue("confirm",true);
                return await Execute(publication,ct);
            }
            if(body.Kind=="match_settings")
            {
                var data=body.Data;
                if(data.ValueKind!=JsonValueKind.Object||data.EnumerateObject().Count()!=4||
                    !data.TryGetProperty("host_id",out var host)||host.ValueKind!=JsonValueKind.String||!ValidHost(host.GetString())||
                    !data.TryGetProperty("expected_version",out var expected)||expected.ValueKind!=JsonValueKind.Number||
                    !expected.TryGetInt32(out var version)||version is <0 or >999999||
                    !data.TryGetProperty("duration_minutes",out var duration)||duration.ValueKind!=JsonValueKind.Number||
                    !duration.TryGetInt32(out var minutes)||minutes is <1 or >180||
                    !data.TryGetProperty("players_on_field",out var format)||format.ValueKind!=JsonValueKind.Number||
                    !format.TryGetInt32(out var players)||players is not (5 or 7 or 9 or 11)||
                    (organization_id=="lefteria_fc"&&players!=11))
                    throw new WebAdminException(422,"match_timing_invalid","Check group, duration, game format and settings version.");
                await using var timingConnection=await connections.OpenAsync(ct);
                await using var timing=new NpgsqlCommand(
                    "SELECT club.write_admin_group_match_timing(@digest,@owner,@host,@expected,@duration,@format)::text",timingConnection);
                timing.Parameters.AddWithValue("digest",secrets.TokenDigest(cookie));
                timing.Parameters.AddWithValue("owner",organization_id!);
                timing.Parameters.AddWithValue("host",host.GetString()!);
                timing.Parameters.AddWithValue("expected",version);
                timing.Parameters.AddWithValue("duration",minutes);
                timing.Parameters.AddWithValue("format",players);
                return await Execute(timing,ct);
            }
            if (body.Kind is not ("city" or "location" or "team_scope" or
                "group_assignment" or "opponent" or "playing_field" or
                "training_base" or "match_draft") ||
                body.Data.ValueKind != JsonValueKind.Object ||
                !ValidCatalogFields(body.Data, body.Kind, organization_id))
                throw new WebAdminException(422, "football_catalog_invalid",
                    "Select an available catalogue operation and provide its details.");

            await using var connection = await connections.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT club.create_admin_football_resource(@digest,@owner,@kind,@data)::text",
                connection);
            command.Parameters.AddWithValue("digest", secrets.TokenDigest(cookie));
            command.Parameters.AddWithValue("owner", organization_id!);
            command.Parameters.AddWithValue("kind", body.Kind);
            command.Parameters.AddWithValue("data", NpgsqlDbType.Jsonb,
                body.Data.GetRawText());
            return await Execute(command, ct);
        }).WithName("CreateAdminFootballTerritoryResource")
          .Accepts<FootballCreate>("application/json")
          .ExcludeFromDescription();
        return endpoints;
    }

    private static bool ValidCatalogFields(JsonElement data, string kind, string? owner)
    {
        var fieldCount = 0;
        var seasonFields = 0;
        foreach (var field in data.EnumerateObject())
        {
            fieldCount++;
            if (field.NameEquals("season_id")) seasonFields++;
        }
        var academySeason = seasonFields == 1 && kind == "match_draft" && owner == "lefteria_fc_academy";
        return seasonFields <= 1 && fieldCount <= (academySeason ? 13 : 12);
    }

    private static bool ValidHost(string? value)=>value is {Length:>0 and <=128}&&value==value.Trim()&&!value.Any(char.IsControl);

    internal static async Task<string> Verify(
        WebAdminService auth, string? owner, HttpContext context,
        bool write, CancellationToken ct)
    {
        if (owner is not ("lefteria_fc" or "lefteria_fc_academy") ||
            context.Request.Query["organization_id"].Count != 1)
            throw new WebAdminException(400, "football_organization_invalid",
                "Select exactly one verified organization.");

        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, ct);
        if (session is null)
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");

        var permission = (owner == "lefteria_fc" ? "teams" : "academy") +
            (write ? ":write" : ":read");
        if (session.User.Role is not ("manager" or "super_admin") ||
            !AdminPermissions.Has(session.User.Role, permission) ||
            !session.User.Organizations.Any(x => x.Id == owner))
            throw new WebAdminException(403, "football_catalog_denied",
                "You do not have permission for this organization.");
        // The database independently checks city/location/team grants.
        return cookie!;
    }

    internal static async Task<IResult> Execute(NpgsqlCommand command, CancellationToken ct)
    {
        try
        {
            var json = await command.ExecuteScalarAsync(ct) as string;
            return json is null ? Results.Problem(statusCode: 503) :
                Results.Content(json, "application/json", Encoding.UTF8, 200);
        }
        catch (PostgresException e) when (e.SqlState is "42501")
        {
            throw new WebAdminException(403, "football_catalog_denied",
                "The territory or permission is unavailable.");
        }
        catch (PostgresException e) when (e.SqlState is "23505" or "23503" or "23514")
        {
            throw new WebAdminException(409, "football_catalog_conflict",
                "The catalog entry has changed or conflicts with another city, location, group or team.");
        }
        catch (PostgresException e) when (e.SqlState is "22023" or "22P02" or "22007" or "22008" or "22001")
        {
            throw new WebAdminException(422, "football_catalog_invalid",
                "Check the provided names, dates, locations and Google Maps links.");
        }
        catch (PostgresException e) when (e.SqlState is "42883" or "3F000")
        {
            throw new WebAdminException(503, "football_catalog_not_enabled",
                "Football catalog administration has not been enabled in this environment.");
        }
    }
}
