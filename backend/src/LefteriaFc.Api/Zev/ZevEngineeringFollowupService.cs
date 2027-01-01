using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

/// <summary>One owner-approved, evidence-bound model proposal. Uses only the
/// existing read-only provider and economy drafting model; no tools or writes.</summary>
public sealed class ZevEngineeringFollowupService(IConfiguration config,ZevEngineeringSettings settings,
    ZevEngineeringRepairModel model,ZevEngineeringBuildVerifier verifier,IHttpClientFactory clients)
{
    public bool Available=>settings.SourceEnabled&&settings.PublicationEvidenceEnabled&&verifier.Available&&model.Available&&
        string.Equals(config["Zev:Engineering:FollowupEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    public bool Trusts(ZevCycleBuildResult build)=>verifier.Trusts(build.SignerSha256);

    public async Task<ZevEngineeringRepairDraft?> ProposeAsync(ZevFollowupCommand command,ZevEngineeringCycle cycle,
        ZevCycleBuildResult build,ZevCyclePublicationResult publication,Func<Task<bool>> live,CancellationToken ct)
    {
        if(!Available||settings.Token is not { } token||!Trusts(build)||
            !ZevEngineeringFollowupPolicy.Eligible(command,cycle,build,publication,DateTimeOffset.UtcNow))return null;
        var target=new ZevPublicationTarget(cycle,build,publication.DraftPullNumber);
        var failure=publication.CiObservation!.FailureTarget!;
        var repairTarget=failure.RepairTarget(publication.DraftHeadSha);
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            using var client=clients.CreateClient("zev-engineering");
            async Task<bool> RemoteCurrent()
            {
                var remote=await ZevEngineeringProvider.VerifyPublicationCoreAsync(client,token,target,timeout.Token);
                return remote is not null&&ZevEngineeringPublicationPolicy.Matches(publication,target,remote)&&
                    await ZevEngineeringProvider.IsCurrentFollowupFailureAsync(client,token,repairTarget,timeout.Token);
            }
            if(!await live()||!await RemoteCurrent())return null;
            var evidence=await ZevEngineeringProvider.ReadRepairEvidenceCoreAsync(client,token,repairTarget,timeout.Token);
            if(evidence is null||!ZevEngineeringRepairPolicy.Valid(evidence,repairTarget)||
                !evidence.ErrorCodes.Contains(failure.ErrorCode,StringComparer.Ordinal)||!await live())return null;
            var draft=await model.ProposeAsync(repairTarget,evidence,timeout.Token);
            if(draft is null||!ZevEngineeringRepairPolicy.Valid(draft,repairTarget,evidence)||
                !await live()||!await RemoteCurrent()||!await live())return null;
            return draft;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(Exception){return null;}
    }
}
