using System.Net;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevBackgroundActivityChecks
{
    internal static async Task RunAsync()
    {
        var clock=new Clock();
        var activity=new ZevBackgroundActivity(clock);
        var start=activity.Snapshot("api");
        Check.True(start.ActiveRequests==0&&start.QuietSince==clock.Now&&
            Guid.TryParseExact(start.ProcessId,"N",out _),"A fresh process must start a new quiet period.");
        clock.Now=clock.Now.AddMinutes(6);
        Check.True(activity.Snapshot("api").QuietSince==start.QuietSince,"Idle sampling must not reset quiet activity.");
        var first=activity.Enter();
        var second=activity.Enter();
        Check.True(activity.Snapshot("api").ActiveRequests==2,"Concurrent user requests must hold admission closed.");
        clock.Now=clock.Now.AddSeconds(12);
        first.Dispose();first.Dispose();
        Check.True(activity.Snapshot("api").ActiveRequests==1,"Disposal must be idempotent.");
        clock.Now=clock.Now.AddSeconds(8);
        second.Dispose();
        var stopped=activity.Snapshot("api");
        Check.True(stopped.ActiveRequests==0&&stopped.QuietSince==clock.Now&&stopped.ProcessId==start.ProcessId,
            "Quiet time starts when the last active request finishes.");
        Check.True(new ZevBackgroundActivity(clock).Snapshot("api").ProcessId!=start.ProcessId,
            "A restart must identify a different publisher process.");
        await CheckMiddlewareAsync();
        await CheckTransportAsync(activity);
        await CheckDispatchAsync();
        Console.WriteLine("PASS ZEV aggregate request tracking, private activity publication, idle admission and cancellation.");
    }

    private static async Task CheckDispatchAsync()
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["Zev:Web:Enabled"]="true",["Zev:Web:BridgeToken"]=new string('x',40),
            ["Zev:Background:ActivitySource"]="api",["Zev:Research:Enabled"]="true",
            ["Zev:Research:WorkerEnabled"]="true",
            ["Zev:Research:WorkerConnection"]="Host=127.0.0.1;Database=synthetic_zev_checks;Username=synthetic_worker;Password=synthetic_unused"
        }).Build();
        using var transport=new Transport();
        var admission=new ZevBackgroundAdmission(new(config),transport);
        var provider=new ResearchProvider();
        var settings=new ZevResearchWorkerSettings(config,new(config));
        using var worker=new ZevResearchScheduleWorker(settings,provider,admission,
            NullLogger<ZevResearchScheduleWorker>.Instance);
        var claims=0;var finishes=0;
        var lease=new ZevResearchLease(Guid.NewGuid(),"football coaching",Guid.NewGuid());
        Task<ZevResearchLease?> Claim(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();claims++;
            return Task.FromResult<ZevResearchLease?>(lease);
        }
        Task Finish(ZevResearchLease job,ZevResearchResult? result,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();finishes++;
            Check.True(job==lease&&result is {HitCount:0},"Unexpected scheduled result.");
            return Task.CompletedTask;
        }
        transport.Decision="{\"allowed\":false,\"reason\":\"user_activity\",\"retry_after_seconds\":30}";
        await worker.DispatchOnceAsync(Claim,Finish,CancellationToken.None);
        Check.True(claims==0&&provider.Calls==0&&finishes==0,"Blocked admission must not claim or execute a scheduled query.");
        transport.Decision="{\"allowed\":true,\"reason\":\"ready\",\"retry_after_seconds\":30}";
        provider.Search=ct=>{
            transport.Decision="{\"allowed\":false,\"reason\":\"user_activity\",\"retry_after_seconds\":30}";
            return Task.FromResult<ZevResearchResult?>(new(0,[]));
        };
        await worker.DispatchOnceAsync(Claim,Finish,CancellationToken.None);
        Check.True(claims==1&&provider.Calls==1&&finishes==0,"A lost admission must not finish a claimed query as successful.");
        transport.Decision="{\"allowed\":true,\"reason\":\"ready\",\"retry_after_seconds\":30}";
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled=false;
        provider.Search=async ct=>{
            started.SetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan,ct); }
            catch(OperationCanceledException) when(ct.IsCancellationRequested) { cancelled=true;throw; }
            return null;
        };
        using(var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(8)))
        {
            var pending=worker.DispatchOnceAsync(Claim,Finish,deadline.Token);
            await started.Task.WaitAsync(deadline.Token);
            transport.Decision="{\"allowed\":false,\"reason\":\"user_activity\",\"retry_after_seconds\":30}";
            await pending;
        }
        Check.True(cancelled&&claims==2&&finishes==0,"Returning activity must cancel the provider without finishing its lease.");
        transport.Decision="{\"allowed\":true,\"reason\":\"ready\",\"retry_after_seconds\":30}";
        provider.Search=ct=>Task.FromResult<ZevResearchResult?>(new(0,[]));
        await worker.DispatchOnceAsync(Claim,Finish,CancellationToken.None);
        Check.True(claims==3&&provider.Calls==3&&finishes==1,"An eligible scheduled query must complete once.");
    }

    private static async Task CheckMiddlewareAsync()
    {
        var clock=new Clock();
        var activity=new ZevBackgroundActivity(clock);
        foreach(var path in new[]{"/api/health/live","/api/health/ready"})
        {
            var before=activity.Snapshot("api");
            clock.Now=clock.Now.AddSeconds(1);
            var middleware=new ZevBackgroundActivityMiddleware(_=>{
                Check.True(activity.Snapshot("api").ActiveRequests==0,"Exact probe incorrectly counted as a user request.");
                return Task.CompletedTask;
            });
            var context=new DefaultHttpContext();context.Request.Path=path;context.Request.Method="GET";
            await middleware.InvokeAsync(context,activity);
            Check.True(activity.Snapshot("api").QuietSince==before.QuietSince,"Probe reset the quiet interval.");
        }
        foreach(var path in new[]{"/api/admin/health","/api/mobile/calendar","/api/public/news","/api/health/live/private"})
        {
            clock.Now=clock.Now.AddSeconds(1);
            var middleware=new ZevBackgroundActivityMiddleware(_=>{
                Check.True(activity.Snapshot("api").ActiveRequests==1,"Ordinary API traffic was not counted.");
                return Task.CompletedTask;
            });
            var context=new DefaultHttpContext();context.Request.Path=path;context.Request.Method="GET";
            await middleware.InvokeAsync(context,activity);
            Check.True(activity.Snapshot("api").ActiveRequests==0&&activity.Snapshot("api").QuietSince==clock.Now,
                "Request completion did not restart the quiet interval.");
        }
        var failure=new ZevBackgroundActivityMiddleware(_=>throw new InvalidOperationException("synthetic failure"));
        var failed=new DefaultHttpContext();failed.Request.Path="/api/admin/zev";failed.Request.Method="POST";
        try { await failure.InvokeAsync(failed,activity); }
        catch(InvalidOperationException) { }
        Check.True(activity.Snapshot("api").ActiveRequests==0,"Failed requests leaked active leases.");
    }

    private static async Task CheckTransportAsync(ZevBackgroundActivity activity)
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection().Build();
        using var transport=new Transport();
        ZevBackgroundActivityPublisher Publisher()=>new(new(config),activity,transport,
            NullLogger<ZevBackgroundActivityPublisher>.Instance,new ZevActivityCache(TimeProvider.System));
        Check.True(!await Publisher().PublishAsync(CancellationToken.None)&&transport.Calls==0,
            "Disabled activity must not contact a worker.");
        config["Zev:Web:Enabled"]="true";
        config["Zev:Web:BridgeToken"]=new string('x',40);
        foreach(var source in new[]{"", "api one", "api/a", "api\n", "Api", "api_1", "1api", "-api", new string('a',33)})
        {
            config["Zev:Background:ActivitySource"]=source;
            Check.True(!new ZevBackgroundActivitySettings(config).Enabled,"Invalid source accepted.");
        }
        foreach(var source in new[]{"a", "api-1", new string('a',32)})
        {
            config["Zev:Background:ActivitySource"]=source;
            Check.True(new ZevBackgroundActivitySettings(config).Enabled,"Valid activity source rejected.");
        }
        config["Zev:Background:ActivitySource"]="api";
        Check.True(await Publisher().PublishAsync(CancellationToken.None)&&transport.Calls==1&&
            transport.Target=="http://zev-web:8090/activity"&&transport.Method==HttpMethod.Post,
            "Activity signal must use only the fixed private route.");
        using(var body=JsonDocument.Parse(transport.Body??throw new InvalidOperationException("Missing activity body.")))
        {
            var root=body.RootElement;
            var names=root.EnumerateObject().Select(x=>x.Name).Order().ToArray();
            Check.True(names.SequenceEqual(new[]{"active_requests","instance_id","observed_at","process_id","quiet_since"})&&
                root.GetProperty("instance_id").GetString()=="api"&&root.GetProperty("active_requests").GetInt32()==0,
                "Activity payload must contain aggregate fields only.");
        }
        using(var handler=ZevBackgroundActivityPublisher.Handler())
            Check.True(!handler.AllowAutoRedirect&&!handler.UseCookies&&!handler.UseProxy&&handler.ActivityHeadersPropagator is null,
                "Activity publication must not forward cookies, proxies, redirects or trace baggage.");
        var admission=new ZevBackgroundAdmission(new(config),transport);
        Check.True(await admission.CanRunAsync(CancellationToken.None)&&transport.Target=="http://zev-web:8090/eligibility",
            "Idle admission did not use the fixed private route.");
        foreach(var body in new[]{"{}","{\"allowed\":true}",
            "{\"allowed\":true,\"allowed\":false,\"reason\":\"ready\",\"retry_after_seconds\":30}",
            "{\"allowed\":false,\"reason\":\"user_activity\",\"retry_after_seconds\":30}",
            "{\"allowed\":true,\"reason\":\"user_requests\",\"retry_after_seconds\":30}",
            "{\"allowed\":true,\"reason\":\"idle\",\"retry_after_seconds\":30}",
            "{\"allowed\":true,\"reason\":\"ready\",\"retry_after_seconds\":30,\"extra\":true}",
            "{\"allowed\":true,\"reason\":null,\"retry_after_seconds\":30}",new string('x',2049)})
        {
            transport.Decision=body;
            Check.True(!await admission.CanRunAsync(CancellationToken.None),"Malformed or denied activity opened admission.");
        }
        transport.Decision="{\"allowed\":true,\"reason\":\"ready\",\"retry_after_seconds\":30}";
        transport.Status=HttpStatusCode.Redirect;
        Check.True(!await admission.CanRunAsync(CancellationToken.None),"A redirect opened background admission.");
        transport.Status=HttpStatusCode.OK;
        transport.Stall=true;
        using(var cancellation=new CancellationTokenSource())
        {
            var pending=admission.CanRunAsync(cancellation.Token);
            await cancellation.CancelAsync();
            try { await pending; throw new InvalidOperationException("Cancellation was ignored."); }
            catch(OperationCanceledException) when(cancellation.IsCancellationRequested) { }
        }
        Check.True(!await admission.CanRunAsync(CancellationToken.None),"Unavailable worker opened background admission.");
        transport.Stall=false;
        transport.Decision="{\"allowed\":false,\"reason\":\"user_activity\",\"retry_after_seconds\":30}";
        using var work=new CancellationTokenSource();
        using var monitor=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await admission.WatchAsync(work,monitor.Token);
        Check.True(work.IsCancellationRequested,"Returning activity must cancel an in-progress scheduled query.");
    }

    private sealed class Clock:TimeProvider
    {
        internal DateTimeOffset Now { get; set; }=new(2027,1,2,12,0,0,TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow()=>Now;
    }

    private sealed class ResearchProvider:IZevResearchProvider
    {
        internal int Calls;
        internal Func<CancellationToken,Task<ZevResearchResult?>> Search=ct=>Task.FromResult<ZevResearchResult?>(new(0,[]));
        public Task<ZevResearchResult?> SearchAsync(string topic,CancellationToken ct)
        {
            Calls++;
            return Search(ct);
        }
    }

    private sealed class Transport:HttpMessageHandler,IHttpClientFactory
    {
        internal int Calls;
        internal string? Target,Body;
        internal HttpMethod? Method;
        internal string Decision="{\"allowed\":true,\"reason\":\"ready\",\"retry_after_seconds\":30}";
        internal HttpStatusCode Status=HttpStatusCode.OK;
        internal bool Stall;
        public HttpClient CreateClient(string name)
        {
            Check.True(name=="zev-background","Unexpected HTTP client.");
            return new(this,disposeHandler:false){Timeout=Timeout.InfiniteTimeSpan};
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            var authorization=request.Headers.Authorization;
            Check.True(authorization is {Scheme:"Bearer"}&&authorization.Parameter==new string('x',40)&&
                !request.Headers.Contains("Cookie"),"Private activity token or cookie boundary failed.");
            Target=request.RequestUri!.ToString();Method=request.Method;
            Body=request.Content is null?null:await request.Content.ReadAsStringAsync(ct);
            if(Stall)await Task.Delay(Timeout.InfiniteTimeSpan,ct);
            return new(Status){Content=new StringContent(Decision,Encoding.UTF8,"application/json")};
        }
    }
}
