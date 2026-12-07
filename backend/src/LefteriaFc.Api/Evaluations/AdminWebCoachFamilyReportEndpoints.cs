using System.Text;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.Family;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Api.Evaluations;

public static class AdminWebCoachFamilyReportEndpoints
{
    public sealed record FamilyReportPlayer(string Id, string Name);
    public sealed record FamilyReportPlayerList(string OrganizationId, IReadOnlyList<FamilyReportPlayer> Players);
    public sealed record FamilyReportCommand(Guid RequestId, string? Text);

    public static void MapWebCoachFamilyReports(this IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/admin/club").WithTags("Academy evaluations").RequireAuthorization(WebAdminServices.Policy);
        admin.MapGet("/family-report-players", async (string? organization_id, WebAdminService auth,
            WebAdminConnections connections, IWebAdminSecrets secrets, HttpContext http, CancellationToken ct) =>
        {
            var digest = await Authorize(organization_id, auth, secrets, http, ct);
            await using var connection = await connections.OpenAsync(ct);
            await using var command = new NpgsqlCommand("SELECT academy_private.read_web_family_report_players(@digest,@owner)::text", connection);
            command.Parameters.AddWithValue("digest", digest);
            command.Parameters.AddWithValue("owner", organization_id!);
            return await Execute(command, ct);
        }).WithName("GetWebCoachFamilyReportPlayers").Produces<FamilyReportPlayerList>();
        admin.MapPost("/players/{playerId}/family-reports", async (string playerId, string? organization_id, FamilyReportCommand body,
            WebAdminService auth, WebAdminConnections connections, IWebAdminSecrets secrets, HttpContext http, CancellationToken ct) =>
        {
            var digest = await Authorize(organization_id, auth, secrets, http, ct);
            if (playerId.Length is < 1 or > 128 || playerId.Any(char.IsControl) || body.RequestId == Guid.Empty ||
                string.IsNullOrWhiteSpace(body.Text) || body.Text.Length > 1600 || body.Text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
                throw new WebAdminException(422, "family_report_invalid", "Provide a player and a report of up to 1,600 characters.");
            await using var connection = await connections.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT academy_private.publish_web_family_coach_report(@digest,@owner,@player,@request,@text)::text", connection);
            command.Parameters.AddWithValue("digest", digest);
            command.Parameters.AddWithValue("owner", organization_id!);
            command.Parameters.AddWithValue("player", playerId);
            command.Parameters.AddWithValue("request", body.RequestId);
            command.Parameters.AddWithValue("text", body.Text);
            return await Execute(command, ct);
        }).WithName("PublishWebCoachFamilyReport").Produces<FamilyCoachReportReceipt>();
    }

    private static async Task<string> Authorize(string? owner, WebAdminService auth, IWebAdminSecrets secrets, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (http.Request.Query["organization_id"].Count != 1 || owner is not ("lefteria_fc" or "lefteria_fc_academy"))
            throw new WebAdminException(400, "family_report_scope_invalid", "Select a valid organization.");
        var cookie = http.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, ct) ?? throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role != "coach" || !AdminPermissions.Has("coach", "messages:write_assigned") ||
            !session.User.Organizations.Any(o => o.Id == owner))
            throw new WebAdminException(403, "family_report_denied", "An assigned coach is required.");
        return secrets.TokenDigest(cookie!);
    }

    private static async Task<IResult> Execute(NpgsqlCommand command, CancellationToken ct)
    {
        try
        {
            var json = await command.ExecuteScalarAsync(ct) as string;
            return json is null ? Results.Problem(statusCode:503) : Results.Content(json, "application/json", Encoding.UTF8, 200);
        }
        catch (PostgresException e) when (e.SqlState is "42501" or "22023" or "40001")
        {
            var status = e.SqlState switch { "42501" => 403, "40001" => 409, _ => 422 };
            throw new WebAdminException(status, "family_report_unavailable", "The report could not be published for this player.");
        }
    }
}
