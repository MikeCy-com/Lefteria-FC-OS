using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Football;

public static partial class AdminFirstTeamLiveMatchEndpoints
{
    internal const string Path = "/api/admin/football/first-team/{draftId:guid}/live";
    private const string Enabled = "FootballLive:WebAdminEnabled";
    private static readonly string[] CommandFields =
        ["publication_version", "expected_revision", "action", "home_score", "away_score", "valid_until", "confirm"];

    public static IEndpointRouteBuilder MapAdminFirstTeamLiveMatch(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, async (Guid draftId, HttpContext context, IConfiguration configuration,
            WebAdminService auth, WebAdminConnections connections, IWebAdminSecrets secrets, CancellationToken token) =>
        {
            var digest = await VerifyAsync(draftId, context, configuration, auth, secrets, "live_score:read", token);
            await using var connection = await connections.OpenAsync(token);
            await using var query = new NpgsqlCommand("SELECT club.read_admin_first_team_live_match(@digest,@draft)::text", connection);
            query.Parameters.AddWithValue("digest", digest);
            query.Parameters.AddWithValue("draft", draftId);
            var json = await ExecuteAsync(query, token);
            return Results.Content(json, "application/json", Encoding.UTF8, 200);
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription();

        endpoints.MapPost(Path, async (Guid draftId, HttpContext context, JsonElement body, IConfiguration configuration,
            WebAdminService auth, WebAdminConnections connections, IWebAdminSecrets secrets, CancellationToken token) =>
        {
            var digest = await VerifyAsync(draftId, context, configuration, auth, secrets, "live_score:write", token);
            var input = ReadCommand(body);
            await using var connection = await connections.OpenAsync(token);
            await using var query = new NpgsqlCommand(
                "SELECT club.write_admin_first_team_live_match(@digest,@draft,@publication,@expected,@action,@home,@away,@deadline,@confirmed)",
                connection);
            query.Parameters.AddWithValue("digest", digest);
            query.Parameters.AddWithValue("draft", draftId);
            query.Parameters.AddWithValue("publication", input.Publication);
            query.Parameters.AddWithValue("expected", input.Expected);
            query.Parameters.AddWithValue("action", input.Action);
            query.Parameters.AddWithValue("home", NpgsqlDbType.Integer, (object?)input.Home ?? DBNull.Value);
            query.Parameters.AddWithValue("away", NpgsqlDbType.Integer, (object?)input.Away ?? DBNull.Value);
            query.Parameters.AddWithValue("deadline", NpgsqlDbType.TimestampTz, (object?)input.Deadline ?? DBNull.Value);
            query.Parameters.AddWithValue("confirmed", true);
            return Results.Json(new { revision = await ExecuteAsync(query, token) });
        }).RequireAuthorization(WebAdminServices.Policy).ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<string> VerifyAsync(Guid draftId, HttpContext context, IConfiguration configuration,
        WebAdminService auth, IWebAdminSecrets secrets, string capability, CancellationToken token)
    {
        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, token);
        if (session is null)
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role is not ("manager" or "super_admin") || !AdminPermissions.Has(session.User.Role, capability)
            || !session.User.Organizations.Any(organization => organization.Id == "lefteria_fc"))
            throw Denied();
        if (!bool.TryParse(configuration[Enabled], out var enabled) || !enabled)
            throw Unavailable();
        if (draftId == Guid.Empty || context.Request.Query.Count != 0)
            throw Invalid();
        return secrets.TokenDigest(cookie!);
    }

    private static LiveCommand ReadCommand(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
            throw Invalid();
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in body.EnumerateObject())
            if (!CommandFields.Contains(field.Name, StringComparer.Ordinal) || !fields.TryAdd(field.Name, field.Value))
                throw Invalid();
        if (fields.Count != CommandFields.Length)
            throw Invalid();

        var publicationValue = fields["publication_version"];
        var revision = fields["expected_revision"];
        var actionValue = fields["action"];
        if (publicationValue.ValueKind != JsonValueKind.Number || !publicationValue.TryGetInt32(out var publication)
            || publication is < 1 or > 1000000 || revision.ValueKind != JsonValueKind.String
            || !RevisionPattern().IsMatch(revision.GetString()!)
            || !long.TryParse(revision.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var expected)
            || expected == long.MaxValue || actionValue.ValueKind != JsonValueKind.String
            || actionValue.GetString() is not ("start" or "update" or "half_time" or "resume" or "finish")
            || fields["confirm"].ValueKind != JsonValueKind.True)
            throw Invalid();

        var action = actionValue.GetString()!;
        var home = ReadScore(fields["home_score"], action is "start" or "update");
        var away = ReadScore(fields["away_score"], action is "start" or "update");
        var deadlineValue = fields["valid_until"];
        DateTimeOffset? deadline = null;
        if (action == "finish")
        {
            if (deadlineValue.ValueKind != JsonValueKind.Null) throw Invalid();
        }
        else
        {
            if (deadlineValue.ValueKind != JsonValueKind.String || !DeadlinePattern().IsMatch(deadlineValue.GetString()!)
                || !deadlineValue.TryGetDateTimeOffset(out var value)) throw Invalid();
            deadline = value.ToUniversalTime();
        }
        return new(publication, expected, action, home, away, deadline);
    }

    private static int? ReadScore(JsonElement field, bool required)
    {
        if (!required && field.ValueKind == JsonValueKind.Null) return null;
        if (required && field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var score) && score is >= 0 and <= 99)
            return score;
        throw Invalid();
    }

    private static async Task<string> ExecuteAsync(NpgsqlCommand query, CancellationToken token)
    {
        try { return await query.ExecuteScalarAsync(token) as string ?? throw Unavailable(); }
        catch (PostgresException error) when (error.SqlState is "42501") { throw Denied(); }
        catch (PostgresException error) when (error.SqlState is "23505" or "23503" or "23514" or "40001")
        { throw new WebAdminException(409, "live_match_conflict", "Live match state changed or is unavailable for this fixture."); }
        catch (PostgresException error) when (error.SqlState == "22023") { throw Invalid(); }
        catch (PostgresException error) when (error.SqlState is "42883" or "3F000") { throw Unavailable(); }
    }

    private static WebAdminException Denied() => new(403, "live_match_denied", "Live match administration is unavailable for this fixture.");
    private static WebAdminException Invalid() => new(422, "live_match_invalid", "Check the confirmed action, fixture revision, score, and deadline.");
    private static WebAdminException Unavailable() => new(503, "live_match_unavailable", "Live match administration is unavailable.");

    [GeneratedRegex(@"\A(?:0|[1-9][0-9]{0,18})\z", RegexOptions.CultureInvariant)]
    private static partial Regex RevisionPattern();
    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?(?:Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeadlinePattern();

    private sealed record LiveCommand(int Publication, long Expected, string Action, int? Home, int? Away, DateTimeOffset? Deadline);
}
