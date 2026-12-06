using System.Text.Json;
using LefteriaFc.Application.PublicContent;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.PublicContent;

public sealed class PostgresPublicLiveStatusReader(LefteriaDbContext database) : IPublicLiveStatusReader
{
    public async Task<PublicLiveStatusDocument> ReadAsync(CancellationToken ct)
    {
        var connectionString = database.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString)) throw Unavailable();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT club.read_public_first_team_live_match()::text", connection)
        { CommandTimeout = 5 };
        if (await command.ExecuteScalarAsync(ct) is not string json || json.Length > 8192) throw Unavailable();
        using var projection = JsonDocument.Parse(json);
        var root = projection.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out var state)
            || state.ValueKind != JsonValueKind.String) throw Unavailable();
        if (state.GetString() == "idle" && root.EnumerateObject().Count() == 1) return new(false);
        if (state.GetString() != "live" || root.EnumerateObject().Count() != 2
            || !root.TryGetProperty("fixture", out var fixture) || fixture.ValueKind != JsonValueKind.Object
            || fixture.EnumerateObject().Count() != 6) throw Unavailable();
        var id = RequiredText(fixture, "id", 45);
        if (!id.StartsWith("os-match-", StringComparison.Ordinal)
            || !Guid.TryParseExact(id.AsSpan(9), "D", out var draft) || draft == Guid.Empty
            || id != $"os-match-{draft:D}"
            || RequiredText(fixture, "team_type", 16) != "First Team") throw Unavailable();
        return new(true) { Fixture = new(id, RequiredText(fixture, "home_team", 200),
            RequiredText(fixture, "away_team", 200), Score(fixture, "home_score"), Score(fixture, "away_score"), "First Team") };
    }

    private static string RequiredText(JsonElement fixture, string property, int limit)
    {
        if (!fixture.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String
            || value.GetString() is not { } text || string.IsNullOrWhiteSpace(text) || text.Length > limit
            || text.Any(char.IsControl)) throw Unavailable();
        return text;
    }

    private static int Score(JsonElement fixture, string property)
    {
        if (!fixture.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var score) || score is < 0 or > 99) throw Unavailable();
        return score;
    }

    private static InvalidOperationException Unavailable() => new("Verified First Team live coverage is unavailable.");
}
