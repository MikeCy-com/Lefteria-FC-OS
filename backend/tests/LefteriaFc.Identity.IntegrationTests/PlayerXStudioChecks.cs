using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Api.Hub;
using LefteriaFc.Application.MobileAuth;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class PlayerXStudioChecks
{
    private sealed class Fixture : HttpMessageHandler
    {
        public int Calls;
        public bool Flag,Invalid;
        public string Shape="build",Lane="centre",Possession="learner";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            string body=await request.Content!.ReadAsStringAsync(ct);
            if(request.RequestUri!.AbsolutePath=="/v1/moderations")
            {
                if(!body.Contains("Midfield",StringComparison.Ordinal) || !body.Contains("Explain",StringComparison.Ordinal))
                    throw new InvalidOperationException("Incomplete moderation.");
                return new(HttpStatusCode.OK){Content=JsonContent.Create(new{results=new[]{new{flagged=Flag}}})};
            }
            if(request.RequestUri.AbsolutePath!="/v1/responses" || body.Contains("organization_id",StringComparison.Ordinal) ||
               body.Contains("member_id",StringComparison.Ordinal) || body.Contains("lease",StringComparison.Ordinal) ||
               body.Contains("private-account",StringComparison.Ordinal) || !body.Contains("\"store\":false",StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected AI request.");
            var text=JsonSerializer.Serialize(new{title="Midfield support",objective="Create a passing angle",
                shape=Shape,lane=Lane,possession=Possession,
                lesson="Look behind you before receiving. Check the passing lane and support your teammate at an angle.",
                questions=Enumerable.Range(1,3).Select(i=>new{prompt="What would you choose at step "+i+"?",
                    choices=new[]{"Open","Turn","Check","Hold"},correct_index=Invalid?6:1,explanation="Explain the available space."})});
            return new(HttpStatusCode.OK){Content=JsonContent.Create(new{status="completed",
                output=new[]{new{type="message",content=new[]{new{type="output_text",text}}}}})};
        }
    }

    internal static async Task RunAsync()
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["LEFTERIA_AI_ENABLED"]="true",["TrainingHub:DraftGenerationEnabled"]="true",
            ["LEFTERIA_AI_MODEL"]="offline-test",["LEFTERIA_AI_API_KEY"]=new string('x',44),
            ["LEFTERIA_AI_WORKER_CONNECTION"]="fixture-only"
        }).Build();
        using var handler=new Fixture();
        using var http=new HttpClient(handler);
        var brief=new StudioBrief("midfielder",5,12,"passing","en",7,10,5);
        var off=new HubEducationProvider(http,new HubAiEducationSettings(config));
        if((await off.GenerateStudioAsync(brief,default)).Material is not null || handler.Calls!=0)
            throw new InvalidOperationException("Disabled studio invoked AI.");
        config["PlayerX:StudioAiEnabled"]="true";
        var provider=new HubEducationProvider(http,new HubAiEducationSettings(config));
        if((await provider.GenerateStudioAsync(brief with {Topic="private-account"},default)).Material is not null || handler.Calls!=0)
            throw new InvalidOperationException("Invalid curriculum brief reached AI.");
        foreach(var n in new[]{5,7,9,11})
        foreach(var role in new[]{"goalkeeper","defender","fullback","midfielder","winger","striker"})
        {
            var (material,error)=await provider.GenerateStudioAsync(brief with {Size=n,Position=role},default);
            if(error!=null || material?.Pack?.Questions.Length!=3 || !PlayerXStudio.Valid(role,material) ||
               material.Players.Length!=n*2 || material.Owner!=material.Controlled ||
               PlayerXStudio.Valid(role,material with {Owner=2*n}) ||
               PlayerXStudio.Valid(role,material with {Players=[..material.Players.Skip(1)]}))
                throw new InvalidOperationException("Incorrect weekly position, questions or layout.");
        }
        var requests=handler.Calls;
        foreach(var shape in new[]{"press","counter","build"})
        foreach(var lane in new[]{"left","right","centre"})
        foreach(var n in new[]{5,7,9,11})
        foreach(var role in new[]{"defender","fullback","winger","striker"})
        {
            handler.Shape=shape;handler.Lane=lane;handler.Possession="opponent";
            var (proposal,error)=await provider.GenerateStudioAsync(brief with {Size=n,Position=role,Variant=n+1},default);
            if(error!=null || proposal is null || !PlayerXStudio.Valid(role,proposal) || proposal.Owner<n)
                throw new InvalidOperationException("Tactical variation lost its shape or possession.");
            requests+=2;
        }
        handler.Invalid=true;
        if((await provider.GenerateStudioAsync(brief,default)).Material!=null || handler.Calls!=requests+1)
            throw new InvalidOperationException("Invalid answer index accepted.");
        handler.Invalid=false;handler.Flag=true;
        if((await provider.GenerateStudioAsync(brief,default)).Error!="moderation_blocked" || handler.Calls!=requests+3)
            throw new InvalidOperationException("Unsafe material persisted.");
    }
}

