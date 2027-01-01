using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Zev;

public static class ZevBrainEndpoints
{
    public static IServiceCollection AddZevBrain(this IServiceCollection services)
    {
        services.AddSingleton<ZevBrainSettings>();
        services.AddSingleton<ZevWebSearch>();
        services.AddHttpClient("zev-web").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(ZevWebSearch.Handler);
        services.AddSingleton<IZevBrainModel,ZevBrainModel>();
        services.AddHttpClient("zev-brain").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler{
            AllowAutoRedirect=false,UseCookies=false,ActivityHeadersPropagator=null,MaxConnectionsPerServer=2,
            PooledConnectionLifetime=TimeSpan.FromMinutes(5)});
        return services;
    }

    public static void MapZevBrain(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/brain").RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV Brain");
        Errors(group.MapGet("/creations",async (HttpContext http,IWebAdminSecrets secrets,
            WebAdminService sessions,ZevWebSearch web,CancellationToken ct)=>{
            Require(http,secrets,false);
            var session=(WebAdminSessionDto)http.Items[typeof(WebAdminSessionDto)]!;
            var feed=await web.CreationsAsync(session.User,
                ()=>sessions.CurrentAsync(http.Request.Cookies[WebAdminServices.CookieName],ct),ct);
            return TypedResults.Ok(feed);
        }),"ReadZevCreations").Produces<ZevCreations>();

        Errors(group.MapPost("/web",async (ZevWebQuestion body,HttpContext http,IWebAdminSecrets secrets,
            WebAdminService sessions,ZevWebSearch web,CancellationToken ct)=>{
            Require(http,secrets,false);
            var session=(WebAdminSessionDto)http.Items[typeof(WebAdminSessionDto)]!;
            var answer=await web.SearchAsync(session.User,body,
                ()=>sessions.CurrentAsync(http.Request.Cookies[WebAdminServices.CookieName],ct),ct);
            return TypedResults.Ok(answer);
        }),"SearchZevWeb").Produces<ZevWebAnswer>().Produces<WebAdminError>(429);

        Errors(group.MapGet("",async (string? scope,string? search,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevBrainSettings settings,CancellationToken ct)=>{
            var digest=Require(http,secrets,true);
            if((scope!=null&&!ZevBrainPolicy.Scope(scope))||(search!=null&&(search.Length>80||search.Any(char.IsControl))))
                throw Invalid();
            var board=await ZevBrainStore.ReadAsync(db,digest,scope,search?.Trim(),ct);
            return TypedResults.Ok(new ZevBrainBoard(settings.EconomyAvailable,settings.AdvancedAvailable,
                board.KnowledgeTotal,board.PlanTotal,board.Knowledge,board.Plans.Select(ZevBrainPolicy.View).ToArray()));
        }),"ReadZevBrain").Produces<ZevBrainBoard>();

        Errors(group.MapPut("/knowledge",async (ZevKnowledgeCommand body,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,CancellationToken ct)=>{
            var digest=Require(http,secrets,false);
            if(!ZevBrainPolicy.Valid(body))throw Invalid();
            return TypedResults.Ok(await ZevBrainStore.PutAsync(db,digest,body,ct));
        }),"PutZevKnowledge").Produces<ZevKnowledge>();

        Errors(group.MapPost("/plans",async (ZevPlanCommand body,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevBrainSettings settings,IZevBrainModel model,CancellationToken ct)=>{
            var digest=Require(http,secrets,false);
            if(!ZevBrainPolicy.Valid(body))throw Invalid();
            var tier=ZevBrainPolicy.SelectTier(body,settings.EconomyAvailable,settings.AdvancedAvailable);
            var result=await ZevBrainStore.CreateAsync(db,digest,body,tier,ct);
            var plan=result.Plan;
            if(result.Claimed)
            {
                // Commit the bounded local plan first. No duplicated paid call
                // after a timeout/restart. Unknown model output keeps local plan.
                var approach=await model.SelectApproachAsync(plan.Goal,plan.Priority,plan.ModelTier,ct);
                plan=await ZevBrainStore.FinishAsync(db,digest,plan.Id,
                    ZevBrainPolicy.Approach(approach)?approach:null,ct);
            }
            return TypedResults.Ok(ZevBrainPolicy.View(plan));
        }),"CreateZevPlan").Produces<ZevPlanView>();
    }

    private static RouteHandlerBuilder Errors(RouteHandlerBuilder route,string name)=>
        route.WithName(name).Produces<WebAdminError>(400).Produces<WebAdminError>(401)
          .Produces<WebAdminError>(403).Produces<WebAdminError>(409).Produces<WebAdminError>(422).Produces<WebAdminError>(503);

    private static string Require(HttpContext http,IWebAdminSecrets secrets,bool allowFilters)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(http.Request.Query.Any(p=>!allowFilters||p.Key is not ("scope" or "search")||p.Value.Count!=1))throw Invalid();
        if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
           http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie||!secrets.IsToken(cookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!ZevMonitorPolicy.Allows(session.User))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        return secrets.TokenDigest(cookie);
    }

    private static WebAdminException Invalid()=>new(422,"zev_invalid","Check the ZEV brain request.");
}
