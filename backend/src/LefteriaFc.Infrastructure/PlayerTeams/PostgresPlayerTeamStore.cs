using System.Data.Common;
using System.Text.Json;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.PlayerTeams;

public sealed record PlayerTeamSummary(string Id, string Kind, string Name, string? BannerUrl);
public sealed record PlayerTeamsResult(Guid IdentityId, string PlayerId, string OrganizationId, IReadOnlyList<PlayerTeamSummary> Teams);
public sealed record PlayerTeamMember(string Id, string Name, int Number, string Position);
public sealed record PlayerTeamStaff(string Name, string Role);
public sealed record PlayerTeamActivity(string Id, string Kind, string Title, DateOnly Date, DateOnly EndDate,
    string? StartTime, string? Location, bool IsCancelled);
public sealed record PlayerTeamDetail(Guid IdentityId, string PlayerId, string OrganizationId, PlayerTeamSummary Team, DateOnly Today,
    string? TrainingSchedule, IReadOnlyList<PlayerTeamMember> Roster, IReadOnlyList<PlayerTeamStaff> Staff,
    IReadOnlyList<PlayerTeamActivity> Activities);

public sealed class PostgresPlayerTeamStore(LefteriaDbContext database)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, RespectRequiredConstructorParameters = true
    };
    public Task<PlayerTeamsResult> ListAsync(MobileSession session, CancellationToken ct) =>
        ReadAsync<PlayerTeamsResult>(session, null, null, ct);

    public Task<PlayerTeamDetail> DetailAsync(MobileSession session, string kind, string teamId, CancellationToken ct)
    {
        if (kind is not ("team" or "academy_group") || !ValidId(teamId)) throw Invalid();
        return ReadAsync<PlayerTeamDetail>(session, kind, teamId, ct);
    }

    private static bool ValidId(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128 &&
        value == value.Trim() && !value.Any(char.IsControl);

    private async Task<T> ReadAsync<T>(MobileSession session, string? kind, string? teamId, CancellationToken ct) where T : class
    {
        if (session.Role != MobileRole.Player || session.DeviceSessionId == Guid.Empty || session.TrainingGeneration < 1) throw Denied();
        try
        {
            var response = await database.Database.SqlQuery<string>($"""
                SELECT club.read_mobile_player_team({session.DeviceSessionId},{session.TrainingGeneration},{session.IdentityId},
                  {session.NormalizedPhone},{session.Role.ToWireValue()},{session.ExpiresAt.ToUniversalTime()},
                  {kind}::text,{teamId}::text)::text AS "Value"
                """).SingleAsync(ct);
            return JsonSerializer.Deserialize<T>(response, Json) ?? throw Unavailable();
        }
        catch (PostgresException e) when (e.SqlState == "42501" && e.MessageText == "training_session_denied")
        {
            throw new MobileAuthException(MobileAuthFaultKind.Unauthorized, MobileAuthErrorCode.SessionInvalid, "The mobile session is no longer valid.");
        }
        catch (PostgresException e) when (e.SqlState == "42501") { throw Denied(); }
        catch (PostgresException e) when (e.SqlState == "22023") { throw Invalid(); }
        catch (DbException) { throw Unavailable(); }
        catch (JsonException) { throw Unavailable(); }
    }
    private static MobileAuthException Invalid() => new(MobileAuthFaultKind.BadRequest, MobileAuthErrorCode.InvalidInput, "Invalid team selection.");
    private static MobileAuthException Denied() => new(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.TeamUnavailable, "This team is unavailable.");
    private static MobileAuthException Unavailable() => new(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.RosterUnavailable, "The team directory is temporarily unavailable.");
}
