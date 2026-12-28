using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using NpgsqlTypes;

namespace LefteriaFc.Api.Identity;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersPostReport([property: JsonRequired] int ExpectedVersion,
    [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersReportDismissal([property: JsonRequired] int ExpectedVersion,
    [property: JsonRequired] Guid Batch);
public sealed record FootVersReportReceipt(bool Accepted);
public sealed record FootVersReportReason(string Reason, int Count);
public sealed record FootVersReportItem(FanSocialPost Post, Guid Batch, FootVersReportReason[] Reasons,
    DateTimeOffset FirstAt);
public sealed record FootVersReportPage(FootVersReportItem[] Items, int? NextOffset);

// Expose assignment relative to the viewer. Case and operator history stay private.
public sealed record FootVersSafetyCase(Guid Id, int Version, DateTimeOffset FirstAt,
    DateTimeOffset LastAt, int Signals, bool Assigned, bool Mine, DateTimeOffset? ClaimedAt,
    DateTimeOffset? EscalatedAt, Guid? PostId, int PostRevision);
public sealed record FootVersSafetyPage(FootVersSafetyCase[] Items, int? NextOffset);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersSafetyFilter([property: JsonRequired] string View,
    [property: JsonRequired] Guid? After);
public sealed record FootVersSafetyInbox(string View, int Urgent, int Mine, int Unassigned, int Total,
    FootVersSafetyCase[] Items, Guid? NextAfter);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersSafetyDecision([property: JsonRequired] int ExpectedVersion,
    [property: JsonRequired] string Action);

public static partial class MobileIdentityEndpoints
{
    private static void MapFootVersReports(IEndpointRouteBuilder endpoints, RouteGroupBuilder admin)
    {
        endpoints.MapPost("/api/mobile/fan-community/social/posts/{postId:guid}/reports",
            (Guid postId, FootVersPostReport input, HttpContext http, LefteriaDbContext db, CancellationToken ct) =>
                Execute(() =>
                {
                    http.Response.Headers.CacheControl = "private, no-store";
                    var actor = MobilePrincipal.Read(http.User);
                    if (!actor.IsFootVers || actor.Role != MobileRole.Fan || actor.TrainingGeneration < 1)
                        throw CommunityDenied();
                    if (http.Request.Query.Count != 0 || postId == Guid.Empty || input.ExpectedVersion < 1 ||
                        input.Reason is not ("spam" or "harassment" or "hate" or "sexual" or "violence" or "child_safety"))
                        throw SocialInvalid();
                    return SocialQuery<FootVersReportReceipt>(db, actor, "club.footvers_report_post",
                        [("club", NpgsqlDbType.Text, OrganizationIds.Club), ("post", NpgsqlDbType.Uuid, postId),
                         ("version", NpgsqlDbType.Integer, input.ExpectedVersion), ("reason", NpgsqlDbType.Text, input.Reason)], ct);
                }, http))
            .RequireAuthorization(IdentityServices.Policy).WithTags("FootVers").WithName("ReportFootVersPost")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(16 * 1024))
            .Produces<FootVersReportReceipt>().Produces(409).WithMobileErrors();

        admin.MapGet("/safety-cases", ListSafetyCases)
            .WithName("ListFootVersSafetyCases").Produces<FootVersSafetyPage>()
            .Produces(401).Produces(403).Produces(422).Produces(503);
        // Keep the case cursor out of URLs and retain the original GET for older consoles.
        admin.MapPost("/safety-cases/inbox", ReadSafetyInbox)
            .WithName("ReadFootVersSafetyInbox").Produces<FootVersSafetyInbox>()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(16 * 1024))
            .Produces(401).Produces(403).Produces(409).Produces(422).Produces(503);
        admin.MapPost("/safety-cases/{caseId:guid}/actions", ActOnSafetyCase)
            .WithName("ActOnFootVersSafetyCase").Produces<FootVersReportReceipt>()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(16 * 1024))
            .Produces(401).Produces(403).Produces(409).Produces(422).Produces(503);
        admin.MapGet("/reports", (string organization_id, int? offset, HttpContext http, WebAdminService service,
            IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct) =>
                ReviewReports(http, service, secrets, db, organization_id, offset, null, null, ct))
            .WithName("ListFootVersReports").Produces<FootVersReportPage>().Produces(401).Produces(403)
            .Produces(422).Produces(503);
        admin.MapPost("/reports/{postId:guid}/dismiss", (string organization_id, Guid postId,
            FootVersReportDismissal input, HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
            WebAdminConnections db, CancellationToken ct) =>
                ReviewReports(http, service, secrets, db, organization_id, null, postId, input, ct))
            .WithName("DismissFootVersReports").Produces<FootVersReportReceipt>().Produces(401).Produces(403)
            .Produces(409).Produces(422).Produces(503);
    }

    private static async Task<IResult> ListSafetyCases(string organization_id, int? offset, HttpContext http,
        WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var digest = await FootVersControlEndpoints.OperatorDigest(http, service, secrets, organization_id, ct);
        if (http.Request.Query.Count != (offset.HasValue ? 2 : 1) ||
            http.Request.Query["offset"].Count > 1 || offset is < 0 or > int.MaxValue - 20)
            throw new WebAdminException(422, "invalid_page", "Έλεγξε τη σελίδα υποθέσεων.");

        var page = await SocialAdminCommand(db, "club.footvers_safety_queue", digest,
            [("club", NpgsqlDbType.Text, organization_id), ("offset", NpgsqlDbType.Integer, offset ?? 0)], false, ct);
        return page is string json && JsonSerializer.Deserialize<FootVersSafetyPage>(json, CommunityJson) is { } result
            ? Results.Ok(result) : Results.StatusCode(503);
    }

    private static async Task<IResult> ReadSafetyInbox(string organization_id, FootVersSafetyFilter input,
        HttpContext http, WebAdminService service, IWebAdminSecrets secrets, WebAdminConnections db, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var digest = await FootVersControlEndpoints.OperatorDigest(http, service, secrets, organization_id, ct);
        if (http.Request.Query.Count != 1 || input.After == Guid.Empty ||
            input.View is not ("overview" or "urgent" or "mine" or "unassigned" or "all") ||
            (input.View == "overview" && input.After.HasValue))
            throw new WebAdminException(422, "invalid_inbox", "Έλεγξε το φίλτρο και τη σελίδα υποθέσεων.");

        var page = await SocialAdminCommand(db, "club.footvers_safety_inbox", digest,
            [("club", NpgsqlDbType.Text, organization_id), ("case_view", NpgsqlDbType.Text, input.View),
             ("anchor", NpgsqlDbType.Uuid, input.After)], false, ct);
        return page is string json && JsonSerializer.Deserialize<FootVersSafetyInbox>(json, CommunityJson) is { } result
            ? Results.Ok(result) : Results.StatusCode(503);
    }

    private static async Task<IResult> ActOnSafetyCase(string organization_id, Guid caseId,
        FootVersSafetyDecision input, HttpContext http, WebAdminService service, IWebAdminSecrets secrets,
        WebAdminConnections db, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var digest = await FootVersControlEndpoints.OperatorDigest(http, service, secrets, organization_id, ct);
        if (http.Request.Query.Count != 1 || caseId == Guid.Empty || input.ExpectedVersion < 1 ||
            input.Action is not ("claim" or "escalate"))
            throw new WebAdminException(422, "invalid_action", "Έλεγξε την ενέργεια και την έκδοση της υπόθεσης.");

        var response = await SocialAdminCommand(db, "club.footvers_safety_action", digest,
            [("club", NpgsqlDbType.Text, organization_id), ("case_id", NpgsqlDbType.Uuid, caseId),
             ("version", NpgsqlDbType.Integer, input.ExpectedVersion), ("action", NpgsqlDbType.Text, input.Action)], false, ct);
        return response is string receipt && JsonSerializer.Deserialize<FootVersReportReceipt>(receipt, CommunityJson) is { Accepted: true } value
            ? Results.Ok(value) : Results.StatusCode(503);
    }

    private static async Task<IResult> ReviewReports(HttpContext http, WebAdminService service,
        IWebAdminSecrets secrets, WebAdminConnections db, string club, int? offset, Guid? post,
        FootVersReportDismissal? input, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var digest = await FootVersControlEndpoints.OperatorDigest(http, service, secrets, club, ct);
        if (http.Request.Query.Count != (offset.HasValue ? 2 : 1) ||
            http.Request.Query["offset"].Count > 1 || offset is < 0 or > 10000 ||
            post.HasValue != (input is not null) || post == Guid.Empty ||
            input is { ExpectedVersion: < 1 } || input?.Batch == Guid.Empty)
            throw new WebAdminException(422, "invalid_report", "Έλεγξε την έκδοση της αναφοράς.");

        if (post is null)
        {
            var page = await SocialAdminCommand(db, "club.footvers_report_queue", digest,
                [("club", NpgsqlDbType.Text, club), ("offset", NpgsqlDbType.Integer, offset ?? 0)], false, ct);
            return page is string json && JsonSerializer.Deserialize<FootVersReportPage>(json, CommunityJson) is { } result
                ? Results.Ok(result) : Results.StatusCode(503);
        }
        var dismissed = await SocialAdminCommand(db, "club.footvers_report_dismiss", digest,
            [("club", NpgsqlDbType.Text, club), ("post", NpgsqlDbType.Uuid, post),
             ("version", NpgsqlDbType.Integer, input!.ExpectedVersion), ("batch", NpgsqlDbType.Uuid, input.Batch)], false, ct);
        return dismissed is string receipt && JsonSerializer.Deserialize<FootVersReportReceipt>(receipt, CommunityJson) is { Accepted: true } value
            ? Results.Ok(value) : Results.StatusCode(503);
    }
}
