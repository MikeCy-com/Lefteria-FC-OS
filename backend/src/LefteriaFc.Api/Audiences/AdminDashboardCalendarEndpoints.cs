using System.Globalization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.Audiences;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;

namespace LefteriaFc.Api.Audiences;

public static class AdminDashboardCalendarEndpoints
{
    public static IEndpointRouteBuilder MapAdminDashboardCalendar(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/football/calendar",
            async (string organization_id, string month, WebAdminService admin,
                IAdminDashboardCalendar calendar, HttpContext context, CancellationToken token) =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                context.Response.Headers.Pragma = "no-cache";
                var query = context.Request.Query;
                if (query.Count != 2 || query["organization_id"].Count != 1 || query["month"].Count != 1 ||
                    organization_id is not ("lefteria_fc" or "lefteria_fc_academy") ||
                    !DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,
                        DateTimeStyles.None,out var start) || start.Year is <2000 or >2100)
                    return Results.Json(new WebAdminError("Choose one organization and month.","invalid_calendar_scope"),statusCode:400);
                var cookie = context.Request.Cookies[WebAdminServices.CookieName];
                var session = await admin.CurrentAsync(cookie,token);
                if (session is null)
                    return Results.Json(new WebAdminError("Sign in again.","not_authenticated"),statusCode:401);
                var role = session.User.Role;
                var coach = role=="coach";
                var capability = (organization_id=="lefteria_fc" ? "teams:" : "academy:") +
                    (coach ? "read_assigned" : "read");
                if (role is not ("manager" or "super_admin" or "coach") ||
                    !session.User.Organizations.Any(org => org.Id==organization_id) ||
                    !AdminPermissions.Has(role,capability) || !AdminPermissions.Has(role,"fixtures:read") ||
                    !AdminPermissions.Has(role,coach ? "training:read_assigned" : "training:read") ||
                    (!coach && !AdminPermissions.Has(role,"events:read")))
                    return Results.Json(new WebAdminError("Access denied.","not_authorized"),statusCode:403);
                var page = await calendar.ReadAsync(cookie!,organization_id,start,token);
                if (coach && page.Events.Any(item => item.Kind is not ("training" or "match") || item.Groups.Count==0))
                    return Results.Json(new WebAdminError("The calendar is unavailable.","calendar_unavailable"),statusCode:503);
                return Results.Ok(page);
            })
            .RequireAuthorization(WebAdminServices.Policy)
            .WithTags("Football administration")
            .WithName("GetAdminDashboardCalendar")
            .WithSummary("Read one YYYY-MM calendar month for an exact organization and current assignments.")
            .Produces<AdminCalendarMonthDto>()
            .Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401)
            .Produces<WebAdminError>(403)
            .Produces<WebAdminError>(503);
        return endpoints;
    }
}
