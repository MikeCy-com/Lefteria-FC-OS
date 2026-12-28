using System.Data.Common;
using System.Text.Json;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.FootVersWorld;

public sealed partial class PostgresFootVersWorldStore(LefteriaDbContext db, WebAdminConnections admin)
    : IFootVersWorldStore, IFootVersPageStore
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public Task<TResult> FanAsync<TResult>(MobileSession session, string clubId, string action, object? request,
        CancellationToken ct) => Read<TResult>(async () =>
    {
        if (request is FootVersPresenceSample) throw new FootVersWorldException(FootVersFailure.Denied);
        var body = request is null ? "{}" : JsonSerializer.Serialize(request, request.GetType(), Json);
        // Older schemas lack the paid owner and delivery checks. Never serve that
        // snapshot in a mixed rollout. Preserve urgent revocation operations.
        var revocation = action is "stop" or "withdraw";
        return await db.Database.SqlQuery<string>($"""
            SELECT CASE WHEN {revocation} OR pg_catalog.to_regprocedure(
                'club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)') IS NOT NULL
              THEN club.footvers_world({session.DeviceSessionId}, {session.TrainingGeneration},
                {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                {action}, CAST({body} AS jsonb))::text ELSE 'null' END AS "Value"
            """).SingleAsync(ct);
    });

    public Task<TResult> StaffAsync<TResult>(string digest, string clubId, FootVersReviewRequest? review,
        CancellationToken ct) => Read<TResult>(async () =>
    {
        await using var connection = await admin.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT CASE WHEN @revocation OR pg_catalog.to_regprocedure(
                'club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)') IS NOT NULL
              THEN club.footvers_world_admin(@digest,@club,@review)::text ELSE 'null' END
            """;
        command.Parameters.AddWithValue("revocation", review?.Decision is "reject" or "revoke");
        command.Parameters.AddWithValue("digest", digest);
        command.Parameters.AddWithValue("club", clubId);
        command.Parameters.Add("review", NpgsqlDbType.Jsonb).Value = review is null
            ? DBNull.Value : JsonSerializer.Serialize(review, Json);
        return (string?)await command.ExecuteScalarAsync(ct) ?? throw new FootVersWorldException(FootVersFailure.Unavailable);
    });

    private static async Task<TResult> Read<TResult>(Func<Task<string>> operation)
    {
        try
        {
            return JsonSerializer.Deserialize<TResult>(await operation(), Json)
                ?? throw new FootVersWorldException(FootVersFailure.Unavailable);
        }
        catch (PostgresException e)
        {
            throw new FootVersWorldException(e.SqlState switch
            {
                "42501" => FootVersFailure.Denied,
                "40001" or "23505" or "40P01" => FootVersFailure.Conflict,
                "22023" or "22P02" or "23514" or "23502" => FootVersFailure.Invalid,
                "P0429" => FootVersFailure.Rate,
                _ => FootVersFailure.Unavailable
            });
        }
        catch (Exception e) when (e is DbException or TimeoutException or JsonException)
        {
            throw new FootVersWorldException(FootVersFailure.Unavailable);
        }
    }
}
