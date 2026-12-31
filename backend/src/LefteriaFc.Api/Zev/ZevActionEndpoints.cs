using System.Globalization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Zev;

public static class ZevActionEndpoints
{
    public static void MapZevActions(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/actions")
            .RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV Actions");
        Register(group.MapGet("",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            return TypedResults.Ok(await ZevActionStore.ReadAsync(db,digest,ct));
        }),"ReadZevActions").Produces<ZevActionBoard>();
        Register(group.MapGet("/debtors",async (string? month,int? offset,HttpContext http,
            WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>{
            var digest=Require(http,secrets,allowDebtorQuery:true);
            if(month is null||month.Length!=7||
               !DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var selected)||
               !ZevDebtorPolicy.ValidFilter(selected,offset??0))
                throw new WebAdminException(422,"zev_invalid","Select a valid Academy fee month.");
            return TypedResults.Ok(await ZevActionStore.ReadDebtorsAsync(db,digest,selected,offset??0,ct));
        }),"ReadZevDebtors").Produces<ZevDebtorReport>();
        Register(group.MapPost("",async (ZevActionCommand body,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevActionPolicy.Valid(body))throw new WebAdminException(422,"zev_invalid","Check the ZEV action.");
            return TypedResults.Ok(await ZevActionStore.RunAsync(db,digest,body,ct));
        }),"ExecuteZevAction").Produces<ZevActionReceipt>();
    }

    private static RouteHandlerBuilder Register(RouteHandlerBuilder route,string name)=>
        route.WithName(name).Produces<WebAdminError>(400).Produces<WebAdminError>(401)
          .Produces<WebAdminError>(403).Produces<WebAdminError>(409).Produces<WebAdminError>(422).Produces<WebAdminError>(503);

    private static string Require(HttpContext http,IWebAdminSecrets secrets,bool allowDebtorQuery=false)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(allowDebtorQuery
            ? http.Request.Query["month"].Count!=1||http.Request.Query.Any(p=>p.Key is not ("month" or "offset")||p.Value.Count!=1)
            : http.Request.Query.Count!=0)
            throw new WebAdminException(400,"zev_invalid","Unexpected ZEV query.");
        if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
           http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie||!secrets.IsToken(cookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!ZevMonitorPolicy.Allows(session.User))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        return secrets.TokenDigest(cookie);
    }
}
