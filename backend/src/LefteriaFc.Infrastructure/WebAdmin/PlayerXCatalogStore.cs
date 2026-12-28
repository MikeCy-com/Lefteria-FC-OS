using System.Text.Json;
using LefteriaFc.Application.WebAdmin;
using Npgsql;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class PlayerXCatalogStore
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static async Task<PlayerXCatalogPage> SearchAsync(WebAdminConnections db, string digest,
        PlayerXCatalogSearch request, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT hub.playerx_catalog(@digest,@owner,@query,@state,@kind,@audience,@start)::text", connection);
            command.Parameters.AddWithValue("digest", digest);
            command.Parameters.AddWithValue("owner", request.OrganizationId);
            command.Parameters.AddWithValue("query", request.Q.Trim());
            command.Parameters.AddWithValue("state", request.Status);
            command.Parameters.AddWithValue("kind", request.Kind);
            command.Parameters.AddWithValue("audience", request.Audience);
            command.Parameters.AddWithValue("start", request.Offset);
            var raw = await command.ExecuteScalarAsync(ct) as string;
            var page = JsonSerializer.Deserialize<PlayerXCatalogPage>(raw ?? "", Json);
            if (page is null || page.OrganizationId != request.OrganizationId || page.Offset != request.Offset ||
                page.Items is not { Length: <= 20 } || page.Items.Any(i => i.OrganizationId != page.OrganizationId))
                throw new InvalidOperationException();
            return page;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        {
            throw new WebAdminException(403, "not_authorized", "School access is required.");
        }
        catch (Exception)
        {
            throw new WebAdminException(503, "playerx_catalog_unavailable", "School catalog is unavailable.");
        }
    }
}
