using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Infrastructure.WebAdmin;

namespace LefteriaFc.Api.Zev;

public static class ZevEngineeringEndpoints
{
    public static IServiceCollection AddZevEngineering(this IServiceCollection services)
    {
        services.AddSingleton<ZevEngineeringSettings>();
        services.AddSingleton<IZevEngineeringProvider,ZevEngineeringProvider>();
        services.AddSingleton<ZevEngineeringAnalysisModel>();
        services.AddSingleton<ZevEngineeringRepairModel>();
        services.AddHttpClient("zev-code").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(ZevEngineeringRepairModel.LocalHandler);
        services.AddSingleton<ZevEngineeringFollowupService>();
        services.AddSingleton<ZevEngineeringBuildVerifier>();
        services.AddSingleton<ZevEngineeringPublicationDispatchSettings>();
        services.AddSingleton<ZevEngineeringReconcileSettings>();
        services.AddHostedService<ZevEngineeringPublicationReconciler>();
        services.AddHttpClient("zev-engineering-reconcile").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler{
            AllowAutoRedirect=false,UseCookies=false,UseProxy=false,ActivityHeadersPropagator=null,MaxConnectionsPerServer=1,
            PooledConnectionLifetime=TimeSpan.FromMinutes(5)});
        services.AddSingleton<ZevEngineeringBuildEncryptor>();
        services.AddSingleton<ZevEngineeringBuildIntakeSettings>();
        services.AddHostedService<ZevEngineeringBuildIntakeWorker>();
        services.AddSingleton<ZevEngineeringCiWorkerSettings>();
        services.AddSingleton<ZevEngineeringCiObserver>();
        services.AddHostedService<ZevEngineeringCiWorker>();
        services.AddHttpClient("zev-engineering-ci").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler{
            AllowAutoRedirect=false,UseCookies=false,UseProxy=false,ActivityHeadersPropagator=null,MaxConnectionsPerServer=1,
            PooledConnectionLifetime=TimeSpan.FromMinutes(5)});
        services.AddHttpClient("zev-engineering").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler{
            AllowAutoRedirect=false,UseCookies=false,UseProxy=false,ActivityHeadersPropagator=null,MaxConnectionsPerServer=1,
            PooledConnectionLifetime=TimeSpan.FromMinutes(5)});
        return services;
    }

    public static void MapZevEngineering(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/admin/zev/engineering").RequireAuthorization(WebAdminServices.Policy).WithTags("ZEV Engineering");
        Register(group.MapGet("",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevEngineeringSettings settings,ZevEngineeringAnalysisModel analysis,ZevEngineeringRepairModel repair,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            var history=await ZevEngineeringStore.ReadAsync(db,digest,ct);
            var destination=settings.SourceEnabled&&settings.DiagnosticsEnabled?repair.Provider:null;
            return TypedResults.Ok(new ZevEngineeringBoard(settings.Enabled,history.Total,history.Inspections,settings.SourceEnabled,
                settings.DiagnosticsEnabled,settings.DiagnosticsEnabled&&analysis.Available,destination is not null,destination));
        }),"ReadZevEngineering").Produces<ZevEngineeringBoard>();
        Register(group.MapPost("/inspect",async (ZevEngineeringCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevEngineeringSettings settings,IZevEngineeringProvider provider,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringPolicy.Valid(input))throw Invalid();
            if(!settings.Enabled)throw new WebAdminException(409,"zev_engineering_disabled","Engineering is not enabled on this host.");
            var intake=await ZevEngineeringStore.ReserveAsync(db,digest,input.RequestId,ct);
            if(!intake.Claimed)return TypedResults.Ok(intake.Inspection);
            var result=await provider.InspectAsync(ct);
            return TypedResults.Ok(await ZevEngineeringStore.FinishAsync(db,digest,input.RequestId,
                result is not null&&ZevEngineeringPolicy.Valid(result)?result:null,ct));
        }),"InspectZevEngineering").Produces<ZevEngineeringInspection>();
        Register(group.MapPost("/source",async (ZevEngineeringSourceCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevEngineeringSettings settings,IZevEngineeringProvider provider,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringPolicy.Valid(input))throw Invalid();
            if(!settings.SourceEnabled)throw new WebAdminException(409,"zev_source_disabled","Source preview is not enabled on this host.");
            var target=ZevEngineeringPolicy.ResolveSource(await ZevEngineeringStore.ReadAsync(db,digest,ct),input);
            if(target is null)throw Invalid();
            var excerpt=await provider.ReadSourceAsync(target,ct);
            // Revalidate the live SQL session/organization grants after outbound work.
            var current=ZevEngineeringPolicy.ResolveSource(await ZevEngineeringStore.ReadAsync(db,digest,ct),input);
            if(current!=target)throw Invalid();
            if(excerpt is null||!ZevEngineeringPolicy.Valid(excerpt,target))
                throw new WebAdminException(503,"zev_source_unavailable","The bounded source preview is unavailable or its budget was reached.");
            return TypedResults.Ok(excerpt);
        }),"ReadZevEngineeringSource").Produces<ZevEngineeringSourceExcerpt>();
        Register(group.MapPost("/repair",async (ZevEngineeringRepairCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevEngineeringSettings settings,IZevEngineeringProvider provider,ZevEngineeringRepairModel repair,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            var command=new ZevEngineeringSourceCommand(input.InspectionId,input.PullNumber,input.CheckId,input.LocationIndex);
            if(!input.Consent||!ZevEngineeringPolicy.Valid(command))throw Invalid();
            if(!settings.SourceEnabled||!settings.DiagnosticsEnabled||!repair.Available)throw new WebAdminException(409,"zev_repair_disabled","AI repair drafting is not enabled on this host.");
            if(!repair.AcceptsProvider(http.Request.Headers))throw Invalid();
            var target=ZevEngineeringRepairPolicy.Resolve(await ZevEngineeringStore.ReadAsync(db,digest,ct),command);
            if(target is null)throw Invalid();
            var evidence=await provider.ReadRepairEvidenceAsync(target,input.PullNumber,ct);
            if(ZevEngineeringRepairPolicy.Resolve(await ZevEngineeringStore.ReadAsync(db,digest,ct),command)!=target)throw Invalid();
            if(evidence is null||!ZevEngineeringRepairPolicy.Valid(evidence,target))
                throw new WebAdminException(503,"zev_repair_evidence_unavailable","Matching compiler evidence or a permitted source excerpt could not be verified.");
            async Task<bool> Current()=>settings.SourceEnabled&&settings.DiagnosticsEnabled&&
                ZevEngineeringRepairPolicy.Resolve(await ZevEngineeringStore.ReadAsync(db,digest,ct),command)==target&&
                await provider.IsRepairEvidenceCurrentAsync(target,evidence,input.PullNumber,ct)&&
                ZevEngineeringRepairPolicy.Resolve(await ZevEngineeringStore.ReadAsync(db,digest,ct),command)==target;
            var draft=await repair.ProposeCurrentAsync(target,evidence,Current,ct);
            if(ZevEngineeringRepairPolicy.Resolve(await ZevEngineeringStore.ReadAsync(db,digest,ct),command)!=target)throw Invalid();
            if(draft is null||!ZevEngineeringRepairPolicy.Valid(draft,target,evidence))
                throw new WebAdminException(503,"zev_repair_unavailable","A bounded repair draft was not available.");
            return TypedResults.Ok(draft);
        }),"DraftZevEngineeringRepair").Produces<ZevEngineeringRepairDraft>();
        Register(group.MapGet("/cycles",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            IConfiguration configuration,ZevEngineeringSettings settings,ZevEngineeringRepairModel repair,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            return TypedResults.Ok(new ZevCycleBoard(CyclesEnabled(configuration,settings,repair),
                await ZevEngineeringStore.ReadCyclesAsync(db,digest,ct),settings.SourceEnabled&&settings.DiagnosticsEnabled?repair.Provider:null));
        }),"ReadZevEngineeringCycles").Produces<ZevCycleBoard>();
        Register(group.MapPost("/cycles",async (ZevCycleEnqueue input,HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            IConfiguration configuration,ZevEngineeringSettings settings,ZevEngineeringRepairModel repair,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringCyclePolicy.Valid(input))throw Invalid();
            if(!CyclesEnabled(configuration,settings,repair))throw CycleDisabled();
            return TypedResults.Ok(await ZevEngineeringStore.EnqueueCycleAsync(db,digest,input,ct));
        }),"EnqueueZevEngineeringCycle").Produces<ZevEngineeringCycle>();
        Register(group.MapGet("/cycles/builds",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevEngineeringBuildVerifier verifier,ZevEngineeringBuildEncryptor encryptor,ZevEngineeringBuildIntakeSettings intake,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            return TypedResults.Ok(new ZevCycleBuildBoard(verifier.Available,await ZevEngineeringStore.ReadCycleBuildsAsync(db,digest,ct),
                verifier.Available&&encryptor.Available&&intake.Enabled,await ZevEngineeringStore.ReadBuildDispatchesAsync(db,digest,ct)));
        }),"ReadZevEngineeringBuilds").Produces<ZevCycleBuildBoard>();
        Register(group.MapPost("/cycles/builds",async (ZevCycleBuildCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevEngineeringBuildVerifier verifier,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!verifier.Available)throw new WebAdminException(409,"zev_build_evidence_disabled","The engineering build verifier is not configured.");
            var verified=verifier.Verify(input);
            if(verified is null)throw new WebAdminException(422,"zev_build_evidence_invalid","The runner signature or build evidence is invalid.");
            var cycle=(await ZevEngineeringStore.ReadCyclesAsync(db,digest,ct)).SingleOrDefault(c=>c.Id==verified.Payload.CycleId);
            if(cycle is null||!ZevEngineeringBuildPolicy.Matches(verified.Payload,cycle,DateTimeOffset.UtcNow))
                throw new WebAdminException(409,"zev_build_evidence_stale","The build evidence does not match the current repair job.");
            return TypedResults.Ok(await ZevEngineeringStore.RecordCycleBuildAsync(db,digest,verified,ct));
        }),"RecordZevEngineeringBuild").Produces<ZevCycleBuildResult>();
        Register(group.MapGet("/cycles/publications",async (HttpContext http,WebAdminConnections db,IWebAdminSecrets secrets,
            ZevEngineeringSettings settings,ZevEngineeringBuildVerifier verifier,ZevEngineeringPublicationDispatchSettings dispatch,
            ZevEngineeringFollowupService followup,ZevEngineeringBuildEncryptor encryptor,ZevEngineeringBuildIntakeSettings intake,
            IConfiguration configuration,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            var enabled=settings.PublicationEvidenceEnabled&&verifier.Available;
            return TypedResults.Ok(new ZevCyclePublicationBoard(enabled,
                await ZevEngineeringStore.ReadCyclePublicationsAsync(db,digest,ct),enabled&&dispatch.Enabled,
                await ZevEngineeringStore.ReadPublicationDispatchesAsync(db,digest,ct),followup.Available,
                FollowupBuildEnabled(configuration,followup,encryptor,intake)));
        }),"ReadZevEngineeringPublications").Produces<ZevCyclePublicationBoard>();
        Register(group.MapPost("/cycles/publications",async (ZevCyclePublicationCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevEngineeringSettings settings,ZevEngineeringBuildVerifier verifier,IZevEngineeringProvider provider,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringPublicationPolicy.Valid(input))throw Invalid();
            if(!settings.PublicationEvidenceEnabled||!verifier.Available)
                throw new WebAdminException(409,"zev_publication_disabled","Publication evidence verification is not configured.");
            var cycle=(await ZevEngineeringStore.ReadCyclesAsync(db,digest,ct)).SingleOrDefault(c=>c.Id==input.CycleId&&c.Revision==input.Revision);
            var build=(await ZevEngineeringStore.ReadCycleBuildsAsync(db,digest,ct)).SingleOrDefault(b=>b.CycleId==input.CycleId&&b.Revision==input.Revision);
            if(cycle is null||build is null||!verifier.Trusts(build.SignerSha256))throw Invalid();
            var target=new ZevPublicationTarget(cycle,build,input.DraftPullNumber);
            if(!ZevEngineeringPublicationPolicy.Valid(target))throw Invalid();
            var remote=await provider.VerifyPublicationAsync(target,ct);
            if(remote is null||!ZevEngineeringPublicationPolicy.Valid(remote,target))
                throw new WebAdminException(503,"zev_publication_unverified","The exact signed candidate draft could not be verified.");
            return TypedResults.Ok(await ZevEngineeringStore.RecordCyclePublicationAsync(db,digest,target,remote,ct));
        }),"RecordZevEngineeringPublication").Produces<ZevCyclePublicationResult>();
        Register(group.MapPost("/cycles/publication-approvals",async (ZevPublicationApprovalCommand input,HttpContext http,
            WebAdminConnections db,IWebAdminSecrets secrets,ZevEngineeringSettings settings,ZevEngineeringBuildVerifier verifier,
            ZevEngineeringPublicationDispatchSettings dispatch,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringPublicationDispatchPolicy.Valid(input))throw Invalid();
            if(!settings.PublicationEvidenceEnabled||!verifier.Available||dispatch.KeySha256 is not { } key)
                throw new WebAdminException(409,"zev_publication_dispatch_disabled","Automatic publication dispatch is not configured.");
            var build=(await ZevEngineeringStore.ReadCycleBuildsAsync(db,digest,ct)).SingleOrDefault(b=>b.CycleId==input.CycleId&&b.Revision==input.Revision);
            if(build is null||build.State!="profile_passed"||build.AttestationSha256!=input.AttestationSha256||!verifier.Trusts(build.SignerSha256))throw Invalid();
            return TypedResults.Ok(await ZevEngineeringStore.ApprovePublicationDispatchAsync(db,digest,input,key,ct));
        }),"ApproveZevEngineeringPublicationDispatch").Produces<ZevPublicationDispatchStatus>();
        Register(group.MapPost("/cycles/follow-up",async (ZevFollowupCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevEngineeringFollowupService followup,ZevEngineeringRepairModel repair,ZevEngineeringBuildEncryptor encryptor,
            ZevEngineeringBuildIntakeSettings intake,IConfiguration configuration,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringFollowupPolicy.Valid(input))throw Invalid();
            if(!followup.Available)throw new WebAdminException(409,"zev_followup_disabled","Follow-up repair drafting is not configured.");
            if(!repair.AcceptsProvider(http.Request.Headers))throw Invalid();
            if(input.AutoBuild&&!FollowupBuildEnabled(configuration,followup,encryptor,intake))
                throw new WebAdminException(409,"zev_followup_build_disabled","Follow-up build dispatch is not configured.");
            var cycle=(await ZevEngineeringStore.ReadCyclesAsync(db,digest,ct)).SingleOrDefault(c=>c.Id==input.CycleId&&c.Revision==input.Revision);
            var build=(await ZevEngineeringStore.ReadCycleBuildsAsync(db,digest,ct)).SingleOrDefault(b=>b.CycleId==input.CycleId&&b.Revision==input.Revision);
            var publication=(await ZevEngineeringStore.ReadCyclePublicationsAsync(db,digest,ct)).SingleOrDefault(p=>p.CycleId==input.CycleId&&p.Revision==input.Revision);
            if(cycle is null||build is null||publication is null||!followup.Trusts(build))throw Invalid();
            if(publication.Followup is { } prior&&ZevEngineeringFollowupPolicy.Matches(prior,input))
                return TypedResults.Ok(new ZevFollowupResult(prior,null,null));
            if(!ZevEngineeringFollowupPolicy.Eligible(input,cycle,build,publication,DateTimeOffset.UtcNow))throw Invalid();
            var claim=await ZevEngineeringStore.ClaimFollowupAsync(db,digest,input,ct);
            if(!claim.Claimed)return TypedResults.Ok(new ZevFollowupResult(claim.Status,null,null));
            async Task<bool> LiveAsync()
            {
                if(!followup.Available||!followup.Trusts(build))return false;
                var current=(await ZevEngineeringStore.ReadCyclesAsync(db,digest,ct)).SingleOrDefault(c=>c.Id==input.CycleId&&c.Revision==input.Revision);
                var latest=(await ZevEngineeringStore.ReadCyclePublicationsAsync(db,digest,ct)).SingleOrDefault(p=>p.CycleId==input.CycleId&&p.Revision==input.Revision);
                return current is not null&&latest is not null&&latest.Followup is {State:"reserved"} active&&
                    ZevEngineeringFollowupPolicy.Matches(active,input)&&
                    ZevEngineeringFollowupPolicy.Eligible(input,current,build,latest,DateTimeOffset.UtcNow);
            }
            var draft=await followup.ProposeAsync(input,cycle,build,publication,LiveAsync,ct,claim.Status.RequestedAt);
            var bundle=draft?.State=="proposal"?ZevEngineeringCyclePolicy.Bundle(draft):null;
            if(bundle is not null&&System.Text.Encoding.UTF8.GetByteCount(bundle)>32768){draft=null;bundle=null;}
            var hash=bundle is null?null:ZevEngineeringCyclePolicy.Digest(bundle);
            var encrypted=input.AutoBuild&&bundle is not null&&FollowupBuildEnabled(configuration,followup,encryptor,intake)?
                encryptor.Encrypt(input.RequestId,input.Revision,bundle,true):null;
            // Do not silently downgrade an explicitly requested automatic build.
            if(input.AutoBuild&&bundle is not null&&encrypted is null){draft=null;bundle=null;hash=null;}
            var finished=encrypted is null?await ZevEngineeringStore.FinishFollowupAsync(db,digest,input,draft?.State??"failed",hash,ct):
                await ZevEngineeringStore.FinishFollowupWithBuildAsync(db,digest,input,encrypted,ct);
            var accepted=finished.State=="proposal"&&hash is not null&&finished.BundleSha256==hash;
            return TypedResults.Ok(new ZevFollowupResult(finished,accepted?draft:null,accepted?bundle:null));
        }),"DraftZevEngineeringFollowup").Produces<ZevFollowupResult>();
        Register(group.MapPost("/cycles/control",async (ZevCycleControl input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,IConfiguration configuration,ZevEngineeringSettings settings,ZevEngineeringRepairModel repair,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringCyclePolicy.Valid(input))throw Invalid();
            if(input.Action=="retry"&&!CyclesEnabled(configuration,settings,repair))throw CycleDisabled();
            return TypedResults.Ok(await ZevEngineeringStore.ControlCycleAsync(db,digest,input,ct));
        }),"ControlZevEngineeringCycle").Produces<ZevEngineeringCycle>();
        Register(group.MapPost("/cycles/dispatch",async (ZevCycleDispatchCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,IConfiguration configuration,ZevEngineeringSettings settings,IZevEngineeringProvider provider,
            ZevEngineeringRepairModel repair,ZevEngineeringBuildEncryptor encryptor,ZevEngineeringBuildVerifier verifier,
            ZevEngineeringBuildIntakeSettings intake,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringCyclePolicy.Valid(input))throw Invalid();
            if(!CyclesEnabled(configuration,settings,repair))throw CycleDisabled();
            if(!repair.AcceptsProvider(http.Request.Headers))throw Invalid();
            if(input.AutoBuild&&(!encryptor.Available||!verifier.Available||!intake.Enabled))
                throw new WebAdminException(409,"zev_build_dispatch_disabled","Automatic build dispatch is not configured.");
            var claim=await ZevEngineeringStore.ClaimCycleAsync(db,digest,input,ct);
            if(!claim.Claimed||claim.Cycle is not { } reserved)
                return TypedResults.Ok(new ZevCycleDispatch(false,claim.Cycle,null,null));

            async Task<bool> LiveAsync()=>CyclesEnabled(configuration,settings,repair)&&
                ZevEngineeringCyclePolicy.Live(reserved,await ZevEngineeringStore.ReadCyclesAsync(db,digest,ct));
            async Task<ZevCycleDispatch> FinishAsync(string state,ZevEngineeringRepairDraft? draft=null,string? bundle=null)
            {
                var hash=bundle is null?null:ZevEngineeringCyclePolicy.Digest(bundle);
                var encrypted=input.AutoBuild&&bundle is not null?encryptor.Encrypt(reserved.Id,reserved.Revision+1,bundle):null;
                if(input.AutoBuild&&bundle is not null&&encrypted is null){state="failed";draft=null;bundle=null;hash=null;}
                var finished=encrypted is null?
                    await ZevEngineeringStore.FinishCycleAsync(db,digest,reserved,input.RequestId,state,hash,ct):
                    await ZevEngineeringStore.FinishCycleWithBuildAsync(db,digest,reserved,input.RequestId,encrypted,ct);
                // A cancellation, stale revision, lease expiry or denial cannot disclose a late draft.
                var accepted=finished.State=="awaiting_build"&&finished.Revision==reserved.Revision+1&&
                    hash is not null&&finished.BundleSha256==hash;
                return new(true,finished,accepted?draft:null,accepted?bundle:null);
            }

            var target=ZevEngineeringRepairPolicy.Resolve(await ZevEngineeringStore.ReadAsync(db,digest,ct),
                ZevEngineeringCyclePolicy.Source(reserved));
            if(target is null||target!=ZevEngineeringCyclePolicy.Target(reserved)||!await LiveAsync())
                return TypedResults.Ok(await FinishAsync("failed"));
            var evidence=await provider.ReadRepairEvidenceAsync(target,reserved.PullNumber,ct);
            if(evidence is null||!ZevEngineeringRepairPolicy.Valid(evidence,target)||!await LiveAsync())
                return TypedResults.Ok(await FinishAsync("failed"));
            async Task<bool> Current()=>await LiveAsync()&&
                await provider.IsRepairEvidenceCurrentAsync(target,evidence,reserved.PullNumber,ct)&&await LiveAsync();
            var draft=await repair.ProposeCurrentAsync(target,evidence,Current,ct,reserved.LeaseUntil);
            if(draft is null||!ZevEngineeringRepairPolicy.Valid(draft,target,evidence)||!await LiveAsync())
                return TypedResults.Ok(await FinishAsync("failed"));
            if(draft.State=="inconclusive")return TypedResults.Ok(await FinishAsync("inconclusive"));
            var bundle=ZevEngineeringCyclePolicy.Bundle(draft);
            if(System.Text.Encoding.UTF8.GetByteCount(bundle)>32768)return TypedResults.Ok(await FinishAsync("failed"));
            return TypedResults.Ok(await FinishAsync("awaiting_build",draft,bundle));
        }),"DispatchZevEngineeringCycle").Produces<ZevCycleDispatch>();
        Register(group.MapPost("/diagnose",async (ZevEngineeringDiagnosticCommand input,HttpContext http,WebAdminConnections db,
            IWebAdminSecrets secrets,ZevEngineeringSettings settings,IZevEngineeringProvider provider,ZevEngineeringAnalysisModel analysis,CancellationToken ct)=>{
            var digest=Require(http,secrets);
            if(!ZevEngineeringPolicy.Valid(input))throw Invalid();
            if(!settings.DiagnosticsEnabled)throw new WebAdminException(409,"zev_diagnostics_disabled","CI diagnostics are not enabled on this host.");
            if(input.AiReview&&!analysis.Available)throw new WebAdminException(409,"zev_analysis_disabled","AI diagnostic review is not enabled on this host.");
            var target=ZevEngineeringPolicy.ResolveDiagnostic(await ZevEngineeringStore.ReadAsync(db,digest,ct),input);
            if(target is null)throw Invalid();
            var diagnostic=await provider.DiagnoseAsync(target,ct);
            if(ZevEngineeringPolicy.ResolveDiagnostic(await ZevEngineeringStore.ReadAsync(db,digest,ct),input)!=target)throw Invalid();
            if(diagnostic is null||!ZevEngineeringPolicy.Valid(diagnostic,target))
                throw new WebAdminException(503,"zev_diagnostics_unavailable","The check could not be tied to a verified GitHub Actions job or the preview budget was reached.");
            if(input.AiReview&&ZevEngineeringPolicy.AnalysisCandidates(diagnostic.ErrorCodes).Count>=2)
            {
                var choice=await analysis.PrioritizeAsync(diagnostic.ErrorCodes,diagnostic.Conclusion,diagnostic.FailedSteps.Count,ct);
                diagnostic=choice switch
                {
                    null=>diagnostic with{AnalysisMode="ai_unavailable"},
                    "none"=>diagnostic with{AnalysisMode="ai_inconclusive"},
                    _=>diagnostic with{AnalysisMode="ai_prioritized",PriorityCode=choice}
                };
                if(ZevEngineeringPolicy.ResolveDiagnostic(await ZevEngineeringStore.ReadAsync(db,digest,ct),input)!=target)throw Invalid();
                if(!ZevEngineeringPolicy.Valid(diagnostic,target))
                    throw new WebAdminException(503,"zev_diagnostics_unavailable","The diagnostic review could not be validated.");
            }
            return TypedResults.Ok(diagnostic);
        }),"DiagnoseZevEngineering").Produces<ZevEngineeringDiagnostic>();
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

    private static bool FollowupBuildEnabled(IConfiguration config,ZevEngineeringFollowupService followup,
        ZevEngineeringBuildEncryptor encryptor,ZevEngineeringBuildIntakeSettings intake)=>followup.Available&&encryptor.Available&&intake.Enabled&&
        string.Equals(config["Zev:Engineering:FollowupBuildEnabled"],"true",StringComparison.OrdinalIgnoreCase);

    private static bool CyclesEnabled(IConfiguration configuration,ZevEngineeringSettings settings,ZevEngineeringRepairModel repair)=>
        settings.SourceEnabled&&settings.DiagnosticsEnabled&&repair.Available&&string.Equals(configuration["Zev:Engineering:CyclesEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    private static WebAdminException CycleDisabled()=>new(409,"zev_cycles_disabled","The engineering repair queue is not enabled on this host.");

    private static WebAdminException Invalid()=>new(422,"zev_invalid","Check the ZEV engineering request.");
}
