using System.Globalization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.ClubCalendar;

namespace LefteriaFc.Api.Attendance;

public static class MobileCoachAttendanceEndpoints
{
    public static IEndpointRouteBuilder MapMobileCoachAttendance(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/coach/attendance/stats", (
            string? month, HttpContext context, PostgresCoachAttendanceStore store, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            return MobileIdentityEndpoints.Execute(() =>
            {
                var actor = MobilePrincipal.Read(context.User);
                if (actor.Role != MobileRole.Coach)
                    throw new MobileAuthException(MobileAuthFaultKind.Forbidden,
                        MobileAuthErrorCode.RoleUnavailable, "Coach role required.");
                if (context.Request.Query.Count != 1 || context.Request.Query["month"].Count != 1 ||
                    month?.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var firstDay))
                    throw new MobileAuthException(MobileAuthFaultKind.BadRequest,
                        MobileAuthErrorCode.InvalidInput, "Choose a calendar month in YYYY-MM format.");
                return store.ReadAsync(actor, firstDay, cancellationToken);
            }, context);
        })
        .RequireAuthorization(IdentityServices.Policy)
        .WithTags("Mobile coach reports")
        .WithName("GetMobileCoachTrainingAttendance")
        .WithDescription("Recorded Academy training attendance for the coach's current assignments in the requested month. Only sessions with an attendance mark contribute.")
        .Produces<CoachTrainingAttendanceSummary>()
        .WithMobileErrors();
        return endpoints;
    }
}
