using System.Data.Common;
using System.Text.Json;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.Family;

public sealed record FamilyTeamSummary(string Id, string Kind, string Name, string? BannerUrl);
public sealed record FamilyTeamsResult(string PlayerId, string OrganizationId, IReadOnlyList<FamilyTeamSummary> Teams);
public sealed record FamilyTeamMember(string Id, string Name, int Number, string Position);
public sealed record FamilyTeamStaff(string Name, string Role);
public sealed record FamilyTeamActivity(string Id, string Kind, string Title, DateOnly Date, DateOnly EndDate,
    string? StartTime, string? Location, bool IsCancelled);
public sealed record FamilyTeamRsvp(string EventId, string Kind, string PlayerId, string Status);
public sealed record FamilyTeamDetail(string PlayerId, string OrganizationId, FamilyTeamSummary Team, DateOnly Today,
    string? TrainingSchedule, IReadOnlyList<FamilyTeamMember> Roster, IReadOnlyList<FamilyTeamStaff> Staff,
    IReadOnlyList<FamilyTeamActivity> Activities, IReadOnlyList<FamilyTeamRsvp> TodayRsvps);

public sealed class PostgresFamilyTeamStore(LefteriaDbContext database)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, RespectRequiredConstructorParameters = true
    };
    public Task<FamilyTeamsResult> ListAsync(MobileSession session, string playerId, CancellationToken ct) =>
        ReadAsync<FamilyTeamsResult>(session, playerId, null, null, ct);

    public Task<FamilyTeamDetail> DetailAsync(MobileSession session, string playerId, string kind, string teamId, CancellationToken ct)
    {
        if (kind is not ("team" or "academy_group") || !ValidId(teamId)) throw Invalid();
        return ReadAsync<FamilyTeamDetail>(session, playerId, kind, teamId, ct);
    }

    private static bool ValidId(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128 &&
        value == value.Trim() && !value.Any(char.IsControl);

    private async Task<T> ReadAsync<T>(MobileSession session, string playerId, string? kind, string? teamId, CancellationToken ct) where T : class
    {
        if (session.Role != MobileRole.Parent || session.DeviceSessionId == Guid.Empty || session.TrainingGeneration < 1) throw Denied();
        if (!ValidId(playerId)) throw Invalid();
        try
        {
            var response = await database.Database.SqlQuery<string>($"""
                SELECT club.read_mobile_family_team({session.DeviceSessionId},{session.TrainingGeneration},{session.IdentityId},
                  {session.NormalizedPhone},{session.Role.ToWireValue()},{session.ExpiresAt.ToUniversalTime()},
                  {playerId},{kind}::text,{teamId}::text)::text AS "Value"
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
    private static MobileAuthException Denied() => new(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.FamilyUnavailable, "This team is unavailable.");
    private static MobileAuthException Unavailable() => new(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.RosterUnavailable, "The team directory is temporarily unavailable.");
}
