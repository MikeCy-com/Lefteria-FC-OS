using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Zev;

public static class ZevTeamEndpoints
{
    public static IServiceCollection AddZevTeam(this IServiceCollection services)
    {services.AddSingleton<IZevTeamProvider,ZevTeamProvider>();return services;}
    public static void MapZevTeam(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/team").RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV Team");
        Errors(group.MapGet("",async(HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            IZevTeamProvider provider,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            var snapshot=await ZevTeamStore.ReadAsync(db,digest,ct);
            return TypedResults.Ok(new ZevTeamBoard(provider.Enabled,snapshot.Team,snapshot.Meetings));
        }),"ReadZevTeam").Produces<ZevTeamBoard>();
        Errors(group.MapPut("",async(ZevTeamCommand input,HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevTeamPolicy.Valid(input))throw Invalid();
            return TypedResults.Ok(await ZevTeamStore.ConfigureAsync(db,digest,input,ct));
        }),"ConfigureZevTeam").Produces<ZevTeamConfiguration>();
        Errors(group.MapPost("/meetings",async(ZevMeetingCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,IZevTeamProvider provider,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevTeamPolicy.Valid(input))throw Invalid();
            if(!provider.Enabled)throw new WebAdminException(503,"zev_team_disabled","The local documentation meeting provider is unavailable.");
            var intake=await ZevTeamStore.ReserveAsync(db,digest,input,ct);
            if(!intake.Claimed)return TypedResults.Ok(intake.Meeting);
            var result=await provider.MeetAsync(input.Topic,input.Language,ct);
            // The reservation commits before dispatch. A cancellation retains its one-time identity.
            // PostgreSQL rechecks the live session, both organization grants and the lease on finish.
            return TypedResults.Ok(await ZevTeamStore.FinishAsync(db,digest,input.RequestId,result,ct));
        }),"CreateZevMeeting").Produces<ZevMeeting>();
    }
    private static RouteHandlerBuilder Errors(RouteHandlerBuilder route,string name)=>route.WithName(name)
        .Produces<WebAdminError>(400).Produces<WebAdminError>(401).Produces<WebAdminError>(403)
        .Produces<WebAdminError>(409).Produces<WebAdminError>(422).Produces<WebAdminError>(503);
    private static string Require(HttpContext http,IWebAdminSecrets secrets)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(http.Request.Query.Count!=0)throw Invalid();
        if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
            http.Request.Cookies[WebAdminServices.CookieName] is not {} cookie||!secrets.IsToken(cookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!ZevMonitorPolicy.Allows(session.User))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        return secrets.TokenDigest(cookie);
    }
    private static WebAdminException Invalid()=>new(422,"zev_team_invalid","Check the team request.");
}
