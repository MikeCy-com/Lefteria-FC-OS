using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.WebAdmin;

public sealed record AdminSmsVerificationCommand(string? ChallengeToken,string? Code)
{
    public override string ToString() => "Administrator SMS verification (redacted)";
}
public sealed record AdminSmsOwnRequestCommand(string? CurrentPassword,bool? Enabled)
{
    public override string ToString() => "Own SMS preference request (redacted)";
}
public sealed record AdminSmsOwnConfirmCommand(string? ChallengeToken,string? Code,bool? Enabled)
{
    public override string ToString() => "Own SMS preference verification (redacted)";
}

public static class WebAdminSmsEndpoints
{
    public static IEndpointRouteBuilder MapWebAdminSms(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/admin/auth/sms/login",async (WebAdminLoginCommand command,
            WebAdminService service,HttpContext context,CancellationToken token) =>
            Results.Json(await service.BeginSmsLoginAsync(command,Client(context),token),statusCode:202))
            .WithName("BeginOptInAdminSmsLogin").WithTags("Web administration").ExcludeFromDescription();
        endpoints.MapPost("/api/admin/auth/sms/verify",async (AdminSmsVerificationCommand command,
            WebAdminService service,HttpContext context,CancellationToken token) =>
        {
            var result=await service.CompleteSmsLoginAsync(command.ChallengeToken,command.Code,Client(context),token);
            context.Response.Cookies.Append(WebAdminServices.CookieName,result.Token,new CookieOptions
            {
                Secure=true,HttpOnly=true,SameSite=SameSiteMode.Lax,Path="/",IsEssential=true,
                Expires=result.Session.ExpiresAt,MaxAge=result.Session.ExpiresAt-DateTimeOffset.UtcNow
            });
            return TypedResults.Ok(result.Session);
        }).WithName("VerifyOptInAdminSmsLogin").WithTags("Web administration").ExcludeFromDescription();

        endpoints.MapGet("/api/admin/auth/profile/sms-2fa",async (WebAdminService service,HttpContext context,CancellationToken token) =>
            TypedResults.Ok(await service.ReadOwnSmsSettingAsync(Cookie(context),token)))
            .RequireAuthorization(WebAdminServices.Policy).WithName("ReadOwnAdminSmsPreference")
            .WithTags("Web administration").ExcludeFromDescription();
        endpoints.MapPost("/api/admin/auth/profile/sms-2fa/request",async (AdminSmsOwnRequestCommand command,
            WebAdminService service,HttpContext context,CancellationToken token) =>
            Results.Json(await service.BeginOwnSmsSettingChangeAsync(Cookie(context),command.CurrentPassword,
                Setting(command.Enabled),Client(context),token),statusCode:202))
            .RequireAuthorization(WebAdminServices.Policy).WithName("RequestOwnAdminSmsPreference")
            .WithTags("Web administration").ExcludeFromDescription();
        endpoints.MapPost("/api/admin/auth/profile/sms-2fa/confirm",async (AdminSmsOwnConfirmCommand command,
            WebAdminService service,HttpContext context,CancellationToken token) =>
        {
            await service.CompleteOwnSmsSettingChangeAsync(Cookie(context),command.ChallengeToken,command.Code,
                Setting(command.Enabled),Client(context),token);
            context.Response.Cookies.Delete(WebAdminServices.CookieName,new CookieOptions
            { Secure=true,HttpOnly=true,SameSite=SameSiteMode.Lax,Path="/" });
            return TypedResults.NoContent();
        }).RequireAuthorization(WebAdminServices.Policy).WithName("ConfirmOwnAdminSmsPreference")
            .WithTags("Web administration").ExcludeFromDescription();
        return endpoints;
    }

    private static string? Cookie(HttpContext context) => context.Request.Cookies[WebAdminServices.CookieName];
    private static string Client(HttpContext context)
    {
        var address=context.Connection.RemoteIpAddress;
        return address?.IsIPv4MappedToIPv6==true ? address.MapToIPv4().ToString() : address?.ToString()??"unknown";
    }
    private static bool Setting(bool? enabled) => enabled ??
        throw new WebAdminException(422,"invalid_admin_sms_setting","Choose whether SMS verification is enabled.");
}
