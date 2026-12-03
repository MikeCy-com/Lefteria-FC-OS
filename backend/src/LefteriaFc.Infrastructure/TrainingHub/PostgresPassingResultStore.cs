using System.Text.Json;
using LefteriaFc.Application.TrainingHub;
using LefteriaFc.Domain.Identity;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.TrainingHub;

// Construct only with dedicated verifier credentials, never the ordinary
// application or migration connection. This adapter is not registered in DI yet.
public sealed class PostgresPassingResultStore(NpgsqlDataSource verifierDataSource) : IPassingResultStore
{
    public async Task<PassingRunAuthority> ReadAuthorityAsync(MobileSession actor, PassingSubmissionTarget target,
        CancellationToken ct)
    {
        await using var connection = await verifierDataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT hub.read_training_passing_verifier_authority(@sid,@generation,@identity,@phone,@role,@expires,@assignment,@version,@run)::text",
            connection);
        BindActor(command, actor, target);
        using var doc = await ReadJsonAsync(command, ct);
        var result = doc.RootElement;
        if (!result.TryGetProperty("status", out var status) || status.GetString() != "issued")
            throw new UnauthorizedAccessException("Football IQ access denied.");
        if (!Shape(result, "status", "run_id", "scenario_version_id", "fingerprint", "definition", "title",
            "objective", "issued_at", "expires_at"))
            throw new InvalidOperationException("Invalid Football IQ authority.");
        return new(result.GetProperty("run_id").GetGuid(), result.GetProperty("scenario_version_id").GetGuid(),
            result.GetProperty("fingerprint").GetString() ?? "", result.GetProperty("definition").GetRawText(),
            result.GetProperty("issued_at").GetDateTimeOffset(), result.GetProperty("expires_at").GetDateTimeOffset());
    }

    public async Task<PassingSubmissionReceipt> RecordAsync(MobileSession actor, PassingSubmissionTarget target,
        VerifiedPassingReplay verified, CancellationToken ct)
    {
        if (target.RunId != verified.RunId) throw new ArgumentException("Invalid Football IQ result.");
        await using var connection = await verifierDataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT hub.record_training_passing_result(@sid,@generation,@identity,@phone,@role,@expires,@assignment,@version,@run,@scenario,@fingerprint,@digest,@rule,@ticks,@opportunities,@received,@intercepted,@decision,@execution)::text",
            connection);
        BindActor(command, actor, target);
        Add(command, "scenario", NpgsqlDbType.Uuid, verified.ScenarioVersionId);
        Add(command, "fingerprint", NpgsqlDbType.Text, verified.ScenarioFingerprint);
        Add(command, "digest", NpgsqlDbType.Text, verified.CommandDigest);
        Add(command, "rule", NpgsqlDbType.Integer, verified.RuleVersion);
        Add(command, "ticks", NpgsqlDbType.Integer, verified.Ticks);
        Add(command, "opportunities", NpgsqlDbType.Integer, verified.Opportunities);
        Add(command, "received", NpgsqlDbType.Integer, verified.Received);
        Add(command, "intercepted", NpgsqlDbType.Integer, verified.Intercepted);
        Add(command, "decision", NpgsqlDbType.Integer, verified.DecisionPoints);
        Add(command, "execution", NpgsqlDbType.Integer, verified.ExecutionPoints);
        using var doc = await ReadJsonAsync(command, ct);
        var r = doc.RootElement;
        if (!Shape(r, "status", "run_id", "rule_version", "ticks", "opportunities", "received", "intercepted",
            "decision_points", "execution_points", "completed_at") || r.GetProperty("status").GetString() != "completed")
            throw new InvalidOperationException("Invalid Football IQ confirmation.");
        return new(r.GetProperty("run_id").GetGuid(), r.GetProperty("rule_version").GetInt32(),
            r.GetProperty("ticks").GetInt32(), r.GetProperty("opportunities").GetInt32(),
            r.GetProperty("received").GetInt32(), r.GetProperty("intercepted").GetInt32(),
            r.GetProperty("decision_points").GetInt32(), r.GetProperty("execution_points").GetInt32(),
            r.GetProperty("completed_at").GetDateTimeOffset());
    }

    private static void BindActor(NpgsqlCommand c, MobileSession a, PassingSubmissionTarget t)
    {
        if (a.Role is not (MobileRole.Player or MobileRole.Fan) || a.TrainingGeneration <= 0)
            throw new UnauthorizedAccessException("Football IQ access denied.");
        Add(c, "sid", NpgsqlDbType.Uuid, a.DeviceSessionId);
        Add(c, "generation", NpgsqlDbType.Bigint, a.TrainingGeneration);
        Add(c, "identity", NpgsqlDbType.Uuid, a.IdentityId);
        Add(c, "phone", NpgsqlDbType.Text, a.NormalizedPhone);
        Add(c, "role", NpgsqlDbType.Text, a.Role == MobileRole.Player ? "player" : "fan");
        Add(c, "expires", NpgsqlDbType.TimestampTz, a.ExpiresAt.ToUniversalTime());
        Add(c, "assignment", NpgsqlDbType.Uuid, t.AssignmentId);
        Add(c, "version", NpgsqlDbType.Uuid, t.UnitVersionId);
        Add(c, "run", NpgsqlDbType.Uuid, t.RunId);
    }
    private static void Add(NpgsqlCommand c, string name, NpgsqlDbType type, object value)
        => c.Parameters.Add(name, type).Value = value;
    private static bool Shape(JsonElement e, params string[] keys) => e.ValueKind == JsonValueKind.Object &&
        e.EnumerateObject().Count() == keys.Length && keys.All(k => e.TryGetProperty(k, out _));

    private static async Task<JsonDocument> ReadJsonAsync(NpgsqlCommand c, CancellationToken ct)
    {
        c.CommandTimeout = 10;
        try
        {
            var raw = await c.ExecuteScalarAsync(ct) as string;
            if (string.IsNullOrEmpty(raw) || raw.Length > 20000)
                throw new InvalidOperationException("Invalid Football IQ database response.");
            return JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 12 });
        }
        catch (PostgresException e) when (e.SqlState == "42501")
        { throw new UnauthorizedAccessException("Football IQ access denied."); }
        catch (PostgresException e) when (e.SqlState is "22023" or "40001")
        { throw new ArgumentException("Invalid or conflicting Football IQ submission."); }
    }
}
