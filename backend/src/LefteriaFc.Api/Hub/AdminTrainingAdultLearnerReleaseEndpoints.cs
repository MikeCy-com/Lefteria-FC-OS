using System.Data;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingAdultLearnerReleaseEndpoints
{
    internal const string Route = "/api/admin/hub/training-adult-learner-release";
    private const int RequestLimitBytes = 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IEndpointRouteBuilder MapAdminTrainingAdultLearnerRelease(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, Execute)
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingAdultLearnerRelease")
            .Produces(200).Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> Execute(WebAdminService auth, WebAdminConnections connections,
        IWebAdminSecrets secrets, IConfiguration configuration, HttpContext context, CancellationToken ct)
    {
        if (!string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            throw new WebAdminException(404, "training_adult_learner_release_not_found", "Release route not found.");
        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, ct);
        if (session is null)
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role != "super_admin" || !AdminPermissions.Has(session.User.Role, "academy:write") ||
            !session.User.Organizations.Any(o => o.Id == "lefteria_fc_academy"))
            throw Denied();
        if (configuration["TrainingHub:AcademyAdultLearnerReleaseAdminEnabled"] != "true")
            throw Disabled();

        var body = await ReadRequestAsync(context.Request, ct);
        if (body.Operation == "enable" && configuration["TrainingHub:AcademyAdultLearnerReleaseEnableEnabled"] != "true")
            throw Disabled();

        try
        {
            await using var connection = await connections.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var command = new NpgsqlCommand("""
                SELECT hub.admin_manage_training_academy_adult_learner_release(
                    @session_digest,@operation,@expected_sequence,@publication_sequence,
                    @revision,@revision_digest,@approval_reference,@attested)::text
                """, connection, transaction) { CommandTimeout = 10 };
            void Param(string name, NpgsqlDbType type, object? value) =>
                command.Parameters.Add(name, type).Value = value ?? DBNull.Value;
            Param("session_digest", NpgsqlDbType.Text, secrets.TokenDigest(cookie!));
            Param("operation", NpgsqlDbType.Text, body.Operation);
            Param("expected_sequence", NpgsqlDbType.Integer, body.ExpectedSequence);
            Param("publication_sequence", NpgsqlDbType.Integer, body.PublicationSequence);
            Param("revision", NpgsqlDbType.Integer, body.Revision);
            Param("revision_digest", NpgsqlDbType.Text, body.Digest);
            Param("approval_reference", NpgsqlDbType.Uuid, body.ApprovalReference);
            Param("attested", NpgsqlDbType.Boolean, body.Operation == "enable" ? true : null);
            // Validate and reconstruct private metadata before committing any change.
            var result = ValidateResult(await command.ExecuteScalarAsync(ct) as string, body);
            await transaction.CommitAsync(ct);
            return Results.Json(result);
        }
        catch (PostgresException error) when (error.SqlState is "42501" or "23505" or "40001" or "22023")
        {
            throw error.SqlState switch
            {
                "42501" => Denied(),
                "23505" or "40001" => new WebAdminException(409, "training_adult_learner_release_conflict",
                    "The review or release state has changed."),
                _ => InvalidInput()
            };
        }
        catch (NpgsqlException) { throw Unavailable(); }
    }

    private static async Task<ReleaseRequest> ReadRequestAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.QueryString.HasValue || !MediaTypeHeaderValue.TryParse(request.ContentType, out var media) ||
            !string.Equals(media.MediaType, "application/json", StringComparison.OrdinalIgnoreCase) ||
            (media.CharSet is { } charset &&
                !string.Equals(charset.Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase)) ||
            request.ContentLength is > RequestLimitBytes)
            throw InvalidInput();
        var buffer = new byte[RequestLimitBytes + 1];
        var length = 0;
        try
        {
            while (length < buffer.Length)
            {
                var count = await request.Body.ReadAsync(buffer.AsMemory(length), ct);
                if (count == 0) break;
                length += count;
            }
            if (length == 0 || length > RequestLimitBytes) throw InvalidInput();
            using var document = JsonDocument.Parse(StrictUtf8.GetString(buffer, 0, length),
                new JsonDocumentOptions { MaxDepth = 2 });
            var value = document.RootElement;
            if (value.ValueKind != JsonValueKind.Object || !ReadText(value, "operation", out var operation))
                throw InvalidInput();
            var countProperties = value.EnumerateObject().Count();
            if (operation == "inspect" && countProperties == 1) return new(operation);
            if (operation is not ("enable" or "disable") ||
                countProperties != (operation == "enable" ? 7 : 5) ||
                !ReadInt(value, "expected_sequence", out var sequence) || sequence == int.MaxValue ||
                !ReadInt(value, "publication_sequence", out var publicationSequence) || publicationSequence == 0 ||
                !ReadInt(value, "revision", out var revision) || revision == 0 ||
                !ReadText(value, "digest", out var digest) || !IsDigest(digest))
                throw InvalidInput();
            if (operation == "disable") return new(operation, sequence, publicationSequence, revision, digest);
            if (!ReadText(value, "approval_reference", out var reference) ||
                !Guid.TryParseExact(reference, "D", out var parsed) || parsed == Guid.Empty ||
                !string.Equals(parsed.ToString("D"), reference, StringComparison.Ordinal) ||
                !value.TryGetProperty("attested", out var attested) || attested.ValueKind != JsonValueKind.True)
                throw InvalidInput();
            return new(operation, sequence, publicationSequence, revision, digest, parsed);
        }
        catch (JsonException) { throw InvalidInput(); }
        catch (DecoderFallbackException) { throw InvalidInput(); }
        catch (InvalidOperationException) { throw InvalidInput(); }
        catch (BadHttpRequestException e) when (e.StatusCode is 400 or 413) { throw InvalidInput(); }
    }

    private static ReleaseResult ValidateResult(string? raw, ReleaseRequest request)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 768) throw Unavailable();
        try
        {
            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 3 });
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 3 ||
                !ReadInt(value, "sequence", out var sequence) ||
                !value.TryGetProperty("publication", out var publicationValue) ||
                !value.TryGetProperty("release", out var releaseValue))
                throw Unavailable();
            PublicationMetadata? publication = null;
            if (publicationValue.ValueKind != JsonValueKind.Null)
            {
                var (headSequence, revision, digest) = Metadata(publicationValue);
                if (!ReadText(publicationValue, "state", out var state) || state is not ("published" or "withdrawn"))
                    throw Unavailable();
                publication = new(state, headSequence, revision, digest);
            }
            ReleaseMetadata? release = null;
            if (releaseValue.ValueKind != JsonValueKind.Null)
            {
                var (releaseSequence, revision, digest) = Metadata(releaseValue);
                if (!releaseValue.TryGetProperty("enabled", out var enabled) ||
                    enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    publication is null || releaseSequence > publication.Sequence ||
                    (releaseSequence == publication.Sequence &&
                        (publication.State != "published" || revision != publication.Revision || digest != publication.Digest)))
                    throw Unavailable();
                release = new(enabled.GetBoolean(), releaseSequence, revision, digest);
            }
            if ((sequence != 0 && release is null) ||
                (request.Operation != "inspect" &&
                    (sequence != (long)request.ExpectedSequence!.Value + 1 || release is null ||
                        release.Sequence != request.PublicationSequence || release.Revision != request.Revision ||
                        release.Digest != request.Digest || release.Enabled != (request.Operation == "enable") ||
                        (request.Operation == "enable" && (publication is null || publication.Sequence != release.Sequence)))))
                throw Unavailable();
            return new(sequence, publication, release);
        }
        catch (JsonException) { throw Unavailable(); }
        catch (InvalidOperationException) { throw Unavailable(); }
    }

    private static (int Sequence, int Revision, string Digest) Metadata(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 4 ||
            !ReadInt(value, "sequence", out var sequence) || sequence == 0 ||
            !ReadInt(value, "revision", out var revision) || revision == 0 ||
            !ReadText(value, "digest", out var digest) || !IsDigest(digest))
            throw Unavailable();
        return (sequence, revision, digest);
    }

    private static bool ReadInt(JsonElement value, string name, out int number)
    {
        number = 0;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number &&
            item.TryGetInt32(out number) && number >= 0;
    }

    private static bool ReadText(JsonElement value, string name, out string text)
    {
        text = "";
        if (!value.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.String) return false;
        text = item.GetString()!;
        return !text.Contains('\0');
    }

    private static bool IsDigest(string value) =>
        value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static WebAdminException InvalidInput() =>
        new(422, "training_adult_learner_release_invalid", "Invalid learner release request.");
    private static WebAdminException Denied() =>
        new(403, "training_adult_learner_release_denied", "Academy Super Admin required.");
    private static WebAdminException Unavailable() =>
        new(503, "training_adult_learner_release_unavailable", "Adult learner release is temporarily unavailable.");
    private static WebAdminException Disabled() =>
        new(503, "training_adult_learner_release_disabled", "Adult learner release control is disabled.");

    private sealed record ReleaseRequest(string Operation, int? ExpectedSequence = null,
        int? PublicationSequence = null, int? Revision = null, string? Digest = null, Guid? ApprovalReference = null);
    private sealed record ReleaseResult(
        [property: JsonPropertyName("sequence")] int Sequence,
        [property: JsonPropertyName("publication")] PublicationMetadata? Publication,
        [property: JsonPropertyName("release")] ReleaseMetadata? Release);
    private sealed record PublicationMetadata(
        [property: JsonPropertyName("state")] string State,
        [property: JsonPropertyName("sequence")] int Sequence,
        [property: JsonPropertyName("revision")] int Revision,
        [property: JsonPropertyName("digest")] string Digest);
    private sealed record ReleaseMetadata(
        [property: JsonPropertyName("enabled")] bool Enabled,
        [property: JsonPropertyName("sequence")] int Sequence,
        [property: JsonPropertyName("revision")] int Revision,
        [property: JsonPropertyName("digest")] string Digest);
}
