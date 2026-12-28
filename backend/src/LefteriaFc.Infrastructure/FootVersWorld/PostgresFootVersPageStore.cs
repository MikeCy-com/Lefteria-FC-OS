using System.Text.Json;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.FootVersWorld;

public sealed partial class PostgresFootVersWorldStore
{
    public Task<TResult> MemberAsync<TResult>(MobileSession session, string clubId, string operation,
        Guid? peer, object? change, CancellationToken ct) => Read<TResult>(async () =>
    {
        var body = change is null ? null : JsonSerializer.Serialize(change, change.GetType(), Json);
        return await db.Database.SqlQuery<string>($"""
            SELECT club.footvers_member_page({session.DeviceSessionId}, {session.TrainingGeneration},
                {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                {operation}, CAST({peer} AS uuid), CAST({body} AS jsonb))::text AS "Value"
            """).SingleAsync(ct);
    });

    public Task<TResult> OperatorAsync<TResult>(string digest, string clubId, bool finance, object? change,
        CancellationToken ct) => Read<TResult>(async () =>
    {
        await using var connection = await admin.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = finance
            ? "SELECT club.footvers_finance(@digest,@club,@change)::text"
            : "SELECT club.footvers_page_admin(@digest,@club,@change)::text";
        command.Parameters.AddWithValue("digest", digest);
        command.Parameters.AddWithValue("club", clubId);
        command.Parameters.Add("change", NpgsqlDbType.Jsonb).Value = change is null
            ? DBNull.Value : JsonSerializer.Serialize(change, change.GetType(), Json);
        return (string?)await command.ExecuteScalarAsync(ct) ??
            throw new FootVersWorldException(
                FootVersFailure.Unavailable);
    });
}
