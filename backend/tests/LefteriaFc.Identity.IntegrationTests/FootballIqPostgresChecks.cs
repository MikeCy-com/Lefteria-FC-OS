using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using LefteriaFc.Application.TrainingHub;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.TrainingHub;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static partial class FootballIqPostgresChecks
{
    private const string Definition = """
      {"rule_version":1,"width":2400,"height":1600,"tick_limit":40,"move_speed":50,
       "pressure_speed":10,"ball_speed":400,"contact_radius":40,"initial_carrier":1,
       "actors":[{"id":1,"attacker":true,"start":{"x":300,"y":800}},
       {"id":2,"attacker":true,"start":{"x":1500,"y":800}},
       {"id":3,"attacker":true,"start":{"x":300,"y":1400}},
       {"id":4,"attacker":false,"start":{"x":900,"y":800}}]}
      """;
    private const string Commands = """
      [{"tick":1,"action":"pass","x":0,"y":0,"target":2},
       {"tick":2,"action":"wait","x":0,"y":0,"target":0}]
      """;
    private const string SafeSupportDefinition = """
      {"rule_version":1,"width":6000,"height":4000,"tick_limit":10,"move_speed":50,
       "pressure_speed":10,"ball_speed":500,"contact_radius":40,"initial_carrier":1,
       "actors":[{"id":1,"attacker":true,"start":{"x":1500,"y":1000}},
       {"id":2,"attacker":true,"start":{"x":1500,"y":1800}},
       {"id":3,"attacker":true,"start":{"x":1500,"y":2600}},
       {"id":4,"attacker":false,"start":{"x":5000,"y":1000}}]}
      """;
    private const string ReadSignature="hub.read_training_passing_verifier_authority(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid)";
    private const string RecordSignature="hub.record_training_passing_result(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid,uuid,text,text,integer,integer,integer,integer,integer,integer,integer)";

    public static async Task RunAsync(WebApplicationFactory<global::Program> tracked,HttpClient client,LefteriaDbContext db,string appConnection,Guid owner,string adminDigest,
        Guid scenario,int policy,string position,string phone,Guid identity,Guid assignment,Guid unit,
        Guid articleId,Guid articleRevision,Guid briefId,bool safeSupportCalibration=false,bool verifyYouthCutoff=false)
    {
        var ownerConnection=db.Database.GetConnectionString()??throw new InvalidOperationException("Missing fixture connection.");
        FixtureConfiguration.ValidateConnection(ownerConnection,"lefteria_tests");
        var appUser=new NpgsqlConnectionStringBuilder(appConnection).Username??throw new InvalidOperationException("Missing fixture role.");
        FixtureConfiguration.ValidateConnection(appConnection,appUser);
        // Role/password are generated exclusively for the verified disposable fixture.
        var role="ci_passing_"+Guid.NewGuid().ToString("N");
        var password=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var settings=new NpgsqlConnectionStringBuilder(ownerConnection){Username=role,Password=password,Pooling=false};
        FixtureConfiguration.ValidateConnection(settings.ConnectionString,role);
        await using var admin=new NpgsqlConnection(ownerConnection);
        await admin.OpenAsync();
        async Task Admin(string sql)
        {
            await using var cmd=new NpgsqlCommand(sql,admin);
            await cmd.ExecuteNonQueryAsync();
        }
        async Task<JsonElement> Query(FormattableString sql)
        {
            using var json=JsonDocument.Parse(await db.Database.SqlQuery<string>(sql).SingleAsync());
            return json.RootElement.Clone();
        }
        bool created=false;
        try
        {
            // Generated identifiers and hex-only password cannot introduce SQL syntax.
            await Admin($"CREATE ROLE {role} LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '{password}'");
            created=true;
            await Admin($"GRANT USAGE ON SCHEMA hub TO {role}; GRANT EXECUTE ON FUNCTION {ReadSignature},{RecordSignature} TO {role}");
            // The operator grant script itself is independently exercised by the
            // rollback-only SQL fixture. Here we test real wire authentication.
            await using var source=NpgsqlDataSource.Create(settings.ConnectionString);
            await using(var probe=await source.OpenConnectionAsync())
            {
                await using var cmd=new NpgsqlCommand("SELECT current_user, current_database(), has_function_privilege(current_user,'hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)','EXECUTE'), has_table_privilege(current_user,'hub.training_passing_results','SELECT')",probe);
                await using var reader=await cmd.ExecuteReaderAsync();
                Check.True(await reader.ReadAsync()&&reader.GetString(0)==role&&reader.GetString(1)==FixtureConfiguration.ExpectedDatabase&&
                    !reader.GetBoolean(2)&&!reader.GetBoolean(3),"Verifier fixture is not isolated.");
            }
            var definition=safeSupportCalibration?SafeSupportDefinition:Definition;
            var scenarioBand=verifyYouthCutoff?"U18":"U12";
            var prepared=await Query($"SELECT hub.admin_review_training_passing_scenario({adminDigest},'prepare',{scenario},0,{policy},{scenarioBand},'el',{position},'Passing space','Find the free player',{definition}::jsonb,NULL,NULL,NULL,NULL,NULL)::text AS \"Value\"");
            var scenarioVersion=prepared.GetProperty("version_id").GetGuid();
            var fingerprint=prepared.GetProperty("fingerprint").GetString()!;
            await Query($"SELECT hub.admin_review_training_passing_scenario({adminDigest},'approve',{scenario},1,NULL,NULL,NULL,NULL,NULL,NULL,NULL,{fingerprint},{Guid.NewGuid()},{Guid.NewGuid()},'Synthetic replay acceptance',true)::text AS \"Value\"");
            await Query($"SELECT hub.admin_map_training_passing_unit({adminDigest},{unit},{scenarioVersion},{Guid.NewGuid()},true)::text AS \"Value\"");
            async Task<JsonElement> Game(object body,int expected=200)
            {
                using var response=await client.PostAsJsonAsync("/api/mobile/hub/football-iq/passing",body);
                Check.Equal(expected,(int)response.StatusCode,"Game HTTP status.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Game response must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
            var requestId=Guid.NewGuid();
            var start=new{operation="start",assignment_id=assignment,unit_version_id=unit,request_id=requestId};
            await Game(start,503);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hub.training_delivery_release SET passing_game_enabled=true WHERE approved_by={owner}");
            var session=await Query($"SELECT jsonb_build_object('sid',device_session_id,'generation',generation,'expires',expires_at)::text AS \"Value\" FROM identity.training_mobile_sessions WHERE identity_id={identity} AND revoked_at IS NULL");
            var actor=new MobileSession(session.GetProperty("sid").GetGuid(),identity,phone,MobileRole.Player,
                session.GetProperty("expires").GetDateTimeOffset().ToUniversalTime()){TrainingGeneration=session.GetProperty("generation").GetInt64()};
            var issued=await Game(start);
            var same=await Game(start);
            Check.Equal(issued.GetProperty("run_id").GetGuid(),same.GetProperty("run_id").GetGuid(),"HTTP start retry changed run.");
            var runId=issued.GetProperty("run_id").GetGuid();
            var read=new{operation="read",assignment_id=assignment,unit_version_id=unit,run_id=runId};
            Check.Equal(runId,(await Game(read)).GetProperty("run_id").GetGuid(),"HTTP read changed run.");
            await Game(new{operation="read",assignment_id=assignment,unit_version_id=unit,run_id=Guid.NewGuid()},403);
            await Game(new{operation="start",assignment_id=assignment,unit_version_id=unit,request_id=requestId,score=100},422);
            Check.Equal("issued",issued.GetProperty("status").GetString(),"Expected issued game.");
            var target=new PassingSubmissionTarget(assignment,unit,issued.GetProperty("run_id").GetGuid());
            var store=new PostgresPassingResultStore(source);
            var service=new PassingResultSubmission(store,TimeProvider.System);
            await Reject<UnauthorizedAccessException>(()=>service.SubmitAsync(actor with{TrainingGeneration=actor.TrainingGeneration+1},target,Commands,default));
            await Reject<UnauthorizedAccessException>(()=>service.SubmitAsync(actor,target with{RunId=Guid.NewGuid()},Commands,default));
            await Reject<ArgumentException>(()=>service.SubmitAsync(actor,target,"[]",default));
            await using(var ordinary=NpgsqlDataSource.Create(appConnection))
            {
                await Reject<UnauthorizedAccessException>(()=>new PostgresPassingResultStore(ordinary).ReadAuthorityAsync(actor,target,default));
            }
            using var commandDoc=JsonDocument.Parse(Commands);
            var submission=new{assignment_id=assignment,unit_version_id=unit,run_id=runId,commands=commandDoc.RootElement.Clone()};
            const string submitPath="/api/mobile/hub/football-iq/passing/submit";
            using(var disabled=await client.PostAsJsonAsync(submitPath,submission))
                Check.Equal(503,(int)disabled.StatusCode,"Unconfigured submission must fail closed.");
            using var submitHost=tracked.WithWebHostBuilder(builder=>builder.ConfigureAppConfiguration((_,config)=>
                config.AddInMemoryCollection(new Dictionary<string,string?>{
                    ["TrainingHub:PassingSubmissionEnabled"]="true",
                    ["TrainingHub:PassingHistoryEnabled"]="true",
                    ["TrainingHub:PassingRecommendationEnabled"]="true",
                    ["TrainingHub:PassingMaterialEnabled"]="true",
                    ["TrainingHub:CohortDemandEnabled"]="true",
                    ["ConnectionStrings:PassingVerifier"]=settings.ConnectionString
                })));
            using var submitClient=submitHost.CreateClient(new(){AllowAutoRedirect=false});
            foreach(var header in client.DefaultRequestHeaders)
                submitClient.DefaultRequestHeaders.TryAddWithoutValidation(header.Key,header.Value);
            async Task<JsonElement> Submit(object body,int expected=200)
            {
                using var response=await submitClient.PostAsJsonAsync(submitPath,body);
                Check.Equal(expected,(int)response.StatusCode,"Submission HTTP status.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Submission response must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
            if(verifyYouthCutoff)
            {
                await VerifyAcademyPassingYouthCutoffAsync(db,submitClient,appConnection,owner,actor,target,
                    requestId,source,Game,Submit);
                return;
            }
            if(safeSupportCalibration)
            {
                const string calibrationPath="/api/mobile/hub/football-iq/passing/recommendation";
                using(var anonymous=submitHost.CreateClient(new(){AllowAutoRedirect=false}))
                {
                    anonymous.DefaultRequestHeaders.TryAddWithoutValidation("X-Identity-Test-Client","249");
                    using var denied=await anonymous.GetAsync(calibrationPath);
                    Check.Equal(401,(int)denied.StatusCode,"Anonymous calibration recommendation must be denied.");
                }
                using(var lesson=await client.PostAsJsonAsync("/api/mobile/hub/training-delivery",
                    new{operation="complete",assignment_id=assignment,unit_version_id=unit}))
                    Check.Equal(200,(int)lesson.StatusCode,"Calibration lesson completion failed.");
                Task<JsonElement> DeliveryState()=>Query($"""
                    WITH exact AS (SELECT learner_id FROM hub.training_learner_units WHERE id={assignment} AND unit_version_id={unit})
                    SELECT jsonb_build_object(
                        'assignments',(SELECT count(*) FROM hub.training_learner_units WHERE learner_id=(SELECT learner_id FROM exact)),
                        'lesson_notices',(SELECT count(*) FROM hub.training_lesson_ready_notices WHERE assignment_id={assignment}),
                        'quiz_notices',(SELECT count(*) FROM hub.training_quiz_notice_queue WHERE assignment_id={assignment}),
                        'material_pushes',(SELECT count(*) FROM hub.training_material_push_queue WHERE assignment_id={assignment}),
                        'acknowledgments',(SELECT count(*) FROM hub.training_material_acknowledgments WHERE assignment_id={assignment}))::text AS "Value"
                    """);
                async Task<JsonElement> ReadRecommendation()
                {
                    using var response=await submitClient.GetAsync(calibrationPath);
                    Check.Equal(200,(int)response.StatusCode,"Calibration recommendation HTTP status.");
                    Check.True(response.Headers.CacheControl?.NoStore==true,"Calibration recommendation must be private/no-store.");
                    using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    var payload=json.RootElement;
                    Check.True(payload.EnumerateObject().All(entry=>entry.Name is "status" or "policy_version"
                        or "assignment_id" or "unit_version_id" or "scenario_version_id" or "focus"),
                        "Calibration recommendation exposed private evidence.");
                    var status=payload.GetProperty("status").GetString();
                    if(status=="optional_practice")
                    {
                        Check.True(payload.EnumerateObject().Count()==6&&
                            payload.GetProperty("assignment_id").GetGuid()==assignment&&
                            payload.GetProperty("unit_version_id").GetGuid()==unit&&
                            payload.GetProperty("scenario_version_id").GetGuid()==scenarioVersion,
                            "Calibration recommendation did not target the exact reviewed fixture.");
                    }
                    else Check.Equal(2,payload.EnumerateObject().Count(),"Calibration hold exposed private fields.");
                    return payload.Clone();
                }
                var baseline=await DeliveryState();
                Check.Equal(1,baseline.GetProperty("assignments").GetInt32(),"Wrong calibration learner assignment.");
                Check.True((await ReadRecommendation()).GetProperty("status").GetString()!="optional_practice",
                    "An unplayed scenario cannot yield a recommendation.");
                var passCommands=Enumerable.Range(1,10).Select(t=>new{
                    tick=t,action=t%2==0?"wait":"pass",x=0,y=0,target=t%2==0?0:t%4==1?2:1}).ToArray();
                string? previousCommandDigest=null;
                for(var i=0;i<2;i++)
                {
                    var issuedRun=runId;
                    if(i==1)
                    {
                        var next=await Game(new{operation="start",assignment_id=assignment,unit_version_id=unit,request_id=Guid.NewGuid()});
                        Check.Equal("issued",next.GetProperty("status").GetString(),"Second trusted run was not issued.");
                        issuedRun=next.GetProperty("run_id").GetGuid();
                        Check.True(runId!=issuedRun,"Distinct calibration requests must issue distinct runs.");
                    }
                    // Trusted verifier rejects commands submitted sooner than
                    // the number of 100ms server ticks they claim.
                    await Task.Delay(TimeSpan.FromMilliseconds(1200));
                    var body=new{assignment_id=assignment,unit_version_id=unit,run_id=issuedRun,commands=passCommands};
                    var receipt=await Submit(body);
                    Check.True(receipt.GetProperty("run_id").GetGuid()==issuedRun&&
                        receipt.GetProperty("ticks").GetInt32()==10&&receipt.GetProperty("opportunities").GetInt32()==5&&
                        receipt.GetProperty("received").GetInt32()==5&&receipt.GetProperty("intercepted").GetInt32()==0&&
                        !receipt.TryGetProperty("command_digest",out _)&&!receipt.TryGetProperty("commands",out _)&&
                        !receipt.TryGetProperty("learner_id",out _),"Trusted support receipt leaked data or lost a clean pass.");
                    Task<JsonElement> ReadEvidence()=>Query($"""
                        SELECT jsonb_build_object('digest',result.command_digest,'ticks',result.ticks,
                            'received',result.received,'intercepted',result.intercepted)::text AS "Value"
                          FROM hub.training_passing_runs issued
                          JOIN hub.training_passing_results result ON result.run_id=issued.id
                         WHERE issued.id={issuedRun} AND issued.assignment_id={assignment} AND issued.unit_version_id={unit}
                           AND issued.identity_id={identity} AND issued.scenario_version_id={scenarioVersion}
                        """);
                    var calibratedEvidence=await ReadEvidence();
                    var digest=calibratedEvidence.GetProperty("digest").GetString();
                    Check.True(digest is {Length:64}&&digest.All(Uri.IsHexDigit)&&digest!=previousCommandDigest&&
                        calibratedEvidence.GetProperty("ticks").GetInt32()==10&&calibratedEvidence.GetProperty("received").GetInt32()==5&&
                        calibratedEvidence.GetProperty("intercepted").GetInt32()==0,"Stored calibration evidence was not the exact verified replay.");
                    previousCommandDigest=digest;
                    Check.True(JsonElement.DeepEquals(receipt,await Submit(body))&&
                        JsonElement.DeepEquals(calibratedEvidence,await ReadEvidence()),"Calibration retry changed immutable evidence.");
                    var recommendation=await ReadRecommendation();
                    var status=recommendation.GetProperty("status").GetString();
                    if(i==0)Check.True(status!="optional_practice","One attempt is not repeated evidence.");
                    // Policy and point values are observations, never a coaching assertion.
                    var decision=receipt.GetProperty("decision_points").GetInt32();
                    var execution=receipt.GetProperty("execution_points").GetInt32();
                    var focus=recommendation.TryGetProperty("focus",out var value)?value.GetString():"none";
                    Console.WriteLine($"Synthetic safe support: run {i+1}, decision {decision}, execution {execution}, recommendation {status}/{focus}.");
                }
                Check.True(JsonElement.DeepEquals(baseline,await DeliveryState()),
                    "Calibration created new assignment, delivery or acknowledgment state.");
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hub.training_delivery_release SET passing_game_enabled=false WHERE approved_by={owner}");
                using(var disabled=await submitClient.GetAsync(calibrationPath))
                    Check.Equal(503,(int)disabled.StatusCode,"Disabled calibration recommendation must fail closed.");
                return;
            }
            const string demandPath="/api/mobile/hub/football-iq/passing/cohort-demand";
            using(var disabled=await client.PostAsync(demandPath,null))
                Check.Equal(503,(int)disabled.StatusCode,"Unconfigured cohort signals must fail closed.");
            using(var anonymous=submitHost.CreateClient(new(){AllowAutoRedirect=false}))
            {
                anonymous.DefaultRequestHeaders.TryAddWithoutValidation("X-Identity-Test-Client","249");
                using var denied=await anonymous.PostAsync(demandPath,null);
                Check.Equal(401,(int)denied.StatusCode,"Anonymous cohort signals must be denied.");
            }
            using(var invalid=await submitClient.PostAsync(demandPath+"?focus=passing_decisions",null))
                Check.Equal(422,(int)invalid.StatusCode,"Client cannot select cohort focus.");
            using(var invalid=await submitClient.PostAsJsonAsync(demandPath,new{learner_id=Guid.NewGuid()}))
                Check.Equal(422,(int)invalid.StatusCode,"Client cannot submit a learner.");
            using(var accepted=await submitClient.PostAsync(demandPath,null))
            {
                Check.Equal(200,(int)accepted.StatusCode,"Authorized signal ingress should be opaque.");
                Check.True(accepted.Headers.CacheControl?.NoStore==true,"Signal response must not be cached.");
                using var json=JsonDocument.Parse(await accepted.Content.ReadAsStringAsync());
                Check.Equal(1,json.RootElement.EnumerateObject().Count(),"Signal response exposed private evidence.");
                Check.Equal("accepted",json.RootElement.GetProperty("status").GetString(),"Unexpected signal status.");
            }
            const string materialPath="/api/mobile/hub/football-iq/passing/material";
            using(var disabled=await client.GetAsync(materialPath))
                Check.Equal(503,(int)disabled.StatusCode,"Unconfigured material must fail closed.");
            using(var anonymous=submitHost.CreateClient(new(){AllowAutoRedirect=false}))
            {
                anonymous.DefaultRequestHeaders.TryAddWithoutValidation("X-Identity-Test-Client","249");
                using var denied=await anonymous.GetAsync(materialPath);
                Check.Equal(401,(int)denied.StatusCode,"Anonymous material must be denied.");
            }
            async Task<JsonElement> Material(int expected=200,string query="")
            {
                using var response=await submitClient.GetAsync(materialPath+query);
                Check.Equal(expected,(int)response.StatusCode,"Material HTTP status.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Material must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
            var emptyMaterial=await Material();
            Check.Equal("no_material",emptyMaterial.GetProperty("status").GetString(),"Incomplete lesson must not expose material.");
            Check.Equal(2,emptyMaterial.EnumerateObject().Count(),"Empty material leaked data.");
            await Material(422,"?content_id="+Guid.NewGuid());
            const string ackPath=materialPath+"/acknowledgment";
            const string availabilityPath=materialPath+"/availability";
            using(var disabled=await client.GetAsync(ackPath))
                Check.Equal(503,(int)disabled.StatusCode,"Disabled acknowledgment must fail closed.");
            using(var anonymous=submitHost.CreateClient(new(){AllowAutoRedirect=false}))
            {
                anonymous.DefaultRequestHeaders.TryAddWithoutValidation("X-Identity-Test-Client","249");
                using var denied=await anonymous.GetAsync(ackPath);
                Check.Equal(401,(int)denied.StatusCode,"Anonymous acknowledgment must be denied.");
                using var deniedWrite=await anonymous.PostAsJsonAsync(ackPath,new{assignment_id=assignment,unit_version_id=unit,revision_id=articleRevision});
                Check.Equal(401,(int)deniedWrite.StatusCode,"Anonymous acknowledgment write must be denied.");
            }
            async Task<JsonElement> Ack(object? target=null,int expected=200)
            {
                using var response=target is null?await submitClient.GetAsync(ackPath):await submitClient.PostAsJsonAsync(ackPath,target);
                Check.Equal(expected,(int)response.StatusCode,"Acknowledgment HTTP status.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Acknowledgment must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
            var emptyAck=await Ack();
            Check.True(emptyAck.GetProperty("status").GetString()=="no_material"&&emptyAck.EnumerateObject().Count()==1,
                "Incomplete lesson acknowledgment exposed data.");
            await Ack(new{assignment_id=assignment,unit_version_id=unit},422);
            await Ack(new{assignment_id=assignment,unit_version_id=unit,revision_id=articleRevision,learner_id=identity},422);
            await Ack(new{assignment_id=Guid.Empty,unit_version_id=unit,revision_id=articleRevision},422);
            using(var invalid=await submitClient.GetAsync(ackPath+"?revision_id="+articleRevision))
                Check.Equal(422,(int)invalid.StatusCode,"Acknowledgment read cannot select another revision.");
            const string recommendationPath="/api/mobile/hub/football-iq/passing/recommendation";
            using(var disabled=await client.GetAsync(recommendationPath))
                Check.Equal(503,(int)disabled.StatusCode,"Unconfigured recommendation must fail closed.");
            using(var anonymous=submitHost.CreateClient(new(){AllowAutoRedirect=false}))
            {
                anonymous.DefaultRequestHeaders.TryAddWithoutValidation("X-Identity-Test-Client","249");
                using var denied=await anonymous.GetAsync(recommendationPath);
                Check.Equal(401,(int)denied.StatusCode,"Anonymous recommendation must be denied.");
            }
            using(var invalid=await submitClient.GetAsync(recommendationPath+"?learner_id="+Guid.NewGuid()))
                Check.Equal(422,(int)invalid.StatusCode,"Client-supplied learner cannot select recommendation.");
            using(var response=await submitClient.GetAsync(recommendationPath))
            {
                Check.Equal(200,(int)response.StatusCode,"Current learner recommendation must be readable.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Recommendation must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Check.Equal("current_unit_first",json.RootElement.GetProperty("status").GetString(),"Recommendation bypassed incomplete lesson.");
                Check.Equal(2,json.RootElement.EnumerateObject().Count(),"Recommendation hold exposed private fields.");
            }
            const string historyPath="/api/mobile/hub/football-iq/passing/history";
            using(var disabled=await client.GetAsync(historyPath))
                Check.Equal(503,(int)disabled.StatusCode,"Unconfigured history must fail closed.");
            using(var anonymous=submitHost.CreateClient(new(){AllowAutoRedirect=false}))
            {
                // The isolated test transport requires a client identifier,
                // but deliberately do not copy the authenticated bearer.
                anonymous.DefaultRequestHeaders.TryAddWithoutValidation("X-Identity-Test-Client",
                    "249");
                using var denied=await anonymous.GetAsync(historyPath);
                Check.Equal(401,(int)denied.StatusCode,"Anonymous history must be denied.");
            }
            async Task<JsonElement> History(int expected=200,string query="")
            {
                using var response=await submitClient.GetAsync(historyPath+query);
                Check.Equal(expected,(int)response.StatusCode,"History HTTP status.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"History response must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
            Check.Equal(0,(await History()).GetProperty("samples").GetArrayLength(),"Open game is not learning evidence.");
            await History(422,"?learner_id="+Guid.NewGuid());
            await Submit(new{assignment_id=assignment,unit_version_id=unit,run_id=runId,commands=Array.Empty<object>()},422);
            await Submit(new{assignment_id=assignment,unit_version_id=unit,run_id=Guid.NewGuid(),commands=submission.commands},403);
            await Submit(new{assignment_id=assignment,unit_version_id=unit,run_id=runId,commands=submission.commands,score=100},422);
            await Task.Delay(250);
            var completed=await Submit(submission);
            Check.True(completed.GetProperty("run_id").GetGuid()==runId&&completed.GetProperty("status").GetString()=="completed"&&
                completed.GetProperty("intercepted").GetInt32()==1&&!completed.TryGetProperty("command_digest",out _)&&
                !completed.TryGetProperty("commands",out _),"Submission returned an unsafe or incorrect receipt.");
            var repeated=await Submit(submission);
            Check.Equal(completed.GetProperty("completed_at").GetString(),repeated.GetProperty("completed_at").GetString(),"HTTP retry changed result.");
            var history=await History();
            var samples=history.GetProperty("samples");
            Check.Equal(1,samples.GetArrayLength(),"History must count the completed attempt once.");
            var sample=samples[0];
            Check.True(sample.GetProperty("scenario_version_id").GetGuid()==scenarioVersion&&
                sample.GetProperty("completed_runs").GetInt32()==1&&sample.GetProperty("opportunities").GetInt32()==1&&
                sample.GetProperty("intercepted").GetInt32()==1&&sample.GetProperty("evidence_status").GetString()=="insufficient"&&
                sample.GetProperty("decision_percent").ValueKind==JsonValueKind.Null&&
                !sample.TryGetProperty("learner_id",out _)&&!sample.TryGetProperty("command_digest",out _),
                "History projection is incorrect or exposes private fields.");
            var result=await service.SubmitAsync(actor,target,Commands,default);
            Check.True(result.Receipt.RunId==target.RunId&&result.Receipt.Ticks==2&&result.Receipt.Opportunities==1&&
                result.Receipt.Intercepted==1&&result.Receipt.Received==0&&result.Receipt.DecisionPoints==0&&
                result.Receipt.ExecutionPoints==0,"Persisted replay summary did not match the engine.");
            var retry=await service.SubmitAsync(actor,target,Commands,default);
            Check.Equal(result.Receipt,retry.Receipt,"Retry changed the immutable result.");
            var persisted=await Query($"SELECT jsonb_build_object('digest',command_digest,'ticks',ticks,'intercepted',intercepted)::text AS \"Value\" FROM hub.training_passing_results WHERE run_id={target.RunId}");
            Check.True(persisted.GetProperty("digest").GetString()==result.Verified.CommandDigest&&persisted.GetProperty("ticks").GetInt32()==2&&
                persisted.GetProperty("intercepted").GetInt32()==1,"Persisted result differs from the verified replay.");
            var different=result.Verified with{CommandDigest=new string('b',64)};
            await Reject<ArgumentException>(()=>store.RecordAsync(actor,target,different,default));
            using(var lesson=await client.PostAsJsonAsync("/api/mobile/hub/training-delivery",
                new{operation="complete",assignment_id=assignment,unit_version_id=unit}))
                Check.Equal(200,(int)lesson.StatusCode,"Fixture lesson completion failed.");
            async Task<JsonElement> Recommendation(int expected=200)
            {
                using var response=await submitClient.GetAsync(recommendationPath);
                Check.Equal(expected,(int)response.StatusCode,"Recommendation HTTP status.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Recommendation must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return json.RootElement.Clone();
            }
            Check.Equal("no_repeated_difficulty",(await Recommendation()).GetProperty("status").GetString(),
                "An isolated small attempt must not generate a recommendation.");
            // This database has already been checked against the disposable
            // fixture. Seed synthetic trusted aggregates, not client scores.
            // Existing exact scenario/identity cleanup removes these rows.
            for(var i=0;i<2;i++)
            {
                var fixtureRun=Guid.NewGuid();
                var inserted=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    WITH issued AS (
                        INSERT INTO hub.training_passing_runs(id,learner_id,assignment_id,unit_version_id,scenario_version_id,
                            identity_id,device_session_id,generation,request_id,issued_at,expires_at)
                        SELECT {fixtureRun},learner_id,assignment_id,unit_version_id,scenario_version_id,
                            identity_id,device_session_id,generation,{Guid.NewGuid()},
                            clock_timestamp()-interval '10 minutes',clock_timestamp()-interval '5 minutes'
                        FROM hub.training_passing_runs WHERE id={runId}
                          AND identity_id={identity} AND scenario_version_id={scenarioVersion}
                        RETURNING id
                    )
                    INSERT INTO hub.training_passing_results(run_id,command_digest,rule_version,ticks,opportunities,
                        received,intercepted,decision_points,execution_points,completed_at)
                    SELECT id,repeat('c',64),1,40,5,5,0,5,10,clock_timestamp()-interval '9 minutes' FROM issued
                    """);
                Check.Equal(1,inserted,"Expected exactly one synthetic aggregate.");
                var recommendation=await Recommendation();
                if(i==0)
                {
                    Check.Equal("no_repeated_difficulty",recommendation.GetProperty("status").GetString(),
                        "One substantial weak attempt is insufficient.");
                    Check.Equal(2,recommendation.EnumerateObject().Count(),"Hold leaked evidence.");
                }
                else
                {
                    Check.Equal("optional_practice",recommendation.GetProperty("status").GetString(),"Repeated evidence did not select practice.");
                    Check.Equal("passing_decisions",recommendation.GetProperty("focus").GetString(),"Wrong focus.");
                    Check.Equal(1,recommendation.GetProperty("policy_version").GetInt32(),"Wrong policy.");
                    Check.Equal(assignment,recommendation.GetProperty("assignment_id").GetGuid(),"Wrong practice assignment.");
                    Check.Equal(unit,recommendation.GetProperty("unit_version_id").GetGuid(),"Wrong unit.");
                    Check.Equal(scenarioVersion,recommendation.GetProperty("scenario_version_id").GetGuid(),"Wrong scenario.");
                    Check.Equal(6,recommendation.EnumerateObject().Count(),"Optional practice leaked private evidence.");
                }
            }
            // Synthetic approved article in the isolated fixture. The
            // HTTP response must carry the exact current revision and focus.
            const string articleTitle="Fixture approved passing guidance";
            var articleBody=string.Concat(Enumerable.Repeat("Look up and check the available passing lanes. ",4)).Trim();
            Check.Equal("no_material",(await Material()).GetProperty("status").GetString(),"No approved supplemental article exists.");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.content(id,organization_id,kind,status,title,audience_parent,audience_player,age_min,age_max,
                    provenance,approved_by,approved_at,published_at)
                VALUES({articleId},'lefteria_fc_academy','article','published',{articleTitle},false,true,11,12,
                    'ai',{owner},clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day')
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                VALUES({articleRevision},{articleId},1,{articleBody},'passed','passed')
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.ai_education_briefs(id,organization_id,requested_by,audience,age_min,age_max,topic,language,status,attempts,completed_at,content_id)
                VALUES({briefId},'lefteria_fc_academy',{owner},'player',11,12,'passing_decisions','el','completed',1,clock_timestamp(),{articleId})
                """);
            Check.Equal("no_material",(await Material()).GetProperty("status").GetString(),"Unreviewed age-band material was exposed.");
            await Query($"SELECT hub.admin_manage_training_lesson_band({adminDigest},'approve',{articleId},{policy},'U12','el',{articleRevision},1,0,'passing','Synthetic material acceptance',true)::text AS \"Value\"");
            var matched=await Material();
            Check.True(matched.GetProperty("status").GetString()=="optional_material"&&
                matched.GetProperty("policy_version").GetInt32()==1&&matched.GetProperty("focus").GetString()=="passing_decisions"&&
                matched.GetProperty("assignment_id").GetGuid()==assignment&&matched.GetProperty("unit_version_id").GetGuid()==unit&&
                matched.GetProperty("scenario_version_id").GetGuid()==scenarioVersion&&matched.GetProperty("content_id").GetGuid()==articleId&&
                matched.GetProperty("revision_id").GetGuid()==articleRevision&&matched.GetProperty("title").GetString()==articleTitle&&
                matched.GetProperty("body").GetString()==articleBody&&matched.EnumerateObject().Count()==10,
                "Exact approved article projection failed.");
            using(var response=await submitClient.GetAsync(availabilityPath))
            {
                Check.Equal(200,(int)response.StatusCode,"Approved material availability HTTP status.");
                Check.True(response.Headers.CacheControl?.NoStore==true,"Availability must not be cached.");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var metadata=json.RootElement;
                Check.True(metadata.GetProperty("revision_id").GetGuid()==articleRevision&&
                    metadata.GetProperty("assignment_id").GetGuid()==assignment&&metadata.GetProperty("title").GetString()==articleTitle&&
                    metadata.EnumerateObject().Count()==9&&!metadata.TryGetProperty("body",out _),
                    "Availability must expose metadata only.");
            }
            var initialAck=await Ack();
            Check.True(initialAck.GetProperty("status").GetString()=="available"&&initialAck.EnumerateObject().Count()==5&&
                initialAck.GetProperty("assignment_id").GetGuid()==assignment&&initialAck.GetProperty("unit_version_id").GetGuid()==unit&&
                initialAck.GetProperty("revision_id").GetGuid()==articleRevision&&!initialAck.GetProperty("acknowledged").GetBoolean(),
                "Opening article must not acknowledge it.");
            await TrainingMaterialPushRehearsal.CheckAcademyAsync(db,actor,assignment,unit,articleRevision);
            await Ack(new{assignment_id=assignment,unit_version_id=unit,revision_id=Guid.NewGuid()},503);
            await Ack(new{assignment_id=Guid.NewGuid(),unit_version_id=unit,revision_id=articleRevision},503);
            var ackTarget=new{assignment_id=assignment,unit_version_id=unit,revision_id=articleRevision};
            Check.True((await Ack(ackTarget)).GetProperty("acknowledged").GetBoolean(),"Explicit acknowledgment was not confirmed.");
            Check.True((await Ack(ackTarget)).GetProperty("acknowledged").GetBoolean(),"Repeated acknowledgment did not remain idempotent.");
            Check.True((await Ack()).GetProperty("acknowledged").GetBoolean(),"Acknowledgment did not persist.");
            Check.Equal(1,await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM hub.training_material_acknowledgments
                WHERE assignment_id={assignment} AND unit_version_id={unit} AND revision_id={articleRevision}
                """).SingleAsync(),"Duplicate material acknowledgment rows.");
            await Query($"SELECT hub.admin_manage_training_lesson_band({adminDigest},'withdraw',{articleId},{policy},'U12','el',{articleRevision},1,1,'passing','Synthetic material withdrawal',true)::text AS \"Value\"");
            Check.Equal("no_material",(await Material()).GetProperty("status").GetString(),"Withdrawn material must no longer be delivered.");
            var withdrawnAck=await Ack();
            Check.True(withdrawnAck.GetProperty("status").GetString()=="no_material"&&withdrawnAck.EnumerateObject().Count()==1,
                "Withdrawn material acknowledgment leaked history.");
            await Ack(ackTarget,503);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE hub.training_delivery_release SET passing_game_enabled=false WHERE approved_by={owner}");
            await Reject<PostgresException>(()=>service.SubmitAsync(actor,target,Commands,default));
            await Submit(submission,503);
            await History(503);
            await Recommendation(503);
            await Material(503);
            await Ack(expected:503);
            Console.WriteLine("PASS Football IQ restricted-login deterministic replay persistence and denial checks.");
        }
        finally
        {
            if(created) await Admin($"DROP OWNED BY {role}; DROP ROLE {role}");
        }
    }
    private static async Task Reject<T>(Func<Task> action) where T:Exception
    {
        try{await action();}catch(T){return;}
        throw new InvalidOperationException("Invalid Football IQ integration action was accepted.");
    }
}
