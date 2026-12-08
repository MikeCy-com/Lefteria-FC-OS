using LefteriaFc.Api.Identity;
using LefteriaFc.Infrastructure.Family;

namespace LefteriaFc.Api.Family;

public sealed record PublishFamilyCoachReportBody(string? OrganizationId, Guid RequestId, string? Text);

public static class MobileFamilyCoachReportEndpoints
{
    public static IEndpointRouteBuilder MapMobileFamilyCoachReports(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/family/children/{player_id}/training-progress",
            (string player_id, HttpContext context, PostgresFamilyCoachReportStore store, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                return MobileIdentityEndpoints.Execute(() => store.ReadAsync(MobilePrincipal.Read(context.User), player_id, ct), context);
            }).RequireAuthorization(IdentityServices.Policy).WithTags("Mobile family")
            .WithName("GetMobileFamilyChildProgress").Produces<FamilyChildProgress>().WithMobileErrors();
        endpoints.MapGet("/api/mobile/family/children/{player_id}/athletic-goals",
            (string player_id, HttpContext context, PostgresFamilyCoachReportStore store, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                return MobileIdentityEndpoints.Execute(() => store.ReadAthleticGoalsAsync(MobilePrincipal.Read(context.User), player_id, ct), context);
            }).RequireAuthorization(IdentityServices.Policy).WithTags("Mobile family")
            .WithName("GetMobileFamilyChildAthleticGoals").Produces<MemberAthleticGoals>().WithMobileErrors();
        endpoints.MapGet("/api/mobile/player/athletic-goals",
            (HttpContext context, PostgresFamilyCoachReportStore store, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                return MobileIdentityEndpoints.Execute(() => store.ReadAthleticGoalsAsync(MobilePrincipal.Read(context.User), null, ct), context);
            }).RequireAuthorization(IdentityServices.Policy).WithTags("Mobile profile")
            .WithName("GetMobileOwnAthleticGoals").Produces<MemberAthleticGoals>().WithMobileErrors();
        endpoints.MapPost("/api/mobile/coach/players/{player_id}/family-reports",
            (string player_id, PublishFamilyCoachReportBody body, HttpContext context, PostgresFamilyCoachReportStore store, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                return MobileIdentityEndpoints.Execute(() => store.PublishAsync(MobilePrincipal.Read(context.User),
                    body.OrganizationId, player_id, body.RequestId, body.Text, ct), context);
            }).RequireAuthorization(IdentityServices.Policy).WithTags("Mobile family")
            .WithName("PublishMobileFamilyCoachReport").Produces<FamilyCoachReportReceipt>().WithMobileErrors();
        return endpoints;
    }
}
