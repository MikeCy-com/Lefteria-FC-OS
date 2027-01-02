using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevPrivateVoiceAdapterChecks
{
    internal static async Task RunAsync()
    {
        using var fake=new Worker();
        var user=new WebAdminIdentityDto(Guid.NewGuid(),"user","Synthetic","super_admin",["*:*"],
            [new("lefteria_fc","Club"),new("lefteria_fc_academy","Academy")]);
        var question=new ZevPrivateVoiceRequest("el-GR","Τι είναι το οφσάιντ;");
        var config=new ConfigurationBuilder().AddInMemoryCollection().Build();
        var disabled=new ZevPrivateVoice(config,fake,TimeProvider.System);
        config["Zev:PrivateVoice:Enabled"]="true";
        var enabled=new ZevPrivateVoice(config,fake,new Clock());
        async Task Denied(ZevPrivateVoice adapter,WebAdminIdentityDto actor,int status)
        {
            try{await adapter.RunAsync(actor,"answer",question,CancellationToken.None);}
            catch(WebAdminException e) when(e.Status==status){return;}
            throw new InvalidOperationException("ZEV voice accepted an invalid request.");
        }
        await Denied(disabled,user,503);
        await Denied(enabled,user with {Role="manager"},403);
        await Denied(enabled,user with {Permissions=[]},403);
        await Denied(enabled,user with {Organizations=[user.Organizations[0]]},403);
        Check.True(fake.Calls==0,"Worker contacted before authorization.");
        var answer=await enabled.RunAsync(user,"answer",question,CancellationToken.None);
        Check.True(answer.Text=="Απάντηση","Missing private reply.");
        fake.Fail=true;
        await Denied(enabled,user,503);
        fake.Fail=false;
        for(var i=2;i<45;i++)await enabled.RunAsync(user,"answer",question,CancellationToken.None);
        await Denied(enabled,user,429);
        Check.True(fake.Calls==45,"ZEV voice rate limit failed.");
        Console.WriteLine("PASS ZEV voice opt-in, scope, isolated worker and request budget.");
        await CheckHttpLimits(config,user,question);
        await CheckLongText(config,user);
    }

    private static async Task CheckLongText(IConfiguration config,WebAdminIdentityDto user)
    {
        using var worker=new BoundedWorker();
        var adapter=new ZevPrivateVoice(config,worker,new Clock());
        var complete="Explain this code:\n\tvalue = 2 ** 3;\r\n"+new string('α',1900);
        worker.ExpectedText=complete;
        var request=new ZevPrivateVoiceRequest("el-GR",complete);
        try
        {
            await adapter.RunAsync(user with {Organizations=[user.Organizations[0]]},"answer",request,CancellationToken.None);
            throw new InvalidOperationException("Long answer bypassed organization authorization.");
        }
        catch(WebAdminException e) when(e.Status==403){}
        Check.True(worker.Calls==0,"Denied long text reached worker.");
        Check.True((await adapter.RunAsync(user,"answer",request,CancellationToken.None)).Text=="Complete reply",
            "Long multiline read-only request failed.");
        worker.ExpectedText=string.Concat(Enumerable.Repeat("😀",1000));
        await adapter.RunAsync(user,"answer",new("el-GR",worker.ExpectedText),CancellationToken.None);
        try
        {
            await adapter.RunAsync(user,"answer",new("el-GR",worker.ExpectedText+"x"),CancellationToken.None);
            throw new InvalidOperationException("Long answer bypassed UTF-16 boundary.");
        }
        catch(WebAdminException e) when(e.Status==422){}
        Check.True(worker.Calls==2,"Oversized text reached worker.");
        worker.ExpectedText=null;
        worker.ReplyText=string.Concat(Enumerable.Repeat("😀",1000));
        var transcript=await adapter.RunAsync(user,"transcribe",new("el-GR",Audio:"AQA="),CancellationToken.None);
        Check.True(transcript.Text==worker.ReplyText,"Complete long transcript was altered.");
        worker.ReplyText+="x";
        try
        {
            await adapter.RunAsync(user,"transcribe",new("el-GR",Audio:"AQA="),CancellationToken.None);
            throw new InvalidOperationException("Oversized transcript was accepted.");
        }
        catch(WebAdminException e) when(e.Status==503){}
        Console.WriteLine("PASS ZEV complete multiline requests and transcripts, UTF-16 bounds and denied long input.");
    }

    private static async Task CheckHttpLimits(IConfiguration config,WebAdminIdentityDto user,ZevPrivateVoiceRequest question)
    {
        const string origin="https://voice.example.invalid";
        var clock=new Clock();
        using var worker=new Worker();
        var builder=WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.Configure<WebAdminOptions>(o=>o.PublicOrigin=origin);
        builder.Services.AddSingleton(new ZevPrivateVoice(config,worker,clock));
        builder.Services.AddAuthorizationBuilder().AddPolicy(WebAdminServices.Policy,p=>p.RequireAuthenticatedUser());
        await using var app=builder.Build();
        app.UseWebAdminGuards();
        // Supply a synthetic authenticated principal and session without real cookies or a database.
        WebAdminIdentityDto? actor=null;
        app.Use((http,next)=>{
            http.User=new ClaimsPrincipal(new ClaimsIdentity("synthetic"));
            if(actor is not null)http.Items[typeof(WebAdminSessionDto)]=new WebAdminSessionDto(actor,DateTimeOffset.MaxValue);
            return next(http);
        });
        app.UseAuthorization();
        app.MapZevPrivateVoice();
        await app.StartAsync();
        using var client=app.GetTestClient();
        client.DefaultRequestHeaders.Add("Origin",origin);
        client.DefaultRequestHeaders.Add("X-Lefteria-Admin","1");

        async Task Post(int expected=200,int? delay=null,string operation="answer")
        {
            var input=operation=="transcribe"?new ZevPrivateVoiceRequest("el-GR",Audio:"AAA="):question;
            using var response=await client.PostAsJsonAsync("/api/admin/zev/private-voice/"+operation,input);
            Check.True((int)response.StatusCode==expected && response.Headers.CacheControl is {Private:true,NoStore:true},
                "Unexpected private voice status or cache headers.");
            Check.True(delay is null ? !response.Headers.Contains("Retry-After") :
                response.Headers.RetryAfter?.Delta==TimeSpan.FromSeconds(delay.Value),"Unexpected voice retry delay.");
            if(expected==429)Check.True(await response.Content.ReadFromJsonAsync<WebAdminError>()==
                new WebAdminError("Please try again later.","zev_voice_busy"),"Voice busy contract changed.");
        }

        await Post(401);
        actor=user with {Role="manager"};
        await Post(403);
        actor=user;
        for(var i=0;i<45;i++)await Post();
        await Post(429,60);
        clock.Advance(TimeSpan.FromMilliseconds(42_750));
        await Post(429,18,"transcribe");
        actor=user with {Id=Guid.NewGuid()};
        for(var i=0;i<45;i++)await Post();
        actor=user with {Id=Guid.NewGuid()};
        await Post(429,18,"speak");
        clock.Advance(TimeSpan.FromMilliseconds(17_249));
        await Post(429,1);
        Check.True(worker.Calls==90,"Denied voice calls reached worker.");
        clock.Advance(TimeSpan.FromMilliseconds(1));
        await Post();
        worker.Pause=true;
        var pending=Task.WhenAll(Post(),Post());
        try
        {
            await worker.BothStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Post(429,1);
        }
        finally{worker.Resume.TrySetResult();await pending;}
        worker.Fail=true;
        await Post(503);
        worker.Fail=false;
        for(var i=4;i<45;i++)await Post();
        await Post(429,60);
        Check.True(worker.Calls==135,"Saturated voice calls were dispatched, retried or charged.");
        Console.WriteLine("PASS ZEV HTTP voice actor and process windows, reset, concurrency and private Retry-After.");
    }

    private sealed class Clock:TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
        public override long GetTimestamp()=>Interlocked.Read(ref ticks);
        public void Advance(TimeSpan span)=>Interlocked.Add(ref ticks,span.Ticks);
    }

    private sealed class BoundedWorker:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls {get;private set;}
        public string? ExpectedText {get;set;}
        public string ReplyText {get;set;}="Complete reply";
        public HttpClient CreateClient(string name)=>name=="zev-private"?new HttpClient(this,false):throw new InvalidOperationException();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            var operation=ExpectedText is null?"transcribe":"answer";
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.AbsoluteUri=="http://zev-private:8090/"+operation
                &&request.Headers.Authorization is null&&!request.Headers.Contains("Cookie"),"Unexpected long-request target or credentials.");
            using var json=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var body=json.RootElement;
            Check.True(body.EnumerateObject().Count()==2&&body.GetProperty("language").GetString()=="el-GR",
                "Long request contains extra fields.");
            Check.True(ExpectedText is null?body.GetProperty("audio").GetString()=="AQA=":
                body.GetProperty("text").GetString()==ExpectedText,"Worker received a partial long request.");
            return new HttpResponseMessage(HttpStatusCode.OK){Content=JsonContent.Create(new{text=ReplyText})};
        }
    }

    private sealed class Worker:HttpMessageHandler,IHttpClientFactory
    {
        private int calls,paused;
        public int Calls=>Volatile.Read(ref calls);
        public bool Pause {get;set;}
        public TaskCompletionSource BothStarted {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Fail {get;set;}
        public HttpClient CreateClient(string name)=>name=="zev-private"?new HttpClient(this,false):throw new InvalidOperationException();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            var slot=Pause?Interlocked.Increment(ref paused):0;
            if(slot==2)BothStarted.TrySetResult();
            if(slot is 1 or 2)await Resume.Task.WaitAsync(ct);
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.AbsoluteUri=="http://zev-private:8090/answer"
                &&request.Headers.Authorization is null&&!request.Headers.Contains("Cookie"),"Unexpected worker target or header.");
            Check.True(request.Content!.Headers.ContentLength>0&&request.Content.Headers.ContentType?.MediaType=="application/json",
                "Worker requires bounded JSON with Content-Length.");
            var content=await request.Content.ReadAsStringAsync(ct);
            Check.True(content=="""{"language":"el-GR","text":"Τι είναι το οφσάιντ;"}""","Worker received unexpected fields.");
            return new HttpResponseMessage(HttpStatusCode.OK)
                {Content=Fail?JsonContent.Create(new{text="unsafe",action="write"}):JsonContent.Create(new{text="Απάντηση"})};
        }
    }
}
