using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminFanSubscriptionAgeEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record AgeReview(string Operation, string Phone, Guid? IdentityId = null,
        DateOnly? BirthDate = null, Guid? CaseReference = null, bool? Attested = null);

    public static IEndpointRouteBuilder MapAdminFanSubscriptionAge(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/hub/fan-subscription-age", Review)
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminFanSubscriptionAge")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> Review(AgeReview request, WebAdminService auth,
        WebAdminConnections connections, IWebAdminSecrets secrets, IConfiguration configuration,
        HttpContext context, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.Pragma = "no-cache";
        var cookie = context.Request.Cookies[WebAdminServices.CookieName];
        var session = await auth.CurrentAsync(cookie, ct);
        if (session is null)
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (session.User.Role != "super_admin" || !AdminPermissions.Has(session.User.Role, "academy:write") ||
            !session.User.Organizations.Any(org => org.Id == "lefteria_fc_academy"))
            throw new WebAdminException(403, "age_review_denied", "Academy Super Admin required.");
        if (request.Operation != "revoke" && configuration["TrainingHub:AdminReviewEnabled"] != "true")
            throw new WebAdminException(503, "age_review_disabled", "Training Hub review is disabled.");
        if (context.Request.Query.Count != 0 || request.Phone is not { Length: >= 8 and <= 15 } ||
            request.Operation is not ("read" or "verify_player" or "verify_parent" or "revoke"))
            throw new WebAdminException(422, "age_review_invalid", "Invalid age review.");

        try
        {
            await using var connection = await connections.OpenAsync(ct);
            await using var command = new NpgsqlCommand("""
                SELECT hub.admin_fan_subscription_age(@digest,@operation,@phone,@identity,@birth,@case_ref,@attested)::text
                """, connection) { CommandTimeout = 10 };
            void Parameter(string name, NpgsqlDbType type, object? value) =>
                command.Parameters.Add(name, type).Value = value ?? DBNull.Value;
            Parameter("digest", NpgsqlDbType.Text, secrets.TokenDigest(cookie!));
            Parameter("operation", NpgsqlDbType.Text, request.Operation);
            Parameter("phone", NpgsqlDbType.Text, request.Phone);
            Parameter("identity", NpgsqlDbType.Uuid, request.IdentityId);
            Parameter("birth", NpgsqlDbType.Date, request.BirthDate);
            Parameter("case_ref", NpgsqlDbType.Uuid, request.CaseReference);
            Parameter("attested", NpgsqlDbType.Boolean, request.Attested);
            var result = await command.ExecuteScalarAsync(ct) as string;
            return result is null ? Results.Problem(statusCode: 503) : Results.Content(result, "application/json");
        }
        catch (PostgresException ex) when (ex.SqlState is "42501" or "23505" or "40001" or "22023" or "55000")
        {
            var status = ex.SqlState switch { "42501" => 403, "23505" or "40001" => 409, "55000" => 503, _ => 422 };
            throw new WebAdminException(status, "age_review_rejected", "Review the account, document and current case.");
        }
        catch (NpgsqlException) { return Results.Problem(statusCode: 503); }
    }
}
