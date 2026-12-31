using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using Microsoft.AspNetCore.Http.Features;

namespace LefteriaFc.Api.Identity;

public sealed record MobileAuthError(
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("code")] string Code);
public sealed record OtpRequestBody(string? Phone);
public sealed record FanRegistrationBody(string? Phone,
    [property: JsonPropertyName("first_name")] string? FirstName = null,
    [property: JsonPropertyName("last_name")] string? LastName = null, string? Name = null, string? Birthday = null);
public sealed record RoleSwitchBody(string? Role);
public sealed record MobileProfilePreferenceBody
{
    [JsonPropertyName("favorite_team")]
    public JsonElement FavoriteTeam { get; init; }
}
public sealed record OrganizationSelectionBody([property: JsonPropertyName("organization_id")] string? OrganizationId);
public sealed record OtpVerificationBody
{
    public string? Phone { get; init; }
    public string? Code { get; init; }
    public string? Role { get; init; }
    [JsonPropertyName("requested_role")]
    public string? RequestedRole { get; init; }
    [JsonPropertyName("remember_days")]
    public JsonElement RememberDays { get; init; }
}

public static partial class MobileIdentityEndpoints
{
    public static IApplicationBuilder UseMobileRequestGuards(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        // Enforce the tiny code-only transfer limit before JSON model binding.
        // Leave the normal authenticated PlayerX endpoints and upload limits intact.
        if (HttpMethods.IsPost(context.Request.Method) &&
            string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/api/playerx/reading/unity", StringComparison.OrdinalIgnoreCase))
        {
            const int limit = 256;
            if (context.Request.ContentLength > limit)
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } transferFeature &&
                (transferFeature.MaxRequestBodySize is null || transferFeature.MaxRequestBodySize > limit))
                transferFeature.MaxRequestBodySize = limit;

            // Some hosts (including TestServer) do not expose or enforce the
            // transport limit. Count actual bytes for streamed requests too,
            // without allocating an unbounded buffer or spooling codes to disk.
            var original = context.Request.Body;
            var bytes = new byte[limit + 1];
            try
            {
                var count = 0;
                try
                {
                    while (count < bytes.Length)
                    {
                        var read = await original.ReadAsync(bytes.AsMemory(count), context.RequestAborted);
                        if (read == 0) break;
                        count += read;
                    }
                }
                catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
                {
                    context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                    return;
                }
                if (count > limit)
                {
                    context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                    return;
                }
                using var bounded = new MemoryStream(bytes, 0, count, writable: false);
                context.Request.Body = bounded;
                await next(context);
            }
            finally
            {
                context.Request.Body = original;
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
            }
            return;
        }
        if (context.Request.Path.StartsWithSegments("/api/mobile") ||
            context.Request.Path.StartsWithSegments("/api/playerx/auth"))
        {
            context.Response.Headers.CacheControl = "no-store";
            if (context.Request.Path.StartsWithSegments("/api/mobile/auth") ||
                context.Request.Path.StartsWithSegments("/api/playerx/auth") ||
                context.Request.Path.StartsWithSegments("/api/mobile/footvers") ||
                context.Request.Path.StartsWithSegments("/api/mobile/family") ||
                context.Request.Path.StartsWithSegments("/api/mobile/chat") ||
                context.Request.Path.StartsWithSegments("/api/mobile/private") ||
                context.Request.Path.StartsWithSegments("/api/mobile/app/announcements") ||
                context.Request.Path.StartsWithSegments("/api/mobile/fan-community/network") ||
                IsFanSocialJsonWrite(context.Request) ||
                (HttpMethods.IsPut(context.Request.Method) && context.Request.Path.StartsWithSegments("/api/mobile/fan-community/posts")) ||
                string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/api/mobile/fan-community/profile", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/api/mobile/profile", StringComparison.OrdinalIgnoreCase))
            {
                // Only the private scan intake accepts three UHD frames. Keep the smaller
                // limit on every other FootVers request, including withdrawals.
                var scanUpload = HttpMethods.IsPost(context.Request.Method) &&
                    string.Equals(context.Request.Path.Value, "/api/mobile/footvers/world/scans", StringComparison.Ordinal);
                long limit = scanUpload ? LefteriaFc.Application.FootVersWorld.FootVersScanLimits.RequestBytes : 16 * 1024;
                if (context.Request.ContentLength > limit)
                {
                    context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                    return;
                }
                if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
                    feature.MaxRequestBodySize = limit;
            }
        }
        await next(context);
    });

    public static IEndpointRouteBuilder MapMobileIdentity(this IEndpointRouteBuilder endpoints)
    {
        MapFootVers(endpoints);
        var auth = endpoints.MapGroup("/api/mobile/auth").WithTags("Mobile identity");
        auth.MapPost("/exchange-legacy",(HttpContext context,MobileAuthService service,ILegacyMobileTokenValidator validator,CancellationToken token)=>
                Execute(()=>service.ExchangeLegacyAsync(validator,LegacyBearer(context),RequestContext(context),token),context))
            .AllowAnonymous().WithMetadata(new LegacyExchangeMetadata())
            .WithName("ExchangeLegacyMobileSession").Produces<MobileLoginResult>().WithMobileErrors();
        auth.MapPost("/request-otp", (OtpRequestBody body, MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.RequestOtpAsync(body.Phone, RequestContext(context), token), context))
            .WithName("RequestMobileOtp").Produces<OtpRequestResult>().WithMobileErrors();
        auth.MapPost("/register-fan", (FanRegistrationBody body, MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.RegisterFanAsync(new(body.Phone, body.FirstName, body.LastName, body.Name, body.Birthday), RequestContext(context), token), context))
            .WithName("RegisterMobileFan").Produces<FanRegistrationResult>().WithMobileErrors();
        auth.MapPost("/verify-otp", (OtpVerificationBody body, MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.VerifyOtpAsync(new(body.Phone, body.Code, body.Role, body.RequestedRole,
                    ParseRemember(body.RememberDays)), RequestContext(context), token), context))
            .WithName("VerifyMobileOtp").Produces<MobileVerificationResult>().WithMobileErrors();
        auth.MapPost("/switch-role", (RoleSwitchBody body, MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.SwitchRoleAsync(MobilePrincipal.Read(context.User), body.Role, RequestContext(context), token), context))
            .RequireAuthorization(IdentityServices.Policy).WithName("SwitchMobileRole").Produces<MobileRoleSwitchResult>().WithMobileErrors();
        // Private exact-path endpoint; the frozen client contract stays unchanged.
        auth.MapPost("/training-session/logout", (MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(async () => new { revoked = await service.LogoutTrainingSessionAsync(
                    MobilePrincipal.Read(context.User), token) }, context))
            .RequireAuthorization(IdentityServices.Policy).WithName("LogoutMobileTrainingSession")
            .ExcludeFromDescription().WithMobileErrors();
        auth.MapGet("/me", (MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.GetMeAsync(MobilePrincipal.Read(context.User), token), context))
            .RequireAuthorization(IdentityServices.Policy).WithName("GetMobileIdentity").Produces<MobileUserDto>().WithMobileErrors();
        auth.MapPut("/me", (MobileProfilePreferenceBody body, MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.UpdateFavoriteTeamAsync(MobilePrincipal.Read(context.User),
                    body.FavoriteTeam.ValueKind != JsonValueKind.Undefined, ParseFavoriteTeam(body.FavoriteTeam), token), context))
            .RequireAuthorization(IdentityServices.Policy).WithName("UpdateMobileProfilePreference")
            .Produces<MobileProfilePreferenceResult>().WithMobileErrors();

        endpoints.MapPut("/api/mobile/profile", (MobileProfileUpdateBody body, MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.UpdateProfileAsync(MobilePrincipal.Read(context.User), body.ToCommand(), token), context))
            .RequireAuthorization(IdentityServices.Policy).WithTags("Mobile profile")
            .WithName("UpdateMobileProfile").Produces<MobileUserDto>()
            .Produces(StatusCodes.Status413PayloadTooLarge).WithMobileErrors();

        var management = endpoints.MapGroup("/api/mobile/management").WithTags("Mobile organization")
            .RequireAuthorization(IdentityServices.Policy);
        management.MapGet("/workspace", (HttpContext context, LefteriaFc.Infrastructure.ClubCalendar.PostgresManagementTerritory store, CancellationToken token) =>
                Execute(() => store.ReadAsync(MobilePrincipal.Read(context.User),token),context))
            .WithName("GetMobileManagementWorkspace").Produces<MobileOrganizationContextDto>().WithMobileErrors();
        management.MapGet("/organization", (MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.GetOrganizationAsync(MobilePrincipal.Read(context.User), token), context))
            .WithName("GetMobileOrganization").Produces<MobileOrganizationContextDto>().WithMobileErrors();
        management.MapPost("/organization", (OrganizationSelectionBody body, MobileAuthService service, HttpContext context, CancellationToken token) =>
                Execute(() => service.SelectOrganizationAsync(MobilePrincipal.Read(context.User), body.OrganizationId, token), context))
            .WithName("SelectMobileOrganization").Produces<MobileOrganizationContextDto>().WithMobileErrors();
        MapMobileAvatar(endpoints);
        MapFanCommunityProfile(endpoints);
        MapFanCommunityPosts(endpoints);
        MapOfficialFanReels(endpoints);
        MapFanCommunityNetwork(endpoints);
        MapFanSocial(endpoints);
        return endpoints;
    }

    private static bool IsFanSocialJsonWrite(HttpRequest request)
    {
        if (!request.Path.StartsWithSegments("/api/mobile/fan-community/social", out var remaining)) return false;
        var parts = remaining.Value?.Trim('/').ToLowerInvariant().Split('/') ?? [];
        if (HttpMethods.IsPut(request.Method))
            return parts is ["posts", _] or ["posts", _, "like"] or ["posts", _, "comments", _] or ["player-links", _];
        return HttpMethods.IsPost(request.Method) &&
            parts is ["posts", _, "publication"] or ["targets", _, _, "relationships"];
    }

    public static RememberDeviceSelection ParseRemember(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined => new(false, null),
        JsonValueKind.Null => new(true, null),
        JsonValueKind.Number when value.GetRawText() is "30" or "60" or "90" => new(true, value.GetInt32()),
        _ => throw new MobileAuthException(MobileAuthFaultKind.Validation, MobileAuthErrorCode.InvalidRememberSelection,
            "Επιλέξτε 30, 60 ή 90 ημέρες.")
    };

    private static string? ParseFavoriteTeam(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        JsonValueKind.String => value.GetString(),
        _ => throw new MobileAuthException(MobileAuthFaultKind.Validation, MobileAuthErrorCode.InvalidTeamPreference,
            "Επιλέξτε πρώτη ομάδα, ακαδημία ή και τις δύο.")
    };

    internal static Task<IResult> Execute<T>(Func<Task<T>> action, HttpContext context) =>
        ExecuteResult(async () => TypedResults.Ok(await action()), context);

    private static async Task<IResult> ExecuteResult(Func<Task<IResult>> action, HttpContext context)
    {
        try { return await action(); }
        catch (MobileAuthException exception)
        {
            if (exception.RetryAfterSeconds is { } retry)
                context.Response.Headers.RetryAfter = retry.ToString(CultureInfo.InvariantCulture);
            return TypedResults.Json(new MobileAuthError(exception.Detail,
                JsonNamingPolicy.SnakeCaseLower.ConvertName(exception.Code.ToString())), statusCode: exception.Kind switch
                {
                    MobileAuthFaultKind.BadRequest => 400, MobileAuthFaultKind.Unauthorized => 401,
                    MobileAuthFaultKind.Forbidden => 403, MobileAuthFaultKind.Conflict => 409,
                    MobileAuthFaultKind.NotFound => 404,
                    MobileAuthFaultKind.Validation => 422, MobileAuthFaultKind.PayloadTooLarge => 413, MobileAuthFaultKind.TooManyRequests => 429,
                    _ => 503
                });
        }
        catch (MobileSessionAccessException)
        {
            return TypedResults.Json(new MobileAuthError("Token expired", "session_expired"), statusCode: 401);
        }
    }

    internal static RouteHandlerBuilder WithMobileErrors(this RouteHandlerBuilder endpoint)
    {
        foreach (var code in new[] { 400, 401, 403, 404, 422, 429, 503 }) endpoint.Produces<MobileAuthError>(code);
        return endpoint;
    }

    private static MobileAuthRequestContext RequestContext(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        var client = address is null ? "unknown" : address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString();
        var agent = context.Request.Headers.UserAgent.ToString();
        var platform = agent.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || agent.Contains("iPad", StringComparison.OrdinalIgnoreCase)
            ? "iOS" : agent.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Android" : "Web/PWA";
        return new(client, platform);
    }

    private static string? LegacyBearer(HttpContext context)
    {
        var values=context.Request.Headers.Authorization;
        if(values.Count!=1||values[0] is not { } value||!value.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase))return null;
        return value[7..];
    }
}

internal sealed record LegacyExchangeMetadata;
