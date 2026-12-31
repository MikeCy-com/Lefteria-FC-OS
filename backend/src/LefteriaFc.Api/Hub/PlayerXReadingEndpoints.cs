using LefteriaFc.Api.Identity;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Http.Features;

namespace LefteriaFc.Api.Hub;

// Explicit metadata for the exact non-bearer, single-use Unity transfer boundary.
internal sealed class PlayerXUnityCodeMetadata { }

public static class PlayerXReadingEndpoints
{
    public static void MapPlayerXReading(this IEndpointRouteBuilder endpoints)
    {
        var learner = endpoints.MapGroup("/api/playerx/reading")
            .RequireAuthorization(PlayerXIdentity.Policy).WithTags("PlayerX");
        learner.MapGet("", (HttpContext http, LefteriaDbContext db, PlayerXRegistration registration,
            IConfiguration config, MobileFanPayablStore billing, TimeProvider time, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(() =>
                ReadAsync(http, db, registration, config, billing, time, ct), http))
            .WithName("ReadPlayerXReading").Produces<PlayerXReadingPage>().WithMobileErrors();

        // Older clients require exactly { lessons }. The guided response builds
        // both parts from one approved page with a single review clock.
        learner.MapGet("/guided", (HttpContext http, LefteriaDbContext db, PlayerXRegistration registration,
            IConfiguration config, MobileFanPayablStore billing, TimeProvider time, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(async () => PlayerXGuidedReading.From(
                await ReadAsync(http, db, registration, config, billing, time, ct)), http))
            .WithName("ReadPlayerXGuidedReading").Produces<PlayerXGuidedReading>().WithMobileErrors();

        learner.MapPost("/answer", (PlayerXReadingAnswer body, HttpContext http, LefteriaDbContext db,
            PlayerXRegistration registration, IConfiguration config, MobileFanPayablStore billing,
            TimeProvider time, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(async () =>
            {
                var rows = await StudyAsync(http, db, registration, config, billing, time, body, ct);
                return PlayerXReading.Feedback(body, rows);
            }, http)).WithName("AnswerPlayerXReading").Produces<PlayerXReadingFeedback>()
            .Produces<MobileAuthError>(409).WithMobileErrors();

        var staff = endpoints.MapGroup("/api/admin/playerx/reading").WithTags("PlayerX")
            .RequireAuthorization(WebAdminServices.Policy).WithMetadata(PlayerXAdminAction.Allowed);
        staff.MapPost("/studio", (StudioRequest body, HttpContext http, WebAdminConnections db,
            IWebAdminSecrets secrets, HubAiEducationSettings settings, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl="private, no-store";
            if (http.Request.QueryString.HasValue || !body.Valid()) throw Invalid();
            var digest=Authorize(http,secrets,body.OrganizationId,body.Action!="read");
            return PlayerXStudioStore.ManageAsync(db,digest,body,settings.StudioEnabled,ct);
        }).WithName("ManagePlayerXStudio").Produces<StudioBoard>()
            .Produces<WebAdminError>(400).Produces<WebAdminError>(401).Produces<WebAdminError>(403)
            .Produces<WebAdminError>(409).Produces<WebAdminError>(503);
        learner.MapPost("/assignment", (StudioAssignmentRequest body, HttpContext http, LefteriaDbContext db,
            PlayerXRegistration registration, IConfiguration config, MobileFanPayablStore billing,
            TimeProvider time, CancellationToken ct) => MobileIdentityEndpoints.Execute(async () =>
        {
            http.Response.Headers.CacheControl="private, no-store";
            if(http.Request.QueryString.HasValue) throw PlayerXReading.Invalid();
            var actor=MobilePrincipal.Read(http.User);
            if(!TrainingHubAvailability.CanReadDelivery(config,actor.Role) ||
                actor.Role==MobileRole.Fan && !PlayerXIdentity.ActivePlayerTrack(
                    await billing.StatusAsync(actor,OrganizationIds.Academy,ct),time.GetUtcNow()))
                throw PlayerXRegistration.Denied();
            return await PlayerXStudioStore.AssignAsync(db,registration.Audience,
                PlayerXSignIn.TokenDigest(PlayerXIdentity.Token(http.Request)!),
                config["TrainingHub:AcademyAdultPathwayReadEnabled"]=="true",
                TrainingHubAvailability.CanReadDelivery(config,MobileRole.Player),
                TrainingHubAvailability.CanReadDelivery(config,MobileRole.Fan),body,ct);
        },http)).WithName("ReadPlayerXAssignment").Produces<StudioAssignment>().WithMobileErrors();

        // Unity gets no bearer credential. A redemption is bound to the session that issued it.
        endpoints.MapPost("/api/playerx/reading/unity", (StudioRedemption body, HttpContext http,
            LefteriaDbContext db, PlayerXRegistration registration, IConfiguration config, CancellationToken ct) =>
            MobileIdentityEndpoints.Execute(async () =>
            {
                http.Response.Headers.CacheControl="private, no-store";
                using var permit=Transfers.AttemptAcquire();
                if(!permit.IsAcquired || !registration.Enabled || http.Request.QueryString.HasValue ||
                   http.Request.Headers.ContainsKey("Authorization") || http.Request.Headers.ContainsKey("Cookie"))
                    throw PlayerXRegistration.Denied();
                return await PlayerXStudioStore.RedeemAsync(db,registration.Audience,
                    config["TrainingHub:AcademyAdultPathwayReadEnabled"]=="true",
                    TrainingHubAvailability.CanReadDelivery(config,MobileRole.Player),
                    TrainingHubAvailability.CanReadDelivery(config,MobileRole.Fan),body.Code,ct);
            },http)).WithTags("PlayerX").WithName("RedeemPlayerXUnityScene")
            .WithMetadata(new PlayerXUnityCodeMetadata(), new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(256))
            .Produces<StudioScene>().WithMobileErrors();

        Register(staff.MapGet("", (string? organization_id, HttpContext http, WebAdminConnections db,
            IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            if (organization_id is null || http.Request.Query.Count != 1 ||
                http.Request.Query["organization_id"].Count != 1) throw Invalid();
            var digest = Authorize(http, secrets, organization_id, false);
            return PlayerXReadingStore.BoardAsync(db, digest, organization_id, null, ct);
        }), "ReadAdminPlayerXReading");

        staff.MapPost("/weeks", (PlayerXReadingWeekAction body, HttpContext http, WebAdminConnections db,
            IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            if (http.Request.QueryString.HasValue) throw Invalid();
            var digest = Authorize(http, secrets, body.OrganizationId, body.Action != "read");
            if (!body.Valid()) throw Invalid();
            return PlayerXReadingStore.WeekAsync(db, digest, body, ct);
        }).WithName("ManagePlayerXReadingWeek").Produces<PlayerXReadingWeek>()
            .Produces<WebAdminError>(400).Produces<WebAdminError>(401).Produces<WebAdminError>(403)
            .Produces<WebAdminError>(409).Produces<WebAdminError>(503);

        Register(staff.MapPut("", (PlayerXReadingChange body, HttpContext http, WebAdminConnections db,
            IWebAdminSecrets secrets, CancellationToken ct) =>
        {
            if (http.Request.Query.Count != 0) throw Invalid();
            var digest = Authorize(http, secrets, body.OrganizationId, true);
            if (!PlayerXReading.Recognized(body.Topic) || body.Enabled is null || body.Version is not > 0 ||
                body.ExpectedRevision is not (>= 0 and < PlayerXReading.MaxRevision)) throw Invalid();
            if (body.Version != PlayerXReading.Version)
                throw new WebAdminException(409, "stale_reading", "Review the updated exercise before saving.");
            return PlayerXReadingStore.BoardAsync(db, digest, body.OrganizationId, body, ct);
        }), "ConfigurePlayerXReading").Produces<WebAdminError>(409);
    }

    private static readonly System.Threading.RateLimiting.FixedWindowRateLimiter Transfers=new(new()
        {PermitLimit=240,Window=TimeSpan.FromMinutes(1),QueueLimit=0,AutoReplenishment=true});

    private static async Task<PlayerXReadingPage> ReadAsync(HttpContext http, LefteriaDbContext db,
        PlayerXRegistration registration, IConfiguration config, MobileFanPayablStore billing,
        TimeProvider time, CancellationToken ct)
    {
        if (http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            throw PlayerXReading.Invalid();
        var rows = await StudyAsync(http, db, registration, config, billing, time, null, ct);
        return PlayerXReading.Page(rows, time.GetUtcNow());
    }

    private static async Task<PlayerXReadingState[]> StudyAsync(HttpContext http, LefteriaDbContext db,
        PlayerXRegistration registration, IConfiguration config, MobileFanPayablStore billing,
        TimeProvider time, PlayerXReadingAnswer? input, CancellationToken ct)
    {
        if (http.Request.QueryString.HasValue) throw PlayerXReading.Invalid();
        var actor = MobilePrincipal.Read(http.User);
        if (!TrainingHubAvailability.CanReadDelivery(config, actor.Role)) throw PlayerXRegistration.Denied();
        if (actor.Role == MobileRole.Fan && !PlayerXIdentity.ActivePlayerTrack(
            await billing.StatusAsync(actor, OrganizationIds.Academy, ct), time.GetUtcNow()))
            throw PlayerXRegistration.Denied();
        if (input is not null) PlayerXReading.Validate(input);
        return await PlayerXReadingStore.StudyAsync(db, registration.Audience,
            PlayerXSignIn.TokenDigest(PlayerXIdentity.Token(http.Request)!),
            config["TrainingHub:AcademyAdultPathwayReadEnabled"] == "true", input, ct);
    }

    private static RouteHandlerBuilder Register(RouteHandlerBuilder route, string name) =>
        route.WithName(name).Produces<PlayerXReadingBoard>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(503);
    private static WebAdminException Invalid() =>
        new(400, "invalid_reading", "Check the school and exercise.");
    private static string Authorize(HttpContext http, IWebAdminSecrets secrets, string owner, bool write)
    {
        if (http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
            http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie || !secrets.IsToken(cookie))
            throw new WebAdminException(401, "not_authenticated", "Sign in again.");
        if (!PlayerXLearnerPolicy.Allows(session, owner, write))
            throw new WebAdminException(403, "not_authorized", "School access is required.");
        return secrets.TokenDigest(cookie);
    }
}
