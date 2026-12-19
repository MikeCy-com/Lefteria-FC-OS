using System.Data.Common;
using System.Text.Json;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

public static partial class MobileIdentityEndpoints
{
    private static Task<T> SocialPosts<T>(LefteriaDbContext db, MobileSession actor, string action,
        Guid? post = null, int? version = null, string? body = null, string? audience = null, int? slot = null,
        byte[]? image = null, string? view = null, int? offset = null, Guid? author = null, CancellationToken ct = default) =>
        SocialQuery<T>(db, actor, "club.fan_social_posts",
            [("action", NpgsqlDbType.Text, action), ("post", NpgsqlDbType.Uuid, post),
             ("version", NpgsqlDbType.Integer, version), ("body", NpgsqlDbType.Text, body),
             ("audience", NpgsqlDbType.Text, audience), ("slot", NpgsqlDbType.Integer, slot),
             ("image", NpgsqlDbType.Bytea, image), ("view", NpgsqlDbType.Text, view),
             ("offset", NpgsqlDbType.Integer, offset), ("author", NpgsqlDbType.Uuid, author)], ct);

    private static Task<T> SocialTargets<T>(LefteriaDbContext db, MobileSession actor, string action,
        string? kind = null, string? target = null, string? query = null, string? view = null,
        int? offset = null, bool? linked = null, CancellationToken ct = default) =>
        SocialQuery<T>(db, actor, "club.fan_social_targets",
            [("action", NpgsqlDbType.Text, action), ("kind", NpgsqlDbType.Text, kind), ("target", NpgsqlDbType.Text, target),
             ("query", NpgsqlDbType.Text, query), ("view", NpgsqlDbType.Text, view), ("offset", NpgsqlDbType.Integer, offset),
             ("linked", NpgsqlDbType.Boolean, linked)], ct);

    private static Task<T> SocialEngagement<T>(LefteriaDbContext db, MobileSession actor, string action,
        Guid post, Guid? comment = null, Guid? parent = null, string? body = null,
        bool? liked = null, int? offset = null, CancellationToken ct = default) =>
        SocialQuery<T>(db, actor, "club.fan_social_engagement",
            [("action", NpgsqlDbType.Text, action), ("post", NpgsqlDbType.Uuid, post), ("comment", NpgsqlDbType.Uuid, comment),
             ("parent", NpgsqlDbType.Uuid, parent), ("body", NpgsqlDbType.Text, body), ("liked", NpgsqlDbType.Boolean, liked),
             ("offset", NpgsqlDbType.Integer, offset)], ct);

    private static async Task<T> SocialQuery<T>(LefteriaDbContext db, MobileSession actor, string function,
        (string Name, NpgsqlDbType Type, object? Value)[] fields, CancellationToken ct)
    {
        var result = await SocialCommand(db, actor, function, fields, false, ct);
        if (result is null or DBNull) throw SocialNotFound();
        if (result is string json && JsonSerializer.Deserialize<T>(json, CommunityJson) is { } value) return value;
        throw CommunityUnavailable();
    }

    private static async Task<object?> SocialCommand(LefteriaDbContext db, MobileSession actor, string function,
        (string Name, NpgsqlDbType Type, object? Value)[] fields, bool binary, CancellationToken ct)
    {
        if (actor.Role != MobileRole.Fan) throw CommunityDenied();
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                // Function and parameter identifiers are fixed by the internal call sites; all user input is a bound value.
                var sql = "SELECT " + function + "(@sid,@generation,@actor,@phone,@role,@expires" +
                    (fields.Length == 0 ? "" : "," + string.Join(',', fields.Select(f => "@" + f.Name))) + ")" + (binary ? "" : "::text");
                await using var cmd = new NpgsqlCommand(sql, (NpgsqlConnection)db.Database.GetDbConnection());
                cmd.Parameters.AddWithValue("sid", actor.DeviceSessionId);
                cmd.Parameters.AddWithValue("generation", actor.TrainingGeneration);
                cmd.Parameters.AddWithValue("actor", actor.IdentityId);
                cmd.Parameters.AddWithValue("phone", actor.NormalizedPhone);
                cmd.Parameters.AddWithValue("role", "fan");
                cmd.Parameters.AddWithValue("expires", actor.ExpiresAt);
                foreach (var f in fields) cmd.Parameters.AddWithValue(f.Name, f.Type, f.Value ?? DBNull.Value);
                return await cmd.ExecuteScalarAsync(ct);
            }
            finally { await db.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState == "42501") { throw CommunityDenied(); }
        catch (PostgresException e) when (e.SqlState is "23505" or "40001") { throw SocialConflict(); }
        catch (PostgresException e) when (e.SqlState is "P0429" or "54000")
        { throw new MobileAuthException(MobileAuthFaultKind.TooManyRequests, MobileAuthErrorCode.RateLimited, "The community limit has been reached. Try again later."); }
        catch (PostgresException e) when (e.SqlState is "23514" or "22023" or "22P02") { throw SocialInvalid(); }
        catch (DbException) { throw CommunityUnavailable(); }
    }

    private static MobileAuthException SocialInvalid() => new(MobileAuthFaultKind.Validation,
        MobileAuthErrorCode.InvalidInput, "Check the post, audience, media and current version.");
    private static MobileAuthException SocialNotFound() => new(MobileAuthFaultKind.NotFound,
        MobileAuthErrorCode.AccountNotFound, "This community item is unavailable.");
    private static MobileAuthException SocialConflict() => new(MobileAuthFaultKind.Conflict,
        MobileAuthErrorCode.InvalidInput, "This item changed. Reload the latest version before trying again.");
}
