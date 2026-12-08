using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.FanEngagement;

public sealed record FanPredictionCommand(string FixtureId, [property: JsonRequired] int HomeScore, [property: JsonRequired] int AwayScore);
public sealed record FanMatchVoteCommand(string PlayerId);
public sealed record FanScoreGuess(int HomeScore, int AwayScore);
public sealed record FanPredictionFixture(string FixtureId, string OrganizationId, string HomeTeam, string AwayTeam,
    string MatchDate, string? MatchTime, string? Venue, string? Competition, bool Locked, FanScoreGuess? MyPrediction);
public sealed record FanPredictionReceipt(bool Ok);
public sealed record FanPredictionStanding(int Rank, string Name, int Points, int Predictions, int Exacts);
public sealed record FanPredictionLeaderboard(FanPredictionStanding[] Leaderboard, int? MyRank);
public sealed record FanMatchCandidate(string Id, string Name);
public sealed record FanMatchWinner(string Id, string Name, int Votes);
public sealed record FanMatchBallot(string FixtureId, FanMatchCandidate[] Players, bool VotingOpen, DateTimeOffset? ClosesAt,
    string? MyVotePlayerId, int TotalVotes, FanMatchWinner? Winner);

public static class MobileFanMatchEndpoints
{
    public static IEndpointRouteBuilder MapMobileFanMatchEngagement(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/mobile").RequireAuthorization(IdentityServices.Policy).WithTags("Mobile fan engagement");
        group.MapGet("/predictions/upcoming", (string? fixture_id, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(http, db, ct, "upcoming", fixture_id)).WithName("GetUpcomingFanPredictions").Produces<FanPredictionFixture[]>().WithMobileErrors();
        group.MapGet("/predictions/leaderboard", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(http, db, ct, "leaderboard")).WithName("GetFanPredictionLeaderboard").Produces<FanPredictionLeaderboard>().WithMobileErrors();
        group.MapPost("/predictions", (FanPredictionCommand command, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(http, db, ct, "predict", command.FixtureId, command.HomeScore, command.AwayScore))
            .WithName("SaveFanPrediction").Produces<FanPredictionReceipt>().Produces<MobileAuthError>(409).WithMobileErrors();
        group.MapGet("/fixtures/{fixture_id}/mvp", (string fixture_id, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(http, db, ct, "ballot", fixture_id)).WithName("GetFanFixtureMvpBallot").Produces<FanMatchBallot>().WithMobileErrors();
        group.MapPost("/fixtures/{fixture_id}/mvp", (string fixture_id, FanMatchVoteCommand command, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
            Execute(http, db, ct, "vote", fixture_id, player: command.PlayerId))
            .WithName("SaveFanFixtureMvpVote").Produces<FanMatchBallot>().Produces<MobileAuthError>(409).WithMobileErrors();
        return endpoints;
    }

    private static Task<IResult> Execute(HttpContext http, LefteriaDbContext db, CancellationToken ct,
        string action, string? fixture = null, int? home = null, int? away = null, string? player = null) =>
        MobileIdentityEndpoints.Execute(async () =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var actor = MobilePrincipal.Read(http.User);
            if (actor.Role != MobileRole.Fan) throw Forbidden();
            var exactFixture = action == "upcoming" && http.Request.Query.Count == 1 &&
                http.Request.Query.TryGetValue("fixture_id", out var filter) && filter.Count == 1 && ValidId(fixture);
            if ((http.Request.Query.Count > 0 && !exactFixture) ||
                (action is "predict" or "vote" or "ballot" && !ValidId(fixture)) ||
                (action == "vote" && !ValidId(player)) ||
                (action == "predict" && (home is null or < 0 or > 20 || away is null or < 0 or > 20)))
                throw Invalid();
            try
            {
                await db.Database.OpenConnectionAsync(ct);
                try
                {
                    const string statement = """
                        SELECT club.fan_match_engagement(@sid,@generation,@actor,@phone,'fan',@expires,
                            @action,@fixture,@home,@away,@player)::text
                        """;
                    await using var query = new NpgsqlCommand(statement, (NpgsqlConnection)db.Database.GetDbConnection());
                    query.Parameters.AddWithValue("sid", actor.DeviceSessionId);
                    query.Parameters.AddWithValue("generation", actor.TrainingGeneration);
                    query.Parameters.AddWithValue("actor", actor.IdentityId);
                    query.Parameters.AddWithValue("phone", actor.NormalizedPhone);
                    query.Parameters.AddWithValue("expires", actor.ExpiresAt);
                    query.Parameters.AddWithValue("action", action);
                    query.Parameters.AddWithValue("fixture", NpgsqlDbType.Text, (object?)fixture ?? DBNull.Value);
                    query.Parameters.AddWithValue("home", NpgsqlDbType.Integer, (object?)home ?? DBNull.Value);
                    query.Parameters.AddWithValue("away", NpgsqlDbType.Integer, (object?)away ?? DBNull.Value);
                    query.Parameters.AddWithValue("player", NpgsqlDbType.Text, (object?)player ?? DBNull.Value);
                    var json = (string?)await query.ExecuteScalarAsync(ct) ?? throw Unavailable();
                    return JsonSerializer.Deserialize<JsonElement>(json);
                }
                finally { await db.Database.CloseConnectionAsync(); }
            }
            catch (PostgresException e) when (e.SqlState == "42501") { throw Forbidden(); }
            catch (PostgresException e) when (e.SqlState == "22023") { throw Invalid(); }
            catch (PostgresException e) when (e.SqlState == "P0002")
            {
                throw new MobileAuthException(MobileAuthFaultKind.NotFound, MobileAuthErrorCode.FixtureNotFound, "Ο αγώνας δεν βρέθηκε.");
            }
            catch (PostgresException e) when (e.SqlState == "55000")
            {
                throw new MobileAuthException(MobileAuthFaultKind.Conflict, MobileAuthErrorCode.FanMatchClosed,
                    action == "predict" ? "Οι προβλέψεις έχουν κλείσει." : "Η ψηφοφορία δεν είναι ανοικτή.");
            }
            catch (NpgsqlException) { throw Unavailable(); }
            catch (TimeoutException) { throw Unavailable(); }
        }, http);

    private static bool ValidId(string? value) => value is { Length: >= 1 and <= 128 } && value == value.Trim() && !value.Any(char.IsControl);
    private static MobileAuthException Invalid() => new(MobileAuthFaultKind.Validation, MobileAuthErrorCode.InvalidInput,
        "Ελέγξτε τα στοιχεία του αγώνα και την επιλογή σας.");
    private static MobileAuthException Forbidden() => new(MobileAuthFaultKind.Forbidden, MobileAuthErrorCode.RoleUnavailable,
        "Απαιτείται ενεργός λογαριασμός φιλάθλου.");
    private static MobileAuthException Unavailable() => new(MobileAuthFaultKind.ServiceUnavailable, MobileAuthErrorCode.FanMatchUnavailable,
        "Η υπηρεσία αγώνα δεν είναι διαθέσιμη αυτή τη στιγμή.");
}
