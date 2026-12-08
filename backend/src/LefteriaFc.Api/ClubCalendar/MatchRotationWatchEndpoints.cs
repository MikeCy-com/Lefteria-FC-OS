using System.Security.Cryptography;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.ClubCalendar;

public static class MatchRotationWatchEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record PairRequest(string Action, string? Code);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record WatchRequest(string Action, int? Version, int? Step);

    public static void MapMatchRotationWatch(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/mobile/calendar/match/{event_id}/rotation-watch", Pair)
            .RequireAuthorization(IdentityServices.Policy).WithName("PairMatchRotationWatch").ExcludeFromDescription();
        app.MapPost("/api/watch/rotation-clock", Watch).WithName("ReadOrConfirmPairedWatchRotation").ExcludeFromDescription();
    }

    private static async Task<IResult> Pair(string event_id, PairRequest body, HttpContext context,
        LefteriaDbContext db, MobileAuthService auth, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        MobileSession actor;
        try
        {
            actor = MobilePrincipal.Read(context.User);
            if (actor.Role != MobileRole.Coach || actor.TrainingGeneration < 1 ||
                !(await auth.GetMeAsync(actor,ct)).CurrentRoleAvailable)
                return Results.StatusCode(403);
        }
        catch (MobileAuthException ex) { return Results.StatusCode(ex.Kind switch
            { MobileAuthFaultKind.Unauthorized => 401, MobileAuthFaultKind.Forbidden => 403, _ => 503 }); }
        catch (MobileSessionAccessException) { return Results.Unauthorized(); }
        if (event_id.Length is <1 or >128 || context.Request.Query.Count != 0 ||
            body.Action is not ("status" or "pair" or "revoke") ||
            (body.Action == "pair" ? body.Code is not { Length:24 } || !body.Code.All(char.IsAsciiHexDigit) : body.Code is not null))
            return Results.BadRequest();
        return await Execute(db, """
            SELECT club.mobile_pair_rotation_watch(@sid,@generation,@actor,@phone,'coach',@expires,@match,@action,@code)::text
            """, command => {
                Parameter(command,"sid",NpgsqlDbType.Uuid,actor.DeviceSessionId);
                Parameter(command,"generation",NpgsqlDbType.Bigint,actor.TrainingGeneration);
                Parameter(command,"actor",NpgsqlDbType.Uuid,actor.IdentityId);
                Parameter(command,"phone",NpgsqlDbType.Text,actor.NormalizedPhone);
                Parameter(command,"expires",NpgsqlDbType.TimestampTz,actor.ExpiresAt);
                Parameter(command,"match",NpgsqlDbType.Text,event_id);
                Parameter(command,"action",NpgsqlDbType.Text,body.Action);
                Parameter(command,"code",NpgsqlDbType.Text,body.Code?.ToLowerInvariant());
            }, ct);
    }

    private static async Task<IResult> Watch(WatchRequest body, HttpContext context, LefteriaDbContext db, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        var authorization = context.Request.Headers.Authorization;
        const string prefix = "MatchWatch ";
        if (authorization.Count != 1 || authorization[0] is not string header ||
            !header.StartsWith(prefix,StringComparison.Ordinal) || header.Length != prefix.Length + 64 ||
            !header[prefix.Length..].All(char.IsAsciiHexDigit)) return Results.Unauthorized();
        if (context.Request.Query.Count != 0 || body.Action is not ("read" or "confirm") ||
            (body.Action == "confirm" ? body.Version is not >0 || body.Step is not >0 : body.Version is not null || body.Step is not null))
            return Results.BadRequest();
        var secret = Convert.FromHexString(header[prefix.Length..]);
        try
        {
            return await Execute(db,"SELECT club.watch_rotation_clock(@secret,@action,@version,@step)::text", command => {
                Parameter(command,"secret",NpgsqlDbType.Bytea,secret);
                Parameter(command,"action",NpgsqlDbType.Text,body.Action);
                Parameter(command,"version",NpgsqlDbType.Integer,body.Version);
                Parameter(command,"step",NpgsqlDbType.Integer,body.Step);
            },ct);
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    internal static void Parameter(NpgsqlCommand command,string name,NpgsqlDbType type,object? value) =>
        command.Parameters.Add(name,type).Value=value??DBNull.Value;

    internal static async Task<IResult> Execute(LefteriaDbContext db,string sql,Action<NpgsqlCommand> bind,CancellationToken ct)
    {
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = new NpgsqlCommand(sql,(NpgsqlConnection)db.Database.GetDbConnection()){CommandTimeout=8};
                bind(command);
                return await command.ExecuteScalarAsync(ct) is string json ? Results.Content(json,"application/json") : Results.StatusCode(503);
            }
            finally { await db.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState is "42501" or "40001" or "23505" or "22023" or "55000")
        {
            return Results.StatusCode(e.SqlState switch {"42501"=>403,"40001" or "23505"=>409,"22023"=>422,_=>503});
        }
        catch(NpgsqlException) { return Results.StatusCode(503); }
    }
}
