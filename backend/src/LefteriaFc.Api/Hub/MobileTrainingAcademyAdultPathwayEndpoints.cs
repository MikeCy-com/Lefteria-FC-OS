using System.Buffers.Binary;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class MobileTrainingAcademyAdultPathwayEndpoints
{
    private const string Route = "/api/mobile/hub/training-adult-pathway";

    public static IEndpointRouteBuilder MapMobileTrainingAcademyAdultPathway(this IEndpointRouteBuilder endpoints)
    {
        // The global mobile API policy applies private/no-store before routing errors or authentication.
        endpoints.MapGet(Route, ReadAsync)
            .RequireAuthorization(IdentityServices.Policy)
            .WithName("MobileTrainingAcademyAdultPathway")
            .Produces(200).Produces(400).Produces(401).Produces(403).Produces(404).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> ReadAsync(HttpContext context, LefteriaDbContext database,
        IConfiguration configuration, CancellationToken ct)
    {
        if (!HttpMethods.IsGet(context.Request.Method) ||
            !string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            return TypedResults.NotFound();

        MobileSession actor;
        try { actor = MobilePrincipal.Read(context.User); }
        catch (MobileAuthException) { return TypedResults.Unauthorized(); }
        if (actor.Role != MobileRole.Player || actor.TrainingGeneration <= 0)
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        if (configuration["TrainingHub:AcademyAdultPathwayReadEnabled"] != "true")
            return Unavailable();

        if (context.Request.QueryString.HasValue || context.Request.ContentLength is > 0 ||
            context.Request.Headers.ContainsKey("Transfer-Encoding") ||
            context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            return TypedResults.BadRequest();

        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                var connection = (NpgsqlConnection)database.Database.GetDbConnection();
                await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                await using var command = new NpgsqlCommand(
                    "SELECT hub.mobile_training_academy_adult_pathway(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    connection, transaction) { CommandTimeout = 10 };
                command.Parameters.Add("sid", NpgsqlDbType.Uuid).Value = actor.DeviceSessionId;
                command.Parameters.Add("generation", NpgsqlDbType.Bigint).Value = actor.TrainingGeneration;
                command.Parameters.Add("identity", NpgsqlDbType.Uuid).Value = actor.IdentityId;
                command.Parameters.Add("phone", NpgsqlDbType.Text).Value = actor.NormalizedPhone;
                command.Parameters.Add("role", NpgsqlDbType.Text).Value = "player";
                command.Parameters.Add("expires", NpgsqlDbType.TimestampTz).Value = actor.ExpiresAt.ToUniversalTime();
                if (await command.ExecuteScalarAsync(ct) is not string json || Project(json) is not { } lesson)
                    return Unavailable();
                await transaction.CommitAsync(ct);
                return TypedResults.Ok(new
                {
                    locale = lesson.Locale, revision = lesson.Revision, digest = lesson.Digest,
                    title = lesson.Title, body = lesson.Body, accessible_text = lesson.AccessibleText,
                });
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch (PostgresException e) when (e.SqlState is "42501" or "55000" or "40001")
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (NpgsqlException) { return Unavailable(); }
        catch (JsonException) { return Unavailable(); }
        catch (TimeoutException) { return Unavailable(); }
    }

    private static AdultLesson? Project(string json)
    {
        if (json.Length > 180_000) return null;
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 2 });
        var value = doc.RootElement;
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 6 ||
            ReadText(value, "locale", 2) != "el" ||
            !value.TryGetProperty("revision", out var rev) || rev.ValueKind != JsonValueKind.Number ||
            !rev.TryGetInt32(out var revision) || revision <= 0 ||
            ReadText(value, "digest", 64) is not { Length: 64 } digest ||
            !digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ||
            ReadText(value, "title", 160) is not { } title ||
            ReadText(value, "body", 10000) is not { } body ||
            ReadText(value, "accessible_text", 4000) is not { } accessibleText ||
            !MatchesEditorialDigest(digest, title, body, accessibleText))
            return null;

        return new("el", revision, digest, title, body, accessibleText);
    }

    private static bool MatchesEditorialDigest(string digest, params string[] fields)
    {
        // Exact immutable #887 editorial encoding: fixed domain tag, then
        // four-byte big-endian byte length and UTF-8 bytes for each field.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData("academy-adult-editorial:lefteria_fc_academy:el:v1"u8);
        Span<byte> length = stackalloc byte[sizeof(int)];
        foreach (var field in fields)
        {
            var bytes = Encoding.UTF8.GetBytes(field);
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }
        return string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), digest, StringComparison.Ordinal);
    }

    private static string? ReadText(JsonElement value, string name, int maximum)
    {
        if (!value.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.String)
            return null;
        string? text;
        try { text = item.GetString(); }
        catch (InvalidOperationException) { return null; }
        if (string.IsNullOrWhiteSpace(text) || text.Contains('\0')) return null;
        var count = 0;
        foreach (var rune in text.EnumerateRunes())
            if (++count > maximum) return null;
        return text;
    }

    private static IResult Unavailable() => TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);

    private sealed record AdultLesson(string Locale, int Revision, string Digest, string Title,
        string Body, string AccessibleText);
}
