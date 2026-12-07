using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.ClubCalendar;

public static class MobileRotationClockEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record Command(string Action, int? Version = null, int? Step = null);

    public static IEndpointRouteBuilder MapMobileRotationClock(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/mobile/calendar/match/{event_id}/rotation-clock",
            (string event_id, Command command, HttpContext context, MobileAuthService identity, LefteriaDbContext database, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                context.Response.Headers.Pragma = "no-cache";
                return MobileIdentityEndpoints.Execute(() => ExecuteAsync(MobilePrincipal.Read(context.User),
                    event_id, command, context.Request.Query.Count, identity, database, ct), context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileMatchRotationClock")
            .ExcludeFromDescription().WithMobileErrors();
        return app;
    }

    private static async Task<JsonElement> ExecuteAsync(MobileSession actor, string match, Command command,
        int queryCount, MobileAuthService identity, LefteriaDbContext database, CancellationToken ct)
    {
        if (actor.Role != MobileRole.Coach)
            throw new MobileAuthException(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Coach access required.");
        if (!(await identity.GetMeAsync(actor, ct)).CurrentRoleAvailable)
            throw new MobileAuthException(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.AccountUnavailable, "Coach account unavailable.");
        if (queryCount != 0 || match.Length is <1 or >128 ||
            command.Action is not ("read" or "start" or "pause" or "resume" or "confirm" or "finish") ||
            (command.Action == "read") != (command.Version is null) || command.Version < 0 ||
            (command.Action == "confirm") != (command.Step is not null) || command.Step < 1)
            throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid clock action.");
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var sql = new NpgsqlCommand(
                    "SELECT club.mobile_match_rotation_clock(@actor,@phone,'coach',@expires,@match,@action,@version,@step)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection());
                sql.Parameters.AddWithValue("actor",actor.IdentityId);
                sql.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                sql.Parameters.AddWithValue("expires",actor.ExpiresAt);
                sql.Parameters.AddWithValue("match",match);
                sql.Parameters.AddWithValue("action",command.Action);
                sql.Parameters.Add("version",NpgsqlDbType.Integer).Value = (object?)command.Version ?? DBNull.Value;
                sql.Parameters.Add("step",NpgsqlDbType.Integer).Value = (object?)command.Step ?? DBNull.Value;
                using var response = JsonDocument.Parse((string)(await sql.ExecuteScalarAsync(ct))!);
                return response.RootElement.Clone();
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { throw new MobileAuthException(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Match access is unavailable."); }
        catch (PostgresException ex) when (ex.SqlState is "40001" or "23505")
        { throw new MobileAuthException(MobileAuthFaultKind.Conflict,MobileAuthErrorCode.InvalidInput,"Refresh the clock before acting."); }
        catch (PostgresException ex) when (ex.SqlState == "22023")
        { throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid rotation parameters."); }
        catch (NpgsqlException)
        { throw new MobileAuthException(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.CalendarUnavailable,"Match clock is unavailable."); }
    }
}
