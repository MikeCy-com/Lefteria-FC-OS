using System.Data.Common;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Api.Identity;

internal static class FootVersAccess
{
    internal static async Task ValidateAsync(TokenValidatedContext context)
    {
        var principal = context.Principal!;
        var services = context.HttpContext.RequestServices;
        var path = context.Request.Path;
        // All FootVers claims are single-valued. Never let a first-match
        // identity read choose between conflicting clients, roles or subjects.
        if (!Allowed(path) || !principal.HasClaim("client", "footvers") ||
            principal.Claims.GroupBy(c => c.Type, StringComparer.OrdinalIgnoreCase).Any(group => group.Skip(1).Any()))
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
        path.Value is "/api/mobile/footvers/subscription-plans" or "/api/mobile/footvers/subscription-orders" ||
        path.Value is "/api/mobile/footvers/settings" or "/api/mobile/footvers/profile-page" or "/api/mobile/footvers/pages" ||
        path.StartsWithSegments("/api/mobile/footvers/world") || path.StartsWithSegments("/api/mobile/footvers/alerts") ||
        path.StartsWithSegments("/api/mobile/fan-community") || path.StartsWithSegments("/api/mobile/fan-reels") ||
        path.StartsWithSegments("/api/mobile/fixtures") || path.StartsWithSegments("/api/mobile/polls") ||
        path.StartsWithSegments("/api/mobile/potm") || path.StartsWithSegments("/api/mobile/predictions");
}
