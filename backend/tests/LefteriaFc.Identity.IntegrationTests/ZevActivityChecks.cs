using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevActivityChecks
{
    private static readonly JsonSerializerOptions Wire=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};
    internal static async Task RunAsync()
    {
        CheckCache();
        await CheckInterleavings();
        await CheckHttp();
        await CheckHeartbeat();
        Console.WriteLine("PASS ZEV passive observation provenance, freshness, scoped HTTP, provisional interleavings and optional heartbeat compatibility.");
    }
    private static ZevActivitySource Source(Clock clock)=>new(new string('a',32),3,clock.Now,clock.Now,
        new(true,null,"code","waiting","quiet_period",clock.Now.AddSeconds(30)),
        new(false,"quiet_period"),new(new string('b',64),clock.Now,"passed",
            ["reader_excerpt","retrieval_controls"],null,null,"none"));
    private static byte[] Ack(ZevActivitySource? source)=>JsonSerializer.SerializeToUtf8Bytes(new{accepted=true,snapshot=source},Wire);
    private static void CheckCache()
    {
        var clock=new Clock();var cache=new ZevActivityCache(clock);var source=Source(clock);
        Check.True(cache.Read(false).Freshness=="off"&&cache.Read(true).Freshness=="unavailable","Unobserved work was invented.");
        Check.True(cache.Observe(Ack(source))&&cache.Read(true).Freshness=="fresh","Valid activity not admitted.");
        clock.Now=clock.Now.AddSeconds(2);
        Check.True(cache.Observe(Ack(source with{SourceObservedAt=clock.Now}))&&cache.Read(true).Revision==3,
            "An identical heartbeat became a new activity.");
        clock.Now=clock.Now.AddSeconds(10);
        Check.True(cache.Read(true).Freshness=="stale","Expired source was called live.");
        var fresh=source with{Revision=4,SourceObservedAt=clock.Now,ChangedAt=clock.Now};
        Check.True(cache.Observe(Ack(fresh)),"New observation did not recover stale state.");
        foreach(var wrong in new[]{fresh with{Revision=3},fresh with{SourceObservedAt=clock.Now.AddSeconds(1)},
            fresh with{Cycle=fresh.Cycle with{Phase="thought_trace"}},
            fresh with{Code=fresh.Code with{CheckedTargets=["all_repository_ci"]}},
            fresh with{Code=fresh.Code with{ProposalId=Guid.NewGuid(),Approval="installed"}},
            fresh with{Admission=new(true,"memory_pressure")}})
        {
            Check.True(!cache.Observe(Ack(wrong))&&cache.Read(true).Freshness=="unavailable","Invalid source accepted.");
            Check.True(cache.Observe(Ack(fresh)),"Valid source did not recover invalid metadata.");
        }
        Check.True(!cache.Observe(Encoding.UTF8.GetBytes("{\"accepted\":true,\"accepted\":true,\"snapshot\":null}")),"Duplicate JSON accepted.");
        Check.True(!cache.Observe(new byte[8193]),"Oversized metadata accepted.");
        Check.True(cache.Observe(Ack(fresh with{SourceId=new string('c',32),Revision=0})),"Worker restart was not recognized.");
        Check.True(cache.Read(true).SourceId==new string('c',32),"Prior worker identity leaked into current state.");
    }
    private static DefaultHttpContext Context(string method="GET",string? path=null,bool metadata=true)
    {
        var context=new DefaultHttpContext();context.Request.Method=method;context.Request.Path=path??ZevActivityEndpoints.Path;
        if(metadata)context.SetEndpoint(new Endpoint(_=>Task.CompletedTask,new EndpointMetadataCollection(ZevPassiveObservationMetadata.Instance),"cache"));
        return context;
    }
    private static async Task CheckInterleavings()
    {
        var clock=new Clock();var activity=new ZevBackgroundActivity(clock);
        var quiet=activity.Snapshot("api").QuietSince;
        clock.Now=clock.Now.AddMinutes(6);
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var middleware=new ZevBackgroundActivityMiddleware(async http=>{
            entered.SetResult();await resume.Task;
            ZevBackgroundActivityMiddleware.ConfirmObservation(http);
            Check.True(activity.Snapshot("api").ActiveRequests==0,"Authorized cache read did not downgrade.");
        });
        var pending=middleware.InvokeAsync(Context(),activity);
        await entered.Task;
        Check.True(activity.Snapshot("api").ActiveRequests==1&&activity.Snapshot("api").QuietSince==quiet,
            "Unverified observer was not held active, or reset the quiet clock prematurely.");
        var actual=activity.Enter();clock.Now=clock.Now.AddSeconds(3);actual.Dispose();
        var genuine=activity.Snapshot("api").QuietSince;
        Check.True(activity.Snapshot("api").ActiveRequests==1,"Concurrent genuine request erased provisional activity.");
        clock.Now=clock.Now.AddSeconds(2);resume.SetResult();await pending;
        Check.True(activity.Snapshot("api").QuietSince==genuine,"Observation restored an older quiet timestamp.");
        for(var i=0;i<30;i++)
        {
            clock.Now=clock.Now.AddSeconds(15);
            await new ZevBackgroundActivityMiddleware(http=>{ZevBackgroundActivityMiddleware.ConfirmObservation(http);return Task.CompletedTask;})
                .InvokeAsync(Context(),activity);
        }
        Check.True(activity.Snapshot("api").QuietSince==genuine&&activity.Snapshot("api").ActiveRequests==0,
            "Passive polling starved a full quiet period.");
        using(var cancel=new CancellationTokenSource())
        {
            var waiting=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var context=Context();context.RequestAborted=cancel.Token;
            var held=new ZevBackgroundActivityMiddleware(async http=>{
                waiting.SetResult();await Task.Delay(Timeout.InfiniteTimeSpan,http.RequestAborted);
            }).InvokeAsync(context,activity);
            await waiting.Task;clock.Now=clock.Now.AddSeconds(12);
            Check.True(activity.Snapshot("api").ActiveRequests==1,"Hanging authentication escaped active accounting.");
            await cancel.CancelAsync();
            try { await held;throw new InvalidOperationException("Cancellation was ignored."); }
            catch(OperationCanceledException){}
            Check.True(activity.Snapshot("api").ActiveRequests==0&&activity.Snapshot("api").QuietSince==clock.Now,
                "Cancelled provisional authentication leaked a lease or failed to restart quiet time.");
        }
        foreach(var failure in new[]{"denied","exception","cancelled","after-confirm"})
        {
            clock.Now=clock.Now.AddSeconds(1);var context=Context();
            using var cancel=new CancellationTokenSource();context.RequestAborted=cancel.Token;
            var handler=new ZevBackgroundActivityMiddleware(http=>{
                Check.True(activity.Snapshot("api").ActiveRequests==1,"Unverified failure was not counted.");
                if(failure=="after-confirm")ZevBackgroundActivityMiddleware.ConfirmObservation(http);
                if(failure is "cancelled" or "after-confirm")cancel.Cancel();
                if(failure=="exception")throw new InvalidOperationException("synthetic");
                http.Response.StatusCode=403;return Task.CompletedTask;
            });
            try { await handler.InvokeAsync(context,activity); } catch(InvalidOperationException){}
            Check.True(activity.Snapshot("api").ActiveRequests==0&&activity.Snapshot("api").QuietSince==clock.Now,
                "Failed or disconnected observation did not become ordinary activity.");
        }
        var bodyContext=Context();bodyContext.Request.ContentLength=1;
        var framedBody=Context();framedBody.Features.Set<IHttpRequestBodyDetectionFeature>(new FramedBody());
        foreach(var context in new[]{Context("POST"),Context("HEAD"),Context(metadata:false),Context(path:"/api/admin/zev/brain/creations"),bodyContext,framedBody})
        {
            clock.Now=clock.Now.AddSeconds(1);
            await new ZevBackgroundActivityMiddleware(http=>{
                ZevBackgroundActivityMiddleware.ConfirmObservation(http);
                Check.True(activity.Snapshot("api").ActiveRequests==1,"Untyped route or ordinary method escaped accounting.");
                return Task.CompletedTask;
            }).InvokeAsync(context,activity);
            Check.True(activity.Snapshot("api").QuietSince==clock.Now,"Ordinary request did not reset quiet time.");
        }
        var lease=activity.EnterObservation();lease.Confirm();lease.Confirm();lease.Complete(true);lease.Complete(false);
        Check.True(activity.Snapshot("api").ActiveRequests==0,"Repeated completion leaked or underflowed leases.");
    }
    private static IConfiguration Config()=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
        ["Zev:Web:Enabled"]="true",["Zev:Web:BridgeToken"]=new string('x',40),["Zev:Background:ActivitySource"]="api"}).Build();
    private static async Task CheckHttp()
    {
        var clock=new Clock();var activity=new ZevBackgroundActivity(clock);var cache=new ZevActivityCache(clock);
        var user=new WebAdminIdentityDto(Guid.NewGuid(),"synthetic","Synthetic","super_admin",["*:*"] ,
            [new("lefteria_fc","Club"),new("lefteria_fc_academy","Academy")]);
        WebAdminIdentityDto? actor=user;
        var builder=WebApplication.CreateSlimBuilder();builder.WebHost.UseTestServer();builder.Logging.ClearProviders();
        builder.Services.AddSingleton(activity);builder.Services.AddSingleton(cache);
        builder.Services.AddSingleton(new ZevBackgroundActivitySettings(Config()));
        builder.Services.AddSingleton<IWebAdminSecrets>(new Secrets());
        builder.Services.ConfigureHttpJsonOptions(o=>o.SerializerOptions.PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower);
        builder.Services.AddAuthorizationBuilder().AddPolicy(WebAdminServices.Policy,p=>p.RequireAuthenticatedUser());
        await using var app=builder.Build();
        app.Use(async(http,next)=>{try { await next(http); } catch(WebAdminException e){http.Response.StatusCode=e.Status;}});
        app.UseRouting();app.UseMiddleware<ZevBackgroundActivityMiddleware>();
        app.Use((http,next)=>{
            http.User=new ClaimsPrincipal(new ClaimsIdentity("synthetic"));
            if(actor is not null)http.Items[typeof(WebAdminSessionDto)]=new WebAdminSessionDto(actor,clock.Now.AddMinutes(10));
            return next(http);
        });
        app.UseAuthorization();app.MapZevActivity();await app.StartAsync();
        using var client=app.GetTestClient();client.DefaultRequestHeaders.Add("Cookie",WebAdminServices.CookieName+"=synthetic");
        var quiet=activity.Snapshot("api").QuietSince;clock.Now=clock.Now.AddMinutes(6);
        Check.True(cache.Observe(Ack(Source(clock))),"HTTP fixture missing source.");
        using(var response=await client.GetAsync(ZevActivityEndpoints.Path))
        {
            Check.True(response.StatusCode==HttpStatusCode.OK&&response.Headers.CacheControl is {Private:true,NoStore:true},"Passive route or cache headers invalid.");
            using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Check.True(json.RootElement.GetProperty("freshness").GetString()=="fresh","Cached route dispatched or lost source.");
        }
        Check.True(activity.Snapshot("api").QuietSince==quiet,"Real routing lost passive endpoint metadata.");
        foreach(var value in new[]{(User:(WebAdminIdentityDto?)null,Status:401),
            (User:(WebAdminIdentityDto?)(user with{Role="manager"}),Status:403),
            (User:(WebAdminIdentityDto?)(user with{Permissions=[]}),Status:403),
            (User:(WebAdminIdentityDto?)(user with{Organizations=[user.Organizations[0]]}),Status:403)})
        {
            actor=value.User;clock.Now=clock.Now.AddSeconds(1);
            using var response=await client.GetAsync(ZevActivityEndpoints.Path);
            Check.True((int)response.StatusCode==value.Status&&activity.Snapshot("api").QuietSince==clock.Now,
                "Revoked or insufficient session bypassed scope/activity enforcement.");
        }
        actor=user;clock.Now=clock.Now.AddSeconds(1);
        using(var response=await client.GetAsync(ZevActivityEndpoints.Path+"?ignore=true"))
            Check.True(response.StatusCode==HttpStatusCode.BadRequest&&activity.Snapshot("api").QuietSince==clock.Now,
                "Unexpected query obtained a passive exemption.");
        client.DefaultRequestHeaders.Remove("Cookie");clock.Now=clock.Now.AddSeconds(1);
        using(var response=await client.GetAsync(ZevActivityEndpoints.Path))
            Check.True(response.StatusCode==HttpStatusCode.Unauthorized&&activity.Snapshot("api").QuietSince==clock.Now,
                "An absent session cookie obtained a passive exemption.");
    }
    private static async Task CheckHeartbeat()
    {
        var clock=new Clock();var cache=new ZevActivityCache(clock);var source=Source(clock);
        using var transport=new Transport();
        using var publisher=new ZevBackgroundActivityPublisher(new(Config()),new(clock),transport,
            NullLogger<ZevBackgroundActivityPublisher>.Instance,cache);
        transport.Body=Ack(source);
        Check.True(await publisher.PublishAsync(CancellationToken.None)&&cache.Read(true).Freshness=="fresh","Heartbeat did not carry observation.");
        foreach(var body in new[]{Array.Empty<byte>(),Encoding.UTF8.GetBytes("{\"accepted\":true}"),new byte[8193]})
        {
            transport.Body=body;
            Check.True(await publisher.PublishAsync(CancellationToken.None)&&cache.Read(true).Freshness=="unavailable",
                "Optional bad metadata stopped activity publication or invented live progress.");
        }
        transport.Status=HttpStatusCode.NoContent;
        Check.True(await publisher.PublishAsync(CancellationToken.None),"Older acknowledgement broke aggregate activity.");
        Check.True(transport.Calls==5,"Observer added upstream requests.");
    }
    private sealed class Clock:TimeProvider
    {
        internal DateTimeOffset Now {get;set;}=new(2027,1,2,12,0,0,TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow()=>Now;
    }
    private sealed class FramedBody:IHttpRequestBodyDetectionFeature { public bool CanHaveBody=>true; }
    private sealed class Secrets:IWebAdminSecrets
    {
        public bool IsToken(string? value)=>value=="synthetic";
        public string NewToken()=>throw new NotSupportedException();
        public string TokenDigest(string value)=>throw new NotSupportedException();
        public string CredentialDigest(string value)=>throw new NotSupportedException();
        public bool SameDigest(string left,string right)=>throw new NotSupportedException();
        public string Fingerprint(string purpose,string value)=>throw new NotSupportedException();
    }
    private sealed class Transport:HttpMessageHandler,IHttpClientFactory
    {
        internal int Calls;internal byte[] Body=[];internal HttpStatusCode Status=HttpStatusCode.OK;
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false){Timeout=Timeout.InfiniteTimeSpan};
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.ToString()=="http://zev-web:8090/activity",
                "Observation contacted a new provider endpoint.");
            var response=new HttpResponseMessage(Status){Content=new ByteArrayContent(Body)};
            response.Content.Headers.ContentType=new("application/json");return Task.FromResult(response);
        }
    }
}
