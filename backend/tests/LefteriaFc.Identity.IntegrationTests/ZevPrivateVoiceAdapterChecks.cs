using System.Net;
using System.Net.Http.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.Extensions.Configuration;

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
        var enabled=new ZevPrivateVoice(config,fake,TimeProvider.System);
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
    }

    private sealed class Worker:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls {get;private set;}
        public bool Fail {get;set;}
        public HttpClient CreateClient(string name)=>name=="zev-private"?new HttpClient(this,false):throw new InvalidOperationException();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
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
