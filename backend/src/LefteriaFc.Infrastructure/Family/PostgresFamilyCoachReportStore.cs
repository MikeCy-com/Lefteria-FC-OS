using System.Data.Common;
using System.Text.Json;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.Family;

public sealed record MemberAthleticGoal(Guid Id, string Title, string Status, int Progress, DateOnly? TargetDate);
public sealed record MemberAthleticGoals(Guid IdentityId, string OrganizationId, string PlayerId, IReadOnlyList<MemberAthleticGoal> Goals);
public sealed record PublishedFamilyCoachReport(Guid Id, string Text, DateTimeOffset PublishedAt);
public sealed record FamilyChildProgress(string PlayerId, string OrganizationId, bool TrainingHubEligible,
    IReadOnlyList<PublishedFamilyCoachReport> CoachReports);
public sealed record FamilyCoachReportReceipt(Guid Id, string PlayerId, string OrganizationId);

public sealed class PostgresFamilyCoachReportStore(LefteriaDbContext database)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, RespectRequiredConstructorParameters = true
    };

    public async Task<MemberAthleticGoals> ReadAthleticGoalsAsync(MobileSession actor, string? childId, CancellationToken ct)
    {
        if (childId is not null)
            Require(actor, MobileRole.Parent, childId);
        else if (actor.Role != MobileRole.Player || actor.DeviceSessionId == Guid.Empty || actor.TrainingGeneration < 1)
            throw Denied();

        var result = await ExecuteAsync<MemberAthleticGoals>($"""
            SELECT club.read_mobile_athletic_goals({actor.DeviceSessionId},{actor.TrainingGeneration},{actor.IdentityId},
              {actor.NormalizedPhone},{actor.Role.ToWireValue()},{actor.ExpiresAt.ToUniversalTime()},CAST({childId} AS text))::text AS "Value"
            """, ct);
        if (result.IdentityId != actor.IdentityId || result.OrganizationId != "lefteria_fc_academy" ||
            string.IsNullOrWhiteSpace(result.PlayerId) || result.PlayerId.Length > 128 ||
            (childId is not null && result.PlayerId != childId) || result.Goals is null || result.Goals.Count > 100 ||
            result.Goals.Any(g => g is null || g.Id == Guid.Empty || string.IsNullOrWhiteSpace(g.Title) || g.Title.Length > 200 ||
                g.Status is not ("active" or "completed") || g.Progress is < 0 or > 100 || g.Progress % 10 != 0 ||
                (g.Status == "completed") != (g.Progress == 100)) || result.Goals.DistinctBy(g => g.Id).Count() != result.Goals.Count)
            throw Unavailable();
        return result;
    }

    public async Task<FamilyChildProgress> ReadAsync(MobileSession actor, string playerId, CancellationToken ct)
    {
        Require(actor, MobileRole.Parent, playerId);
        var result = await ExecuteAsync<FamilyChildProgress>($"""
            SELECT club.read_mobile_family_child_progress({actor.DeviceSessionId},{actor.TrainingGeneration},
              {actor.IdentityId},{actor.NormalizedPhone},{actor.Role.ToWireValue()},{actor.ExpiresAt.ToUniversalTime()},
              {playerId})::text AS "Value"
            """, ct);
        if (result.PlayerId != playerId || result.OrganizationId is not ("lefteria_fc" or "lefteria_fc_academy") ||
            (result.TrainingHubEligible && result.OrganizationId != "lefteria_fc_academy") ||
            result.CoachReports is null || result.CoachReports.Count > 20 ||
            result.CoachReports.Any(r => r is null || r.Id == Guid.Empty || string.IsNullOrWhiteSpace(r.Text) || r.Text.Length > 1600))
            throw Unavailable();
        return result;
    }

    public async Task<FamilyCoachReportReceipt> PublishAsync(MobileSession actor, string? organizationId,
        string playerId, Guid requestId, string? text, CancellationToken ct)
    {
        Require(actor, MobileRole.Coach, playerId);
        if (organizationId is not ("lefteria_fc" or "lefteria_fc_academy") || requestId == Guid.Empty ||
            string.IsNullOrWhiteSpace(text) || text.Length > 1600 || text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            throw Invalid();
        var result = await ExecuteAsync<FamilyCoachReportReceipt>($"""
            SELECT club.publish_mobile_family_coach_report({actor.DeviceSessionId},{actor.TrainingGeneration},
              {actor.IdentityId},{actor.NormalizedPhone},{actor.Role.ToWireValue()},{actor.ExpiresAt.ToUniversalTime()},
              {organizationId},{playerId},{requestId},{text})::text AS "Value"
            """, ct);
        if (result.Id == Guid.Empty || result.PlayerId != playerId || result.OrganizationId != organizationId)
            throw Unavailable();
        return result;
    }

    private static void Require(MobileSession actor, MobileRole role, string playerId)
    {
        if (actor.Role != role || actor.DeviceSessionId == Guid.Empty || actor.TrainingGeneration < 1) throw Denied();
        if (string.IsNullOrWhiteSpace(playerId) || playerId.Length > 128 || playerId != playerId.Trim() ||
            playerId.Any(char.IsControl)) throw Invalid();
    }

    private async Task<T> ExecuteAsync<T>(FormattableString query, CancellationToken ct) where T : class
    {
        try
        {
            var json = await database.Database.SqlQuery<string>(query).SingleAsync(ct);
            return JsonSerializer.Deserialize<T>(json, Json) ?? throw Unavailable();
        }
        catch (PostgresException e) when (e.SqlState == "42501" && e.MessageText == "training_session_denied")
        {
            throw new MobileAuthException(MobileAuthFaultKind.Unauthorized, MobileAuthErrorCode.SessionInvalid, "The mobile session is no longer valid.");
        }
        catch (PostgresException e) when (e.SqlState == "42501") { throw Denied(); }
        catch (PostgresException e) when (e.SqlState == "22023") { throw Invalid(); }
        catch (PostgresException e) when (e.SqlState == "40001")
        {
            throw new MobileAuthException(MobileAuthFaultKind.Conflict, MobileAuthErrorCode.InvalidInput,
                "A different report already used this request.");
        }
        catch (DbException) { throw Unavailable(); }
        catch (JsonException) { throw Unavailable(); }
    }
    private static MobileAuthException Invalid() => new(MobileAuthFaultKind.BadRequest, MobileAuthErrorCode.InvalidInput, "Invalid family report request.");
    private static MobileAuthException Denied() => new(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.FamilyUnavailable, "Access to this player is unavailable.");
    private static MobileAuthException Unavailable() => new(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.RosterUnavailable, "Family progress is unavailable.");
}
