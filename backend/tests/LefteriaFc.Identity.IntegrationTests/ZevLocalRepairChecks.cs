using System.Net;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevLocalRepairChecks
{
    private const string Provider="Zev:Engineering:RepairProvider";
    private const string Token="Zev:Engineering:RepairBridgeToken";
    private const string Enabled="Zev:Engineering:RepairEnabled";
    private const string Header="X-ZEV-Repair-Provider";
    private static readonly string SyntheticToken=new('x',32);

    internal static async Task RunAsync(ZevEngineeringRepairTarget target,ZevEngineeringRepairEvidence evidence)
    {
        using var fake=new Bridge();
        using var handler=ZevEngineeringRepairModel.LocalHandler();
        Check.True(!handler.AllowAutoRedirect&&!handler.UseCookies&&!handler.UseProxy&&
            handler.ActivityHeadersPropagator is null&&handler.MaxConnectionsPerServer==1,"Unsafe local repair transport.");
        var config=new ConfigurationBuilder().AddInMemoryCollection().Build();
        ZevEngineeringRepairModel Model()=>new(new(config),config,fake);
        config[Provider]="local";
        config[Token]=SyntheticToken;
        Check.True(!Model().Available,"Local repair bypassed opt-in.");
        config[Enabled]="true";
        var local=Model();
        var now=DateTimeOffset.UtcNow;
        Check.True(ZevEngineeringRepairModel.LocalLeaseBudget(now.AddSeconds(90),now)==TimeSpan.FromSeconds(80)&&
            ZevEngineeringRepairModel.LocalLeaseBudget(now.AddSeconds(71),now)==TimeSpan.FromSeconds(61)&&
            ZevEngineeringRepairModel.LocalLeaseBudget(now.AddSeconds(10),now)==TimeSpan.Zero&&
            await local.ProposeCurrentAsync(target,evidence,()=>Task.FromResult(true),default,now.AddSeconds(5)) is null&&
            fake.Clients.Count==0,"Local repairs must reserve time for completion without wasting a model attempt.");
        Check.True(local.Provider=="local"&&local.AcceptsProvider(new HeaderDictionary{[Header]="local"})&&
            !local.AcceptsProvider(new HeaderDictionary())&&!local.AcceptsProvider(new HeaderDictionary{[Header]="openai"})&&
            !local.AcceptsProvider(new HeaderDictionary{[Header]="LOCAL"})&&
            !local.AcceptsProvider(new HeaderDictionary{[Header]=new string[]{"local","local"}}),
            "Local disclosure was not required exactly once.");
        var sensitive=evidence with{Source=evidence.Source with{
            Lines=evidence.Source.Lines.Select((line,index)=>index==0?"password = \"fixture\"":line).ToArray()}};
        Check.True(await local.ProposeCurrentAsync(target,evidence,()=>Task.FromResult(false),default) is null&&
            await local.ProposeAsync(target,sensitive,default) is null&&
            fake.Clients.Count==0,"Invalid authority or source reached local repair.");
        var draft=await local.ProposeCurrentAsync(target,evidence,()=>Task.FromResult(true),default);
        Check.True(draft is {State:"proposal"}&&draft.ReplacementLines.SequenceEqual(new[]{"corrected line"})&&
            draft.OriginalLines.SequenceEqual(new[]{"line 12","line 13"})&&fake.Calls==1&&
            fake.Lines.SequenceEqual(evidence.Source.Lines),"Local repair failed without cloud credentials.");
        Check.True(await local.ProposeAsync(target,evidence,default) is null&&fake.Calls==1,
            "Local repair retried an attempted excerpt.");
        ZevEngineeringRepairEvidence Other(int i)=>evidence with{Source=evidence.Source with{
            Lines=evidence.Source.Lines.Select((line,index)=>index==0?"context "+i:line).ToArray()}};
        var reads=0;
        Check.True(await local.ProposeCurrentAsync(target,Other(2),()=>Task.FromResult(++reads==1),default) is null&&
            fake.Calls==2&&reads==2,"A stale local draft was returned.");
        fake.Mode="inconclusive";
        Check.True((await local.ProposeAsync(target,Other(3),default)) is {State:"inconclusive",ReplacementLines.Count:0},
            "Inconclusive local repair failed.");
        fake.Mode="failed";
        Check.True(await local.ProposeAsync(target,Other(4),default) is null&&fake.Calls==4&&
            await local.ProposeAsync(target,Other(5),default) is null&&fake.Calls==4,"Local attempt limit changed.");

        // Even if a cloud key is also configured, an invalid or failed local bridge must stay closed.
        config["Zev:Brain:Enabled"]="true";
        config["Zev:Brain:ApiKey"]="synthetic_repair_fixture_only";
        config["Zev:Brain:EconomyModel"]="synthetic-economy";
        foreach(var invalid in new[]{null,"",new string('x',31),new string('x',129),SyntheticToken+"!"})
        {
            config[Token]=invalid;
            var unavailable=Model();
            Check.True(!unavailable.Available&&await unavailable.ProposeAsync(target,evidence,default) is null,
                "Malformed local token enabled an alternate provider.");
        }
        config[Token]=SyntheticToken;
        foreach(var invalid in new[]{null,"","remote","local "})
        {
            config[Provider]=invalid;
            Check.True(!Model().Available,"Unknown or missing repair provider selected the cloud.");
        }
        config[Provider]="local";
        var pinned=Model();
        config[Provider]="openai";
        Check.True(!pinned.Available&&await pinned.ProposeAsync(target,evidence,default) is null&&fake.Calls==4,
            "Changed repair provider silently rerouted source.");
        config[Token]=null;
        foreach(var name in new[]{null,"openai"})
        {
            config[Provider]=name;
            var cloud=Model();
            Check.True(cloud.Provider=="openai"&&cloud.AcceptsProvider(new HeaderDictionary())&&
                cloud.AcceptsProvider(new HeaderDictionary{[Header]="openai"})&&
                !cloud.AcceptsProvider(new HeaderDictionary{[Header]="local"}),"Wrong legacy consent boundary.");
        }

        config[Provider]="local";
        config[Token]=SyntheticToken;
        foreach(var mode in new[]{"failed","redirect","wrong-media","oversize","malformed","extra","duplicate","cloud","unsafe"})
        {
            fake.Mode=mode;
            var before=fake.Calls;
            Check.True(await Model().ProposeAsync(target,evidence,default) is null&&fake.Calls==before+1,
                "Invalid local response accepted or retried.");
        }
        Check.True(fake.Clients.All(name=>name=="zev-code")&&fake.Clients.Count==fake.Calls,
            "A local failure selected another client.");
        Console.WriteLine("PASS ZEV isolated repair transport, provider consent, freshness, strict replies and no fallback.");
    }

    private sealed class Bridge:HttpMessageHandler,IHttpClientFactory
    {
        private const string Valid="""{"state":"proposal","reason":"Use the correct type.","replacement_lines":["corrected line"]}""";
        public List<string> Clients {get;}=[];
        public int Calls {get;private set;}
        public string Mode {get;set;}="";
        public string[] Lines {get;private set;}=[];
        public HttpClient CreateClient(string name)
        {
            Clients.Add(name);
            return new(this,disposeHandler:false);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.AbsoluteUri=="http://zev-code:8091/repair"&&
                request.Headers.Authorization?.Scheme=="Bearer"&&request.Headers.Authorization.Parameter==SyntheticToken&&
                !request.Headers.Contains("Cookie")&&request.Content!.Headers.ContentLength is >0 and <=65536&&
                request.Content.Headers.ContentType?.MediaType=="application/json","Unexpected repair transport.");
            using var json=JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(ct));
            var data=json.RootElement;
            Lines=data.GetProperty("source_lines").Deserialize<string[]>()!;
            Check.True(data.EnumerateObject().Count()==5&&data.GetProperty("language").GetString()=="csharp"&&
                data.GetProperty("error_codes").Deserialize<string[]>()!.SequenceEqual(new[]{"CS0712"})&&
                data.GetProperty("replace_from").GetInt32()==11&&data.GetProperty("replace_to").GetInt32()==12,
                "Unexpected data in local repair request.");
            var response=Mode switch
            {
                "inconclusive"=>"""{"state":"inconclusive","reason":"Insufficient context.","replacement_lines":[]}""",
                "malformed"=>"{",
                "extra"=>Valid[..^1]+",\"command\":\"run\"}",
                "duplicate"=>Valid[..^1]+",\"state\":\"proposal\"}",
                "cloud"=>"""{"status":"completed","output":[]}""",
                "oversize"=>new string(' ',48*1024)+Valid,
                "unsafe"=>Valid.Replace("corrected line","nested\\nline"),
                _=>Valid
            };
            return new HttpResponseMessage(Mode switch {
                "failed"=>HttpStatusCode.ServiceUnavailable,"redirect"=>HttpStatusCode.Redirect,_=>HttpStatusCode.OK
            }){Content=new StringContent(response,Encoding.UTF8,Mode=="wrong-media"?"text/plain":"application/json")};
        }
    }
}
