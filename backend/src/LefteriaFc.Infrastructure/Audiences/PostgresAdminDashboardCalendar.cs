using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.Audiences;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;

namespace LefteriaFc.Infrastructure.Audiences;

public sealed class PostgresAdminDashboardCalendar(
    WebAdminConnections connections, IWebAdminSecrets secrets) : IAdminDashboardCalendar
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private static WebAdminException Unavailable() =>
        new(503,"calendar_unavailable","The calendar is unavailable.");

    public async Task<AdminCalendarMonthDto> ReadAsync(
        string adminCookie, string organizationId, DateOnly month, CancellationToken token)
    {
        if (!secrets.IsToken(adminCookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        try
        {
            await using var connection = await connections.OpenAsync(token);
            await using var command = new NpgsqlCommand(
                "SELECT club.read_admin_calendar_month(@digest,@owner,@month)::text",connection);
            command.Parameters.AddWithValue("digest",secrets.TokenDigest(adminCookie));
            command.Parameters.AddWithValue("owner",organizationId);
            command.Parameters.AddWithValue("month",month);
            var raw = await command.ExecuteScalarAsync(token) as string;
            var page = raw is null ? null : JsonSerializer.Deserialize<AdminCalendarMonthDto>(raw,Json);
            var next = month.AddMonths(1);
            if (page is null || page.OrganizationId != organizationId ||
                page.Month != month.ToString("yyyy-MM",CultureInfo.InvariantCulture) ||
                page.Events.Count > 1000 || page.Events.Any(item => item is null ||
                    item.Kind is not ("training" or "match" or "event") ||
                    item.Day >= next || item.EndDay < month || item.EndDay < item.Day ||
                    string.IsNullOrWhiteSpace(item.Title) || item.Groups.Count > 150))
                throw Unavailable();
            return page;
        }
        catch (PostgresException e) when (e.SqlState=="P0001" && e.MessageText=="admin_club_session_lock_missing")
        { throw new WebAdminException(401,"not_authenticated","Sign in again."); }
        catch (PostgresException e) when (e.SqlState=="P0001" && e.MessageText=="admin_club_grant_lock_missing" ||
            e.SqlState=="42501" && e.MessageText=="calendar_scope_denied")
        { throw new WebAdminException(403,"not_authorized","Calendar access changed."); }
        catch (Exception e) when (!token.IsCancellationRequested && e is NpgsqlException or JsonException or TimeoutException)
        { throw Unavailable(); }
    }
}
