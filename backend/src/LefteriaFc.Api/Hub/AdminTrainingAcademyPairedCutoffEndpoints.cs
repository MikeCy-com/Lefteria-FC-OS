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

public static class AdminTrainingAcademyPairedCutoffEndpoints
{
    internal const string Route = "/api/admin/hub/training-academy-paired-cutoff";
    private const int RequestLimitBytes = 4096;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static IEndpointRouteBuilder MapAdminTrainingAcademyPairedCutoff(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, Execute)
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingAcademyPairedCutoff")
            .Produces(200).Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503)
            .ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> Execute(WebAdminService auth, WebAdminConnections connections,
        IWebAdminSecrets secrets, IConfiguration configuration, HttpContext context, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        if (!string.Equals(context.Request.Path.Value, Route, StringComparison.Ordinal))
            throw new WebAdminException(404, "training_academy_cutoff_not_found", "Route not found.");
        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, ct);
        if (session is null)
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role != "super_admin" || !AdminPermissions.Has(session.User.Role, "academy:write") ||
            !session.User.Organizations.Any(o => o.Id == "lefteria_fc_academy"))
            throw Denied();
        if (configuration["TrainingHub:AcademyPairedCutoffAdminEnabled"] != "true")
            throw Unavailable();
        var body = await ReadRequestAsync(context.Request, ct);
        if ((body.Operation == "prepare" && configuration["TrainingHub:AcademyContinuationPrepareEnabled"] != "true") ||
            (body.Operation == "activate" && configuration["TrainingHub:AcademyPairedCutoffEnableEnabled"] != "true"))
            throw Unavailable();

        try
        {
            await using var connection = await connections.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using var command = new NpgsqlCommand(body.Operation == "activate"
                ? """
                  SELECT hub.admin_enable_training_academy_paired_cutoff(
                    @session,@publication,@revision,@digest,@release,@adult_approval,@reference,true)::text
                  """
                : "SELECT hub.admin_manage_training_academy_continuation_preparation(@session,@operation,@reference,@attested)::text",
                connection, transaction) { CommandTimeout = 10 };
            void Param(string name, NpgsqlDbType type, object? value) =>
                command.Parameters.Add(name, type).Value = value ?? DBNull.Value;
            Param("session", NpgsqlDbType.Text, secrets.TokenDigest(cookie!));
            Param("reference", NpgsqlDbType.Uuid, body.Reference);
            if (body.Operation == "activate")
            {
                Param("publication", NpgsqlDbType.Integer, body.Publication);
                Param("revision", NpgsqlDbType.Integer, body.Revision);
                Param("digest", NpgsqlDbType.Text, body.Digest);
                Param("release", NpgsqlDbType.Integer, body.Release);
                Param("adult_approval", NpgsqlDbType.Uuid, body.AdultApproval);
            }
            else
            {
                Param("operation", NpgsqlDbType.Text, body.Operation);
                Param("attested", NpgsqlDbType.Boolean, body.Operation == "prepare" ? true : null);
            }

            var result = Project(await command.ExecuteScalarAsync(ct) as string, body.Operation);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (PostgresException error) when (error.SqlState is "42501" or "23505" or "40001" or "22023" or "55000")
        {
            throw error.SqlState switch
            {
                "42501" => Denied(),
                "23505" or "40001" => new WebAdminException(409, "training_academy_cutoff_conflict", "The reviewed release state has changed."),
                "22023" => Invalid(),
                _ => Unavailable()
            };
        }
        catch (NpgsqlException) { throw Unavailable(); }
    }

    private static async Task<OperatorRequest> ReadRequestAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.QueryString.HasValue || !request.HasJsonContentType() ||
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var media) ||
            (media.CharSet is { } charset &&
                !string.Equals(charset.Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase)) ||
            request.ContentLength is > RequestLimitBytes)
            throw Invalid();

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
            if (total == 0 || total > RequestLimitBytes) throw Invalid();
            using var doc = JsonDocument.Parse(StrictUtf8.GetString(buffer, 0, total), new JsonDocumentOptions { MaxDepth = 2 });
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object || !ReadText(value, "operation", out var operation))
                throw Invalid();
            var properties = value.EnumerateObject().Count();
            if (operation == "inspect" && properties == 1) return new(operation);
            if (!ReadBoolean(value, "attested", out var attested) || !attested) throw Invalid();
            if (operation == "prepare" && properties == 3 && ReadReference(value, "approval_reference", out var reference))
                return new(operation, reference);
            if (operation == "activate" && properties == 8 &&
                ReadReference(value, "cutoff_decision_reference", out var cutoff) &&
                ReadReference(value, "learner_release_approval_reference", out var adultApproval) && cutoff != adultApproval &&
                ReadPositiveInt(value, "publication_sequence", out var publication) &&
                ReadPositiveInt(value, "learner_release_sequence", out var release) &&
                ReadPositiveInt(value, "revision", out var revision) &&
                ReadText(value, "digest", out var digest) &&
                digest.Length == 64 && digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
                return new(operation, cutoff, publication, revision, digest, release, adultApproval);
            throw Invalid();
        }
        catch (JsonException) { throw Invalid(); }
        catch (DecoderFallbackException) { throw Invalid(); }
        catch (InvalidOperationException) { throw Invalid(); }
        catch (BadHttpRequestException e) when (e.StatusCode is 400 or 413) { throw Invalid(); }
    }

    private static IResult Project(string? raw, string operation)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 512) throw Unavailable();
        try
        {
            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 2 });
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object || !ReadText(value, "status", out var status))
                throw Unavailable();
            var properties = value.EnumerateObject().Count();
            if (operation == "activate")
            {
                if (properties != 2 || status != "enabled" || !ReadBoolean(value, "recorded", out var recorded) || !recorded)
                    throw Unavailable();
                return TypedResults.Ok(new { status, recorded });
            }
            if (properties != 4 || status is not ("unavailable" or "mixed" or "inconsistent" or "unprepared" or "prepared") ||
                !ReadBoolean(value, "lesson_start_enabled", out var start) ||
                !ReadBoolean(value, "continuation_finish_enabled", out var finish) ||
                !ReadBoolean(value, "youth_cutoff_enabled", out var cutoff) ||
                (status == "prepared" && (!start || !finish)) ||
                (status == "unprepared" && (start || finish)) ||
                (status == "mixed" && start == finish) ||
                (status == "unavailable" && (start || finish || cutoff)) ||
                (operation == "prepare" && (status != "prepared" || cutoff)))
                throw Unavailable();
            return TypedResults.Ok(new { status, lesson_start_enabled = start, continuation_finish_enabled = finish, youth_cutoff_enabled = cutoff });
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

    private static bool ReadPositiveInt(JsonElement value, string name, out int number)
    {
        number = 0;
        return value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Number &&
            item.TryGetInt32(out number) && number > 0;
    }

    private static bool ReadReference(JsonElement value, string name, out Guid reference)
    {
        reference = Guid.Empty;
        return ReadText(value, name, out var raw) && Guid.TryParseExact(raw, "D", out reference) &&
            reference != Guid.Empty && string.Equals(reference.ToString("D"), raw, StringComparison.Ordinal);
    }

    private static bool ReadBoolean(JsonElement value, string name, out bool boolean)
    {
        boolean = false;
        if (!value.TryGetProperty(name, out var item) || item.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        boolean = item.GetBoolean();
        return true;
    }

    private static WebAdminException Invalid() =>
        new(422, "training_academy_cutoff_invalid", "Invalid Academy transition request.");
    private static WebAdminException Denied() =>
        new(403, "training_academy_cutoff_denied", "Academy Super Admin required.");
    private static WebAdminException Unavailable() =>
        new(503, "training_academy_cutoff_unavailable", "Academy transition is temporarily unavailable.");

    private sealed record OperatorRequest(string Operation, Guid? Reference = null, int? Publication = null,
        int? Revision = null, string? Digest = null, int? Release = null, Guid? AdultApproval = null);
}
