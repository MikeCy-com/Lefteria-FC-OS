using System.Security.Cryptography;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.ClubCalendar;

public static class TrainingClockEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ClockRequest(string Action, int? Version);
    private static bool Valid(ClockRequest request) => request.Action == "read" ? request.Version is null :
        request.Action is ("start" or "pause" or "resume" or "next" or "skip" or "finish") && request.Version is > 0;

    public static void MapTrainingClock(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/mobile/calendar/training/{event_id}/training-clock", MobileClock)
            .RequireAuthorization(IdentityServices.Policy).WithName("CoachTrainingClock").ExcludeFromDescription();
        app.MapPost("/api/mobile/calendar/training/{event_id}/training-watch", Pair)
            .RequireAuthorization(IdentityServices.Policy).WithName("PairCoachTrainingWatch").ExcludeFromDescription();
        app.MapPost("/api/watch/training-clock", Watch)
            .WithName("PairedCoachTrainingClock").ExcludeFromDescription();
    }

    private static Task<IResult> MobileClock(string event_id, ClockRequest body, HttpContext context,
        LefteriaDbContext db, MobileAuthService auth, CancellationToken ct) =>
        Mobile(event_id, context, db, auth, ct, Valid(body),
            "SELECT club.mobile_training_clock(@sid,@generation,@actor,@phone,'coach',@expires,@event,@action,@version)::text",
            command => BindAction(command, body));

    private static Task<IResult> Pair(string event_id, MatchRotationWatchEndpoints.PairRequest body, HttpContext context,
        LefteriaDbContext db, MobileAuthService auth, CancellationToken ct) =>
        Mobile(event_id, context, db, auth, ct, body.Action is ("status" or "pair" or "revoke") &&
            (body.Action == "pair" ? body.Code is { Length: 24 } && body.Code.All(char.IsAsciiHexDigit) : body.Code is null),
            "SELECT club.mobile_pair_training_watch(@sid,@generation,@actor,@phone,'coach',@expires,@event,@action,@code)::text",
            command => {
                command.Parameters.AddWithValue("action", body.Action);
                MatchRotationWatchEndpoints.Parameter(command, "code", NpgsqlDbType.Text, body.Code?.ToLowerInvariant());
            });

    private static async Task<IResult> Mobile(string eventId, HttpContext context, LefteriaDbContext db,
        MobileAuthService auth, CancellationToken ct, bool valid, string sql, Action<NpgsqlCommand> bind)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        if (!valid || eventId.Length is < 1 or > 128 || context.Request.Query.Count != 0)
            return Results.BadRequest();
        MobileSession actor;
        try
        {
            actor = MobilePrincipal.Read(context.User);
            if (actor.Role != MobileRole.Coach || actor.TrainingGeneration < 1 ||
                !(await auth.GetMeAsync(actor, ct)).CurrentRoleAvailable) return Results.StatusCode(403);
        }
        catch (MobileSessionAccessException) { return Results.Unauthorized(); }
        catch (MobileAuthException ex) { return Results.StatusCode(ex.Kind switch {
            MobileAuthFaultKind.Unauthorized => 401, MobileAuthFaultKind.Forbidden => 403, _ => 503 }); }
        return await MatchRotationWatchEndpoints.Execute(db, sql, command => {
            MatchRotationWatchEndpoints.Parameter(command, "sid", NpgsqlDbType.Uuid, actor.DeviceSessionId);
            MatchRotationWatchEndpoints.Parameter(command, "generation", NpgsqlDbType.Bigint, actor.TrainingGeneration);
            command.Parameters.AddWithValue("actor", actor.IdentityId);
            command.Parameters.AddWithValue("phone", actor.NormalizedPhone);
            command.Parameters.AddWithValue("expires", actor.ExpiresAt);
            command.Parameters.AddWithValue("event", eventId);
            bind(command);
        }, ct);
    }

    private static void BindAction(NpgsqlCommand command, ClockRequest body)
    {
        command.Parameters.AddWithValue("action", body.Action);
        MatchRotationWatchEndpoints.Parameter(command, "version", NpgsqlDbType.Integer, body.Version);
    }

    private static async Task<IResult> Watch(ClockRequest body, HttpContext context, LefteriaDbContext db, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        const string prefix = "TrainingWatch ";
        var authorization = context.Request.Headers.Authorization;
        if (authorization.Count != 1 || authorization[0] is not string header ||
            !header.StartsWith(prefix, StringComparison.Ordinal) || header.Length != prefix.Length + 64 ||
            !header[prefix.Length..].All(char.IsAsciiHexDigit)) return Results.Unauthorized();
        if (!Valid(body) || context.Request.Query.Count != 0) return Results.BadRequest();
        var secret = Convert.FromHexString(header[prefix.Length..]);
        try
        {
            return await MatchRotationWatchEndpoints.Execute(db,
                "SELECT club.watch_training_clock(@secret,@action,@version)::text", command => {
                    command.Parameters.AddWithValue("secret", NpgsqlDbType.Bytea, secret);
                    BindAction(command, body);
                }, ct);
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }
}
