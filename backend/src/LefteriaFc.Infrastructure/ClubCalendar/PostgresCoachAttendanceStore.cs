using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.ClubCalendar;

public sealed record CoachTrainingAttendanceSummary(
    string Month, string OrganizationId, int SessionsWithMarks, int Present, int Absent);

public sealed class PostgresCoachAttendanceStore(LefteriaDbContext database)
{
    private static readonly JsonSerializerOptions SummaryJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true
    };

    public async Task<CoachTrainingAttendanceSummary> ReadAsync(
        MobileSession actor, DateOnly firstDay, CancellationToken cancellationToken)
    {
        try
        {
            var raw = await database.Database.SqlQuery<string>($"""
                SELECT club.read_mobile_coach_training_attendance(
                    {actor.DeviceSessionId}, {actor.TrainingGeneration}, {actor.IdentityId},
                    {actor.NormalizedPhone}, {actor.Role.ToWireValue()}, {actor.ExpiresAt.ToUniversalTime()},
                    {firstDay})::text AS "Value"
                """).SingleAsync(cancellationToken);
            var result = JsonSerializer.Deserialize<CoachTrainingAttendanceSummary>(raw, SummaryJson);
            if (result is null || result.OrganizationId != "lefteria_fc_academy" ||
                result.Month != firstDay.ToString("yyyy-MM", CultureInfo.InvariantCulture) ||
                result.Present < 0 || result.Absent < 0 || result.SessionsWithMarks < 0 ||
                result.SessionsWithMarks > (long)result.Present + result.Absent ||
                (result.SessionsWithMarks == 0 && (result.Present != 0 || result.Absent != 0)))
                throw Unavailable();
            return result;
        }
        catch (PostgresException error) when (error.SqlState == "42501")
        {
            throw new MobileAuthException(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.RoleUnavailable,
                "Training attendance is unavailable for this assignment.");
        }
        catch (PostgresException error) when (error.SqlState == "22023")
        {
            throw new MobileAuthException(MobileAuthFaultKind.BadRequest, MobileAuthErrorCode.InvalidInput,
                "Invalid attendance report month.");
        }
        catch (DbException) { throw Unavailable(); }
        catch (JsonException) { throw Unavailable(); }
    }

    private static MobileAuthException Unavailable() => new(
        MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.CalendarUnavailable,
        "Training attendance is temporarily unavailable.");
}
