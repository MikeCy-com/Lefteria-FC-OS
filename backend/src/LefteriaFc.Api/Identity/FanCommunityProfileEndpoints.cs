using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FanCommunityEdit(int ExpectedVersion, string Handle, string DisplayName, string Bio, string City);
public sealed record FanCommunityOwner(string? Handle, string DisplayName, string Bio, string City,
    int Revision, bool HasCover, bool CanUseCover);

public static partial class MobileIdentityEndpoints
{
    private static readonly JsonSerializerOptions CommunityJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private static void MapFanCommunityProfile(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/mobile/fan-community/profile")
            .RequireAuthorization(IdentityServices.Policy).WithTags("Fan community profile");
        group.MapGet("", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
                Execute(() => FanProfileAsync(db, MobilePrincipal.Read(http.User), "read", null, null, null, ct), http))
            .WithName("ReadFanCommunityOwner").Produces<FanCommunityOwner>().WithMobileErrors();
        group.MapPut("", (FanCommunityEdit body, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
                Execute(() => FanProfileAsync(db, MobilePrincipal.Read(http.User), "save", body.ExpectedVersion, body, null, ct), http))
            .WithName("SaveFanCommunityOwner").Produces<FanCommunityOwner>().WithMobileErrors();
        group.MapGet("/cover", (HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
                ExecuteResult(async () => {
                    var value = await FanCommunityCommand(db, MobilePrincipal.Read(http.User), null, null, null, null, ct);
                    if (value is not byte[] image) return Results.NotFound();
                    http.Response.Headers.XContentTypeOptions = "nosniff";
                    http.Response.Headers.CacheControl = "private, no-store";
                    return Results.File(image, "image/jpeg");
                }, http))
            .WithName("ReadFanOwnerCover").Produces(200, contentType: "image/jpeg").WithMobileErrors();
        group.MapPost("/cover", (int version, HttpContext http, LefteriaDbContext db, IAvatarImageSanitizer sanitizer, CancellationToken ct) =>
                Execute(async () => {
                    var actor = MobilePrincipal.Read(http.User);
                    var current = await FanProfileAsync(db, actor, "read", null, null, null, ct);
                    if (!current.CanUseCover) throw CommunityDenied();
                    if (current.Revision != version) throw CommunityConflict();
                    return await WithFanImageAsync(http.Request, sanitizer, ct,
                        jpeg => FanProfileAsync(db, actor, "cover_set", version, null, jpeg, ct));
                }, http))
            .DisableAntiforgery().Accepts<MobileAvatarUploadBody>("multipart/form-data").WithName("SaveFanOwnerCover")
            .Produces<FanCommunityOwner>().Produces(413).WithMobileErrors();
        group.MapDelete("/cover", (int version, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
                Execute(() => FanProfileAsync(db, MobilePrincipal.Read(http.User), "cover_remove", version, null, null, ct), http))
            .WithName("RemoveFanOwnerCover").Produces<FanCommunityOwner>().WithMobileErrors();
    }

    private static async Task<T> WithFanImageAsync<T>(HttpRequest request, IAvatarImageSanitizer sanitizer,
        CancellationToken ct, Func<byte[],Task<T>> save)
    {
        var (bytes, type) = await ReadAvatarAsync(request, ct);
        try {
            if (type is not ("image/jpeg" or "image/png" or "image/webp") || bytes.AsSpan().StartsWith("GIF8"u8))
                throw InvalidAvatarForm();
            var image = sanitizer.Sanitize(bytes, type, ct);
            try { return await save(image.JpegBytes); }
            finally { CryptographicOperations.ZeroMemory(image.JpegBytes); }
        } finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static async Task<FanCommunityOwner> FanProfileAsync(LefteriaDbContext db, MobileSession actor,
        string operation, int? version, FanCommunityEdit? edit, byte[]? image, CancellationToken ct)
    {
        var value = await FanCommunityCommand(db, actor, operation, version, edit, image, ct);
        if (value is string json && JsonSerializer.Deserialize<FanCommunityOwner>(json, CommunityJson) is { } profile)
            return profile;
        throw CommunityUnavailable();
    }

    private static async Task<object?> FanCommunityCommand(LefteriaDbContext db, MobileSession actor,
        string? operation, int? version, FanCommunityEdit? edit, byte[]? image, CancellationToken ct)
    {
        if (actor.Role != MobileRole.Fan) throw CommunityDenied();
        try {
            await db.Database.OpenConnectionAsync(ct);
            try {
                const string actorParameters = "@sid,@generation,@id,@phone,@role,@expires";
                var sql = operation is null ? "SELECT club.read_fan_owner_cover(" + actorParameters + ")"
                    : "SELECT club.fan_community_owner(" + actorParameters + ",@action,@version,@handle,@display,@bio,@city,@image)::text";
                await using var cmd = new NpgsqlCommand(sql, (NpgsqlConnection)db.Database.GetDbConnection());
                cmd.Parameters.AddWithValue("sid", actor.DeviceSessionId);
                cmd.Parameters.AddWithValue("generation", actor.TrainingGeneration);
                cmd.Parameters.AddWithValue("id", actor.IdentityId);
                cmd.Parameters.AddWithValue("phone", actor.NormalizedPhone);
                cmd.Parameters.AddWithValue("role", "fan");
                cmd.Parameters.AddWithValue("expires", actor.ExpiresAt);
                if (operation is not null) {
                    cmd.Parameters.AddWithValue("action", operation);
                    cmd.Parameters.AddWithValue("version", NpgsqlDbType.Integer, (object?)version ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("handle", NpgsqlDbType.Text, (object?)edit?.Handle?.Trim().TrimStart('@').ToLowerInvariant() ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("display", NpgsqlDbType.Text, (object?)edit?.DisplayName?.Trim() ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("bio", NpgsqlDbType.Text, (object?)edit?.Bio?.Trim() ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("city", NpgsqlDbType.Text, (object?)edit?.City?.Trim() ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("image", NpgsqlDbType.Bytea, (object?)image ?? DBNull.Value);
                }
                return await cmd.ExecuteScalarAsync(ct);
            } finally { await db.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException ex) when (ex.SqlState == "42501") { throw CommunityDenied(); }
        catch (PostgresException ex) when (ex.SqlState is "23505" or "40001") { throw CommunityConflict(); }
        catch (PostgresException ex) when (ex.SqlState is "22023" or "23514") {
            throw new MobileAuthException(MobileAuthFaultKind.Validation, MobileAuthErrorCode.InvalidProfileField, "Invalid fan profile.");
        }
        catch (DbException) { throw CommunityUnavailable(); }
    }

    private static MobileAuthException CommunityDenied() => new(MobileAuthFaultKind.Forbidden,
        MobileAuthErrorCode.RoleUnavailable, "This fan account cannot perform this action.");
    private static MobileAuthException CommunityConflict() => new(MobileAuthFaultKind.Conflict,
        MobileAuthErrorCode.InvalidProfileField, "The profile changed or this handle is unavailable.");
    private static MobileAuthException CommunityUnavailable() => new(MobileAuthFaultKind.ServiceUnavailable,
        MobileAuthErrorCode.AccountUnavailable, "Fan profile storage is unavailable.");
}
