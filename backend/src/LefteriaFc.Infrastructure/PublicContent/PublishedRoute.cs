using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Infrastructure.PublicContent;

internal sealed class PublishedRoute
{
    public required string Id { get; init; }
    public required string Slug { get; init; }
    public required string[] Aliases { get; init; }

    public static Task<Dictionary<string, PublishedRoute>> ReadMatchesAsync(
        LefteriaDbContext database, string organizationId, CancellationToken token) =>
        database.Database.SqlQueryRaw<PublishedRoute>("""
            SELECT id AS "Id", slug AS "Slug", aliases AS "Aliases"
            FROM public_content.published_match_routes WHERE organization_id={0}
            """, organizationId).ToDictionaryAsync(row => row.Id, token);
}
