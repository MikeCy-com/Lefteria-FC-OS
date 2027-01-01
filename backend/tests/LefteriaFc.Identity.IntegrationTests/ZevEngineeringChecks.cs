using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Api.Zev;
using LefteriaFc.Application.WebAdmin;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using ZevPreviewReleaseReviewEvidence=LefteriaFc.Infrastructure.Persistence.Migrations.ZevPreviewReleaseReviewEvidence;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class ZevEngineeringChecks
{
    private static readonly JsonSerializerOptions Wire=new()
    {PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true};
    private static readonly string Sha=new('a',40);
    private static readonly string Main=new('b',40);
    private const string At="2026-12-31T12:00:00Z";

    internal static async Task RunProviderChecksAsync()
    {
        await ZevGitHubTransportChecks.RunAsync();
        await ProviderChecksAsync();
        await AnalysisChecksAsync();
        await RepairChecksAsync();
        await ZevEngineeringFreshnessChecks.RunAsync();
        CiPolicyChecks();
    }

    internal static async Task RunAsync(FixtureConfiguration fixture)
    {
        await RunProviderChecksAsync();
        FixtureConfiguration.ValidateConnection(fixture.AdminConnectionString,fixture.AdminUsername);
        await using var connection=new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction=await connection.BeginTransactionAsync();
        async Task<object?> Run(string sql,params (string Name,object Value)[] parameters)
        {
            await using var cmd=new NpgsqlCommand(sql,connection,transaction);
            foreach(var (name,value) in parameters)cmd.Parameters.AddWithValue(name,value);
            return await cmd.ExecuteScalarAsync();
        }
        async Task<T> Read<T>(string sql,params (string Name,object Value)[] p) where T:class =>
            JsonSerializer.Deserialize<T>((string)(await Run(sql,p)??throw new InvalidOperationException("Missing engineering result.")),Wire)
              ??throw new InvalidOperationException("Invalid engineering result.");
        async Task<(Guid Id,string Digest)> Seed(string role,bool both)
        {
            var id=Guid.NewGuid();var digest=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
            await Run("""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                VALUES(@id,@username,'Synthetic ZEV engineering',@role,true,'$2b$12$'||repeat('A',53),false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc');
                INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
                SELECT gen_random_uuid(),@digest,@id,repeat('2',64),t,t+interval '1 hour' FROM (SELECT clock_timestamp() AS t) q;
                """,("id",id),("username","ZevEngineeringFixture-"+id.ToString("N")),("role",role),("digest",digest));
            if(both)await Run("INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(@id,'lefteria_fc_academy')",("id",id));
            return(id,digest);
        }
        async Task Refuse(string state,string sql,params (string Name,object Value)[] p)
        {
            await transaction.SaveAsync("engineering_refusal");
            try{await Run(sql,p);}
            catch(PostgresException error) when(error.SqlState==state)
            {await transaction.RollbackAsync("engineering_refusal");await transaction.ReleaseAsync("engineering_refusal");return;}
            throw new InvalidOperationException("ZEV accepted an invalid engineering request.");
        }
        var reviewMigration=new ZevPreviewReleaseReviewEvidence();
        async Task ApplyReviewOperations(IReadOnlyList<MigrationOperation> operations)
        {
            Check.True(operations.Count>0&&operations.All(x=>x is SqlOperation {SuppressTransaction:false}),
                "Review recovery fixture cannot silently omit a migration operation.");
            foreach(var operation in operations.Cast<SqlOperation>())await Run(operation.Sql);
        }
        const string reviewFunctions="""
            SELECT jsonb_agg(jsonb_build_object('signature',p.oid::regprocedure::text,'definition',pg_get_functiondef(p.oid),
              'acl',p.proacl::text,'owner',pg_get_userbyid(p.proowner),'definer',p.prosecdef,'settings',p.proconfig)
              ORDER BY p.proname)::text FROM pg_proc p WHERE p.oid IN (
                'zev.host_review_preview_release_request(uuid,bigint,text,boolean)'::regprocedure,
                'zev.host_read_reviewed_preview_release_request(uuid)'::regprocedure,
                'zev.host_claim_preview_release_execution(uuid,text,bigint,text)'::regprocedure,
                'zev.host_check_preview_release_execution(uuid,uuid)'::regprocedure)
            """;
        const string reviewHistory="""SELECT jsonb_agg(to_jsonb(h) ORDER BY h."MigrationId")::text FROM public."__EFMigrationsHistory" h""";
        await transaction.SaveAsync("review_empty_recovery");
        Check.True(await Run("SELECT count(*)=0 FROM zev.preview_release_review_evidence") is true,"Review recovery fixture must start empty.");
        var functionsBefore=await Run(reviewFunctions);var historyBefore=await Run(reviewHistory);
        await ApplyReviewOperations(reviewMigration.DownOperations);
        Check.True(await Run("SELECT to_regclass('zev.preview_release_review_evidence') IS NULL") is true,"Empty review migration Down did not remove the table.");
        await ApplyReviewOperations(reviewMigration.UpOperations);
        Check.True(Equals(functionsBefore,await Run(reviewFunctions))&&Equals(historyBefore,await Run(reviewHistory))&&
            await Run("SELECT relrowsecurity FROM pg_class WHERE oid='zev.preview_release_review_evidence'::regclass") is true,
            "Review Down/Up changed function definitions, execution privileges, owner, security settings or migration history.");
        await transaction.RollbackAsync("review_empty_recovery");
        await transaction.ReleaseAsync("review_empty_recovery");
        const string boardSql="SELECT zev.admin_read_engineering(@digest)::text";
        const string reserveSql="SELECT zev.admin_reserve_engineering(@digest,@id)::text";
        const string finishSql="SELECT zev.admin_finish_engineering(@digest,@id,@main,@pulls::jsonb)::text";
        async Task<ZevEngineeringIntake> Reserve(string digest,Guid id)=>
            await Read<ZevEngineeringIntake>(reserveSql,("digest",digest),("id",id));
        try
        {
            var owner=await Seed("super_admin",true);var other=await Seed("super_admin",true);
            var third=await Seed("super_admin",true);var manager=await Seed("manager",true);
            var narrow=await Seed("super_admin",false);
            // The transport can only store evidence; the read-side independently verifies it.
            const string releaseRead="SELECT zev.admin_read_preview_release_status(@digest)::text";
            const string releasePublish="SELECT zev.publish_preview_release_status(@payload,@signature)";
            await Refuse("42501",releaseRead,("digest",manager.Digest));
            await Refuse("42501",releaseRead,("digest",narrow.Digest));
            using(var statusKey=ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                var publicDer=statusKey.ExportSubjectPublicKeyInfo();
                var statusPin=Convert.ToHexString(SHA256.HashData(publicDer)).ToLowerInvariant();
                var settings=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
                    ["Zev:Release:StatusEnabled"]="true",["Zev:Release:StatusPublicKey"]=Convert.ToBase64String(publicDer),
                    ["Zev:Release:StatusSignerSha256"]=statusPin}).Build();
                var statusVerifier=new ZevReleaseStatusVerifier(settings);
                var stamp=DateTimeOffset.UtcNow;
                var report=new ZevReleaseReport(1,"MikeCy-com/Lefteria-FC-OS","preview","lefteria-os-preview",Guid.NewGuid(),Sha,Main,
                    new string('c',64),null,"not_prepared",false,true,false,stamp.AddMinutes(20),stamp.AddHours(1),stamp,1,null,false,false);
                string Payload(ZevReleaseReport value)=>JsonSerializer.Serialize(value,Wire);
                string Signature(string value)=>Convert.ToBase64String(statusKey.SignData(Encoding.UTF8.GetBytes(ZevReleaseStatusPolicy.Domain+value),
                    HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
                async Task<bool> Publish(ZevReleaseReport value)
                {
                    var payload=Payload(value);
                    return await Run(releasePublish,("payload",payload),("signature",Signature(payload))) is true;
                }
                Check.True(statusVerifier.Available&&await Publish(report)&&!await Publish(report),"Preview status replay was accepted.");
                var ready=report with{Sequence=2,Revision=0,State="ready"};
                Check.True(await Publish(ready)&&await Publish(ready with{Sequence=3}),"Preview status update failed.");
                var raw=(string)(await Run(releaseRead,("digest",owner.Digest))??throw new InvalidOperationException());
                var statusBoard=statusVerifier.VerifyBoard(raw,stamp);
                Check.True(statusBoard is {Fresh:true,Latest.Sequence:3,History.Count:2},"Release status history or signature was not verified.");
                Check.True(statusVerifier.VerifyBoard(raw,stamp.AddMinutes(3)) is {Fresh:false},"Stale evidence was marked live.");
                Check.True(statusVerifier.Verify(Payload(ready),Signature(Payload(report)),stamp) is null,"Tampered status was accepted.");
                var bad=Payload(ready with{Sequence=4,ProductionAuthorized=true});
                await Refuse("22023",releasePublish,("payload",bad),("signature",Signature(bad)));
                const string requestRead="SELECT zev.admin_read_preview_release_requests(@digest)::text";
                const string requestCreate="SELECT zev.admin_create_preview_release_request(@digest,@request,@release,@plan,@revision,@sequence,@report,@action)::text";
                const string requestCancel="SELECT zev.admin_cancel_preview_release_request(@digest,@request)::text";
                const string hostRead="SELECT zev.host_read_preview_release_request(@request)::text";
                const string hostReview="SELECT zev.host_review_preview_release_request(@request,@sequence,@report,true)::text";
                var pauseReport=ready with{Sequence=4,ExecutionEnabled=true};
                Check.True(await Publish(pauseReport),"Request fixture status did not publish.");
                var releaseRequestId=Guid.NewGuid();
                var statusDigest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Payload(pauseReport)))).ToLowerInvariant();
                var requestConsent=new ZevReleaseRequestCommand(releaseRequestId,pauseReport.ReleaseId,pauseReport.PlanSha256,0,4,"pause",true);
                Check.True(ZevReleaseRequestPolicy.Matches(requestConsent,pauseReport,stamp)&&
                    !ZevReleaseRequestPolicy.Valid(requestConsent with{Consent=false})&&
                    !ZevReleaseRequestPolicy.Eligible(pauseReport,"deploy",stamp),"Preview request policy accepted missing requestConsent or missing health.");
                var requestArgs=new (string Name,object Value)[]{("digest",owner.Digest),("request",releaseRequestId),("release",pauseReport.ReleaseId),
                    ("plan",pauseReport.PlanSha256),("revision",0L),("sequence",4L),("report",statusDigest),("action","pause")};
                await Refuse("42501",requestRead,("digest",manager.Digest));
                var pendingRequest=await Read<ZevReleaseRequestView>(requestCreate,requestArgs);
                Check.True(ZevReleaseRequestPolicy.Matches(pendingRequest,requestConsent)&&pendingRequest.State=="pending_review","Consent-bound request was not recorded.");
                Check.True((await Read<ZevReleaseRequestView>(requestCreate,requestArgs)).RequestId==releaseRequestId,"Identical request replay changed identity.");
                Check.True((await Read<ZevReleaseRequestView[]>(requestRead,("digest",other.Digest))).Length==0,"Cross-actor request disclosure.");
                await Refuse("42501",requestCancel,("digest",other.Digest),("request",releaseRequestId));
                await Refuse("55000",requestCreate,requestArgs.Select(a=>a.Name=="request"?("request",(object)Guid.NewGuid()):a).ToArray());
                var reviewPacket=await Read<JsonDocument>(hostRead,("request",releaseRequestId));
                using(reviewPacket)
                {
                    var q=reviewPacket.RootElement.GetProperty("request");
                    Check.True(q.GetProperty("request_id").GetGuid()==releaseRequestId&&!q.TryGetProperty("actor_id",out _)&&
                        !q.TryGetProperty("session_id",out _),"Host review exposed internal authority data.");
                }
                await Refuse("55000",hostReview,("request",releaseRequestId),("sequence",3L),("report",statusDigest));
                var reviewReport5=pauseReport with{Sequence=5};
                Check.True(await Publish(reviewReport5),"Second status report did not publish.");
                var reviewDigest5=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Payload(reviewReport5)))).ToLowerInvariant();
                await Refuse("55000",hostReview,("request",releaseRequestId),("sequence",4L),("report",statusDigest));
                var reviewedRequest=await Read<ZevReleaseRequestView>(hostReview,("request",releaseRequestId),("sequence",5L),("report",reviewDigest5));
                Check.True(await Run("SELECT EXISTS(SELECT 1 FROM zev.preview_release_review_evidence v WHERE v.request_id=@request AND v.accepted AND v.report_sequence=5 AND v.report_sha256=@report)",
                    ("request",releaseRequestId),("report",reviewDigest5)) is true,"The independently reviewed report digest was not retained.");
                Check.True(reviewedRequest.State=="reviewed"&&ZevReleaseRequestPolicy.Valid(reviewedRequest),"Independent review was not recorded.");
                const string executionRead="SELECT zev.host_read_reviewed_preview_release_request(@request)::text";
                const string executionClaim="SELECT zev.host_claim_preview_release_execution(@request,@action,@sequence,@report)::text";
                const string executionCheck="SELECT zev.host_check_preview_release_execution(@request,@claim)";
                const string executionFinish="SELECT zev.host_finish_preview_release_execution(@request,@claim,@outcome)::text";
                await transaction.SaveAsync("release_review_ineligible_fixture");
                var disabledReport6=reviewReport5 with{Sequence=6,ExecutionEnabled=false};
                Check.True(await Publish(disabledReport6),"Ineligible status fixture failed to publish.");
                var disabledDigest6=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Payload(disabledReport6)))).ToLowerInvariant();
                Check.True(await Run(executionRead,("request",releaseRequestId)) is null or DBNull,"Ineligible newer report remained executable.");
                await Refuse("55000",executionClaim,("request",releaseRequestId),("action","pause"),("sequence",6L),("report",disabledDigest6));
                await transaction.RollbackAsync("release_review_ineligible_fixture");
                await transaction.ReleaseAsync("release_review_ineligible_fixture");
                await transaction.SaveAsync("release_execution_fixture");
                var claimReport6=reviewReport5 with{Sequence=6};
                Check.True(await Publish(claimReport6),"Third status report did not publish.");
                var claimDigest6=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Payload(claimReport6)))).ToLowerInvariant();
                Check.True(await Run(executionRead,("request",releaseRequestId)) is string,"Reviewed request not available to executor.");
                await Refuse("55000",executionClaim,("request",releaseRequestId),("action","deploy"),("sequence",6L),("report",claimDigest6));
                await Refuse("55000",executionClaim,("request",releaseRequestId),("action","pause"),("sequence",5L),("report",reviewDigest5));
                using var executionPacket=await Read<JsonDocument>(executionClaim,("request",releaseRequestId),("action","pause"),("sequence",6L),("report",claimDigest6));
                var executionId=executionPacket.RootElement.GetProperty("claim_id").GetGuid();
                Check.True(await Run("SELECT EXISTS(SELECT 1 FROM zev.preview_release_requests q JOIN zev.preview_release_review_evidence v ON v.request_id=q.request_id JOIN zev.preview_release_executions e ON e.request_id=q.request_id WHERE q.request_id=@request AND q.report_sequence=4 AND q.report_sha256=@original AND v.report_sequence=5 AND v.report_sha256=@review AND e.report_sequence=6 AND e.report_sha256=@claim)",
                    ("request",releaseRequestId),("original",statusDigest),("review",reviewDigest5),("claim",claimDigest6)) is true,
                    "Request, independent review and execution claim did not retain three distinct report identities.");
                Check.True(await Run(executionCheck,("request",releaseRequestId),("claim",executionId)) is true,"Execution claim not current.");
                const string reviewLedger="""
                    SELECT jsonb_build_object('request',to_jsonb(q),'review',to_jsonb(v),'execution',to_jsonb(e))::text
                    FROM zev.preview_release_requests q JOIN zev.preview_release_review_evidence v USING(request_id)
                    JOIN zev.preview_release_executions e USING(request_id) WHERE q.request_id=@request
                    """;
                var ledgerBefore=await Run(reviewLedger,("request",releaseRequestId));
                var populatedFunctions=await Run(reviewFunctions);var populatedHistory=await Run(reviewHistory);
                await transaction.SaveAsync("review_populated_recovery");
                var recoveryRefused=false;
                try{await ApplyReviewOperations(reviewMigration.DownOperations);}
                catch(PostgresException error) when(error.SqlState=="P0001"&&error.MessageText=="zev_release_review_evidence_requires_forward_recovery")
                {recoveryRefused=true;await transaction.RollbackAsync("review_populated_recovery");}
                Check.True(recoveryRefused,"Populated review migration permitted destructive rollback.");
                await transaction.ReleaseAsync("review_populated_recovery");
                Check.True(Equals(ledgerBefore,await Run(reviewLedger,("request",releaseRequestId)))&&
                    Equals(populatedFunctions,await Run(reviewFunctions))&&Equals(populatedHistory,await Run(reviewHistory))&&
                    await Run(executionCheck,("request",releaseRequestId),("claim",executionId)) is true,
                    "Refused review rollback changed the request/review/claim ledger, function privileges, history or live claim.");
                Check.True(await Run(executionRead,("request",releaseRequestId)) is null or DBNull,"Claimed execution was exposed for replay.");
                var cannotCancel=await Read<ZevReleaseRequestView>(requestCancel,("digest",owner.Digest),("request",releaseRequestId));
                Check.True(cannotCancel.State=="execution_claimed","A claimed execution could be cancelled or retried.");
                await Refuse("55000",executionClaim,("request",releaseRequestId),("action","pause"),("sequence",6L),("report",claimDigest6));
                await Refuse("55000",executionFinish,("request",releaseRequestId),("claim",executionId),("outcome","dispatched"));
                var pausedRequest=await Read<ZevReleaseRequestView>(executionFinish,("request",releaseRequestId),("claim",executionId),("outcome","paused"));
                Check.True(pausedRequest.State=="execution_paused"&&ZevReleaseRequestPolicy.Valid(pausedRequest),"Execution receipt not stored.");
                Check.True(await Run(executionCheck,("request",releaseRequestId),("claim",executionId)) is false,"Completed claim remained active.");
                await Refuse("55000",executionFinish,("request",releaseRequestId),("claim",executionId),("outcome","paused"));
                await transaction.RollbackAsync("release_execution_fixture");
                await transaction.ReleaseAsync("release_execution_fixture");
                await transaction.SaveAsync("release_cancel_review_fixture");
                var cancelledReviewed=await Read<ZevReleaseRequestView>(requestCancel,("digest",owner.Digest),("request",releaseRequestId));
                Check.True(cancelledReviewed.State=="cancelled","Reviewed request could not be withdrawn before claim.");
                await Refuse("55000",executionClaim,("request",releaseRequestId),("action","pause"),("sequence",5L),("report",reviewDigest5));
                await transaction.RollbackAsync("release_cancel_review_fixture");
                await transaction.ReleaseAsync("release_cancel_review_fixture");

                await Refuse("55000",hostReview,("request",releaseRequestId),("sequence",5L),("report",reviewDigest5));
                var nextId=Guid.NewGuid();
                var nextArgs=requestArgs.Select(a=>a.Name switch{
                    "request"=>("request",(object)nextId),"sequence"=>("sequence",(object)5L),"report"=>("report",(object)reviewDigest5),_=>a}).ToArray();
                var nextRequest=await Read<ZevReleaseRequestView>(requestCreate,nextArgs);
                var cancelledRequest=await Read<ZevReleaseRequestView>(requestCancel,("digest",owner.Digest),("request",nextRequest.RequestId));
                Check.True(cancelledRequest.State=="cancelled","Pending request could not be cancelledRequest.");
                await Refuse("55000",hostReview,("request",nextId),("sequence",5L),("report",reviewDigest5));
            }
            await Refuse("42501",boardSql,("digest",manager.Digest));
            await Refuse("42501",reserveSql,("digest",narrow.Digest),("id",Guid.NewGuid()));
            await Refuse("22023",reserveSql,("digest",owner.Digest),("id",Guid.Empty));
            var id=Guid.NewGuid();var intake=await Reserve(owner.Digest,id);
            Check.True(intake.Claimed&&intake.Inspection.State=="reserved"&&ZevEngineeringPolicy.Valid(intake.Inspection),"Engineering reservation failed.");
            Check.True(!(await Reserve(owner.Digest,id)).Claimed,"Engineering replay claimed a second dispatch.");
            await Refuse("23505",reserveSql,("digest",other.Digest),("id",id));
            var at=DateTimeOffset.Parse(At,System.Globalization.CultureInfo.InvariantCulture);
            var failure=new ZevEngineeringFailure("2","Build","failure",[
                new("backend/src/Foo.cs",12,13,"failure"),new("frontend/src/Foo.ts",5,5,"failure")]);
            var pull=new ZevEngineeringPull(1078,"Synthetic PR",Sha,true,at,at,new LefteriaFc.Application.WebAdmin.ZevEngineeringChecks(4,4,1,1,1,1,[failure]));
            string Json(params ZevEngineeringPull[] pulls)=>JsonSerializer.Serialize(pulls,Wire);
            await Refuse("22023",finishSql,("digest",owner.Digest),("id",id),("main",Main),("pulls",Json(pull,pull)));
            await Refuse("22023",finishSql,("digest",owner.Digest),("id",id),("main",Main),("pulls",Json(pull with{Checks=new(4,4,5,0,0,0)})));
            await Refuse("22023",finishSql,("digest",owner.Digest),("id",id),("main",Main),
                ("pulls",Json(pull with{Checks=pull.Checks! with{FailureDetails=[failure with{Locations=[new("../secret",1,1,"failure")]}]}})));
            await Refuse("22023",finishSql,("digest",owner.Digest),("id",id),("main",Main),
                ("pulls",Json(pull with{Checks=pull.Checks! with{FailureDetails=[]}})));
            await Refuse("42501",finishSql,("digest",other.Digest),("id",id),("main",Main),("pulls",Json(pull)));
            var completed=await Read<ZevEngineeringInspection>(finishSql,("digest",owner.Digest),("id",id),("main",Main),("pulls",Json(pull)));
            Check.True(ZevEngineeringPolicy.Valid(completed)&&completed.MainSha==Main&&completed.Pulls.Single().Checks?.Failure==1&&
                completed.Pulls.Single().Checks?.FailureDetails?.Single().Locations is {Count:2} observedLocations&&
                observedLocations[0].Path=="backend/src/Foo.cs",
                "Exact engineering observation was not persisted.");
            const string cyclesSql="SELECT zev.admin_read_cycles(@digest)::text";
            const string enqueueSql="SELECT zev.admin_enqueue_cycle(@digest,@job,@inspection,1078,'2',@idx,@priority)::text";
            const string claimSql="SELECT zev.admin_claim_cycle(@digest,@dispatch,@job,@revision)::text";
            const string cycleFinishSql="SELECT zev.admin_finish_cycle(@digest,@job,@revision,@dispatch,@state,@hash)::text";
            const string controlSql="SELECT zev.admin_control_cycle(@digest,@job,@revision,@action)::text";
            var normal=Guid.NewGuid();var high=Guid.NewGuid();
            async Task<ZevEngineeringCycle> Enqueue(Guid job,int index,int priority)=>
                await Read<ZevEngineeringCycle>(enqueueSql,("digest",owner.Digest),("job",job),("inspection",id),("idx",index),("priority",priority));
            await Refuse("42501",cyclesSql,("digest",manager.Digest));
            await Refuse("42501",cyclesSql,("digest",narrow.Digest));
            await Refuse("22023",enqueueSql,("digest",other.Digest),("job",Guid.NewGuid()),("inspection",id),("idx",0),("priority",0));
            await Refuse("22023",enqueueSql,("digest",owner.Digest),("job",Guid.NewGuid()),("inspection",id),("idx",4),("priority",0));
            var normalRow=await Enqueue(normal,0,0);
            var highRow=await Enqueue(high,1,1);
            Check.True(ZevEngineeringCyclePolicy.Valid(normalRow)&&normalRow.State=="queued"&&normalRow.Attempts==0&&
                normalRow.HeadSha==Sha&&normalRow.Location.Path=="backend/src/Foo.cs"&&highRow.Priority==1,
                "Cycle enqueue failed.");
            Check.True(await Enqueue(normal,0,0)==normalRow,"Cycle request replay was not idempotent.");
            await Refuse("23505",enqueueSql,("digest",owner.Digest),("job",normal),("inspection",id),("idx",0),("priority",1));
            await Refuse("23505",enqueueSql,("digest",owner.Digest),("job",Guid.NewGuid()),("inspection",id),("idx",0),("priority",0));
            var queue=await Read<ZevEngineeringCycle[]>(cyclesSql,("digest",owner.Digest));
            Check.True(ZevEngineeringCyclePolicy.Valid(queue)&&queue.Length==2&&queue[0].Id==high&&
                (await Read<ZevEngineeringCycle[]>(cyclesSql,("digest",other.Digest))).Length==0,
                "Cycle priority or actor isolation failed.");
            await Refuse("42501",controlSql,("digest",other.Digest),("job",high),("revision",0),("action","cancel"));
            var dispatch=Guid.NewGuid();
            await Refuse("40001",claimSql,("digest",owner.Digest),("dispatch",dispatch),("job",normal),("revision",0));
            var claim=await Read<ZevCycleClaim>(claimSql,("digest",owner.Digest),("dispatch",dispatch),("job",high),("revision",0));
            var reserved=claim.Cycle??throw new InvalidOperationException("Missing reserved cycle.");
            Check.True(claim.Claimed&&ZevEngineeringCyclePolicy.Valid(claim)&&reserved.State=="drafting"&&reserved.Attempts==1&&
                reserved.Revision==1&&ZevEngineeringCyclePolicy.Live(reserved,[reserved]),"Cycle dispatch failed.");
            Check.True(!ZevEngineeringCyclePolicy.Live(reserved,[reserved with{LeaseUntil=DateTimeOffset.UtcNow.AddSeconds(-1)}]),
                "Expired reservation remained live.");
            Check.True(!(await Read<ZevCycleClaim>(claimSql,("digest",owner.Digest),("dispatch",dispatch),("job",high),("revision",0))).Claimed,
                "Cycle replay claimed twice.");
            await Refuse("23505",claimSql,("digest",owner.Digest),("dispatch",dispatch),("job",normal),("revision",0));
            await Refuse("23505",claimSql,("digest",other.Digest),("dispatch",dispatch),("job",high),("revision",0));
            await Refuse("55000",claimSql,("digest",owner.Digest),("dispatch",Guid.NewGuid()),("job",normal),("revision",0));
            var hash=new string('d',64);
            await Refuse("23505",cycleFinishSql,("digest",owner.Digest),("job",high),("revision",1),("dispatch",Guid.NewGuid()),("state","awaiting_build"),("hash",hash));
            await Refuse("40001",controlSql,("digest",owner.Digest),("job",high),("revision",0),("action","cancel"));
            var cancelled=await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",high),("revision",1),("action","cancel"));
            Check.True(cancelled.State=="cancelled"&&!ZevEngineeringCyclePolicy.Live(reserved,[cancelled]),"Cycle cancellation failed.");
            var late=await Read<ZevEngineeringCycle>(cycleFinishSql,("digest",owner.Digest),("job",high),("revision",1),("dispatch",dispatch),("state","awaiting_build"),("hash",hash));
            Check.True(late==cancelled&&late.BundleSha256 is null,"Late cycle result overwrote cancellation.");
            var nextDispatch=Guid.NewGuid();
            var next=await Read<ZevCycleClaim>(claimSql,("digest",owner.Digest),("dispatch",nextDispatch),("job",normal),("revision",0));
            Check.True(next.Claimed&&next.Cycle?.Id==normal,"Next cycle was not claimed.");
            // Exercise the encrypted runner mailbox and its independently verified
            // report in a savepoint, then retain the original manual-path fixture.
            await transaction.SaveAsync("build_dispatch_fixture");
            using(var encryptionKey=RSA.Create(3072))
            using(var dispatchSigningKey=ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                const string autoFinishSql="SELECT zev.admin_finish_cycle_with_build(@digest,@job,@revision,@dispatch,@hash,@envelope::jsonb)::text";
                const string dispatchReadSql="SELECT zev.admin_read_build_dispatches(@digest)::text";
                const string runnerClaimSql="SELECT zev.build_dispatch_claim(@key)::text";
                const string runnerSubmitSql="SELECT zev.build_dispatch_submit_with_artifacts(@job,@revision,@lease,@payload,@signature,@artifact::jsonb)";
                const string verifierNextSql="SELECT zev.build_verify_next()::text";
                const string verifierFinishSql="SELECT zev.build_verify_finish(@job,@revision,@report,@signer)";
                var autoConfig=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
                    ["Zev:Engineering:BuildDispatchPublicKey"]=Convert.ToBase64String(encryptionKey.ExportSubjectPublicKeyInfo()),
                    ["Zev:Engineering:BuildVerifierPublicKey"]=Convert.ToBase64String(dispatchSigningKey.ExportSubjectPublicKeyInfo())
                }).Build();
                var bundleText="{\"fixture\":\"encrypted private handoff\"}\n";
                Check.True(new ZevEngineeringBuildEncryptor(autoConfig).Encrypt(normal,2,bundleText) is null,
                    "Build dispatch was enabled by default.");
                autoConfig["Zev:Engineering:BuildDispatchEnabled"]="true";
                autoConfig["Zev:Engineering:BuildEvidenceEnabled"]="true";
                var encrypted=new ZevEngineeringBuildEncryptor(autoConfig).Encrypt(normal,2,bundleText)
                    ??throw new InvalidOperationException("Encrypted runner handoff unavailable.");
                var key=encryptionKey.Decrypt(Convert.FromBase64String(encrypted.WrappedKey),RSAEncryptionPadding.OaepSHA256);
                var cipher=Convert.FromBase64String(encrypted.Ciphertext);var plain=new byte[cipher.Length];
                using(var aes=new AesGcm(key,16))
                    aes.Decrypt(Convert.FromBase64String(encrypted.Nonce),cipher,Convert.FromBase64String(encrypted.Tag),plain,
                        Encoding.UTF8.GetBytes(ZevEngineeringBuildDispatchPolicy.AssociatedData(normal,2,encrypted.BundleSha256,encrypted.KeySha256)));
                Check.True(Encoding.UTF8.GetString(plain)==bundleText&&encrypted.BundleSha256==ZevEngineeringCyclePolicy.Digest(bundleText),
                    "Encrypted handoff did not preserve the exact bundle bytes.");
                CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(plain);
                var envelopeText=JsonSerializer.Serialize(encrypted,Wire);
                var autoDraft=await Read<ZevEngineeringCycle>(autoFinishSql,("digest",owner.Digest),("job",normal),("revision",1),
                    ("dispatch",nextDispatch),("hash",encrypted.BundleSha256),("envelope",envelopeText));
                Check.True(autoDraft.State=="awaiting_build"&&autoDraft.BundleSha256==encrypted.BundleSha256,
                    "Draft and encrypted mailbox were not committed together.");
                var dispatchRows=await Read<ZevBuildDispatchStatus[]>(dispatchReadSql,("digest",owner.Digest));
                Check.True(ZevEngineeringBuildDispatchPolicy.Valid(dispatchRows)&&dispatchRows.Single().State=="queued"&&
                    (await Read<ZevBuildDispatchStatus[]>(dispatchReadSql,("digest",other.Digest))).Length==0,
                    "Encrypted mailbox owner isolation failed.");
                Check.True((await Run(runnerClaimSql,("key",new string('f',64)))) is null or DBNull,
                    "A different runner key claimed the encrypted job.");
                await transaction.SaveAsync("cancel_dispatch_fixture");
                var stoppedAuto=await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","cancel"));
                Check.True(stoppedAuto.State=="cancelled"&&
                    (await Read<ZevBuildDispatchStatus[]>(dispatchReadSql,("digest",owner.Digest))).Single().State=="cancelled"&&
                    (await Run(runnerClaimSql,("key",encrypted.KeySha256))) is null or DBNull,
                    "Cancelled encrypted job could still be claimed.");
                await transaction.RollbackAsync("cancel_dispatch_fixture");
                await transaction.ReleaseAsync("cancel_dispatch_fixture");
                using var leaseDoc=JsonDocument.Parse((string)(await Run(runnerClaimSql,("key",encrypted.KeySha256))
                    ??throw new InvalidOperationException("Missing encrypted runner lease.")));
                var buildLease=leaseDoc.RootElement.GetProperty("lease").GetGuid();
                var received=leaseDoc.RootElement.GetProperty("envelope").Deserialize<ZevBuildEnvelope>(Wire);
                Check.True(received==encrypted&&(await Run(runnerClaimSql,("key",encrypted.KeySha256))) is null or DBNull,
                    "Runner claim did not consume the exact ciphertext once.");
                var autoPayload=new ZevCycleBuildPayload(1,normal,2,encrypted.BundleSha256,Sha,"2","backend/src/Foo.cs","backend",
                    "sha256:"+new string('1',64),new string('b',40),new string('c',40),new string('2',64),new string('3',64),
                    new string('4',64),"profile_passed",0,true,false,false,false,DateTimeOffset.UtcNow.AddSeconds(1));
                var autoPayloadText=JsonSerializer.Serialize(autoPayload,Wire);
                var autoSignature=Convert.ToBase64String(dispatchSigningKey.SignData(Encoding.UTF8.GetBytes(
                    ZevEngineeringBuildPolicy.Domain+autoPayloadText),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
                var publisherKey=new string('e',64);
                var publisherReportHash=ZevEngineeringCyclePolicy.Digest(autoPayloadText+"\n"+autoSignature);
                var artifact=JsonSerializer.Serialize(new{schema_version=1,cycle_id=normal,revision=2,bundle_sha256=encrypted.BundleSha256,
                    report_sha256=publisherReportHash,key_sha256=publisherKey,wrapped_key=new string('A',512),nonce=new string('A',16),
                    tag=new string('A',22)+"==",ciphertext="AAAA"},Wire);
                var submitArgs=new (string Name,object Value)[]{("job",normal),("revision",2),("lease",buildLease),("payload",autoPayloadText),
                    ("signature",autoSignature),("artifact",artifact)};
                Check.True(await Run(runnerSubmitSql,submitArgs.Select(a=>a.Name=="lease"?("lease",(object)Guid.NewGuid()):a).ToArray()) is false&&
                    await Run(runnerSubmitSql,submitArgs) is true&&await Run(runnerSubmitSql,submitArgs) is false,
                    "Runner accepted a foreign or replayed lease.");
                Check.True((await Read<ZevCycleBuildResult[]>("SELECT zev.admin_read_cycle_builds(@digest)::text",("digest",owner.Digest))).Length==0,
                    "An unverified runner submission became trusted evidence.");
                const string publishRead="SELECT zev.admin_read_publication_dispatches(@digest)::text";
                const string publishApprove="SELECT zev.admin_approve_publication_dispatch(@digest,@job,@revision,@attestation,@key)::text";
                const string publishClaim="SELECT zev.publication_dispatch_claim(@key)::text";
                const string publishCheck="SELECT zev.publication_dispatch_check(@job,@revision,@lease)";
                const string publishFinish="SELECT zev.publication_dispatch_finish(@job,@revision,@lease,@draft,@head)";
                var approveArgs=new (string Name,object Value)[]{("digest",owner.Digest),("job",normal),("revision",2),
                    ("attestation",ZevEngineeringCyclePolicy.Digest(autoPayloadText)),("key",publisherKey)};
                Check.True((await Read<ZevPublicationDispatchStatus[]>(publishRead,("digest",owner.Digest))).Single().State=="staged"&&
                    (await Read<ZevPublicationDispatchStatus[]>(publishRead,("digest",other.Digest))).Length==0&&
                    (await Run(publishClaim,("key",publisherKey))) is null or DBNull,
                    "Unverified publication package became claimable.");
                await Refuse("55000",publishApprove,approveArgs);
                var pendingReport=await Read<ZevBuildReport>(verifierNextSql);
                var acceptedReport=new ZevEngineeringBuildVerifier(autoConfig).Verify(new(pendingReport.Payload,pendingReport.Signature))
                    ??throw new InvalidOperationException("Runner report did not verify.");
                var verifyArgs=new (string Name,object Value)[]{("job",normal),("revision",2),("report",pendingReport.ReportSha256),("signer",acceptedReport.SignerSha256)};
                Check.True(await Run(verifierFinishSql,verifyArgs.Select(a=>a.Name=="report"?("report",(object)new string('0',64)):a).ToArray()) is false,
                    "Verification accepted a different submitted report.");
                Check.True(await Run(verifierFinishSql,verifyArgs) is true&&await Run(verifierFinishSql,verifyArgs) is false,
                    "Verifier completion was not single-use.");
                var autoEvidence=(await Read<ZevCycleBuildResult[]>("SELECT zev.admin_read_cycle_builds(@digest)::text",("digest",owner.Digest))).Single();
                Check.True(autoEvidence.AttestationSha256==acceptedReport.AttestationSha256&&autoEvidence.BundleSha256==encrypted.BundleSha256&&
                    (await Read<ZevBuildDispatchStatus[]>(dispatchReadSql,("digest",owner.Digest))).Single().State=="verified",
                    "Verified runner report was not imported atomically.");
                Check.True((await Run(verifierNextSql)) is null or DBNull,"Verified report remained in the mailbox.");
                await Refuse("42501",publishApprove,approveArgs.Select(a=>a.Name=="digest"?("digest",(object)other.Digest):a).ToArray());
                await Refuse("55000",publishApprove,approveArgs.Select(a=>a.Name=="key"?("key",(object)new string('f',64)):a).ToArray());
                await Refuse("55000",publishApprove,approveArgs.Select(a=>a.Name=="attestation"?("attestation",(object)new string('0',64)):a).ToArray());
                var approvedPublication=await Read<ZevPublicationDispatchStatus>(publishApprove,approveArgs);
                Check.True(ZevEngineeringPublicationDispatchPolicy.Valid(approvedPublication)&&approvedPublication.State=="approved"&&
                    approvedPublication.ApprovedAttestationSha256==autoEvidence.AttestationSha256,"Exact verified publication was not approved.");
                Check.True(await Read<ZevPublicationDispatchStatus>(publishApprove,approveArgs)==approvedPublication,
                    "Publication approval replay was not idempotent.");
                using var publisherLeaseDoc=JsonDocument.Parse((string)(await Run(publishClaim,("key",publisherKey))
                    ??throw new InvalidOperationException("Missing publisher lease.")));
                var publisherLease=publisherLeaseDoc.RootElement.GetProperty("lease").GetGuid();
                Check.True(publisherLeaseDoc.RootElement.GetProperty("attestation_sha256").GetString()==autoEvidence.AttestationSha256&&
                    publisherLeaseDoc.RootElement.GetProperty("candidate_blob_sha").GetString()==autoEvidence.CandidateBlobSha&&
                    (await Run(publishClaim,("key",publisherKey))) is null or DBNull,"Publication lease was not exact or single-use.");
                var publisherCheckArgs=new (string Name,object Value)[]{("job",normal),("revision",2),("lease",publisherLease)};
                Check.True(await Run(publishCheck,publisherCheckArgs) is true&&
                    await Run(publishCheck,publisherCheckArgs.Select(a=>a.Name=="lease"?("lease",(object)Guid.NewGuid()):a).ToArray()) is false,
                    "Publication lease check accepted a foreign lease.");
                var publisherFinishArgs=publisherCheckArgs.Concat(new (string Name,object Value)[]{("draft",1079),("head",new string('d',40))}).ToArray();
                await transaction.SaveAsync("publisher_cancel_fixture");
                var publisherStopped=await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","cancel"));
                Check.True(publisherStopped.State=="cancelled"&&await Run(publishCheck,publisherCheckArgs) is false&&
                    await Run(publishFinish,publisherFinishArgs) is false,"Cancelled publisher was still allowed to write.");
                await transaction.RollbackAsync("publisher_cancel_fixture");
                await transaction.ReleaseAsync("publisher_cancel_fixture");
                Check.True(await Run(publishFinish,publisherFinishArgs) is true&&await Run(publishFinish,publisherFinishArgs) is false,
                    "Publication completion was not single-use.");
                var reportedPublication=(await Read<ZevPublicationDispatchStatus[]>(publishRead,("digest",owner.Digest))).Single();
                Check.True(ZevEngineeringPublicationDispatchPolicy.Valid(reportedPublication)&&reportedPublication.State=="reported"&&
                    reportedPublication.DraftPullNumber==1079&&
                    (await Read<ZevCyclePublicationResult[]>("SELECT zev.admin_read_cycle_publications(@digest)::text",("digest",owner.Digest))).Length==0,
                    "Publisher report was incorrectly treated as independent evidence.");
                const string lineageSql="SELECT zev.cycle_lineage_packet(@id,@revision)::text";
                Check.True(await Run(lineageSql,("id",normal),("revision",2)) is null or DBNull,
                    "Unreconciled publication was exposed as lineage evidence.");
                const string reconcileClaim="SELECT zev.publication_reconcile_claim()::text";
                const string reconcileFinish="SELECT zev.publication_reconcile_finish(@id,@lease,@head,@base,@branch)";
                var reconcileJob=await Read<ZevPublicationReconcileLease>(reconcileClaim);
                Check.True(ZevEngineeringPublicationReconciliationPolicy.Valid(reconcileJob)&&reconcileJob.Cycle.Id==normal&&
                    reconcileJob.DraftPullNumber==1079&&reconcileJob.DraftHeadSha==reportedPublication.DraftHeadSha&&
                    reconcileJob.Build.AttestationSha256==autoEvidence.AttestationSha256,"Reconciler did not bind the exact approved report.");
                Check.True((await Run(reconcileClaim)) is null or DBNull,"Reconciler claimed a duplicate live lease.");
                var baseName="feat/example";
                var repairName=ZevEngineeringPublicationPolicy.RepairBranch(1078,autoDraft.HeadSha,autoEvidence.CandidateBlobSha);
                var remoteCandidate=new ZevVerifiedPublication(1079,reconcileJob.DraftHeadSha,baseName,repairName);
                Check.True(ZevEngineeringPublicationReconciliationPolicy.Matches(reconcileJob,remoteCandidate)&&
                    !ZevEngineeringPublicationReconciliationPolicy.Matches(reconcileJob,remoteCandidate with{DraftHeadSha=new string('f',40)}),
                    "Reconciler accepted a different reported commit.");
                var reconcileArgs=new (string Name,object Value)[]{("id",reconcileJob.Id),("lease",reconcileJob.Lease),
                    ("head",remoteCandidate.DraftHeadSha),("base",baseName),("branch",repairName)};
                Check.True(await Run(reconcileFinish,reconcileArgs.Select(a=>a.Name=="lease"?("lease",(object)Guid.NewGuid()):a).ToArray()) is false,
                    "Reconciler accepted a foreign lease.");
                await transaction.SaveAsync("reconcile_wrong_head");
                Check.True(await Run(reconcileFinish,reconcileArgs.Select(a=>a.Name=="head"?("head",(object)new string('f',40)):a).ToArray()) is true&&
                    (await Read<ZevPublicationDispatchStatus[]>(publishRead,("digest",owner.Digest))).Single().Reconciliation?.State=="unconfirmed"&&
                    (await Read<ZevCyclePublicationResult[]>("SELECT zev.admin_read_cycle_publications(@digest)::text",("digest",owner.Digest))).Length==0&&
                    (await Run(reconcileClaim)) is null or DBNull,"A changed head became evidence or retried immediately.");
                await transaction.RollbackAsync("reconcile_wrong_head");
                await transaction.ReleaseAsync("reconcile_wrong_head");
                await transaction.SaveAsync("reconcile_cancel_fixture");
                var reconcileStopped=await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","cancel"));
                Check.True(reconcileStopped.State=="cancelled"&&await Run(reconcileFinish,reconcileArgs) is false&&
                    (await Read<ZevCyclePublicationResult[]>("SELECT zev.admin_read_cycle_publications(@digest)::text",("digest",owner.Digest))).Length==0,
                    "Cancelled reconciliation produced trusted evidence.");
                await transaction.RollbackAsync("reconcile_cancel_fixture");
                await transaction.ReleaseAsync("reconcile_cancel_fixture");
                Check.True(await Run(reconcileFinish,reconcileArgs) is true&&await Run(reconcileFinish,reconcileArgs) is false,
                    "Reconciliation was not single-use.");
                var reconciled=(await Read<ZevCyclePublicationResult[]>("SELECT zev.admin_read_cycle_publications(@digest)::text",("digest",owner.Digest))).Single();
                Check.True(ZevEngineeringPublicationPolicy.Matches(reconciled,reconcileJob.Target(),remoteCandidate)&&
                    (await Read<ZevPublicationDispatchStatus[]>(publishRead,("digest",owner.Digest))).Single().Reconciliation is {State:"verified",Attempt:1}&&
                    (await Run(reconcileClaim)) is null or DBNull,"Verified draft was not independently recorded.");
                using(var lineagePacket=JsonDocument.Parse((string)(await Run(lineageSql,("id",normal),("revision",2))
                    ??throw new InvalidOperationException("Reconciled lineage packet unavailable."))))
                {
                    var lineage=lineagePacket.RootElement;
                    Check.True(lineage.GetProperty("cycle_id").GetGuid()==normal&&
                        lineage.GetProperty("draft_pull_number").GetInt32()==1079&&
                        lineage.GetProperty("draft_head_sha").GetString()==reconciled.DraftHeadSha&&
                        lineage.GetProperty("attestation_sha256").GetString()==autoEvidence.AttestationSha256&&
                        !lineage.TryGetProperty("actor_id",out _)&&!lineage.TryGetProperty("session_id",out _),
                        "Lineage dossier did not bind the exact reconciled build.");
                }
                Check.True(await Run(lineageSql,("id",normal),("revision",5)) is null or DBNull,
                    "A different cycle revision was treated as lineage evidence.");
                const string historyRead="SELECT zev.admin_read_cycle_history(@digest)::text";
                await ZevNativeEvidenceChecks.RunAsync(connection,transaction,normal,owner.Digest,other.Digest,manager.Digest,narrow.Digest);
                const string historyPublish="SELECT zev.publish_cycle_history(@payload,@signature)";
                using(var historyKey=ECDsa.Create(ECCurve.NamedCurves.nistP256))
                {
                    var historyDer=historyKey.ExportSubjectPublicKeyInfo();
                    var historyPin=Convert.ToHexString(SHA256.HashData(historyDer)).ToLowerInvariant();
                    var historyConfig=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
                        ["Zev:CycleHistory:Enabled"]="true",["Zev:CycleHistory:PublicKey"]=Convert.ToBase64String(historyDer),
                        ["Zev:CycleHistory:SignerSha256"]=historyPin}).Build();
                    var historyVerifier=new ZevCycleHistoryVerifier(historyConfig);
                    var historyTime=DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    // Synthetic transport fixture, not evidence of any real release.
                    var historyReport=new ZevCycleHistoryReport(1,"MikeCy-com/Lefteria-FC-OS","preview",Guid.NewGuid(),normal,2,
                        1078,1079,reconciled.SourceHeadSha,reconciled.DraftHeadSha,autoEvidence.AttestationSha256,
                        null,null,null,"blocked","cycle_evidence_unavailable",
                        ["signed_isolated_build","independently_reconciled_publication"],historyTime,null,null,null,false,false);
                    string HistoryPayload(ZevCycleHistoryReport row)=>JsonSerializer.Serialize(row,Wire);
                    string HistorySignature(string value)=>Convert.ToBase64String(historyKey.SignData(
                        Encoding.UTF8.GetBytes(ZevCycleHistoryPolicy.Domain+value),HashAlgorithmName.SHA256,
                        DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
                    var historyText=HistoryPayload(historyReport);
                    var historySignature=HistorySignature(historyText);
                    Check.True(historyVerifier.Verify(historyText,historySignature,historyTime) is {State:"blocked"}&&
                        historyVerifier.Verify(historyText+" ",historySignature,historyTime) is null,
                        "History verifier did not bind signed evidence.");
                    await Refuse("42501",historyRead,("digest",manager.Digest));
                    Check.True(await Run(historyPublish,("payload",historyText),("signature",historySignature)) is true&&
                        await Run(historyPublish,("payload",historyText),("signature",historySignature)) is false,
                        "Append-only history accepted replay.");
                    var historyRaw=(string)(await Run(historyRead,("digest",owner.Digest))??throw new InvalidOperationException());
                    Check.True(historyVerifier.VerifyBoard(historyRaw,historyTime) is {Reports.Count:1} historyBoard&&
                        historyBoard.Reports[0].ReportId==historyReport.ReportId,"History board did not verify persisted report.");
                    var otherHistory=(string)(await Run(historyRead,("digest",other.Digest))??throw new InvalidOperationException());
                    Check.True(historyVerifier.VerifyBoard(otherHistory,historyTime) is {Reports.Count:0},
                        "Cross-actor cycle history disclosure.");
                    var wrongHistory=HistoryPayload(historyReport with{ReportId=Guid.NewGuid(),DraftHeadSha=new string('f',40)});
                    await Refuse("55000",historyPublish,("payload",wrongHistory),("signature",HistorySignature(wrongHistory)));
                    var unsafeHistory=HistoryPayload(historyReport with{ProductionAuthorized=true});
                    Check.True(historyVerifier.Verify(unsafeHistory,HistorySignature(unsafeHistory),historyTime) is null,
                        "History report incorrectly granted production authority.");
                    await Refuse("22023",historyPublish,("payload",unsafeHistory),("signature",HistorySignature(unsafeHistory)));
                    var staleHistory=HistoryPayload(historyReport with{ReportId=Guid.NewGuid(),CheckedAt=historyTime.AddMinutes(-3)});
                    await Refuse("22023",historyPublish,("payload",staleHistory),("signature",HistorySignature(staleHistory)));
                    historyConfig["Zev:CycleHistory:Enabled"]="false";
                    Check.True(!new ZevCycleHistoryVerifier(historyConfig).Available,"History verifier enabled without configuration.");
                }


                const string autoCiClaim="SELECT zev.engineering_ci_claim()::text";
                var autoCi=await Read<ZevCiLease>(autoCiClaim);
                Check.True(autoCi.DraftHeadSha==reconciled.DraftHeadSha&&autoCi.DraftPullNumber==reconciled.DraftPullNumber,
                    "Verified publication did not unlock the exact-head CI observer.");
                await Refuse("55000",controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","retry"));
            }
            await transaction.RollbackAsync("build_dispatch_fixture");
            await transaction.ReleaseAsync("build_dispatch_fixture");
            var drafted=await Read<ZevEngineeringCycle>(cycleFinishSql,("digest",owner.Digest),("job",normal),("revision",1),("dispatch",nextDispatch),("state","awaiting_build"),("hash",hash));
            Check.True(ZevEngineeringCyclePolicy.Valid(drafted)&&drafted.State=="awaiting_build"&&drafted.BundleSha256==hash,
                "Cycle draft digest was not retained.");
            const string buildReadSql="SELECT zev.admin_read_cycle_builds(@digest)::text";
            const string buildRecordSql="SELECT zev.admin_record_cycle_build(@digest,@payload,@signature,@signer,@attestation)::text";
            using var signingKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var buildConfig=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
                ["Zev:Engineering:BuildVerifierPublicKey"]=Convert.ToBase64String(signingKey.ExportSubjectPublicKeyInfo())
            }).Build();
            var finishedAt=DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.AddSeconds(1).ToUnixTimeMilliseconds());
            var payload=new ZevCycleBuildPayload(1,normal,2,hash,Sha,"2","backend/src/Foo.cs","backend","sha256:"+new string('1',64),
                new string('b',40),new string('c',40),new string('2',64),new string('3',64),new string('4',64),
                "profile_passed",0,true,false,false,false,finishedAt);
            ZevCycleBuildCommand Sign(ZevCycleBuildPayload value)
            {
                var text=JsonSerializer.Serialize(value,Wire);
                var signature=signingKey.SignData(Encoding.UTF8.GetBytes(ZevEngineeringBuildPolicy.Domain+text),
                    HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
                return new(text,Convert.ToBase64String(signature));
            }
            var envelope=Sign(payload);
            Check.True(new ZevEngineeringBuildVerifier(buildConfig).Verify(envelope) is null,"Build verifier was enabled by default.");
            buildConfig["Zev:Engineering:BuildEvidenceEnabled"]="true";
            var verifier=new ZevEngineeringBuildVerifier(buildConfig);
            var verified=verifier.Verify(envelope)??throw new InvalidOperationException("Valid P-256 attestation rejected.");
            Check.True(ZevEngineeringBuildPolicy.Matches(verified.Payload,drafted,DateTimeOffset.UtcNow)&&
                !ZevEngineeringBuildPolicy.Matches(verified.Payload,drafted with{Revision=5},DateTimeOffset.UtcNow)&&
                !ZevEngineeringBuildPolicy.Matches(verified.Payload,drafted with{BundleSha256=new string('e',64)},DateTimeOffset.UtcNow),
                "Build evidence was not bound to current queue revision and digest.");
            Check.True(verifier.Verify(envelope with{Payload=envelope.Payload+" "}) is null&&
                verifier.Verify(Sign(payload with{ReleaseAuthorized=true})) is null&&
                verifier.Verify(Sign(payload with{ExitCode=1})) is null&&
                verifier.Verify(Sign(payload with{FullCiVerified=true})) is null&&
                verifier.Verify(Sign(payload with{Profile="frontend"})) is null,
                "Invalid or release-authorizing evidence was accepted.");
            using var foreignKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var foreignSignature=Convert.ToBase64String(foreignKey.SignData(Encoding.UTF8.GetBytes(ZevEngineeringBuildPolicy.Domain+envelope.Payload),
                HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
            Check.True(verifier.Verify(envelope with{Signature=foreignSignature}) is null,"Foreign signing key was accepted.");
            var buildArgs=new (string Name,object Value)[]{("payload",verified.PayloadText),("signature",verified.Signature),
                ("signer",verified.SignerSha256),("attestation",verified.AttestationSha256)};
            await Refuse("42501",buildRecordSql,[("digest",other.Digest),..buildArgs]);
            await Refuse("42501",buildReadSql,("digest",manager.Digest));
            var recorded=await Read<ZevCycleBuildResult>(buildRecordSql,[("digest",owner.Digest),..buildArgs]);
            Check.True(ZevEngineeringBuildPolicy.Valid(recorded)&&recorded.CycleId==normal&&recorded.BundleSha256==hash&&
                recorded.State=="profile_passed"&&recorded.AttestationSha256==verified.AttestationSha256,
                "Signed build receipt was not recorded.");
            Check.True(await Read<ZevCycleBuildResult>(buildRecordSql,[("digest",owner.Digest),..buildArgs])==recorded,
                "Identical build receipt was not idempotent.");
            var changed=verifier.Verify(Sign(payload with{State="profile_failed",ExitCode=1}))??throw new InvalidOperationException();
            await Refuse("23505",buildRecordSql,("digest",owner.Digest),("payload",changed.PayloadText),("signature",changed.Signature),
                ("signer",changed.SignerSha256),("attestation",changed.AttestationSha256));
            Check.True((await Read<ZevCycleBuildResult[]>(buildReadSql,("digest",owner.Digest))).Single()==recorded&&
                (await Read<ZevCycleBuildResult[]>(buildReadSql,("digest",other.Digest))).Length==0,
                "Build evidence crossed actor scope.");
            // Test durable publication without affecting the existing retry fixture.
            await transaction.SaveAsync("publication_fixture");
            const string publicationSql="SELECT zev.admin_record_cycle_publication(@digest,@job,@rev,@draft,@head,@base,@branch,@attestation)::text";
            const string publicationsSql="SELECT zev.admin_read_cycle_publications(@digest)::text";
            var publicationTarget=new ZevPublicationTarget(drafted,recorded,1079);
            var repairBranch=ZevEngineeringPublicationPolicy.RepairBranch(drafted.PullNumber,drafted.HeadSha,recorded.CandidateBlobSha);
            var remote=new ZevVerifiedPublication(1079,new string('d',40),"feat/example",repairBranch);
            Check.True(ZevEngineeringPublicationPolicy.Valid(remote,publicationTarget)&&
                !ZevEngineeringPublicationPolicy.Valid(remote,publicationTarget with{Build=recorded with{State="profile_failed",ExitCode=1}}),
                "Publication accepted failed build evidence.");
            string Evidence(string payloadHash)=>"Signed runner evidence: "+JsonSerializer.Serialize(new{
                cycle_id=normal,revision=2,bundle_sha256=hash,signer_sha256=recorded.SignerSha256,
                attestation_file_sha256=new string('a',64),signed_payload_sha256=payloadHash,receipt_sha256=recorded.ReceiptSha256});
            Check.True(ZevEngineeringPublicationPolicy.BodyMatches(Evidence(recorded.AttestationSha256),publicationTarget)&&
                !ZevEngineeringPublicationPolicy.BodyMatches(Evidence(new string('f',64)),publicationTarget)&&
                !ZevEngineeringPublicationPolicy.BodyMatches(Evidence(recorded.AttestationSha256)+"\n"+Evidence(recorded.AttestationSha256),publicationTarget),
                "Publication evidence line was not bound to the verified build.");
            var publicationArgs=new (string Name,object Value)[]{("job",normal),("rev",2),("draft",1079),("head",remote.DraftHeadSha),
                ("base",remote.BaseBranch),("branch",remote.Branch),("attestation",recorded.AttestationSha256)};
            await Refuse("42501",publicationSql,[("digest",other.Digest),..publicationArgs]);
            await Refuse("42501",publicationsSql,("digest",manager.Digest));
            var wrongArgs=publicationArgs.Select(a=>a.Name=="attestation"?("attestation",(object)new string('0',64)):a).ToArray();
            await Refuse("40001",publicationSql,[("digest",owner.Digest),..wrongArgs]);
            var published=await Read<ZevCyclePublicationResult>(publicationSql,[("digest",owner.Digest),..publicationArgs]);
            Check.True(ZevEngineeringPublicationPolicy.Matches(published,publicationTarget,remote)&&
                await Read<ZevCyclePublicationResult>(publicationSql,[("digest",owner.Digest),..publicationArgs])==published,
                "Publication was not durably and idempotently recorded.");
            Check.True((await Read<ZevCyclePublicationResult[]>(publicationsSql,("digest",owner.Digest))).Single()==published&&
                (await Read<ZevCyclePublicationResult[]>(publicationsSql,("digest",other.Digest))).Length==0,
                "Publication history crossed owner scope.");
            // The migration-owner fixture exercises the exact lease functions.
            const string ciClaim="SELECT zev.engineering_ci_claim()::text";
            const string ciFinish="SELECT zev.engineering_ci_finish(@id,@lease,@state,@total,@success,@failure,@pending,@other)";
            var lease=await Read<ZevCiLease>(ciClaim);
            Check.True(ZevEngineeringCiPolicy.Valid(lease)&&lease.DraftPullNumber==1079&&lease.DraftHeadSha==remote.DraftHeadSha&&lease.RepairPath==drafted.Location.Path,
                "CI worker did not claim the exact published head.");
            Check.True((await Run(ciClaim)) is null or DBNull,"CI worker claimed two simultaneous leases.");
            var finishArgs=new (string Name,object Value)[]{("id",lease.Id),("lease",lease.Lease),("state","observed"),
                ("total",2),("success",2),("failure",0),("pending",0),("other",0)};
            var wrongLease=finishArgs.Select(a=>a.Name=="lease"?("lease",(object)Guid.NewGuid()):a).ToArray();
            Check.True(await Run(ciFinish,wrongLease) is false,"A foreign CI lease was accepted.");
            await Refuse("22023",ciFinish,finishArgs.Select(a=>a.Name=="total"?("total",(object)1):a).ToArray());
            // Exercise the new metadata-only failure intake without replacing
            // the existing green-CI and cancellation fixture.
            await transaction.SaveAsync("ci_failure_intake_fixture");
            const string ciFailureFinish="SELECT zev.engineering_ci_finish_with_failure(@id,@lease,@state,@total,@success,@failure,@pending,@other,@target::jsonb)";
            var failureTarget=new ZevCiFailureTarget("17",drafted.Location.Path,12,13,"CS0029");
            var failureArgs=finishArgs.Select(a=>a.Name=="success"?(Name:"success",Value:(object)1):a.Name=="failure"?(Name:"failure",Value:(object)1):a)
                .Append((Name:"target", Value:(object)JsonSerializer.Serialize(failureTarget,Wire))).ToArray();
            await Refuse("22023",ciFailureFinish,failureArgs.Select(a=>a.Name=="target"?("target",(object)JsonSerializer.Serialize(failureTarget with{Path="backend/src/Other.cs"},Wire)):a).ToArray());
            await Refuse("22023",ciFailureFinish,failureArgs.Select(a=>a.Name=="target"?("target",(object)JsonSerializer.Serialize(failureTarget with{ErrorCode="TS2322"},Wire)):a).ToArray());
            await Refuse("22023",ciFailureFinish,failureArgs.Select(a=>a.Name=="failure"?("failure",(object)0):a.Name=="success"?("success",(object)2):a).ToArray());
            Check.True(await Run(ciFailureFinish,failureArgs) is true&&await Run(ciFailureFinish,failureArgs) is false,
                "Failure intake did not complete exactly once.");
            var failedObservation=(await Read<ZevCyclePublicationResult[]>(publicationsSql,("digest",owner.Digest))).Single();
            Check.True(failedObservation.CiObservation is {State:"observed",Failure:1}&&
                failedObservation.CiObservation.FailureTarget==failureTarget&&ZevEngineeringPublicationPolicy.Valid(failedObservation)&&
                (await Run(ciClaim)) is null or DBNull,"Failure target was not stored or terminal observation was replayed.");
            const string followupClaimSql="SELECT zev.admin_claim_followup(@digest,@request,@job,@rev,@head,@check)::text";
            const string followupFinishSql="SELECT zev.admin_finish_followup(@digest,@request,@job,@rev,@state,@hash)::text";
            var followupInput=new ZevFollowupCommand(Guid.NewGuid(),normal,2,failedObservation.DraftHeadSha,failureTarget.CheckId,true);
            var claimFollowupArgs=new (string Name,object Value)[]{("digest",owner.Digest),("request",followupInput.RequestId),
                ("job",normal),("rev",2),("head",followupInput.HeadSha),("check",followupInput.CheckId)};
            Check.True(ZevEngineeringFollowupPolicy.Eligible(followupInput,drafted,recorded,failedObservation,DateTimeOffset.UtcNow)&&
                !ZevEngineeringFollowupPolicy.Eligible(followupInput with{Consent=false},drafted,recorded,failedObservation,DateTimeOffset.UtcNow),
                "Follow-up did not bind consent and observed failure.");
            await Refuse("42501",followupClaimSql,claimFollowupArgs.Select(a=>a.Name=="digest"?("digest",(object)other.Digest):a).ToArray());
            await Refuse("55000",followupClaimSql,claimFollowupArgs.Select(a=>a.Name=="head"?("head",(object)new string('f',40)):a).ToArray());
            var followupClaim=await Read<ZevFollowupClaim>(followupClaimSql,claimFollowupArgs);
            Check.True(followupClaim.Claimed&&ZevEngineeringFollowupPolicy.Valid(followupClaim,followupInput)&&
                !(await Read<ZevFollowupClaim>(followupClaimSql,claimFollowupArgs)).Claimed,"Follow-up claim was not single-use.");
            await Refuse("23505",followupClaimSql,claimFollowupArgs.Select(a=>a.Name=="request"?("request",(object)Guid.NewGuid()):a).ToArray());
            var proposalHash=new string('9',64);
            var finishFollowupArgs=new (string Name,object Value)[]{("digest",owner.Digest),("request",followupInput.RequestId),
                ("job",normal),("rev",2),("state","proposal"),("hash",proposalHash)};
            await Refuse("42501",followupFinishSql,finishFollowupArgs.Select(a=>a.Name=="digest"?("digest",(object)other.Digest):a).ToArray());
            await transaction.SaveAsync("followup_cancel_fixture");
            await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","cancel"));
            var cancelledFollowup=await Read<ZevFollowupStatus>(followupFinishSql,finishFollowupArgs);
            Check.True(cancelledFollowup.State=="cancelled"&&cancelledFollowup.BundleSha256 is null,"Cancelled follow-up accepted a late proposal.");
            await transaction.RollbackAsync("followup_cancel_fixture");
            await transaction.ReleaseAsync("followup_cancel_fixture");
            // Exercise the isolated retest mailbox, then restore manual export.
            await transaction.SaveAsync("followup_retest_fixture");
            using(var retestEncryptionKey=RSA.Create(3072))
            {
                buildConfig["Zev:Engineering:BuildDispatchEnabled"]="true";
                buildConfig["Zev:Engineering:BuildDispatchPublicKey"]=Convert.ToBase64String(retestEncryptionKey.ExportSubjectPublicKeyInfo());
                var retestEnvelope=new ZevEngineeringBuildEncryptor(buildConfig).Encrypt(followupInput.RequestId,2,"{\"fixture\":\"private retest\"}\n",true)
                    ??throw new InvalidOperationException("Follow-up encryption unavailable.");
                const string retestQueue="SELECT zev.admin_finish_followup_with_build(@digest,@request,@job,@rev,@hash,@envelope::jsonb)::text";
                const string retestClaim="SELECT zev.followup_build_claim(@key)::text";
                const string retestSubmit="SELECT zev.followup_build_submit(@request,@rev,@lease,@payload,@signature)";
                const string retestNext="SELECT zev.followup_build_verify_next()::text";
                const string retestFinish="SELECT zev.followup_build_verify_finish(@request,@rev,@report,@signer)";
                var retestQueueArgs=new (string Name,object Value)[]{("digest",owner.Digest),("request",followupInput.RequestId),("job",normal),("rev",2),
                    ("hash",retestEnvelope.BundleSha256),("envelope",JsonSerializer.Serialize(retestEnvelope,Wire))};
                await Refuse("42501",retestQueue,retestQueueArgs.Select(a=>a.Name=="digest"?("digest",(object)other.Digest):a).ToArray());
                var retestQueued=await Read<ZevFollowupStatus>(retestQueue,retestQueueArgs);
                Check.True(ZevEngineeringFollowupPolicy.Valid(retestQueued)&&retestQueued.Retest is {State:"queued"}&&
                    retestQueued.BundleSha256==retestEnvelope.BundleSha256&&await Read<ZevFollowupStatus>(retestQueue,retestQueueArgs)==retestQueued,
                    "Follow-up proposal and encrypted retest were not atomically or idempotently queued.");
                Check.True((await Run(retestClaim,("key",new string('f',64)))) is null or DBNull,"Foreign retest key was accepted.");
                using var retestLeaseDoc=JsonDocument.Parse((string)(await Run(retestClaim,("key",retestEnvelope.KeySha256))
                    ??throw new InvalidOperationException("Missing retest lease.")));
                var retestLeaseId=retestLeaseDoc.RootElement.GetProperty("lease").GetGuid();
                Check.True(retestLeaseDoc.RootElement.GetProperty("envelope").Deserialize<ZevBuildEnvelope>(Wire)==retestEnvelope&&
                    (await Run(retestClaim,("key",retestEnvelope.KeySha256))) is null or DBNull,"Retest lease did not consume the exact ciphertext once.");
                var retestPayload=payload with{CycleId=followupInput.RequestId,BundleSha256=retestEnvelope.BundleSha256,
                    HeadSha=followupInput.HeadSha,CheckId=followupInput.CheckId,BaseBlobSha=recorded.CandidateBlobSha,
                    CandidateBlobSha=new string('e',40),FinishedAt=DateTimeOffset.UtcNow.AddSeconds(1)};
                var retestPayloadText=JsonSerializer.Serialize(retestPayload,Wire);
                var retestSignature=Convert.ToBase64String(signingKey.SignData(Encoding.UTF8.GetBytes(
                    ZevEngineeringFollowupRetestPolicy.Domain+retestPayloadText),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
                var retestCommand=new ZevCycleBuildCommand(retestPayloadText,retestSignature);
                var retestVerified=verifier.VerifyFollowup(retestCommand)??throw new InvalidOperationException("Valid retest signature rejected.");
                Check.True(verifier.Verify(retestCommand) is null&&verifier.VerifyFollowup(Sign(retestPayload)) is null,
                    "Retest and ordinary publication signature domains were interchangeable.");
                var retestSubmitArgs=new (string Name,object Value)[]{("request",followupInput.RequestId),("rev",2),("lease",retestLeaseId),
                    ("payload",retestPayloadText),("signature",retestSignature)};
                Check.True(await Run(retestSubmit,retestSubmitArgs.Select(a=>a.Name=="lease"?("lease",(object)Guid.NewGuid()):a).ToArray()) is false,
                    "A foreign retest lease was accepted.");
                await transaction.SaveAsync("retest_cancel_fixture");
                await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","cancel"));
                Check.True(await Run(retestSubmit,retestSubmitArgs) is false,"Cancelled retest accepted a late report.");
                await transaction.RollbackAsync("retest_cancel_fixture");
                await transaction.ReleaseAsync("retest_cancel_fixture");
                Check.True(await Run(retestSubmit,retestSubmitArgs) is true&&await Run(retestSubmit,retestSubmitArgs) is false,
                    "Retest report submission was not single-use.");
                var retestReport=await Read<ZevBuildReport>(retestNext);
                var retestFinishArgs=new (string Name,object Value)[]{("request",followupInput.RequestId),("rev",2),
                    ("report",retestReport.ReportSha256),("signer",retestVerified.SignerSha256)};
                Check.True(await Run(retestFinish,retestFinishArgs.Select(a=>a.Name=="report"?("report",(object)new string('0',64)):a).ToArray()) is false,
                    "Retest verifier accepted an unrelated report.");
                Check.True(await Run(retestFinish,retestFinishArgs) is true&&await Run(retestFinish,retestFinishArgs) is false,
                    "Retest verification was not single-use.");
                var retestPublication=(await Read<ZevCyclePublicationResult[]>(publicationsSql,("digest",owner.Digest))).Single();
                Check.True(ZevEngineeringPublicationPolicy.Valid(retestPublication)&&retestPublication.Followup?.Retest is
                    {State:"verified",Evidence:{State:"profile_passed"} retestEvidence}&&
                    retestEvidence.AttestationSha256==retestVerified.AttestationSha256&&
                    (await Read<ZevCycleBuildResult[]>(buildReadSql,("digest",owner.Digest))).Single()==recorded&&
                    (await Run(retestNext)) is null or DBNull,"Retest evidence was missing or entered the ordinary publication flow.");
                const string reviewPacketSql="SELECT zev.followup_review_packet(@request)::text";
                using(var reviewPacket=JsonDocument.Parse((string)(await Run(reviewPacketSql,("request",followupInput.RequestId))
                    ??throw new InvalidOperationException("Verified follow-up review packet unavailable."))))
                {
                    var packet=reviewPacket.RootElement;
                    Check.True(packet.GetProperty("request_id").GetGuid()==followupInput.RequestId&&
                        packet.GetProperty("cycle_id").GetGuid()==normal&&
                        packet.GetProperty("bundle_sha256").GetString()==retestEnvelope.BundleSha256&&
                        packet.GetProperty("payload").GetString()==retestPayloadText&&
                        packet.GetProperty("signature").GetString()==retestSignature&&
                        packet.GetProperty("prior_candidate_blob_sha").GetString()==recorded.CandidateBlobSha,
                        "Review dossier was not bound to the exact separately verified retest.");
                }
                Check.True((await Run(reviewPacketSql,("request",Guid.NewGuid()))) is null or DBNull,
                    "Unrelated review request returned evidence.");
                await transaction.SaveAsync("followup_review_cancel_fixture");
                await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","cancel"));
                Check.True((await Run(reviewPacketSql,("request",followupInput.RequestId))) is null or DBNull,
                    "Cancelled cycle still exported a live follow-up review dossier.");
                await transaction.RollbackAsync("followup_review_cancel_fixture");
                await transaction.ReleaseAsync("followup_review_cancel_fixture");
            }
            await transaction.RollbackAsync("followup_retest_fixture");
            await transaction.ReleaseAsync("followup_retest_fixture");
            var proposed=await Read<ZevFollowupStatus>(followupFinishSql,finishFollowupArgs);
            Check.True(ZevEngineeringFollowupPolicy.Matches(proposed,followupInput)&&proposed.State=="proposal"&&proposed.BundleSha256==proposalHash&&
                await Read<ZevFollowupStatus>(followupFinishSql,finishFollowupArgs)==proposed,
                "Follow-up result was not recorded idempotently.");
            var followupPublication=(await Read<ZevCyclePublicationResult[]>(publicationsSql,("digest",owner.Digest))).Single();
            Check.True(ZevEngineeringPublicationPolicy.Valid(followupPublication)&&followupPublication.Followup==proposed,
                "Follow-up status was not bound to publication history.");
            await transaction.RollbackAsync("ci_failure_intake_fixture");
            await transaction.ReleaseAsync("ci_failure_intake_fixture");
            Check.True(await Run(ciFinish,finishArgs) is true&&await Run(ciFinish,finishArgs) is false,
                "CI completion was not single-use.");
            var observed=(await Read<ZevCyclePublicationResult[]>(publicationsSql,("digest",owner.Digest))).Single();
            Check.True(observed.CiObservation is {State:"observed",Attempt:1,Total:2,Success:2}&&
                ZevEngineeringPublicationPolicy.Valid(observed),"Exact-head CI observation was not recorded.");
            Check.True((await Run(ciClaim)) is null or DBNull,"Terminal CI observation was automatically replayed.");
            await Refuse("55000",controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","retry"));
            var stopped=await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","cancel"));
            Check.True(stopped.State=="cancelled"&&(await Read<ZevCyclePublicationResult[]>(publicationsSql,("digest",owner.Digest))).Single()==observed,
                "Cancellation erased remote publication history.");
            await transaction.RollbackAsync("publication_fixture");
            await transaction.ReleaseAsync("publication_fixture");
            var retry=await Read<ZevEngineeringCycle>(controlSql,("digest",owner.Digest),("job",normal),("revision",2),("action","retry"));
            Check.True((await Read<ZevCycleBuildResult[]>(buildReadSql,("digest",owner.Digest))).Length==0,
                "Previous build evidence remained current after retry.");
            await Refuse("40001",buildRecordSql,[("digest",owner.Digest),..buildArgs]);
            Check.True(retry.State=="queued"&&retry.Attempts==1&&retry.Revision==3&&retry.BundleSha256 is null,"Cycle retry did not invalidate digest.");
            await Refuse("55000",claimSql,("digest",owner.Digest),("dispatch",Guid.NewGuid()),("job",normal),("revision",3));
            var replay=await Read<ZevEngineeringInspection>(finishSql,("digest",owner.Digest),("id",id),("main",Sha),("pulls",Json(pull)));
            Check.True(replay.MainSha==Main,"Terminal engineering receipt was overwritten.");
            var failedId=Guid.NewGuid();await Reserve(owner.Digest,failedId);
            var failed=await Read<ZevEngineeringInspection>("SELECT zev.admin_finish_engineering(@digest,@id,NULL,NULL)::text",("digest",owner.Digest),("id",failedId));
            Check.True(ZevEngineeringPolicy.Valid(failed)&&failed.State=="failed","Failed engineering request became success.");
            await Reserve(owner.Digest,Guid.NewGuid());await Reserve(owner.Digest,Guid.NewGuid());
            await Refuse("55000",reserveSql,("digest",owner.Digest),("id",Guid.NewGuid()));
            var history=await Read<ZevEngineeringHistory>(boardSql,("digest",owner.Digest));
            Check.True(ZevEngineeringPolicy.Valid(history)&&history.Total==4,"Engineering history or actor budget inconsistent.");
            Check.True((await Read<ZevEngineeringHistory>(boardSql,("digest",other.Digest))).Total==0,"Engineering history crossed actor scope.");
            for(var i=0;i<4;i++){await Reserve(other.Digest,Guid.NewGuid());await Reserve(third.Digest,Guid.NewGuid());}
            var fourth=await Seed("super_admin",true);
            await Refuse("55000",reserveSql,("digest",fourth.Digest),("id",Guid.NewGuid()));
            await Run("DELETE FROM identity.admin_organization_grants WHERE admin_account_id=@id AND organization_id='lefteria_fc_academy'",("id",owner.Id));
            await Refuse("42501",boardSql,("digest",owner.Digest));
            await Refuse("42501",cyclesSql,("digest",owner.Digest));
            Check.True(await Run("""
                SELECT NOT has_schema_privilege(@role,'zev','USAGE') AND
                  NOT has_function_privilege(@role,'zev.admin_read_engineering(text)','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.engineering_inspections','SELECT') AND
                  NOT has_function_privilege(@role,'zev.admin_read_cycles(text)','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.engineering_cycles','SELECT') AND
                  NOT has_function_privilege(@role,'zev.admin_read_cycle_builds(text)','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.engineering_build_evidence','SELECT') AND
                  NOT has_function_privilege(@role,'zev.admin_read_cycle_publications(text)','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.engineering_publication_evidence','SELECT') AND
                  NOT has_table_privilege(@role,'zev.engineering_ci_attempts','SELECT') AND
                  NOT has_table_privilege(@role,'zev.engineering_followups','SELECT') AND
                  NOT has_table_privilege(@role,'zev.engineering_followup_builds','SELECT') AND
                  NOT has_function_privilege(@role,'zev.followup_build_claim(text)','EXECUTE') AND
                  NOT has_function_privilege(@role,'zev.admin_claim_followup(text,uuid,uuid,integer,text,text)','EXECUTE') AND
                  NOT has_table_privilege(@role,'zev.engineering_build_dispatches','SELECT') AND
                  NOT has_table_privilege(@role,'zev.engineering_publication_dispatches','SELECT') AND
                  NOT has_table_privilege(@role,'zev.engineering_publication_reconciliations','SELECT') AND
                  NOT has_function_privilege(@role,'zev.publication_reconcile_claim()','EXECUTE') AND
                  NOT has_function_privilege(@role,'zev.publication_dispatch_claim(text)','EXECUTE') AND
                  NOT has_function_privilege(@role,'zev.build_dispatch_claim(text)','EXECUTE') AND
                  NOT has_function_privilege(@role,'zev.build_verify_next()','EXECUTE') AND
                  NOT has_function_privilege(@role,'zev.engineering_ci_claim()','EXECUTE')
                """,("role",fixture.AppUsername)) is true,"Mobile role gained engineering authority.");
        }
        finally{await transaction.RollbackAsync();}
    }

    private static void CiPolicyChecks()
    {
        using var valid=JsonDocument.Parse(JsonSerializer.Serialize(new{total_count=2,check_runs=new object[]{
            new{id=1,head_sha=Sha,status="completed",conclusion="success"},
            new{id=2,head_sha=Sha,status="in_progress",conclusion=(string?)null}}}));
        var result=ZevEngineeringCiObserver.ParseChecks(valid.RootElement,Sha);
        Check.True(result is {State:"observed",Total:2,Success:1,Pending:1}&&ZevEngineeringCiPolicy.Valid(result),
            "CI check parser lost exact-head status.");
        Check.True(ZevEngineeringCiObserver.ParseChecks(valid.RootElement,Main) is null,
            "CI check parser accepted a different commit.");
        using var duplicate=JsonDocument.Parse(JsonSerializer.Serialize(new{total_count=2,check_runs=new[]{
            new{id=1,head_sha=Sha,status="completed",conclusion="success"},
            new{id=1,head_sha=Sha,status="completed",conclusion="success"}}}));
        Check.True(ZevEngineeringCiObserver.ParseChecks(duplicate.RootElement,Sha) is null,
            "Duplicate CI check was accepted.");
        Check.True(!ZevEngineeringCiPolicy.Valid(new ZevCiOutcome("observed",1,1,1,0,0))&&
            !ZevEngineeringCiPolicy.Valid(new ZevCiOutcome("stale",1,1,0,0,0))&&
            ZevEngineeringCiPolicy.Valid(new ZevCiOutcome("unconfirmed")),
            "CI observation policy accepted invalid counts.");
        var failureLease=new ZevCiLease(Guid.NewGuid(),Guid.NewGuid(),1078,Sha,1079,Main,"feat/example",
            ZevEngineeringPublicationPolicy.RepairBranch(1078,Sha,new string('c',40)),"backend/src/Foo.cs");
        using var failures=JsonDocument.Parse(JsonSerializer.Serialize(new{total_count=3,check_runs=new[]{
            new{id=17,head_sha=Main,status="completed",conclusion="failure",app=new{slug="github-actions"}},
            new{id=18,head_sha=Main,status="completed",conclusion="timed_out",app=new{slug="github-actions"}},
            new{id=19,head_sha=Main,status="completed",conclusion="failure",app=new{slug="foreign-app"}}}}));
        Check.True(ZevEngineeringCiObserver.EligibleFailureChecks(failures.RootElement,Main).SequenceEqual(new[]{"17"})&&
            ZevEngineeringCiObserver.EligibleFailureChecks(failures.RootElement,Sha).Count==0,
            "Failure intake did not restrict exact-head GitHub Actions checks.");
        using var annotations=JsonDocument.Parse(JsonSerializer.Serialize(new[]{
            new{path="backend/src/Foo.cs",annotation_level="failure",start_line=12,end_line=13,title="CS0029",message="CS0029 untrusted text"},
            new{path="backend/src/Other.cs",annotation_level="failure",start_line=1,end_line=1,title="CS0103",message="wrong file"},
            new{path="backend/src/Foo.cs",annotation_level="warning",start_line=1,end_line=1,title="CS0246",message="warning"},
            new{path="backend/src/Foo.cs",annotation_level="failure",start_line=1,end_line=8,title="CS0246",message="too broad"},
            new{path="backend/src/Foo.cs",annotation_level="failure",start_line=2,end_line=2,title="TS2322",message="wrong language"}}));
        var target=ZevEngineeringCiObserver.ParseFailureTarget(annotations.RootElement,failureLease,"17");
        Check.True(target==new ZevCiFailureTarget("17","backend/src/Foo.cs",12,13,"CS0029")&&
            ZevEngineeringCiObserver.ParseFailureTarget(annotations.RootElement,failureLease with{RepairPath="backend/src/Auth/Foo.cs"},"17") is null&&
            ZevEngineeringCiObserver.ParseFailureTarget(annotations.RootElement,failureLease,"0") is null,
            "Failure intake selected an ineligible location.");
        Check.True(!ZevEngineeringCiPolicy.Valid(new ZevCiOutcome("observed",1,1,0,0,0,target))&&
            ZevEngineeringCiPolicy.Valid(new ZevCiOutcome("observed",1,0,1,0,0,target)),
            "A green observation carried failure evidence.");
    }

    private static async Task ProviderChecksAsync()
    {
        using var fake=new FakeProvider();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Zev:Engineering:Token"]="github_pat_synthetic_engineering_fixture_only"
        }).Build();
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake).InspectAsync(default) is null&&fake.Calls==0,
            "Disabled engineering reached GitHub.");
        config["Zev:Engineering:Enabled"]="true";
        var provider=new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake);
        var result=await provider.InspectAsync(default);
        Check.True(result is not null&&ZevEngineeringPolicy.Valid(result)&&result.MainSha==Main&&result.Pulls.Count==2&&
            result.Pulls[0].Checks is {Total:4,Observed:4,Success:1,Failure:1,Pending:1,Other:1,FailureDetails:{Count:1} details}&&
            details[0].CheckId=="2"&&details[0].Name=="Build"&&details[0].Locations is {Count:1} locations&&
            locations[0]==new ZevEngineeringLocation("backend/Foo.cs",12,13,"failure")&&fake.Calls==4,
            "GitHub inspection or shared SHA lookup failed.");
        var sourceLocation=new ZevEngineeringLocation("backend/src/Foo.cs",12,13,"failure");
        var target=new ZevEngineeringSourceTarget(Sha,sourceLocation);
        {
            var calls=fake.Calls;
            Check.True(await provider.ReadSourceAsync(target,default) is null&&fake.Calls==calls,"Source preview enabled by default.");
        }
        config["Zev:Engineering:SourceEnabled"]="true";
        var sourceProvider=new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake);
        var sourceBefore=fake.Calls;
        var source=await sourceProvider.ReadSourceAsync(target,default);
        Check.True(source is not null&&source.StartLine==2&&source.HeadSha==Sha&&source.Path==sourceLocation.Path&&
            source.Lines.Count==22&&source.Lines[10]=="line 12"&&fake.Calls==sourceBefore+2,"Exact source excerpt or lookup failed.");
        sourceBefore=fake.Calls;
        Check.True(await sourceProvider.ReadSourceAsync(target,default) is null&&fake.Calls==sourceBefore,"Source cooldown allowed duplicate request.");
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake)
            .ReadSourceAsync(target with{Location=sourceLocation with{Path="backend/src/AuthToken.cs"}},default) is null&&fake.Calls==sourceBefore,
            "Sensitive source path reached GitHub.");
        fake.SourceSymlink=true;
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake).ReadSourceAsync(target,default) is null&&
            fake.Calls==sourceBefore+1,"Symlink directory entry reached file lookup.");
        fake.SourceSymlink=false;fake.SourceWrongBlob=true;
        sourceBefore=fake.Calls;
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake).ReadSourceAsync(target,default) is null&&
            fake.Calls==sourceBefore+2,"Mismatched blob identity accepted.");
        fake.SourceWrongBlob=false;
        var receiptId=Guid.NewGuid();
        var observedPull=result?.Pulls[0]??throw new InvalidOperationException("Missing observed pull.");
        var annotatedPull=observedPull with{Checks=observedPull.Checks! with{
            FailureDetails=[new ZevEngineeringFailure("2","Build","failure",[sourceLocation])]}};
        var receipt=new ZevEngineeringInspection(receiptId,"completed",DateTimeOffset.UtcNow,DateTimeOffset.UtcNow,Main,[annotatedPull]);
        var history=new ZevEngineeringHistory(1,[receipt]);
        var command=new ZevEngineeringSourceCommand(receiptId,annotatedPull.Number,"2",0);
        Check.True(ZevEngineeringPolicy.ResolveSource(history,command)==target,"Recorded source location was not resolved.");
        Check.True(ZevEngineeringPolicy.ResolveSource(history,command with{InspectionId=Guid.NewGuid()}) is null&&
            ZevEngineeringPolicy.ResolveSource(history,command with{LocationIndex=1}) is null&&
            ZevEngineeringPolicy.ResolveSource(history,command with{CheckId="3"}) is null&&
            ZevEngineeringPolicy.ResolveSource(new ZevEngineeringHistory(0,[]),command) is null,
            "Unobserved or inaccessible source location was resolved.");
        var diagnosticTarget=new ZevEngineeringDiagnosticTarget(Sha,"2","failure");
        var diagnosticCommand=new ZevEngineeringDiagnosticCommand(receiptId,annotatedPull.Number,"2");
        Check.True(ZevEngineeringPolicy.ResolveDiagnostic(history,diagnosticCommand)==diagnosticTarget&&
            ZevEngineeringPolicy.ResolveDiagnostic(history,diagnosticCommand with{CheckId="3"}) is null&&
            ZevEngineeringPolicy.ResolveDiagnostic(new ZevEngineeringHistory(0,[]),diagnosticCommand) is null,
            "Diagnostic target resolution failed.");
        var diagnosticBefore=fake.Calls;
        Check.True(await provider.DiagnoseAsync(diagnosticTarget,default) is null&&fake.Calls==diagnosticBefore,
            "Diagnostics enabled by default.");
        config["Zev:Engineering:DiagnosticsEnabled"]="true";
        var diagnosticProvider=new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake);
        var diagnostic=await diagnosticProvider.DiagnoseAsync(diagnosticTarget,default);
        Check.True(diagnostic is not null&&diagnostic.RunId=="30"&&diagnostic.JobId=="40"&&diagnostic.CheckId=="2"&&
            diagnostic.FailedSteps is {Count:1} steps&&steps[0].Number==8&&steps[0].Name=="Build tests"&&
            diagnostic.ErrorCodes is {Count:2} codes&&codes.SequenceEqual(new[]{"CS0712","TS2322"})&&
            fake.Calls==diagnosticBefore+3,"Exact CI job and structured diagnostics not verified.");
        diagnosticBefore=fake.Calls;
        Check.True(await diagnosticProvider.DiagnoseAsync(diagnosticTarget,default) is null&&fake.Calls==diagnosticBefore,
            "Diagnostic cooldown failed.");
        fake.ForeignJobUrl=true;
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake).DiagnoseAsync(diagnosticTarget,default) is null&&
            fake.Calls==diagnosticBefore+1,"Foreign details URL reached another request.");
        fake.ForeignJobUrl=false;fake.WrongJobCheck=true;
        diagnosticBefore=fake.Calls;
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake).DiagnoseAsync(diagnosticTarget,default) is null&&
            fake.Calls==diagnosticBefore+2,"Mismatched check/job binding was accepted.");
        fake.WrongJobCheck=false;
        fake.AnnotationUnavailable=true;
        diagnostic=await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake).DiagnoseAsync(diagnosticTarget,default);
        Check.True(diagnostic is not null&&diagnostic.ErrorCodes is null&&diagnostic.FailedSteps.Count==1,
            "Unavailable annotations erased verified job or appeared as an empty result.");
        result=await provider.InspectAsync(default);
        Check.True(result is not null&&result.Pulls[0].Checks is {Failure:1,FailureDetails:{Count:1} unavailable}&&
            unavailable[0].Locations is null,"Unavailable annotation request erased counts or became a verified empty response.");
        fake.AnnotationUnavailable=false;
        fake.BadCheckSha=true;
        result=await provider.InspectAsync(default);
        Check.True(result is not null&&result.Pulls.All(p=>p.Checks is null),"Wrong check SHA was accepted.");
        fake.BadCheckSha=false;fake.CheckUnavailable=true;
        result=await provider.InspectAsync(default);
        Check.True(result is not null&&result.Pulls.All(p=>p.Checks is null),"Unavailable checks became zero.");
        fake.CheckUnavailable=false;fake.BadBase=true;
        var before=fake.Calls;
        Check.True(await provider.InspectAsync(default) is null&&fake.Calls==before+2,"Cross-repository pull caused extra lookup.");
    }

    private static async Task AnalysisChecksAsync()
    {
        using var fake=new FakeAnalysisProvider();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Zev:Brain:Enabled"]="true",["Zev:Brain:ApiKey"]="synthetic_analysis_fixture_only",
            ["Zev:Brain:EconomyModel"]="synthetic-economy"
        }).Build();
        var brain=new ZevBrainSettings(config);
        var model=new ZevEngineeringAnalysisModel(brain,config,fake);
        var codes=new[]{"CS0712","TS2322","CS9999"};
        Check.True(!model.Available&&await model.PrioritizeAsync(codes,"failure",1,default) is null&&fake.Calls==0,
            "AI review was enabled by default.");
        config["Zev:Engineering:AiReviewEnabled"]="true";
        Check.True(model.Available&&await model.PrioritizeAsync(["CS0712","CS9999"],"failure",1,default) is null&&fake.Calls==0,
            "Insufficient curated evidence reached a model.");
        Check.True(await model.PrioritizeAsync(codes,"failure",1,default)=="CS0712"&&fake.Calls==1,
            "Expected curated priority was not accepted.");
        Check.True(await model.PrioritizeAsync(["TS2322","CS0712"],"failure",1,default)=="CS0712"&&fake.Calls==1,
            "Duplicate bounded evidence caused another model request.");
        fake.Choice="CS9999";
        Check.True(await model.PrioritizeAsync(codes,"failure",2,default) is null&&fake.Calls==2,
            "Unobserved or uncurated priority was accepted.");
        Check.True(await model.PrioritizeAsync(codes,"failure",2,default) is null&&fake.Calls==2,
            "Failed model attempt was not reserved.");
        fake.Choice="none";
        Check.True(await model.PrioritizeAsync(codes,"failure",3,default)=="none"&&fake.Calls==3,
            "Inconclusive analysis was not preserved.");
        for(var i=4;i<=6;i++)await model.PrioritizeAsync(codes,"failure",i,default);
        Check.True(fake.Calls==6&&await model.PrioritizeAsync(codes,"failure",7,default) is null&&fake.Calls==6,
            "Daily AI review budget was exceeded.");
        var diagnostic=new ZevEngineeringDiagnostic(Sha,"2","30","40","Build","failure",[],false,codes,"local",null);
        var target=new ZevEngineeringDiagnosticTarget(Sha,"2","failure");
        Check.True(ZevEngineeringPolicy.Valid(diagnostic,target)&&
            ZevEngineeringPolicy.Valid(diagnostic with{AnalysisMode="ai_prioritized",PriorityCode="CS0712"},target)&&
            !ZevEngineeringPolicy.Valid(diagnostic with{AnalysisMode="ai_prioritized",PriorityCode="CS9999"},target)&&
            !ZevEngineeringPolicy.Valid(diagnostic with{AnalysisMode="local",PriorityCode="CS0712"},target)&&
            !ZevEngineeringPolicy.Valid(diagnostic with{AnalysisMode="ai_prioritized",PriorityCode="CS0712",ErrorCodes=["CS0712"]},target),
            "Diagnostic priority validation failed.");
    }

    private static async Task RepairChecksAsync()
    {
        using var fake=new FakeProvider();
        using var modelFake=new FakeRepairProvider();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Zev:Engineering:Token"]="github_pat_synthetic_engineering_fixture_only",
            ["Zev:Engineering:Enabled"]="true",["Zev:Engineering:SourceEnabled"]="true",["Zev:Engineering:DiagnosticsEnabled"]="true",
            ["Zev:Brain:Enabled"]="true",["Zev:Brain:ApiKey"]="synthetic_repair_fixture_only",
            ["Zev:Brain:EconomyModel"]="synthetic-economy"
        }).Build();
        var location=new ZevEngineeringLocation("backend/src/Foo.cs",12,13,"failure");
        var target=new ZevEngineeringRepairTarget(Sha,"2","failure",location);
        fake.RepairAnnotation=true;
        var provider=new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake);
        var evidence=await provider.ReadRepairEvidenceAsync(target,1078,default)??throw new InvalidOperationException("Missing repair evidence.");
        Check.True(fake.Calls==9&&evidence.ErrorCodes.SequenceEqual(new[]{"CS0712"})&&
            ZevEngineeringRepairPolicy.Original(evidence,target).SequenceEqual(new[]{"line 12","line 13"}),
            "Repair evidence was not bound to the exact code location and language.");
        var before=fake.Calls;
        Check.True(await provider.ReadRepairEvidenceAsync(target,1078,default) is null&&fake.Calls==before,
            "Repair bypassed the preview cooldown.");
        fake.RepairAnnotation=false;
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake).ReadRepairEvidenceAsync(target,1078,default) is null&&
            fake.Calls==before+6,"Unmatched annotation reached source retrieval.");
        fake.RepairAnnotation=true;
        before=fake.Calls;
        Check.True(await new ZevEngineeringProvider(new ZevEngineeringSettings(config),fake)
            .ReadRepairEvidenceAsync(target with{Location=location with{Path="backend/src/Auth/Foo.cs"}},1078,default) is null&&fake.Calls==before,
            "Protected path reached the provider.");
        var brain=new ZevBrainSettings(config);
        var model=new ZevEngineeringRepairModel(brain,config,modelFake);
        Check.True(!model.Available&&await model.ProposeAsync(target,evidence,default) is null&&modelFake.Calls==0,
            "Repair drafting was enabled by default.");
        config["Zev:Engineering:RepairEnabled"]="true";
        var secretEvidence=evidence with{Source=evidence.Source with{Lines=evidence.Source.Lines.Select((s,i)=>i==0?"password = \"fixture\"":s).ToArray()}};
        Check.True(await model.ProposeAsync(target,secretEvidence,default) is null&&modelFake.Calls==0,
            "Potential credential reached repair model.");
        var draft=await model.ProposeAsync(target,evidence,default);
        Check.True(draft is not null&&draft.State=="proposal"&&draft.ReplacementLines.SequenceEqual(new[]{"corrected line"})&&
            draft.OriginalLines.SequenceEqual(new[]{"line 12","line 13"})&&modelFake.Calls==1,"Bounded repair proposal failed.");
        Check.True(await model.ProposeAsync(target,evidence,default) is null&&modelFake.Calls==1,"Duplicate source evidence was resent.");
        var validDraft=draft??throw new InvalidOperationException("Missing repair draft.");
        Check.True(!ZevEngineeringRepairPolicy.Valid(validDraft with{StartLine=13},target,evidence)&&
            !ZevEngineeringRepairPolicy.Valid(validDraft with{ReplacementLines=validDraft.OriginalLines},target,evidence)&&
            !ZevEngineeringRepairPolicy.Valid(validDraft with{ReplacementLines=["line\nother"]},target,evidence)&&
            !ZevEngineeringRepairPolicy.Valid(validDraft with{ErrorCodes=["TS2322"]},target,evidence)&&
            ZevEngineeringRepairPolicy.Valid(validDraft with{State="inconclusive",ReplacementLines=[]},target,evidence),
            "Repair draft validation failed.");
        modelFake.Replacement=["line\nother"];
        var other=evidence with{Source=evidence.Source with{Lines=evidence.Source.Lines.Select((s,i)=>i==0?"other context":s).ToArray()}};
        Check.True(await model.ProposeAsync(target,other,default) is null&&modelFake.Calls==2,
            "Invalid model replacement was accepted.");
        modelFake.Replacement=["corrected line"];
        for(var i=3;i<=4;i++)
        {
            var next=evidence with{Source=evidence.Source with{Lines=evidence.Source.Lines.Select((s,j)=>j==0?"context "+i:s).ToArray()}};
            await model.ProposeAsync(target,next,default);
        }
        Check.True(modelFake.Calls==4&&await model.ProposeAsync(target,evidence with{Source=evidence.Source with{
            Lines=evidence.Source.Lines.Select((s,i)=>i==0?"fifth context":s).ToArray()}},default) is null&&modelFake.Calls==4,
            "Repair model exceeded its daily attempt budget.");
        await ZevLocalRepairChecks.RunAsync(target,evidence);
    }

    private sealed class FakeRepairProvider:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls{get;private set;}
        public string[] Replacement{get;set;}=["corrected line"];
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.AbsoluteUri=="https://api.openai.com/v1/responses"&&
                request.Headers.Authorization?.Parameter=="synthetic_repair_fixture_only","Unexpected repair request.");
            using var requestDoc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var root=requestDoc.RootElement;
            using var inputDoc=JsonDocument.Parse(root.GetProperty("input").GetString()!);
            var input=inputDoc.RootElement;
            Check.True(root.GetProperty("model").GetString()=="synthetic-economy"&&!root.GetProperty("store").GetBoolean()&&
                root.GetProperty("tools").GetArrayLength()==0&&root.GetProperty("tool_choice").GetString()=="none"&&
                input.EnumerateObject().Count()==5&&input.GetProperty("language").GetString()=="csharp"&&
                input.GetProperty("error_codes").EnumerateArray().Select(c=>c.GetString()).SequenceEqual(new[]{"CS0712"})&&
                input.GetProperty("replace_from").GetInt32()==11&&input.GetProperty("replace_to").GetInt32()==12,
                "Repair prompt contained unexpected data or an unbound location.");
            var reply=new{status="completed",output=new[]{new{type="message",role="assistant",
                content=new[]{new{type="output_text",text=JsonSerializer.Serialize(new{state="proposal",reason="Use the correct type.",replacement_lines=Replacement})}}}}};
            return new HttpResponseMessage(HttpStatusCode.OK){
                Content=new StringContent(JsonSerializer.Serialize(reply),Encoding.UTF8,"application/json")};
        }
    }

    private sealed class FakeAnalysisProvider:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls{get;private set;}
        public string Choice{get;set;}="CS0712";
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Check.True(request.Method==HttpMethod.Post&&request.RequestUri?.AbsoluteUri=="https://api.openai.com/v1/responses"&&
                request.Headers.Authorization?.Parameter=="synthetic_analysis_fixture_only","Unexpected analysis request.");
            using var requestDoc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var root=requestDoc.RootElement;
            using var inputDoc=JsonDocument.Parse(root.GetProperty("input").GetString()!);
            var input=inputDoc.RootElement;
            Check.True(root.GetProperty("model").GetString()=="synthetic-economy"&&!root.GetProperty("store").GetBoolean()&&
                root.GetProperty("tools").GetArrayLength()==0&&root.GetProperty("tool_choice").GetString()=="none"&&
                input.EnumerateObject().Count()==3&&input.GetProperty("codes").EnumerateArray().Select(c=>c.GetString())
                    .SequenceEqual(new[]{"CS0712","TS2322"})&&input.GetProperty("conclusion").GetString()=="failure",
                "Analysis prompt contained unexpected or uncurated evidence.");
            var reply=new{status="completed",output=new[]{new{type="message",role="assistant",
                content=new[]{new{type="output_text",text=JsonSerializer.Serialize(new{priority_code=Choice})}}}}};
            return new HttpResponseMessage(HttpStatusCode.OK){
                Content=new StringContent(JsonSerializer.Serialize(reply),Encoding.UTF8,"application/json")};
        }
    }

    private sealed class FakeProvider:HttpMessageHandler,IHttpClientFactory
    {
        public int Calls{get;private set;}
        public bool BadCheckSha{get;set;}
        public bool CheckUnavailable{get;set;}
        public bool BadBase{get;set;}
        public bool AnnotationUnavailable{get;set;}
        public bool SourceSymlink{get;set;}
        public bool SourceWrongBlob{get;set;}
        public bool ForeignJobUrl{get;set;}
        public bool WrongJobCheck{get;set;}
        public bool RepairAnnotation{get;set;}
        public HttpClient CreateClient(string name)=>new(this,disposeHandler:false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            var uri=request.RequestUri!;
            Check.True(request.Method==HttpMethod.Get&&uri.Scheme=="https"&&uri.Host=="api.github.com"&&
                uri.AbsolutePath.StartsWith("/repos/"+ZevEngineeringPolicy.Repository+"/",StringComparison.Ordinal)&&
                request.Headers.Authorization?.Parameter=="github_pat_synthetic_engineering_fixture_only"&&
                request.Content is null&&!request.Headers.Contains("Cookie"),"Unexpected GitHub request.");
            var path=uri.AbsolutePath;
            object reply;
            if(path.EndsWith("/git/ref/heads/main",StringComparison.Ordinal))
                reply=new{@ref="refs/heads/main",@object=new{type="commit",sha=Main}};
            else if(path.EndsWith("/pulls",StringComparison.Ordinal))
            {
                Check.True(uri.Query=="?state=open&base=main&sort=created&direction=asc&per_page=5&page=1","Unexpected PR selection.");
                reply=Enumerable.Range(1077,2).Select(n=>new{number=n,title="Synthetic PR "+n,state="open",draft=true,
                    created_at=At,updated_at=At,@base=new{@ref="main",repo=new{full_name=BadBase?"foreign/repository":ZevEngineeringPolicy.Repository}},
                    head=new{sha=Sha},html_url="https://invalid.example/not-followed"}).ToArray();
            }
            else if(path.EndsWith("/contents/backend/src",StringComparison.Ordinal)||
                path.EndsWith("/contents/backend/src/Foo.cs",StringComparison.Ordinal))
            {
                Check.True(uri.Query=="?ref="+Sha,"Source preview did not use the exact observed commit.");
                var bytes=Encoding.UTF8.GetBytes(string.Join("\n",Enumerable.Range(1,40).Select(i=>"line "+i))+"\n");
                var blob=new string('c',40);
                if(path.EndsWith("/contents/backend/src",StringComparison.Ordinal))
                    reply=new[]{new{path="backend/src/Foo.cs",type=SourceSymlink?"symlink":"file",sha=blob,size=bytes.Length}};
                else reply=new{path="backend/src/Foo.cs",type="file",sha=SourceWrongBlob?Main:blob,size=bytes.Length,
                    encoding="base64",content=Convert.ToBase64String(bytes)};
            }
            else if(path.EndsWith("/check-runs/2",StringComparison.Ordinal))
            {
                Check.True(uri.Query.Length==0,"Unexpected check query.");
                reply=new{id=2,head_sha=Sha,status="completed",conclusion="failure",app=new{slug="github-actions"},check_suite=new{id=7},
                    details_url=ForeignJobUrl?"https://foreign.example/actions/runs/30/job/40":
                        "https://github.com/"+ZevEngineeringPolicy.Repository+"/actions/runs/30/job/40?pr=1078"};
            }
            else if(path.EndsWith("/pulls/1078",StringComparison.Ordinal))
                reply=new{number=1078,state="open",merged=false,head=new{@ref="feat/example",sha=Sha,repo=new{full_name=ZevEngineeringPolicy.Repository}},
                    @base=new{@ref="main",sha=Main,repo=new{full_name=ZevEngineeringPolicy.Repository}}};
            else if(path.EndsWith("/actions/runs/30",StringComparison.Ordinal))
                reply=ZevEngineeringFreshnessChecks.RunRow(Sha);
            else if(path.EndsWith("/actions/runs/30/attempts/1/jobs",StringComparison.Ordinal))
            {
                Check.True(uri.Query=="?per_page=100&page=1","Unexpected attempt query.");
                reply=new{total_count=1,jobs=new[]{ZevEngineeringFreshnessChecks.JobRow(Sha)}};
            }
            else if(path.EndsWith("/actions/workflows/5/runs",StringComparison.Ordinal))
            {
                Check.True(uri.Query=="?head_sha="+Sha+"&per_page=100&page=1","Unexpected current-run query.");
                reply=new{total_count=1,workflow_runs=new[]{ZevEngineeringFreshnessChecks.RunRow(Sha)}};
            }
            else if(path.EndsWith("/actions/jobs/40",StringComparison.Ordinal))
            {
                Check.True(uri.Query.Length==0,"Unexpected job query.");
                reply=new{id=40,run_id=30,head_sha=Sha,status="completed",conclusion="failure",name="Build",
                    check_run_url="https://api.github.com/repos/"+ZevEngineeringPolicy.Repository+"/check-runs/"+(WrongJobCheck?"3":"2"),
                    steps=new[]{
                        new{number=2,name="Setup",status="completed",conclusion="success"},
                        new{number=8,name="Build tests",status="completed",conclusion="failure"}}};
            }
            else if(path.EndsWith("/check-runs/2/annotations",StringComparison.Ordinal))
            {
                Check.True(uri.Query=="?per_page=5&page=1","Unexpected annotation lookup.");
                if(AnnotationUnavailable)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
                reply=new[]{
                    new{path=RepairAnnotation?"backend/src/Foo.cs":"backend/Foo.cs",start_line=12,end_line=13,annotation_level="failure",message="error CS0712 and TS2322; CS0712; unrelated secret fixture never returned"},
                    new{path="../secret",start_line=1,end_line=1,annotation_level="failure",message="untrusted fixture"},
                    new{path="/runner/secret",start_line=1,end_line=2,annotation_level="warning",message="untrusted fixture"}};
            }
            else
            {
                Check.True(path=="/repos/"+ZevEngineeringPolicy.Repository+"/commits/"+Sha+"/check-runs"&&
                    uri.Query=="?filter=latest&per_page=20&page=1","Unexpected check lookup.");
                if(CheckUnavailable)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
                var checkSha=BadCheckSha?Main:Sha;
                reply=new{total_count=4,check_runs=new[]{
                    new{id=1,name="Lint",head_sha=checkSha,status="completed",conclusion=(string?)"success"},
                    new{id=2,name="Build",head_sha=checkSha,status="completed",conclusion=(string?)"failure"},
                    new{id=3,name="Tests",head_sha=checkSha,status="in_progress",conclusion=(string?)null},
                    new{id=4,name="Other",head_sha=checkSha,status="completed",conclusion=(string?)"cancelled"}}};
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
                Content=new StringContent(JsonSerializer.Serialize(reply),Encoding.UTF8,"application/json")});
        }
    }
}
