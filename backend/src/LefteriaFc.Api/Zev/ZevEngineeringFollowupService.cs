using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

/// <summary>One owner-approved, evidence-bound model proposal. Uses only the
/// existing read-only provider and configured repair model. No tools or writes.</summary>
public sealed class ZevEngineeringFollowupService(IConfiguration config,ZevEngineeringSettings settings,
    ZevEngineeringRepairModel model,ZevEngineeringBuildVerifier verifier,IHttpClientFactory clients)
{
    public bool Available=>settings.SourceEnabled&&settings.DiagnosticsEnabled&&settings.PublicationEvidenceEnabled&&verifier.Available&&model.Available&&
        string.Equals(config["Zev:Engineering:FollowupEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    public bool Trusts(ZevCycleBuildResult build)=>verifier.Trusts(build.SignerSha256);

    public async Task<ZevEngineeringRepairDraft?> ProposeAsync(ZevFollowupCommand command,ZevEngineeringCycle cycle,
        ZevCycleBuildResult build,ZevCyclePublicationResult publication,Func<Task<bool>> live,CancellationToken ct,
        DateTimeOffset reservedAt)
    {
        if(!Available||settings.Token is not { } token||!Trusts(build)||
            !ZevEngineeringFollowupPolicy.Eligible(command,cycle,build,publication,DateTimeOffset.UtcNow))return null;
        var target=new ZevPublicationTarget(cycle,build,publication.DraftPullNumber);
        var failure=publication.CiObservation!.FailureTarget!;
        var repairTarget=failure.RepairTarget(publication.DraftHeadSha);
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            var budget=model.Provider=="local"
                ?ZevEngineeringRepairModel.LocalLeaseBudget(reservedAt.AddSeconds(90),DateTimeOffset.UtcNow)
                :TimeSpan.FromSeconds(45);
            if(budget<=TimeSpan.Zero)return null;
            timeout.CancelAfter(budget);
            using var client=clients.CreateClient("zev-engineering");
            if(!await live())return null;
            var pin=await ZevEngineeringFailureEvidence.PinAsync(client,token,repairTarget.HeadSha,repairTarget.CheckId,publication.DraftPullNumber,timeout.Token);
            if(pin is null)return null;
            async Task<bool> RemoteCurrent()
            {
                var remote=await ZevEngineeringProvider.VerifyPublicationCoreAsync(client,token,target,timeout.Token);
                return remote is not null&&ZevEngineeringPublicationPolicy.Matches(publication,target,remote)&&
                    await ZevEngineeringFailureEvidence.IsCurrentAsync(client,token,pin,timeout.Token);
            }
            if(!await live()||!await ZevEngineeringFailureEvidence.IsCurrentAsync(client,token,pin,timeout.Token))return null;
            var evidence=await ZevEngineeringProvider.ReadRepairEvidenceCoreAsync(client,token,repairTarget,pin,timeout.Token);
            if(evidence is null||!ZevEngineeringRepairPolicy.Valid(evidence,repairTarget)||
                !evidence.ErrorCodes.Contains(failure.ErrorCode,StringComparer.Ordinal)||!await live())return null;
            async Task<bool> Current()=>Available&&await live()&&await RemoteCurrent()&&await live();
            var draft=await model.ProposeCurrentAsync(repairTarget,evidence,Current,timeout.Token);
            if(draft is null||!ZevEngineeringRepairPolicy.Valid(draft,repairTarget,evidence)||
                !await live())return null;
            return draft;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;}
    }
}
