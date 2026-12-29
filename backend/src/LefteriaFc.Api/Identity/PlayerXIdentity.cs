using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using LefteriaFc.Api.Hub;
using LefteriaFc.Api.Release;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace LefteriaFc.Api.Identity;

public static class PlayerXIdentity
{
    public const string Scheme = "PlayerX";
    public const string Policy = "PlayerXLearner";

    internal static void AddPlayerX(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(provider => new PlayerXRegistration(
            configuration["PlayerX:Enabled"] == "true"
                && provider.GetRequiredService<IOptions<MobileAuthOptions>>().Value.TrainingSessionTrackingEnabled,
            configuration["PlayerX:ClubOrigin"] ?? "https://lefteriafc.cy",
            configuration["PlayerX:WebOrigin"] ?? "https://playerx.lefteriafc.cy",
            !AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"])));
        services.AddScoped<IPlayerXSignInStore, PostgresPlayerXSignInStore>();
        services.AddScoped<PlayerXSignIn>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, PlayerXHandler>(Scheme, _ => { });
        services.AddAuthorization(options => options.AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(Scheme).RequireAuthenticatedUser().RequireClaim("aud", Scheme)));
    }

    // Only the existing named learner operations are shared. A new endpoint
    // under /hub, even a new classroom action, is inaccessible until reviewed.
    public static bool CanStudy(string? endpoint, MobileRole role) => endpoint switch
    {
        "ReadMobileTrainingEnrollment" or "StartMobileTrainingEnrollment" or "MobileTrainingDelivery"
        or "MobileTrainingEducationalAchievements" or "MobileTrainingEducationalCelebrations"
        or "MobileTrainingEducationalCelebrationAcknowledge" or "MobileFootballIqPassingGame"
        or "MobileFootballIqPassingHistory" or "MobileFootballIqPassingRecommendation"
        or "MobileFootballIqPassingSubmit" or "MobileFootballIqPassingMaterial"
        or "MobileFootballIqPassingMaterialAvailability" or "MobileFootballIqMaterialAcknowledgmentRead"
        or "MobileFootballIqMaterialAcknowledgmentWrite" or "MobileFootballIqCohortDemand"
            => role is MobileRole.Player or MobileRole.Fan,
        "MobileTrainingAcademyAgePathway" or "MobileTrainingAcademyAdultPathway"
        or "MobileTrainingAcademyLessonStart" or "MobileTrainingAcademyLessonState"
        or "MobileTrainingAcademyLessonContinuationRead" or "MobileTrainingAcademyLessonContinuationFinish"
        or "MobileTrainingAcademyLessonContinuationState" or "MobileTrainingAcademyExactReminders"
        or "MobileTrainingAcademyReminderPreference" or "MobileTrainingAcademyDisableReminderPreference"
        or "GetMobilePlayerClassrooms" or "StartMobilePlayerQuizTrack" or "GetMobilePlayerWeeklyQuiz"
        or "SubmitMobilePlayerWeeklyQuiz" or "EnrollMobilePersonalLessonSchedule"
        or "GetMobilePersonalLessonDeliveries" or "GetMobileHubNextLesson" or "CompleteMobileHubLesson"
            => role == MobileRole.Player,
        "MobileTrainingEducationalShare" => role == MobileRole.Fan,
        _ => false
    };

    internal static string? Token(HttpRequest request)
    {
        var values = request.Headers.Authorization;
        return values.Count == 1 && values[0] is { } header
            && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            && header.AsSpan(7).StartsWith(PlayerXSignIn.Prefix, StringComparison.Ordinal)
            ? header[7..] : null;
    }

    internal static string? Forward(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api/mobile/hub") || Token(context.Request) is null)
            return null;
        var name = context.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;
        return CanStudy(name, MobileRole.Player) || CanStudy(name, MobileRole.Fan) ? Scheme : null;
    }

    public static bool ActivePlayerTrack(MobileFanHubStatus status, DateTimeOffset now) =>
        status is { OrganizationId: OrganizationIds.Academy, Status: "active", AudiencePlayer: true }
            && status.ExpiresAt > now;
}

internal sealed class PlayerXHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, PlayerXSignIn signIn, IConfiguration configuration)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private int failure = StatusCodes.Status401Unauthorized;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (PlayerXIdentity.Token(Request) is not { } token) return AuthenticateResult.NoResult();
        var endpoint = Context.GetEndpoint();
        var dedicated = Request.Path.StartsWithSegments("/api/playerx")
            && endpoint?.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(x => x.Policy == PlayerXIdentity.Policy) == true;
        if (!dedicated && PlayerXIdentity.Forward(Context) is null) return AuthenticateResult.NoResult();
        try
        {
            var actor = await signIn.ResolveAsync(token, Context.RequestAborted);
            if (!dedicated)
            {
                var name = endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;
                if (!PlayerXIdentity.CanStudy(name, actor.Role)) return Forbidden();
                if (actor.Role == MobileRole.Fan)
                {
                    if (!TrainingHubAvailability.CanReadDelivery(configuration, actor.Role)) return Forbidden();
                    var store = Context.RequestServices.GetRequiredService<MobileFanPayablStore>();
                    var status = await store.StatusAsync(actor, OrganizationIds.Academy, Context.RequestAborted);
                    if (!PlayerXIdentity.ActivePlayerTrack(status, TimeProvider.GetUtcNow())) return Forbidden();
                }
            }

            // Supply only the local claims needed by existing lesson handlers.
            // No reusable mobile JWT is created, returned or accepted here.
            var identity = new ClaimsIdentity([
                new Claim("aud", PlayerXIdentity.Scheme),
                new Claim("type", "mobile_access"),
                new Claim("sid", actor.DeviceSessionId.ToString("D")),
                new Claim("sub", actor.IdentityId.ToString("D")),
                new Claim("phone", actor.NormalizedPhone),
                new Claim("role", actor.Role.ToWireValue()),
                new Claim("exp", actor.ExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
                new Claim("training_generation", actor.TrainingGeneration.ToString(CultureInfo.InvariantCulture))
            ], Scheme.Name);
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
        }
        catch (MobileAuthException e)
        {
            if (e.Kind == MobileAuthFaultKind.ServiceUnavailable) failure = StatusCodes.Status503ServiceUnavailable;
            return AuthenticateResult.Fail("PlayerX session unavailable.");
        }
        catch (System.Data.Common.DbException)
        {
            failure = StatusCodes.Status503ServiceUnavailable;
            return AuthenticateResult.Fail("PlayerX session unavailable.");
        }
    }

    private AuthenticateResult Forbidden()
    {
        failure = StatusCodes.Status403Forbidden;
        return AuthenticateResult.Fail("PlayerX access denied.");
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = failure;
        return Response.WriteAsJsonAsync(failure switch
        {
            403 => new MobileAuthError("Απαιτείται πρόσβαση στο μάθημα.", "not_authorized"),
            503 => new MobileAuthError("Το PlayerX δεν είναι διαθέσιμο.", "playerx_unavailable"),
            _ => new MobileAuthError("Συνδέσου ξανά στο PlayerX.", "not_authenticated")
        });
    }
}

public sealed class PlayerXSecurityTransformer : IOpenApiDocumentTransformer, IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken ct)
    {
        document.Components ??= new();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[PlayerXIdentity.Scheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "Opaque PlayerX session",
            Description = "Restricted to PlayerX identity, subscription and eligible learner operations."
        };
        return Task.CompletedTask;
    }

    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var name = metadata.OfType<IEndpointNameMetadata>().LastOrDefault()?.EndpointName;
        if (metadata.OfType<IAuthorizeData>().Any(m => m.Policy == PlayerXIdentity.Policy)
            || PlayerXIdentity.CanStudy(name, MobileRole.Player) || PlayerXIdentity.CanStudy(name, MobileRole.Fan))
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(PlayerXIdentity.Scheme, context.Document)] = []
            });
        }
        return Task.CompletedTask;
    }
}
