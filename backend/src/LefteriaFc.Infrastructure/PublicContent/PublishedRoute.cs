using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Application.PublicContent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.PublicContent;

internal sealed class PublishedRoute
{
    public required string Id { get; init; }
    public required string Slug { get; init; }
    public required string[] Aliases { get; init; }

    public required string FixtureJson { get; init; }
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower };

    // Do not link a section fixture with conflicting publication facts
    // to the canonical route of its higher-priority source.
    public bool Matches(PublicFixture fixture)
    {
        var row=JsonSerializer.Deserialize<PublicFixture>(FixtureJson,Json);
        return row is not null && row.Id==fixture.Id && row.OrganizationId==fixture.OrganizationId &&
            row.HomeTeam==fixture.HomeTeam && row.AwayTeam==fixture.AwayTeam && row.MatchDate==fixture.MatchDate &&
            row.MatchTime==fixture.MatchTime && row.Status==fixture.Status && row.HomeScore==fixture.HomeScore &&
            row.AwayScore==fixture.AwayScore && row.TeamId==fixture.TeamId && row.AcademyGroupId==fixture.AcademyGroupId &&
            row.Venue==fixture.Venue && row.Competition==fixture.Competition;
    }

    public static async Task<Dictionary<string, PublishedRoute>> ReadMatchesAsync(
        LefteriaDbContext database, string organizationId, IEnumerable<string> ids, CancellationToken token)
    {
        var result = new Dictionary<string,PublishedRoute>(StringComparer.Ordinal);
        // The site supplies at most 50 IDs. The sections reader may already
        // project a longer archive; use small exact-key batches there.
        foreach (var batch in ids.Distinct(StringComparer.Ordinal).Chunk(512))
        {
            var routes = await database.Database.SqlQueryRaw<PublishedRoute>("""
                SELECT id AS "Id", slug AS "Slug", aliases AS "Aliases", fixture AS "FixtureJson"
                FROM public_content.read_published_match_routes(@owner,@fixture_ids)
                """,new NpgsqlParameter<string>("owner",organizationId),
                new NpgsqlParameter<string[]>("fixture_ids",batch)).ToArrayAsync(token);
            foreach (var route in routes) result.Add(route.Id,route);
        }
        return result;
    }
}
