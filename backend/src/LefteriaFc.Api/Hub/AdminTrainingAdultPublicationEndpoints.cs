using System.Data;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingAdultPublicationEndpoints
{
    internal const string Route = "/api/admin/hub/training-adult-publication";
    internal const int RequestLimitBytes = 16 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IEndpointRouteBuilder MapAdminTrainingAdultPublication(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, Execute)
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingAdultPublication")
            .Produces(200).Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> Execute(WebAdminService auth, WebAdminConnections connections,
        IWebAdminSecrets secrets, IConfiguration configuration, HttpContext context, CancellationToken ct)
    {
        if (!string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            throw new WebAdminException(404, "training_adult_publication_not_found", "Publication route not found.");
        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, ct);
        if (session is null)
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role != "super_admin" || !AdminPermissions.Has(session.User.Role, "academy:write") ||
            !session.User.Organizations.Any(o => o.Id == "lefteria_fc_academy"))
            throw Denied();
        var body = await ReadRequestAsync(context.Request, ct);
        if (body.Operation == "publish" && configuration["TrainingHub:AcademyAdultEditorialPublishEnabled"] != "true")
            throw new WebAdminException(503, "training_adult_publication_disabled", "Adult publication is disabled.");
        try
        {
            await using var connection = await connections.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var command = new NpgsqlCommand("""
                SELECT hub.admin_manage_training_academy_adult_publication(
                    @digest,@operation,@expected_sequence,@revision,@revision_digest)::text
                """, connection, transaction) { CommandTimeout = 10 };
            void Param(string name, NpgsqlDbType type, object? value) =>
                command.Parameters.Add(name, type).Value = value ?? DBNull.Value;
            Param("digest", NpgsqlDbType.Text, secrets.TokenDigest(cookie!));
            Param("operation", NpgsqlDbType.Text, body.Operation);
            Param("expected_sequence", NpgsqlDbType.Integer, body.ExpectedSequence);
            Param("revision", NpgsqlDbType.Integer, body.Revision);
            Param("revision_digest", NpgsqlDbType.Text, body.Digest);
            var raw = await command.ExecuteScalarAsync(ct) as string;
            // Validate before committing so a malformed success cannot persist a publication change.
            var result = ValidateResult(raw, body);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (PostgresException error) when (error.SqlState is "42501" or "23505" or "40001" or "22023" or "55000")
        {
            throw error.SqlState switch
            {
                "42501" => Denied(),
                "23505" or "40001" => new WebAdminException(409, "training_adult_publication_conflict", "The publication or editorial revision has changed."),
                "22023" => InvalidInput(),
                _ => Unavailable()
            };
        }
        catch (NpgsqlException) { throw Unavailable(); }
    }

    private static async Task<PublicationRequest> ReadRequestAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.QueryString.HasValue || !request.HasJsonContentType() ||
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var media) ||
            (media.CharSet is { } charset &&
                !string.Equals(charset.Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase)) ||
            request.ContentLength is > RequestLimitBytes)
            throw InvalidInput();

        // The global origin guard already bounds and buffers writes. Keep an
        // independent byte ceiling and require UTF-8 even for chunked bodies.
        var buffer = new byte[RequestLimitBytes + 1];
        var total = 0;
        try
        {
            while (total < buffer.Length)
            {
                var count = await request.Body.ReadAsync(buffer.AsMemory(total), ct);
                if (count == 0) break;
                total += count;
            }
            if (total == 0 || total > RequestLimitBytes) throw InvalidInput();
            using var document = JsonDocument.Parse(StrictUtf8.GetString(buffer, 0, total),
                new JsonDocumentOptions { MaxDepth = 2 });
            var value = document.RootElement;
            if (value.ValueKind != JsonValueKind.Object || !ReadText(value, "operation", out var operation))
                throw InvalidInput();

            var countProperties = value.EnumerateObject().Count();
            // The required set plus its exact property count also excludes
            // duplicates, alternate casing, and explicit unknown/null fields.
            if (operation == "inspect" && countProperties == 1) return new(operation);
            if (operation is ("publish" or "withdraw") && countProperties == 4 &&
                ReadNonnegativeInt(value, "expected_sequence", out var sequence) &&
                ReadNonnegativeInt(value, "revision", out var revision) && revision > 0 &&
                ReadText(value, "digest", out var digest) && IsDigest(digest))
                return new(operation, sequence, revision, digest);
            throw InvalidInput();
        }
        catch (JsonException) { throw InvalidInput(); }
        catch (DecoderFallbackException) { throw InvalidInput(); }
        catch (InvalidOperationException) { throw InvalidInput(); }
        catch (BadHttpRequestException e) when (e.StatusCode is 400 or 413) { throw InvalidInput(); }
    }

    private static IResult ValidateResult(string? raw, PublicationRequest request)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 512) throw Unavailable();
        try
        {
            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 2 });
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 4 ||
                !ReadText(value, "status", out var status) || !ReadNonnegativeInt(value, "sequence", out var sequence))
                throw Unavailable();
            if (status == "unpublished")
            {
                if (request.Operation != "inspect" || sequence != 0 ||
                    !IsNull(value, "revision") || !IsNull(value, "digest"))
                    throw Unavailable();
            }
            else
            {
                if (status is not ("published" or "withdrawn") || sequence == 0 ||
                    !ReadNonnegativeInt(value, "revision", out var revision) || revision == 0 ||
                    !ReadText(value, "digest", out var digest) || !IsDigest(digest))
                    throw Unavailable();
                if (request.Operation != "inspect" &&
                    (status != (request.Operation == "publish" ? "published" : "withdrawn") ||
                     sequence != (long)request.ExpectedSequence!.Value + 1 ||
                     revision != request.Revision || digest != request.Digest))
                    throw Unavailable();
            }
            return Results.Content(raw, "application/json", StrictUtf8);
        }
        catch (JsonException) { throw Unavailable(); }
        catch (InvalidOperationException) { throw Unavailable(); }
    }

    private static bool ReadText(JsonElement value, string name, out string text)
    {
        text = "";
        if (!value.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.String) return false;
        text = item.GetString()!;
        return !text.Contains('\0');
    }

    private static bool ReadNonnegativeInt(JsonElement value, string name, out int number)
    {
        number = 0;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number &&
            item.TryGetInt32(out number) && number >= 0;
    }

    private static bool IsNull(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Null;

    private static bool IsDigest(string value) =>
        value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static WebAdminException InvalidInput() =>
        new(422, "training_adult_publication_invalid", "Invalid publication request.");

    private static WebAdminException Denied() =>
        new(403, "training_adult_publication_denied", "Academy Super Admin required.");

    private static WebAdminException Unavailable() =>
        new(503, "training_adult_publication_unavailable", "Adult publication is temporarily unavailable.");

    private sealed record PublicationRequest(string Operation, int? ExpectedSequence = null,
        int? Revision = null, string? Digest = null);
}
