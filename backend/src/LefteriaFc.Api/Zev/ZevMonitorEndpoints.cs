using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Zev;

public static class ZevMonitorEndpoints
{
    public static void MapZevMonitor(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/monitor")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV");
        Register(group.MapGet("",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevMonitorSettings settings,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            return TypedResults.Ok(new ZevMonitorBoard(settings.Enabled,await ZevMonitorStore.ReadAsync(db,digest,ct)));
        }),"ReadZevMonitor");
        Register(group.MapPut("/settings",async (ZevMonitorSettingsCommand body,HttpContext http,
            WebAdminConnections db,IWebAdminSecrets secrets,ZevMonitorSettings settings,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevMonitorPolicy.Valid(body))throw new WebAdminException(422,"zev_invalid","Check the ZEV settings.");
            if(body.Enabled&&!settings.Enabled)throw new WebAdminException(409,"zev_worker_disabled","The ZEV worker is not enabled on this host.");
            return TypedResults.Ok(new ZevMonitorBoard(settings.Enabled,await ZevMonitorStore.ConfigureAsync(db,digest,body,ct)));
        }),"ConfigureZevMonitor");
        Register(group.MapPost("/jobs",async (ZevMonitorRequest body,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevMonitorSettings settings,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(body.RequestId==Guid.Empty)throw new WebAdminException(422,"zev_invalid","Check the ZEV request.");
            return TypedResults.Ok(new ZevMonitorBoard(settings.Enabled,await ZevMonitorStore.EnqueueAsync(db,digest,body.RequestId,ct)));
        }),"EnqueueZevMonitor");
        Register(group.MapPost("/jobs/{id:guid}/cancel",async (Guid id,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevMonitorSettings settings,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(id==Guid.Empty)throw new WebAdminException(422,"zev_invalid","Check the ZEV request.");
            return TypedResults.Ok(new ZevMonitorBoard(settings.Enabled,await ZevMonitorStore.CancelAsync(db,digest,id,ct)));
        }),"CancelZevMonitor");
    }

    private static void Register(RouteHandlerBuilder route,string name) =>
        route.WithName(name).Produces<ZevMonitorBoard>().Produces<WebAdminError>(400)
            .Produces<WebAdminError>(401).Produces<WebAdminError>(403).Produces<WebAdminError>(409)
            .Produces<WebAdminError>(422).Produces<WebAdminError>(503);

    private static string Require(HttpContext http,IWebAdminSecrets secrets)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(http.Request.Query.Count!=0)throw new WebAdminException(400,"zev_invalid","Unexpected ZEV query.");
        if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session ||
           http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie || !secrets.IsToken(cookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!ZevMonitorPolicy.Allows(session.User))
            throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        return secrets.TokenDigest(cookie);
    }
}
