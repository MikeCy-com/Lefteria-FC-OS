using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class PlayerXLearnerStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    public static Task<PlayerXLearnerPage> SearchAsync(WebAdminConnections db, string digest,
        PlayerXLearnerSearch query, CancellationToken ct) => ExecuteAsync<PlayerXLearnerPage>(db,
            "SELECT hub.search_playerx_learners($1,$2,$3,$4,$5,$6,$7)::text", ct,
            digest, query.OrganizationId, query.Status, query.Kind, query.Q, query.Offset!.Value, query.Limit!.Value);

    public static Task<PlayerXLearnerDetail> ReadAsync(WebAdminConnections db, string digest,
        string owner, Guid id, CancellationToken ct) => ExecuteAsync<PlayerXLearnerDetail>(db,
            "SELECT hub.read_playerx_learner($1,$2,$3)::text", ct, digest, owner, id);

    public static Task<PlayerXLearnerDetail> ChangeAsync(WebAdminConnections db, string digest,
        Guid id, PlayerXAccessChange change, CancellationToken ct) => ExecuteAsync<PlayerXLearnerDetail>(db,
            "SELECT hub.change_playerx_access($1,$2,$3,$4,$5,$6)::text", ct,
            digest, change.OrganizationId, id, change.Action, change.Reason, change.ExpectedRevision!.Value);

    private static async Task<T> ExecuteAsync<T>(WebAdminConnections db, string sql, CancellationToken ct,
        params object[] args) where T : class
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 10 };
            foreach (var value in args) command.Parameters.Add(new NpgsqlParameter { Value = value });
            var json = (string)(await command.ExecuteScalarAsync(ct) ?? throw new JsonException());
            return JsonSerializer.Deserialize<T>(json, Json) ?? throw new JsonException();
        }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { throw new WebAdminException(403, "not_authorized", "School access is required."); }
        catch (PostgresException ex) when (ex.SqlState == "P0002")
        { throw new WebAdminException(404, "learner_not_found", "Learner unavailable."); }
        catch (PostgresException ex) when (ex.SqlState is "40001" or "40P01")
        { throw new WebAdminException(409, "learner_access_conflict", "Refresh before saving."); }
        catch (Exception ex) when (ex is NpgsqlException or JsonException or TimeoutException)
        { throw new WebAdminException(503, "learners_unavailable", "School records unavailable."); }
    }
}
