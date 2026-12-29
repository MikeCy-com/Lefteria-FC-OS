using System.Net;
using System.Security.Cryptography;
using System.Text;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LefteriaFc.Api.Identity;

public static class IdentityServices
{
    public const string Scheme = "Mobile";
    public const string Policy = "MobileIdentity";

    public static IServiceCollection AddMobileIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MobileAuthOptions>().Bind(configuration.GetSection("MobileAuth"))
            .Validate(x => MobileAuthOptions.IsStrongKey(x.SigningKey), "MobileAuth:SigningKey must be base64 encoding at least 32 random bytes.")
            .Validate(x => MobileAuthOptions.IsStrongKey(x.OtpKey), "MobileAuth:OtpKey must be base64 encoding at least 32 random bytes.")
            .Validate(x => !string.IsNullOrWhiteSpace(x.Issuer) && !string.IsNullOrWhiteSpace(x.Audience), "Mobile token issuer and audience are required.")
            .ValidateOnStart();
        services.AddOptions<TwilioSmsOptions>().Bind(configuration.GetSection("Twilio"));
        services.AddOptions<LegacyMobileBridgeOptions>().Bind(configuration.GetSection("LegacyMobileBridge"))
            .Validate(LegacyMobileBridgeOptions.IsValid,"Enabled legacy bridge requires its literal signing secret, independent fingerprint key and bounded UTC acceptance window.")
            .Validate<IOptions<MobileAuthOptions>>((legacy,mobile)=>DistinctLegacyKeys(legacy,mobile.Value),
                "Legacy, fingerprint, rewrite signing and OTP keys must be independent.")
            .ValidateOnStart();
        services.AddSingleton<ILegacyMobileTokenValidator,LegacyMobileTokenValidator>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IOtpProtector, HmacOtpProtector>();
        services.AddSingleton<IMobileTokenIssuer, JwtMobileTokenIssuer>();
        services.AddScoped<IAuthThrottle, PostgresAuthThrottle>();
        services.AddScoped<IMobileAuthRepository, PostgresMobileAuthRepository>();
        services.AddScoped<MobileAuthService>();
        services.AddSingleton(sp => new FootVersRegistry(configuration["FootVers:IssuerOrigin"],
            configuration["FootVers:AppOrigin"], sp.GetRequiredService<IOptions<MobileAuthOptions>>().Value.TrainingSessionTrackingEnabled));
        services.AddScoped<IFootVersStore, PostgresFootVersStore>();
        services.AddScoped<FootVersService>();
        services.AddHttpClient<ISmsSender, TwilioSmsSender>(client =>
        {
            client.Timeout=TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize=4096;
        }).ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler
        {
            AllowAutoRedirect=false,UseCookies=false
        }).RemoveAllLoggers();

        services.AddPlayerX(configuration);
        services.AddAuthentication().AddJwtBearer(Scheme, _ => { });
        services.AddOptions<JwtBearerOptions>(Scheme).Configure<IOptions<MobileAuthOptions>, FootVersRegistry>((options, configured, registry) =>
        {
            var settings = configured.Value;
            var footVersAudience = registry.SessionAudience(settings.Audience);
            options.MapInboundClaims = false;
            options.ForwardDefaultSelector = PlayerXIdentity.Forward;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(settings.SigningKey)),
                RequireSignedTokens = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ValidateIssuer = true, ValidIssuer = settings.Issuer,
                ValidateAudience = true, ValidAudience = settings.Audience,
                ValidAudiences = footVersAudience is null ? null : [footVersAudience],
                IgnoreTrailingSlashWhenValidatingAudience = false,
                ValidateLifetime = true, RequireExpirationTime = true, ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    // JWT validation permits any matching audience in a list.
                    // These sessions are issued to exactly one application.
                    if (context.Principal is not { } principal ||
                        principal.FindAll("aud").ToArray() is not [{ Value: var audience }])
                    {
                        context.Fail("Invalid mobile audience.");
                        return;
                    }
                    if (footVersAudience is not null && audience == footVersAudience)
                    {
                        await FootVersAccess.ValidateAsync(context);
                        return;
                    }
                    if (audience != settings.Audience || principal.FindAll("client").Any())
                    {
                        context.Fail("Invalid mobile client.");
                        return;
                    }
                    var role=context.Principal?.FindFirst("role")?.Value;
                    if(role is not ("management" or "player" or "coach") ||
                        !context.Request.Path.StartsWithSegments("/api/mobile") ||
                        context.Request.Path.StartsWithSegments("/api/mobile/auth"))return;
                    try
                    {
                        var session=MobilePrincipal.Read(context.Principal!);
                        if(role is "player" or "coach")
                        {
                            // Existing Team and Training Hub endpoints enforce their own
                            // tracked-session contracts. This guard covers communication only.
                            if(!CommunicationPath(context.Request.Path))return;
                            // Legacy JWTs also carry a device sid; only a positive training generation proves tracking.
                            var tracked=session.TrainingGeneration>0;
                            if(!tracked)
                            {
                                if(role=="player"&&PlayerCommunicationRequiresTrackedSession(context.Request))
                                {
                                    context.HttpContext.Items["PlayerCommunicationSessionRequired"]=true;
                                    context.Fail("This communication feature requires a tracked player session.");
                                }
                                return; // Preserve legacy shared chat and other established member routes.
                            }
                            var database=context.HttpContext.RequestServices.GetRequiredService<LefteriaDbContext>();
                            await database.Database.ExecuteSqlInterpolatedAsync($"""
                                SELECT identity.assert_training_mobile_session({session.DeviceSessionId},{session.TrainingGeneration},
                                  {session.IdentityId},{session.NormalizedPhone},{session.Role.ToWireValue()},{session.ExpiresAt.ToUniversalTime()})
                                """,context.HttpContext.RequestAborted);
                        }
                        else
                        {
                            var store=context.HttpContext.RequestServices.GetRequiredService<LefteriaFc.Infrastructure.ClubCalendar.PostgresManagementTerritory>();
                            if(!await store.SessionCurrentAsync(session,context.HttpContext.RequestAborted))context.Fail("Management session expired.");
                        }
                    }
                    catch(MobileAuthException){context.Fail("Invalid mobile session.");}
                    catch(Npgsql.PostgresException exception) when(exception.SqlState=="42501")
                    {context.Fail("Invalid mobile session.");}
                    catch(System.Data.Common.DbException)
                    {
                        context.HttpContext.Items[role is "player" or "coach"?"CommunicationDatabaseUnavailable":"ManagementDatabaseUnavailable"]=true;
                        context.Fail("Mobile access is temporarily unavailable.");
                    }
                },
                OnChallenge = async context =>
                {
                    context.HandleResponse();
                    if(context.HttpContext.Items.ContainsKey("PlayerCommunicationSessionRequired"))
                    {
                        context.Response.StatusCode=StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsJsonAsync(new MobileAuthError("Sign in again to use player communication","communication_session_required"));
                        return;
                    }
                    if(context.HttpContext.Items.ContainsKey("CommunicationDatabaseUnavailable"))
                    {
                        context.Response.StatusCode=StatusCodes.Status503ServiceUnavailable;
                        await context.Response.WriteAsJsonAsync(new MobileAuthError("Mobile access unavailable","roster_unavailable"));
                        return;
                    }
                    if(context.HttpContext.Items.ContainsKey("ManagementDatabaseUnavailable"))
                    {
                        context.Response.StatusCode=StatusCodes.Status503ServiceUnavailable;
                        await context.Response.WriteAsJsonAsync(new MobileAuthError("Management access unavailable","organization_unavailable"));
                        return;
                    }
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await context.Response.WriteAsJsonAsync(new MobileAuthError("Not authenticated", "not_authenticated"));
                },
                OnForbidden = async context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new MobileAuthError("Not authorized", "not_authorized"));
                }
            };
        });
        services.AddAuthorization(options => options.AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(Scheme).RequireAuthenticatedUser().RequireClaim("type", "mobile_access")));
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            foreach (var value in configuration.GetSection("Http:KnownProxies").Get<string[]>() ?? [])
            {
                if (!IPAddress.TryParse(value, out var address)) throw new InvalidOperationException("Http:KnownProxies must contain explicit IP addresses.");
                options.KnownProxies.Add(address);
            }
        });
        return services;
    }

    private static bool CommunicationPath(PathString path) =>
        path.StartsWithSegments("/api/mobile/private") || path.StartsWithSegments("/api/mobile/chat") ||
        path.StartsWithSegments("/api/mobile/app/notifications") || path.StartsWithSegments("/api/mobile/app/announcements");

    private static bool PlayerCommunicationRequiresTrackedSession(HttpRequest request) =>
        request.Path.StartsWithSegments("/api/mobile/private") ||
        request.Path.StartsWithSegments("/api/mobile/app/notifications") ||
        request.Path.StartsWithSegments("/api/mobile/chat/unread-summary") ||
        (request.Path.StartsWithSegments("/api/mobile/chat/groups") && request.Query["channel"].Any(value=>value=="players"));

    private static bool DistinctLegacyKeys(LegacyMobileBridgeOptions legacy,MobileAuthOptions mobile)
    {
        if(!legacy.Enabled)return true;
        if(!MobileAuthOptions.IsStrongKey(legacy.FingerprintKey)||!MobileAuthOptions.IsStrongKey(mobile.SigningKey)||
            !MobileAuthOptions.IsStrongKey(mobile.OtpKey)||legacy.SigningSecret is null)return false;
        var fingerprint=Convert.FromBase64String(legacy.FingerprintKey);
        var source=Encoding.UTF8.GetBytes(legacy.SigningSecret);
        var signing=Convert.FromBase64String(mobile.SigningKey);var otp=Convert.FromBase64String(mobile.OtpKey);
        return !CryptographicOperations.FixedTimeEquals(fingerprint,source)&&
            !CryptographicOperations.FixedTimeEquals(fingerprint,signing)&&!CryptographicOperations.FixedTimeEquals(fingerprint,otp)&&
            !CryptographicOperations.FixedTimeEquals(source,signing)&&!CryptographicOperations.FixedTimeEquals(source,otp)&&
            !CryptographicOperations.FixedTimeEquals(signing,otp);
    }
}
