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

    // Existing OS callers retain their policies. In FootVers, the materialized
    // guard obtains a shared lock on the settings revision for this statement.
    // Owners can still delete posts, remove media and withdraw interactions.
    private static void GuardFootVers(NpgsqlCommand cmd, MobileSession actor, string? feature, Guid? post = null, long? number = null)
    {
        if (!actor.IsFootVers || feature is null) return;
        cmd.Parameters.AddWithValue("fvfeature", feature);
        cmd.Parameters.AddWithValue("fvpost", NpgsqlDbType.Uuid, (object?)post ?? DBNull.Value);
        cmd.Parameters.AddWithValue("fvactor", actor.IdentityId);
        cmd.Parameters.AddWithValue("fvnumber", NpgsqlDbType.Bigint, (object?)number ?? DBNull.Value);
        cmd.CommandText = "WITH allowed AS MATERIALIZED (SELECT club.footvers_require_feature(" +
            "@sid,@generation,@fvactor,@phone,@role,@expires,@fvfeature,@fvpost,@fvnumber) ok) " +
            cmd.CommandText + " FROM allowed WHERE ok";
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
                if (actor.IsFootVers)
                {
                    object? Field(string name) => fields.FirstOrDefault(x => x.Name == name).Value;
                    var action = Field("action") as string;
                    var feature = function switch
                    {
                        "club.fan_social_posts" when action == "story" => "stories",
                        "club.fan_social_posts" when action is "publication" or "write" or "image_set" => "content",
                        "club.enqueue_fan_video" => "content",
                        "club.fan_social_stories" or "club.fan_social_story" => "stories",
                        "club.fan_social_timeline" when Field("view") is "stories" => "stories",
                        "club.fan_social_media" => "media",
                        "club.fan_social_friends" => "messages",
                        "club.fan_social_message_source" => "source",
                        "club.fan_social_send_reference" => Field("kind") is "story" ? "story_reply" : "share",
                        "club.fan_social_distribution" when action is "repost" or "share" && Field("enabled") is true => "posts",
                        "club.fan_social_engagement" when action == "comment" || Field("liked") is true => "posts",
                        "club.fan_social_thread_reply" => "posts",
                        "club.fan_ad_feed" or "club.fan_ad_image" => "ads",
                        _ => null
                    };
                    GuardFootVers(cmd, actor, feature, Field("post") as Guid?, Field("number") as long?);
                }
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
