using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class PlayerXAgentStore
{
    private sealed record Snapshot(string OrganizationId, PlayerXAgent[] Agents);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static Task<IReadOnlyList<PlayerXAgent>> ReadAsync(WebAdminConnections db, string digest,
        string owner, CancellationToken ct) =>
        ExecuteAsync(db, digest, owner, "SELECT hub.read_playerx_agents(@digest,@owner)::text", null, ct);

    public static Task<IReadOnlyList<PlayerXAgent>> ConfigureAsync(WebAdminConnections db, string digest,
        string owner, string agent, PlayerXAgentSettings input, CancellationToken ct) =>
        ExecuteAsync(db, digest, owner, """
            SELECT hub.configure_playerx_agent(@digest,@owner,@agent,@expected,@enabled,@min,@max,@language)::text
            """, command =>
        {
            command.Parameters.AddWithValue("agent", agent);
            command.Parameters.AddWithValue("expected", input.ExpectedRevision);
            command.Parameters.AddWithValue("enabled", input.Enabled);
            command.Parameters.AddWithValue("min", input.AgeMin);
            command.Parameters.AddWithValue("max", input.AgeMax);
            command.Parameters.AddWithValue("language", input.Language);
        }, ct);

    public static Task<IReadOnlyList<PlayerXAgent>> RunAsync(WebAdminConnections db, string digest,
        string owner, string agent, long expected, CancellationToken ct) =>
        ExecuteAsync(db, digest, owner, "SELECT hub.run_playerx_agent(@digest,@owner,@agent,@expected,@brief)::text",
            command =>
            {
                command.Parameters.AddWithValue("agent", agent);
                command.Parameters.AddWithValue("expected", expected);
                command.Parameters.AddWithValue("brief", Guid.NewGuid());
            }, ct);

    private static async Task<IReadOnlyList<PlayerXAgent>> ExecuteAsync(WebAdminConnections db, string digest,
        string owner, string sql, Action<NpgsqlCommand>? bind, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("digest", digest);
            command.Parameters.AddWithValue("owner", owner);
            bind?.Invoke(command);
            var result = await command.ExecuteScalarAsync(ct) as string;
            var board = result is null ? null : JsonSerializer.Deserialize<Snapshot>(result, Json);
            if (board is null || board.OrganizationId != owner ||
                board.Agents.Length != (owner == "lefteria_fc_academy" ? 7 : 5) ||
                board.Agents.Select(x => x.Agent).Distinct().Count() != board.Agents.Length ||
                board.Agents.Any(x => !PlayerXAgentPolicy.Supports(owner, x.Agent) || x.Runs.Count > 5))
                throw new InvalidOperationException();
            return board.Agents;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { throw new WebAdminException(403, "not_authorized", "School access is required."); }
        catch (PostgresException ex) when (ex.SqlState == "22023")
        { throw new WebAdminException(422, "invalid_agent", "Check the school agent settings."); }
        catch (PostgresException ex) when (ex.SqlState is "40001" or "23505" or "55000")
        { throw new WebAdminException(409, "agent_conflict", "Refresh the agent before requesting a new draft."); }
        catch (Exception)
        { throw new WebAdminException(503, "agents_unavailable", "School agents are unavailable."); }
    }
}
