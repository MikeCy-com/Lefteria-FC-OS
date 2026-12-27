using System.Data.Common;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Api.Identity;

internal static class FootVersAccess
{
    // A previous OS deployment that only recognises the original audience must
    // reject a FootVers token as well. A client string alone would not ensure this.
    internal static string Audience(MobileAuthOptions settings) => settings.Audience + ":footvers";

    internal static async Task ValidateAsync(TokenValidatedContext context, MobileAuthOptions settings)
    {
        var principal = context.Principal!;
        var services = context.HttpContext.RequestServices;
        var path = context.Request.Path;
        if (principal.FindFirst("aud")?.Value != Audience(settings) ||
            principal.FindFirst("client")?.Value != "footvers" ||
            !services.GetRequiredService<FootVersRegistry>().Enabled || !Allowed(path))
        {
            context.Fail("FootVers access denied.");
            return;
        }

        try
        {
            var session = MobilePrincipal.Read(principal);
            if (!session.IsFootVers || session.Role != MobileRole.Fan || session.TrainingGeneration < 1)
            {
                context.Fail("Invalid FootVers identity.");
                return;
            }
            // Logout itself verifies the exact session and permits idempotent retry.
            if (path == "/api/mobile/auth/training-session/logout") return;
            var db = services.GetRequiredService<LefteriaDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT identity.assert_training_mobile_session({session.DeviceSessionId},{session.TrainingGeneration},
                    {session.IdentityId},{session.NormalizedPhone},'fan',{session.ExpiresAt})
                """, context.HttpContext.RequestAborted);
        }
        catch (MobileAuthException) { context.Fail("Invalid FootVers identity."); }
        catch (Npgsql.PostgresException e) when (e.SqlState == "42501") { context.Fail("Expired FootVers session."); }
        catch (DbException)
        {
            context.HttpContext.Items["CommunicationDatabaseUnavailable"] = true;
            context.Fail("FootVers temporarily unavailable.");
        }
    }

    // Only the existing fan surfaces. In particular no role selection, club
    // communication, academy/management, finance, training or other auth paths.
    private static bool Allowed(PathString path) =>
        path.Value is "/api/mobile/auth/me" or "/api/mobile/auth/training-session/logout" or
            "/api/mobile/profile" or "/api/mobile/profile/avatar" or "/api/mobile/players-list" ||
        path.Value == "/api/mobile/footvers/settings" ||
        path.StartsWithSegments("/api/mobile/footvers/world") || path.StartsWithSegments("/api/mobile/footvers/alerts") ||
        path.StartsWithSegments("/api/mobile/fan-community") || path.StartsWithSegments("/api/mobile/fan-reels") ||
        path.StartsWithSegments("/api/mobile/fixtures") || path.StartsWithSegments("/api/mobile/polls") ||
        path.StartsWithSegments("/api/mobile/potm") || path.StartsWithSegments("/api/mobile/predictions");
}
