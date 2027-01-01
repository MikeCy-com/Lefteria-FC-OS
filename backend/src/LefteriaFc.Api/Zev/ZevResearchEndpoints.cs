using System.Net.Sockets;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Zev;

public static class ZevResearchEndpoints
{
    public static IServiceCollection AddZevResearch(this IServiceCollection services)
    {
        services.AddSingleton<ZevResearchSettings>();
        services.AddSingleton<ZevResearchWorkerSettings>();
        services.AddHostedService<ZevResearchScheduleWorker>();
        services.AddSingleton<IZevResearchProvider,ZevResearchProvider>();
        services.AddHttpClient("zev-research").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(
            provider => ResearchHandler(provider.GetRequiredService<ZevResearchSettings>()));
        return services;
    }

    public static SocketsHttpHandler ResearchHandler(ZevResearchSettings settings)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect=false, UseCookies=false, UseProxy=false, ActivityHeadersPropagator=null,
            MaxConnectionsPerServer=2, PooledConnectionLifetime=TimeSpan.FromMinutes(5)
        };
        // Only the TCP destination changes. HttpClient still authenticates www.ebi.ac.uk
        // and encrypts the original HTTPS request end to end through the fixed relay.
        if (settings.Relay) handler.ConnectCallback = static async (context, ct) =>
        {
            if (context.DnsEndPoint is not { Host: "www.ebi.ac.uk", Port: 443 } ||
                context.InitialRequestMessage.RequestUri is not { Scheme: "https", Host: "www.ebi.ac.uk", Port: 443 })
                throw new HttpRequestException("Unexpected Europe PMC destination.");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay=true };
            try
            {
                await socket.ConnectAsync("zev-pmc", 8443, ct);
                return new NetworkStream(socket, ownsSocket:true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };
        return handler;
    }

    public static void MapZevResearch(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/research").RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV Research");
        Register(group.MapGet("",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevResearchSettings settings,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            var history=await ZevResearchStore.ReadAsync(db,digest,ct);
            return TypedResults.Ok(new ZevResearchBoard(settings.Enabled,history.Total,history.Searches));
        }),"ReadZevResearch").Produces<ZevResearchBoard>();

        Register(group.MapGet("/schedule",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevResearchWorkerSettings worker,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            return TypedResults.Ok(new ZevResearchScheduleBoard(worker.Enabled,await ZevResearchStore.ReadScheduleAsync(db,digest,ct)));
        }),"ReadZevResearchSchedule").Produces<ZevResearchScheduleBoard>();

        Register(group.MapPut("/schedule",async (ZevResearchScheduleCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevResearchWorkerSettings worker,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevResearchSchedulePolicy.Valid(input))throw Invalid();
            if(input.Enabled&&!worker.Enabled)throw new WebAdminException(409,"zev_research_worker_disabled","The research worker is not enabled on this host.");
            return TypedResults.Ok(new ZevResearchScheduleBoard(worker.Enabled,
                await ZevResearchStore.ConfigureScheduleAsync(db,digest,input,ct)));
        }),"ConfigureZevResearchSchedule").Produces<ZevResearchScheduleBoard>();

        Register(group.MapPost("/search",async (ZevResearchCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevResearchSettings settings,IZevResearchProvider provider,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevResearchPolicy.Valid(input))throw Invalid();
            if(!settings.Enabled)throw new WebAdminException(409,"zev_research_disabled","Research is not enabled on this host.");
            var intake=await ZevResearchStore.ReserveAsync(db,digest,input,ct);
            if(!intake.Claimed)return TypedResults.Ok(intake.Search);
            var result=await provider.SearchAsync(input.Topic,ct);
            // Reserve before outbound request; an abandoned request is never
            // automatically sent again. Fresh authority is checked on finish.
            var completed=await ZevResearchStore.FinishAsync(db,digest,input.RequestId,
                result is not null&&ZevResearchPolicy.Valid(result)?result:null,ct);
            return TypedResults.Ok(completed);
        }),"SearchZevResearch").Produces<ZevResearchSearch>();

        Register(group.MapPost("/drafts",async (ZevResearchImportCommand input,HttpContext http,
            WebAdminConnections db,IWebAdminSecrets secrets,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevResearchPolicy.Valid(input))throw Invalid();
            return TypedResults.Ok(await ZevResearchStore.ImportAsync(db,digest,input,ct));
        }),"ImportZevResearchDraft").Produces<ZevResearchImport>();
    }

    private static RouteHandlerBuilder Register(RouteHandlerBuilder route,string name)=>
        route.WithName(name).Produces<WebAdminError>(400).Produces<WebAdminError>(401)
          .Produces<WebAdminError>(403).Produces<WebAdminError>(409).Produces<WebAdminError>(422).Produces<WebAdminError>(503);
    private static string Require(HttpContext http,IWebAdminSecrets secrets)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(http.Request.Query.Count!=0)throw Invalid();
        if(http.Items[typeof(WebAdminSessionDto)] is not WebAdminSessionDto session||
           http.Request.Cookies[WebAdminServices.CookieName] is not { } cookie||!secrets.IsToken(cookie))
            throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(!ZevMonitorPolicy.Allows(session.User))throw new WebAdminException(403,"zev_denied","ZEV access is required.");
        return secrets.TokenDigest(cookie);
    }

    private static WebAdminException Invalid()=>new(422,"zev_invalid","Check the ZEV research request.");
}
