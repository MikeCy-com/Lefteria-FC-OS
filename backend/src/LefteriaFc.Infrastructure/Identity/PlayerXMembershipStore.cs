using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.Identity;

public static class PlayerXMembershipStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private static void Add(NpgsqlCommand sql, string name, NpgsqlDbType type, object? value) =>
        sql.Parameters.Add(name, type).Value = value ?? DBNull.Value;

    private static async Task<T> Read<T>(NpgsqlCommand sql, CancellationToken ct) where T : class =>
        await sql.ExecuteScalarAsync(ct) is string json
            ? JsonSerializer.Deserialize<T>(json, Json) ?? throw new JsonException()
            : throw new JsonException();

    public static async Task<PlayerXMemberCenter> MemberAsync(LefteriaDbContext db, string audience, byte[] token,
        bool delivery, PlayerXMemberCommand? input, CancellationToken ct)
    {
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var sql = new NpgsqlCommand("""
                    SELECT hub.playerx_membership(@audience,@token,@delivery,@action,@id,@offer,@version,@price,@through)::text
                    """, (NpgsqlConnection)db.Database.GetDbConnection()) { CommandTimeout = 10 };
                sql.Parameters.AddWithValue("audience", audience);
                sql.Parameters.AddWithValue("token", token);
                sql.Parameters.AddWithValue("delivery", delivery);
                sql.Parameters.AddWithValue("action", input?.Action ?? "read");
                Add(sql, "id", NpgsqlDbType.Uuid, input?.Id);
                Add(sql, "offer", NpgsqlDbType.Uuid, input?.OfferId);
                Add(sql, "version", NpgsqlDbType.Integer, input?.Version);
                Add(sql, "price", NpgsqlDbType.Bigint, input?.PriceCents);
                Add(sql, "through", NpgsqlDbType.Bigint, input?.Through);
                return await Read<PlayerXMemberCenter>(sql, ct);
            }
            finally { await db.Database.CloseConnectionAsync(); }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501") { throw PlayerXRegistration.Denied(); }
        catch (PostgresException ex) when (ex.SqlState == "40001")
        {
            throw new MobileAuthException(MobileAuthFaultKind.Conflict, MobileAuthErrorCode.InvalidInput,
                "The plan or request has changed. Check its current status.");
        }
        catch (Exception) { throw PlayerXRegistration.Unavailable(); }
    }

    public static async Task<PlayerXPlanBoard> StaffAsync(WebAdminConnections db, string digest,
        bool delivery, PlayerXPlanCommand? input, CancellationToken ct)
    {
        try
        {
            await using var connection = await db.OpenAsync(ct);
            await using var sql = new NpgsqlCommand("""
                SELECT hub.admin_playerx_membership(@digest,@action,@revision,@id,@label,@price,@delivery)::text
                """, connection) { CommandTimeout = 10 };
            sql.Parameters.AddWithValue("digest", digest);
            sql.Parameters.AddWithValue("delivery", delivery);
            sql.Parameters.AddWithValue("action", input?.Action ?? "read");
            Add(sql, "revision", NpgsqlDbType.Integer, input?.Revision);
            Add(sql, "id", NpgsqlDbType.Uuid, input?.Id);
            Add(sql, "label", NpgsqlDbType.Text, input?.Label);
            Add(sql, "price", NpgsqlDbType.Bigint, input?.PriceCents);
            return await Read<PlayerXPlanBoard>(sql, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (PostgresException ex) when (ex.SqlState == "42501")
        { throw new WebAdminException(403, "not_authorized", "Academy administration required."); }
        catch (PostgresException ex) when (ex.SqlState == "22023")
        { throw new WebAdminException(400, "invalid_offer", "Check the plan and the current price."); }
        catch (PostgresException ex) when (ex.SqlState == "40001")
        { throw new WebAdminException(409, "membership_changed", "Reload the plan or request."); }
        catch (Exception)
        { throw new WebAdminException(503, "membership_unavailable", "Membership service unavailable."); }
    }
}
