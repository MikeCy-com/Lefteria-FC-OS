using System.Security.Cryptography;

namespace LefteriaFc.Application.Marketing;

/// <summary>A private, already committed single-use reservation, never a browser DTO.
/// The store must bind the job to its current approved content and account revision,
/// check current approval authority and provider entitlement, and commit before returning.
/// An unfinished reservation must never become eligible for automatic redispatch.</summary>
public sealed class FacebookDispatchClaim(Guid jobId,Guid attemptId,string organizationId,string pageId,
    string credentialEnvelope,string caption,DateTimeOffset plannedAt)
{
    public Guid JobId {get;}=jobId;
    public Guid AttemptId {get;}=attemptId;
    public string OrganizationId {get;}=organizationId;
    public string PageId {get;}=pageId;
    public string CredentialEnvelope {get;}=credentialEnvelope;
    public string Caption {get;}=caption;
    public DateTimeOffset PlannedAt {get;}=plannedAt;
    public override string ToString()=>"Private Facebook dispatch claim";
}

public interface IFacebookDispatchStore
{
    // Null means no eligible job. Must atomically reserve exactly once, check
    // current scope/approval/account, and never retry a claimed or unknown job.
    Task<FacebookDispatchClaim?> TryClaimNextAsync(CancellationToken ct);
    // Compare-and-set exact attempt; no raw provider response or credential.
    Task<bool> CompleteAsync(Guid jobId,Guid attemptId,FacebookScheduleResult result,CancellationToken ct);
}

public enum FacebookDispatchCycle { Disabled, Idle, Rejected, Scheduled, ReconciliationRequired }

/// <summary>One bounded dispatch cycle. No hosted service or production registration.
/// The default is disabled; a real durable store and explicit release approval
/// are prerequisites. Provider acceptance is not evidence of publication.</summary>
public sealed class FacebookDispatchCycleRunner(IFacebookDispatchStore store,SocialCredentialVault vault,
    FacebookPagePublisher publisher,bool enabled=false)
{
    public async Task<FacebookDispatchCycle> RunOnceAsync(CancellationToken ct=default)
    {
        if(!enabled)return FacebookDispatchCycle.Disabled;
        ct.ThrowIfCancellationRequested();
        var claim=await store.TryClaimNextAsync(ct);
        if(claim is null)return FacebookDispatchCycle.Idle;
        // A store violation must not be sent upstream. Never substitute IDs.
        if(claim.JobId==Guid.Empty||claim.AttemptId==Guid.Empty)
            return FacebookDispatchCycle.ReconciliationRequired;
        FacebookScheduleResult result;
        string? token=null;
        try
        {
            token=vault.Open(claim.OrganizationId,"facebook",claim.PageId,claim.CredentialEnvelope);
        }
        catch(CryptographicException){}
        catch(ArgumentException){}
        if(token is null)
            result=new(SocialDeliveryState.Rejected,null,"credential_unavailable");
        else
        {
            try
            {
                result=await publisher.ScheduleTextAsync(claim.PageId,token,claim.Caption,claim.PlannedAt,ct);
            }
            catch(OperationCanceledException)
            {
                // A claim is already durable: uncertainty must never be retried.
                result=new(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");
            }
            catch(HttpRequestException)
            {
                result=new(SocialDeliveryState.OutcomeUnknown,null,"reconcile_required");
            }
        }
        // Shutdown must not silently discard the known outcome. Use a short
        // independent completion budget; a failed write leaves the reservation
        // in reconciliation, not eligible for automatic dispatch again.
        using var completion=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            if(!await store.CompleteAsync(claim.JobId,claim.AttemptId,result,completion.Token))
                return FacebookDispatchCycle.ReconciliationRequired;
        }
        catch(Exception)
        {
            // Do not surface DB/credential/provider exception details to logs.
            // The durable attempt remains unresolved, never reset here.
            return FacebookDispatchCycle.ReconciliationRequired;
        }
        return result.State switch
        {
            SocialDeliveryState.Accepted=>FacebookDispatchCycle.Scheduled,
            SocialDeliveryState.Rejected=>FacebookDispatchCycle.Rejected,
            _=>FacebookDispatchCycle.ReconciliationRequired
        };
    }
}
