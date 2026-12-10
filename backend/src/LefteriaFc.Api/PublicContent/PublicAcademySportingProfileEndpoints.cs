using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Api.PublicContent;

public sealed record PublicAcademyOfficialTotals(
    long ObservedMatches, long VerifiedMatches, bool StatisticsIncomplete,
    long? Appearances, long? MinutesPlayed, long? Goals, long? Assists,
    decimal? AverageMinutes, long? HatTricks, long ClosedAwardMatches, long? PlayerOfTheGame);

public sealed record PublicAcademyOfficialSeason(string Id, string Name, PublicAcademyOfficialTotals Statistics);

public sealed record PublicAcademySportingProfile(
    string OrganizationId, string PlayerId, string Coverage,
    PublicAcademyOfficialTotals AllVerified, PublicAcademyOfficialSeason? CurrentSeason);

public static class PublicAcademySportingProfileEndpoints
{
    private static readonly JsonSerializerOptions ProjectionJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static IEndpointRouteBuilder MapPublicAcademySportingProfile(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/public/academy/player-statistics", async (
            string? player_id, HttpContext context, IConfiguration configuration, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
            var query = context.Request.Query;
            if (query.Count != 1 || query.Keys.Single() != "player_id"
                || !query.TryGetValue("player_id", out var selected) || selected.Count != 1
                || !ValidText(player_id, 128) || selected[0] != player_id)
                return Results.Json(new PublicContentError("Μη έγκυρο προφίλ.", "invalid_player_id"), statusCode: 400);

            // The dark route cannot contact the database unless this exact
            // configuration switch is explicitly enabled. The database has
            // an independent default-off release and per-player permission.
            if (!bool.TryParse(configuration["AcademySporting:PublicReadEnabled"], out var enabled) || !enabled)
                return Unavailable();

            try
            {
                var database = context.RequestServices.GetRequiredService<LefteriaDbContext>();
                var connectionString = database.Database.GetConnectionString();
                if (string.IsNullOrWhiteSpace(connectionString)) return Unavailable();
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(ct);
                await using var command = new NpgsqlCommand(
                    "SELECT public_content.read_academy_sporting_profile(@player)::text", connection)
                    { CommandTimeout = 3 };
                command.Parameters.AddWithValue("player", player_id!);
                var value = await command.ExecuteScalarAsync(ct);
                if (value is null or DBNull) return NotPublished();
                if (value is not string json || json.Length > 8192) return Unavailable();
                var result = JsonSerializer.Deserialize<PublicAcademySportingProfile>(json, ProjectionJson);
                if (!ValidProfile(result, player_id!)) return Unavailable();
                return Results.Ok(result);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable(); }
        }).AllowAnonymous().WithTags("Public website")
            .WithName("GetPublicAcademyPlayerStatistics")
            .WithDescription("Reads one currently authorized Academy player's verified native official-match aggregates only. Disabled by default.")
            .Produces<PublicAcademySportingProfile>(200)
            .Produces<PublicContentError>(400).Produces<PublicContentError>(404).Produces<PublicContentError>(503);
        return endpoints;
    }

    private static bool ValidText(string? value, int maxLength) =>
        value is { Length: > 0 } && value.Length <= maxLength
        && !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Any(char.IsControl);

    private static bool ValidProfile(PublicAcademySportingProfile? profile, string playerId)
    {
        if (profile is null || profile.OrganizationId != "lefteria_fc_academy"
            || profile.PlayerId != playerId || profile.Coverage != "verified_native_official_only"
            || !ValidTotals(profile.AllVerified)) return false;
        if (profile.CurrentSeason is not { } season) return true;
        return ValidText(season.Id, 128) && ValidText(season.Name, 100) && ValidTotals(season.Statistics)
            && season.Statistics.ObservedMatches <= profile.AllVerified.ObservedMatches
            && season.Statistics.VerifiedMatches <= profile.AllVerified.VerifiedMatches
            && season.Statistics.ClosedAwardMatches <= profile.AllVerified.ClosedAwardMatches;
    }

    private static bool ValidTotals(PublicAcademyOfficialTotals? t)
    {
        // Bound counts well below JavaScript's safe integer limit and
        // reject impossible or malformed values instead of displaying them.
        if (t is null || t.ObservedMatches is < 0 or > 1000000
            || t.VerifiedMatches < 0 || t.VerifiedMatches > t.ObservedMatches
            || t.ClosedAwardMatches < 0 || t.ClosedAwardMatches > t.ObservedMatches
            || t.StatisticsIncomplete != (t.VerifiedMatches == 0 || t.VerifiedMatches != t.ObservedMatches))
            return false;
        if (t.ClosedAwardMatches == 0 ? t.PlayerOfTheGame is not null
            : t.PlayerOfTheGame is not long awards || awards < 0 || awards > t.ClosedAwardMatches)
            return false;
        if (t.VerifiedMatches == 0)
            return t.Appearances is null && t.MinutesPlayed is null && t.Goals is null
                && t.Assists is null && t.AverageMinutes is null && t.HatTricks is null;
        if (t.Appearances is not long appearances || appearances < 0 || appearances > t.VerifiedMatches
            || t.MinutesPlayed is not long minutes || minutes < appearances || minutes > appearances * 180
            || t.Goals is not long goals || goals < 0 || goals > appearances * 50
            || t.Assists is not long assists || assists < 0 || assists > appearances * 50
            || t.HatTricks is not long hatTricks || hatTricks < 0 || hatTricks > appearances || hatTricks > goals / 3)
            return false;
        return appearances == 0 ? t.AverageMinutes is null
            : t.AverageMinutes == Math.Round((decimal)minutes / appearances, 1, MidpointRounding.AwayFromZero);
    }

    private static IResult NotPublished() => Results.Json(
        new PublicContentError("Τα στατιστικά δεν είναι δημοσιευμένα.", "public_academy_statistics_not_published"), statusCode: 404);
    private static IResult Unavailable() => Results.Json(
        new PublicContentError("Τα στατιστικά δεν είναι προσωρινά διαθέσιμα.", "public_academy_statistics_unavailable"), statusCode: 503);
}
