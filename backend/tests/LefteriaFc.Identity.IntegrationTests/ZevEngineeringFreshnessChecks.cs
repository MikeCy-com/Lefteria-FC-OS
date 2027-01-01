using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevEngineeringFreshnessChecks
{
    private const string Repository=ZevEngineeringPolicy.Repository;
    private const string Root="https://api.github.com/repos/"+Repository;
    private static readonly string Sha=new('a',40),Main=new('b',40);
    private static readonly ZevEngineeringRepairTarget Target=new(Sha,"2","failure",new("backend/src/Foo.cs",12,13,"failure"));
    internal static object RunRow(string sha,int pull=1078,int id=30,int attempt=1,string status="completed",string? conclusion="failure",string @event="pull_request")=>new{
        id,workflow_id=5,run_number=id,run_attempt=attempt,check_suite_id=7,head_sha=sha,head_branch="feat/example",@event,status,conclusion,
        created_at=id==30?"2027-01-01T10:00:00Z":"2027-01-01T10:01:00Z",
        repository=new{id=1433001537,full_name=Repository},head_repository=new{id=1433001537,full_name=Repository},
        pull_requests=@event=="pull_request"?new[]{new{number=pull,url=Root+"/pulls/"+pull,
            head=new{@ref="feat/example",sha,repo=new{id=1433001537,url=Root}},
            @base=new{@ref="main",sha=Main,repo=new{id=1433001537,url=Root}}}}:[]};
    internal static object JobRow(string sha)=>new{id=40,run_id=30,head_sha=sha,status="completed",conclusion="failure",check_run_url=Root+"/check-runs/2"};
    private static IConfigurationRoot Config()=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
        ["Zev:Engineering:Token"]="github_pat_synthetic_engineering_fixture_only",["Zev:Engineering:Enabled"]="true",
        ["Zev:Engineering:SourceEnabled"]="true",["Zev:Engineering:DiagnosticsEnabled"]="true",["Zev:Engineering:RepairEnabled"]="true",
        ["Zev:Brain:Enabled"]="true",["Zev:Brain:ApiKey"]="synthetic_repair_fixture_only",["Zev:Brain:EconomyModel"]="synthetic-economy"}).Build();

    internal static async Task RunAsync()
    {
        var scenarios=new[]{"new_pending","new_green","rerun_pending","rerun_green","partial_rerun","attempt_changed",
            "wrong_job","wrong_suite","wrong_pull","ambiguous_pull","missing_pull","truncated_runs","truncated_jobs",
            "duplicate_run","conflicting_order","missing_actions","during_annotations","during_source","unknown_event",
            "forged_job_attempt","foreign_url","pull_advanced","pull_closed","pull_merged","pull_foreign","pull_retargeted"};
        foreach(var scenario in scenarios)
        {
            using var fake=new Fake{Scenario=scenario};var config=Config();
            var provider=new ZevEngineeringProvider(new(config),fake);
            var model=new ZevEngineeringRepairModel(new(config),config,fake);
            var evidence=await provider.ReadRepairEvidenceAsync(Target,1078,default);
            if(evidence is not null)
                await model.ProposeCurrentAsync(Target,evidence,()=>provider.IsRepairEvidenceCurrentAsync(Target,evidence,1078,default),default);
            Check.True(evidence is null&&fake.ModelCalls==0&&fake.Writes==0,"Stale/ambiguous Actions evidence reached admission: "+scenario);
            Check.True(fake.Requests.Count<=9,"Rejected evidence exceeded its fixed read bound: "+scenario);
        }
        foreach(var scenario in new[]{"current","other_pull","other_event","matching_job_attempt"})
        {
            using var fake=new Fake{Scenario=scenario};var config=Config();
            var provider=new ZevEngineeringProvider(new(config),fake);
            var evidence=await provider.ReadRepairEvidenceAsync(Target,1078,default);
            Check.True(evidence is not null&&fake.Requests.Count==9,"A current failure or demonstrably distinct run was rejected: "+scenario);
            var current=evidence??throw new InvalidOperationException("Missing current evidence.");
            Check.True(await provider.IsRepairEvidenceCurrentAsync(Target,current,1078,default),"Current evidence was not reusable for its exact admission.");
            var before=fake.Requests.Count;
            Check.True(!await provider.IsRepairEvidenceCurrentAsync(Target,current with{},1078,default)&&
                !await provider.IsRepairEvidenceCurrentAsync(Target,current,1079,default)&&fake.Requests.Count==before,
                "Copied evidence or a different PR acquired the process-local pin.");
        }
        using(var fake=new Fake())
        {
            var config=Config();config["Zev:Engineering:DiagnosticsEnabled"]="false";
            Check.True(await new ZevEngineeringProvider(new(config),fake).ReadRepairEvidenceAsync(Target,1078,default) is null&&fake.Requests.Count==0,
                "Actions evidence silently enabled the existing diagnostics capability.");
        }
        foreach(var when in new[]{"before_model","during_model","live_revoked","pull_advanced","pull_closed","pull_foreign","pull_during_model","current"})
        {
            using var fake=new Fake();var config=Config();
            var provider=new ZevEngineeringProvider(new(config),fake);
            var evidence=await provider.ReadRepairEvidenceAsync(Target,1078,default)??throw new InvalidOperationException("Missing model fixture evidence.");
            var model=new ZevEngineeringRepairModel(new(config),config,fake);
            if(when=="before_model")fake.Scenario="new_pending";
            if(when=="during_model")fake.OnModel=()=>fake.Scenario="new_green";
            if(when is "pull_advanced" or "pull_closed" or "pull_foreign")fake.Scenario=when;
            if(when=="pull_during_model")fake.OnModel=()=>fake.Scenario="pull_advanced";
            var draft=await model.ProposeCurrentAsync(Target,evidence,async()=>when!="live_revoked"&&
                await provider.IsRepairEvidenceCurrentAsync(Target,evidence,1078,default),default);
            Check.True((when=="current")== (draft is not null)&&fake.ModelCalls==(when is "current" or "during_model" or "pull_during_model"?1:0)&&fake.Writes==0,
                "Actual repair-model admission/return did not fence the current run: "+when);
        }
        foreach(var when in new[]{"new_pending","during_model","live_revoked","current","local","short_lease"})
        {
            using var fake=new Fake();var config=Config();
            var fixture=Followup(fake,config);
            if(when is "local" or "short_lease")
            {
                config["Zev:Engineering:RepairProvider"]="local";
                config["Zev:Engineering:RepairBridgeToken"]=new string('x',32);
            }
            var model=new ZevEngineeringRepairModel(new(config),config,fake);
            var service=new ZevEngineeringFollowupService(config,new(config),model,new(config),fake);
            if(when=="new_pending")fake.Scenario=when;
            if(when=="during_model")fake.OnModel=()=>fake.Scenario="new_green";
            var draft=await service.ProposeAsync(fixture.Command,fixture.Cycle,fixture.Build,fixture.Publication,
                ()=>Task.FromResult(when!="live_revoked"),default,DateTimeOffset.UtcNow.AddSeconds(when=="short_lease"?-81:0));
            Check.True(service.Available&&(when is "current" or "local")== (draft is not null)&&
                fake.ModelCalls==(when is "current" or "during_model" or "local"?1:0)&&fake.Writes==0&&fake.Requests.Count<=22&&
                (when!="short_lease"||fake.Requests.Count==0),
                "Actual follow-up service used superseded evidence or exceeded its bounded reads: "+when);
        }
        foreach(var scenario in new[]{"current","new_pending","missing_actions","during_annotations"})
        {
            using var fake=new Fake{Scenario=scenario};var config=Config();var fixture=Followup(fake,config);
            config["Zev:Engineering:CiWorkerEnabled"]="true";config["Zev:Engineering:CiFailureIntakeEnabled"]="true";
            config["Zev:Engineering:CiWorkerToken"]="github_pat_synthetic_engineering_ci_fixture_only";
            config["Zev:Engineering:CiWorkerConnection"]="Host=127.0.0.1;Database=synthetic_ci_fixture;Username=synthetic_ci;Password=synthetic_only";
            var observer=new ZevEngineeringCiObserver(new(config),fake);
            var lease=new ZevCiLease(Guid.NewGuid(),Guid.NewGuid(),1078,Main,1079,Sha,fixture.Publication.BaseBranch,
                fixture.Publication.Branch,Target.Location.Path);
            var observed=await observer.ObserveAsync(lease,default);
            Check.True(observed is {State:"observed",Failure:1}&&(scenario=="current")== (observed.FailureTarget is not null)&&
                fake.ModelCalls==0&&fake.Writes==0&&fake.Requests.Count<=11,
                "CI observation promoted historical evidence to an actionable target: "+scenario);
        }
        Console.WriteLine("PASS ZEV Actions freshness: 26 rejected provider cases, 4 compatible cases, capability/identity and 8 actual model-boundary cases.");
        Console.WriteLine("PASS ZEV Actions freshness: 6 actual follow-up service and 4 actual CI observer boundary cases; synthetic HTTP only.");
    }

    private sealed record FollowupFixture(ZevFollowupCommand Command,ZevEngineeringCycle Cycle,ZevCycleBuildResult Build,ZevCyclePublicationResult Publication);
    private static FollowupFixture Followup(Fake fake,IConfigurationRoot config)
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);var der=key.ExportSubjectPublicKeyInfo();
        var pin=Convert.ToHexString(SHA256.HashData(der)).ToLowerInvariant();var now=DateTimeOffset.UtcNow;var id=Guid.NewGuid();
        config["Zev:Engineering:FollowupEnabled"]="true";config["Zev:Engineering:PublicationEvidenceEnabled"]="true";
        config["Zev:Engineering:BuildEvidenceEnabled"]="true";config["Zev:Engineering:BuildVerifierPublicKey"]=Convert.ToBase64String(der);
        var cycle=new ZevEngineeringCycle(id,Guid.NewGuid(),1078,Main,"1",0,Target.Location,0,"awaiting_build",2,1,
            now.AddMinutes(-5),now.AddMinutes(-4),null,new string('d',64));
        var build=new ZevCycleBuildResult(id,2,cycle.BundleSha256!,"profile_passed",0,"backend","sha256:"+new string('e',64),
            new string('c',40),new string('f',64),new string('1',64),pin,new string('2',64),now.AddMinutes(-3),now.AddMinutes(-2));
        var publication=new ZevCyclePublicationResult(id,2,cycle.BundleSha256!,1078,Main,1079,Sha,"feat/source",
            ZevEngineeringPublicationPolicy.RepairBranch(1078,Main,build.CandidateBlobSha),build.CandidateBlobSha,build.AttestationSha256,
            now.AddMinutes(-1),new(1,"observed",now.AddSeconds(-30),1,0,1,0,0,new("2",Target.Location.Path,12,13,"CS0712")),null);
        var command=new ZevFollowupCommand(Guid.NewGuid(),id,2,Sha,"2",true);
        Check.True(ZevEngineeringFollowupPolicy.Eligible(command,cycle,build,publication,now),"Invalid follow-up fixture.");
        var result=new FollowupFixture(command,cycle,build,publication);fake.Bound=result;return result;
    }

    private sealed class Fake:HttpMessageHandler,IHttpClientFactory
    {
        internal string Scenario{get;set;}="current";
        internal Action? OnModel{get;set;}
        internal int ModelCalls{get;private set;}
        internal int Writes{get;private set;}
        internal List<string> Requests{get;}=[];
        internal FollowupFixture? Bound{get;set;}
        private bool sourceObserved,annotationsObserved;
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var uri=request.RequestUri!;
            if(uri.AbsoluteUri=="http://zev-code:8091/repair")
            {
                Check.True(request.Method==HttpMethod.Post&&request.Headers.Authorization?.Parameter==new string('x',32),
                    "Unexpected local follow-up request.");
                ModelCalls++;
                return Reply(new{state="proposal",reason="Use the correct type.",replacement_lines=new[]{"corrected line"}});
            }
            if(uri.AbsoluteUri=="https://api.openai.com/v1/responses")
            {
                Check.True(request.Method==HttpMethod.Post&&request.Headers.Authorization?.Parameter=="synthetic_repair_fixture_only","Unexpected fake model request.");
                ModelCalls++;OnModel?.Invoke();
                return Reply(new{status="completed",output=new[]{new{type="message",role="assistant",content=new[]{new{type="output_text",
                    text=JsonSerializer.Serialize(new{state="proposal",reason="Use the correct type.",replacement_lines=new[]{"corrected line"}})}}}}});
            }
            if(request.Method!=HttpMethod.Get)Writes++;
            Check.True(request.Method==HttpMethod.Get&&uri.GetLeftPart(UriPartial.Authority)=="https://api.github.com"&&
                uri.AbsolutePath.StartsWith("/repos/"+Repository+"/",StringComparison.Ordinal)&&
                request.Headers.Authorization?.Parameter is "github_pat_synthetic_engineering_fixture_only" or "github_pat_synthetic_engineering_ci_fixture_only"&&request.Content is null,
                "Unexpected Actions fixture request.");
            var path=uri.AbsolutePath[("/repos/"+Repository).Length..];Requests.Add(path+uri.Query);
            if(Bound is null&&path=="/pulls/1078")return Reply(new{number=1078,state=Scenario=="pull_closed"?"closed":"open",merged=Scenario=="pull_merged",
                head=new{@ref="feat/example",sha=Scenario=="pull_advanced"?Main:Sha,repo=new{full_name=Scenario=="pull_foreign"?"other/repo":Repository}},
                @base=new{@ref=Scenario=="pull_retargeted"?"feat/other":"main",sha=Main,repo=new{full_name=Repository}}});
            JsonNode Run(int id=30,int attempt=1,string status="completed",string? conclusion="failure",bool otherPull=false,string @event="pull_request")
            {
                var pull=(Bound is null?1078:1079)+(otherPull?1:0);
                var row=JsonSerializer.SerializeToNode(RunRow(Sha,pull,id,attempt,status,conclusion,@event))!;
                if(Bound is not null)
                {
                    row["head_branch"]=Bound.Publication.Branch;
                    if(@event=="pull_request")
                    {
                        row["pull_requests"]![0]!["head"]!["ref"]=Bound.Publication.Branch;
                        row["pull_requests"]![0]!["base"]!["ref"]=Bound.Publication.BaseBranch;
                    }
                }
                return row;
            }
            if(Bound is { } bound)
            {
                if(path=="/pulls/1078")return Reply(new{number=1078,state="open",merged=false,
                    head=new{@ref=bound.Publication.BaseBranch,sha=Main,repo=new{full_name=Repository}},
                    @base=new{@ref="main",sha=new string('c',40),repo=new{full_name=Repository}}});
                if(path=="/pulls/1079")return Reply(new{number=1079,state="open",draft=true,merged=false,changed_files=1,
                    head=new{@ref=bound.Publication.Branch,sha=Sha,repo=new{full_name=Repository}},
                    @base=new{@ref=bound.Publication.BaseBranch,sha=Main,repo=new{full_name=Repository}},
                    body="Signed runner evidence: "+JsonSerializer.Serialize(new{cycle_id=bound.Cycle.Id,revision=2,bundle_sha256=bound.Build.BundleSha256,
                        signer_sha256=bound.Build.SignerSha256,attestation_file_sha256=new string('3',64),signed_payload_sha256=bound.Build.AttestationSha256,
                        receipt_sha256=bound.Build.ReceiptSha256})});
                if(path=="/git/commits/"+Sha)return Reply(new{sha=Sha,parents=new[]{new{sha=Main}}});
                if(path=="/pulls/1079/files")return Reply(new[]{new{filename=Target.Location.Path,status="modified",sha=bound.Build.CandidateBlobSha}});
                if(path=="/commits/"+Sha+"/check-runs")return Reply(new{total_count=1,check_runs=new[]{new{id=2,head_sha=Sha,status="completed",
                    conclusion="failure",app=new{slug="github-actions"}}}});
            }
            if(path.StartsWith("/actions/",StringComparison.Ordinal)&&Scenario=="missing_actions")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            if(path=="/check-runs/2")return Reply(new{id=2,head_sha=Sha,status="completed",conclusion="failure",app=new{slug="github-actions"},
                check_suite=new{id=Scenario=="wrong_suite"?8:7},details_url=Scenario=="foreign_url"?"https://foreign.invalid/actions/runs/30/job/40":
                "https://github.com/"+Repository+"/actions/runs/30/job/40"});
            if(path=="/actions/runs/30")
            {
                var row=Run(otherPull:Scenario=="wrong_pull",
                    attempt:Scenario=="partial_rerun"?2:1,status:Scenario=="rerun_pending"?"queued":"completed",
                    conclusion:Scenario=="rerun_pending"?null:Scenario=="rerun_green"?"success":"failure");
                if(Scenario=="ambiguous_pull")row["pull_requests"]!.AsArray().Add(row["pull_requests"]![0]!.DeepClone());
                if(Scenario=="missing_pull")row["pull_requests"]=new JsonArray();
                if(Scenario=="unknown_event")row["event"]=null;
                return Reply(row);
            }
            if(path is "/actions/runs/30/attempts/1/jobs" or "/actions/runs/30/attempts/2/jobs")
            {
                Check.True(uri.Query=="?per_page=100&page=1","Attempt jobs used an unbounded query.");
                var row=JsonSerializer.SerializeToNode(JobRow(Sha))!;
                if(Scenario=="wrong_job")row["check_run_url"]=Root+"/check-runs/3";
                if(Scenario is "matching_job_attempt" or "forged_job_attempt")row["run_attempt"]=Scenario=="matching_job_attempt"?1:2;
                return Reply(new{total_count=Scenario=="truncated_jobs"?101:Scenario=="partial_rerun"?0:1,
                    jobs=Scenario=="partial_rerun"?Array.Empty<JsonNode>():new[]{row}});
            }
            if(path=="/actions/workflows/5/runs")
            {
                Check.True(uri.Query=="?head_sha="+Sha+"&per_page=100&page=1","Current-run query hid pending runs or changed bounds.");
                var rows=new List<JsonNode>{Run(attempt:Scenario=="attempt_changed"?2:1)};
                if(Scenario is "new_pending" or "new_green" or "other_pull" or "other_event" or "conflicting_order"||
                    Scenario=="during_annotations"&&annotationsObserved||Scenario=="during_source"&&sourceObserved)
                {
                    rows.Add(Run(otherPull:Scenario=="other_pull",id:31,
                        status:Scenario=="new_green"?"completed":"queued",conclusion:Scenario=="new_green"?"success":null,
                        @event:Scenario=="other_event"?"push":"pull_request"));
                    if(Scenario=="conflicting_order")rows[^1]["created_at"]="2026-12-31T10:00:00Z";
                }
                if(Scenario=="duplicate_run")rows.Add(rows[0].DeepClone());
                return Reply(new{total_count=Scenario=="truncated_runs"?101:rows.Count,workflow_runs=rows});
            }
            if(path=="/check-runs/2/annotations")
            {
                Check.True(uri.Query=="?per_page=5&page=1","Annotations changed bounds.");annotationsObserved=true;
                return Reply(new[]{new{path=Target.Location.Path,start_line=12,end_line=13,annotation_level="failure",message="CS0712"}});
            }
            if(path is "/contents/backend/src" or "/contents/backend/src/Foo.cs")
            {
                Check.True(uri.Query=="?ref="+Sha,"Source query lost exact commit.");
                var bytes=Encoding.UTF8.GetBytes(string.Join('\n',Enumerable.Range(1,40).Select(i=>"line "+i))+"\n");
                if(path.EndsWith("/Foo.cs",StringComparison.Ordinal))
                {sourceObserved=true;return Reply(new{path=Target.Location.Path,type="file",sha=new string('c',40),size=bytes.Length,
                    encoding="base64",content=Convert.ToBase64String(bytes)});}
                return Reply(new[]{new{path=Target.Location.Path,type="file",sha=new string('c',40),size=bytes.Length}});
            }
            throw new InvalidOperationException("Unexpected synthetic request: "+path);
        }
        private static Task<HttpResponseMessage> Reply(object value)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
            Content=new StringContent(JsonSerializer.Serialize(value),Encoding.UTF8,"application/json")});
    }
}
