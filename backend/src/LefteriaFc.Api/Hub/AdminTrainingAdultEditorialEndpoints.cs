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

public static class AdminTrainingAdultEditorialEndpoints
{
    internal const string Route = "/api/admin/hub/training-adult-editorial";
    internal const int RequestLimitBytes = 64 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IEndpointRouteBuilder MapAdminTrainingAdultEditorial(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, Execute)
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingAdultEditorial")
            .Produces(200).Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> Execute(WebAdminService auth, WebAdminConnections connections,
        IWebAdminSecrets secrets, IConfiguration configuration, HttpContext context, CancellationToken ct)
    {
        if (!string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            throw new WebAdminException(404, "training_adult_editorial_not_found", "Editorial route not found.");
        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, ct);
        if (session is null)
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role != "super_admin" || !AdminPermissions.Has(session.User.Role, "academy:write") ||
            !session.User.Organizations.Any(o => o.Id == "lefteria_fc_academy"))
            throw Denied();
        if (configuration["TrainingHub:AcademyAdultEditorialAdminEnabled"] != "true")
            throw new WebAdminException(503, "training_adult_editorial_disabled", "Adult editorial review is disabled.");

        var body = await ReadRequestAsync(context.Request, ct);
        try
        {
            await using var connection = await connections.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var command = new NpgsqlCommand("""
                SELECT hub.admin_manage_training_academy_adult_editorial(@digest,@operation,@revision,@approved,
                  @expected_digest,@title,@body,@accessible_text,@approval_reference,@attested)::text
                """, connection, transaction) { CommandTimeout = 10 };
            void Param(string name, NpgsqlDbType type, object? value) =>
                command.Parameters.Add(name, type).Value = value ?? DBNull.Value;
            Param("digest", NpgsqlDbType.Text, secrets.TokenDigest(cookie!));
            Param("operation", NpgsqlDbType.Text, body.Operation);
            Param("revision", NpgsqlDbType.Integer, body.ExpectedRevision);
            Param("approved", NpgsqlDbType.Boolean, body.ExpectedApproved);
            Param("expected_digest", NpgsqlDbType.Text, body.ExpectedDigest);
            Param("title", NpgsqlDbType.Text, body.Title);
            Param("body", NpgsqlDbType.Text, body.Body);
            Param("accessible_text", NpgsqlDbType.Text, body.AccessibleText);
            Param("approval_reference", NpgsqlDbType.Uuid, body.ApprovalReference);
            Param("attested", NpgsqlDbType.Boolean, body.Attested);
            var raw = await command.ExecuteScalarAsync(ct) as string;
            // Validate before committing so a malformed success cannot persist an immutable edit.
            var result = ValidateResult(raw, body);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (PostgresException error) when (error.SqlState is "42501" or "23505" or "40001" or "22023" or "55000")
        {
            throw error.SqlState switch
            {
                "42501" => Denied(),
                "23505" or "40001" => new WebAdminException(409, "training_adult_editorial_conflict", "The editorial revision has changed."),
                "22023" => InvalidInput(),
                _ => Unavailable()
            };
        }
        catch (NpgsqlException) { throw Unavailable(); }
    }

    private static async Task<EditorialRequest> ReadRequestAsync(HttpRequest request, CancellationToken ct)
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
            if (operation == "save_draft" && countProperties == 6 &&
                ReadRevision(value, "expected_revision", out var revision) && revision < int.MaxValue &&
                ReadBoolean(value, "expected_approved", out var approved) &&
                ReadEditorialText(value, "title", out var title) && ReadEditorialText(value, "body", out var body) &&
                ReadEditorialText(value, "accessible_text", out var accessible))
                return new(operation, revision, approved, Title: title, Body: body, AccessibleText: accessible);
            if (operation == "approve" && countProperties == 5 &&
                ReadRevision(value, "expected_revision", out revision) && revision > 0 &&
                ReadText(value, "expected_digest", out var digest) && IsDigest(digest) &&
                value.TryGetProperty("approval_reference", out var reference) && reference.ValueKind == JsonValueKind.String &&
                reference.TryGetGuid(out var approval) && approval != Guid.Empty &&
                ReadBoolean(value, "attested", out var attested) && attested)
                return new(operation, revision, ExpectedDigest: digest, ApprovalReference: approval, Attested: true);
            throw InvalidInput();
        }
        catch (JsonException) { throw InvalidInput(); }
        catch (DecoderFallbackException) { throw InvalidInput(); }
        catch (InvalidOperationException) { throw InvalidInput(); }
        catch (BadHttpRequestException e) when (e.StatusCode is 400 or 413) { throw InvalidInput(); }
    }

    private static IResult ValidateResult(string? raw, EditorialRequest request)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > RequestLimitBytes * 2) throw Unavailable();
        try
        {
            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 2 });
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 6 ||
                !ReadText(value, "status", out var status) || !ReadRevision(value, "revision", out var revision))
                throw Unavailable();
            if (status == "empty")
            {
                if (request.Operation != "inspect" || revision != 0 ||
                    !IsNull(value, "digest") || !IsNull(value, "title") ||
                    !IsNull(value, "body") || !IsNull(value, "accessible_text"))
                    throw Unavailable();
            }
            else
            {
                if (status is not ("draft" or "approved") || revision == 0 ||
                    !ReadText(value, "digest", out var digest) || !IsDigest(digest) ||
                    !ReadEditorialText(value, "title", out _) || !ReadEditorialText(value, "body", out _) ||
                    !ReadEditorialText(value, "accessible_text", out _))
                    throw Unavailable();
                if (request.Operation == "save_draft" &&
                        (status != "draft" || revision != request.ExpectedRevision + 1) ||
                    request.Operation == "approve" &&
                        (status != "approved" || revision != request.ExpectedRevision || digest != request.ExpectedDigest))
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

    private static bool ReadEditorialText(JsonElement value, string name, out string text) =>
        ReadText(value, name, out text) && !string.IsNullOrWhiteSpace(text);

    private static bool ReadRevision(JsonElement value, string name, out int revision)
    {
        revision = 0;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number &&
            item.TryGetInt32(out revision) && revision >= 0;
    }

    private static bool ReadBoolean(JsonElement value, string name, out bool flag)
    {
        flag = false;
        if (!value.TryGetProperty(name, out var item) || item.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        flag = item.GetBoolean();
        return true;
    }

    private static bool IsNull(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Null;

    private static bool IsDigest(string value) =>
        value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static WebAdminException InvalidInput() =>
        new(422, "training_adult_editorial_invalid", "Invalid editorial request.");

    private static WebAdminException Denied() =>
        new(403, "training_adult_editorial_denied", "Academy Super Admin required.");

    private static WebAdminException Unavailable() =>
        new(503, "training_adult_editorial_unavailable", "Adult editorial review is temporarily unavailable.");

    private sealed record EditorialRequest(string Operation, int? ExpectedRevision = null, bool? ExpectedApproved = null,
        string? ExpectedDigest = null, string? Title = null, string? Body = null, string? AccessibleText = null,
        Guid? ApprovalReference = null, bool? Attested = null);
}
