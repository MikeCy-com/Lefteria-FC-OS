using System.Text;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.TrainingHub;

// Internal server-side contract. The client must never supply authority,
// a verified summary, an identity, or a server timestamp.
public sealed record PassingSubmissionTarget(Guid AssignmentId, Guid UnitVersionId, Guid RunId);
public sealed record PassingSubmissionReceipt(Guid RunId, int RuleVersion, int Ticks,
    int Opportunities, int Received, int Intercepted, int DecisionPoints, int ExecutionPoints,
    DateTimeOffset CompletedAt);

public interface IPassingResultStore
{
    Task<PassingRunAuthority> ReadAuthorityAsync(MobileSession actor, PassingSubmissionTarget target,
        CancellationToken ct);
    // Persistence must reauthorize actor and exact scenario atomically before closure.
    Task<PassingSubmissionReceipt> RecordAsync(MobileSession actor, PassingSubmissionTarget target,
        VerifiedPassingReplay verified, CancellationToken ct);
}

public sealed record PassingSubmissionOutcome(PassingSubmissionReceipt Receipt, VerifiedPassingReplay Verified);

public sealed class PassingResultSubmission(IPassingResultStore store, TimeProvider clock)
{
    public async Task<PassingSubmissionOutcome> SubmitAsync(MobileSession actor, PassingSubmissionTarget target,
        string commandsJson, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(target);
        var now = clock.GetUtcNow();
        if (actor.Role is not (MobileRole.Player or MobileRole.Fan) || actor.TrainingGeneration <= 0 ||
            actor.DeviceSessionId == Guid.Empty || actor.IdentityId == Guid.Empty ||
            string.IsNullOrWhiteSpace(actor.NormalizedPhone) || actor.ExpiresAt <= now)
            throw new UnauthorizedAccessException("Football IQ access denied.");
        if (target.AssignmentId == Guid.Empty || target.UnitVersionId == Guid.Empty || target.RunId == Guid.Empty ||
            string.IsNullOrEmpty(commandsJson) || commandsJson.Length > PassingReplayVerifier.MaxCommandBytes ||
            Encoding.UTF8.GetByteCount(commandsJson) > PassingReplayVerifier.MaxCommandBytes)
            throw new ArgumentException("Invalid Football IQ submission.");
        ct.ThrowIfCancellationRequested();
        var authority = await store.ReadAuthorityAsync(actor, target, ct);
        now = clock.GetUtcNow();
        if (authority.RunId != target.RunId || actor.ExpiresAt <= now || authority.ExpiresAt > actor.ExpiresAt)
            throw new UnauthorizedAccessException("Football IQ access denied.");
        var verified = PassingReplayVerifier.Verify(authority, commandsJson, now);
        ct.ThrowIfCancellationRequested();
        var receipt = await store.RecordAsync(actor, target, verified, ct);
        if (receipt.RunId != verified.RunId || receipt.RuleVersion != verified.RuleVersion ||
            receipt.Ticks != verified.Ticks || receipt.Opportunities != verified.Opportunities ||
            receipt.Received != verified.Received || receipt.Intercepted != verified.Intercepted ||
            receipt.DecisionPoints != verified.DecisionPoints || receipt.ExecutionPoints != verified.ExecutionPoints ||
            receipt.CompletedAt < authority.IssuedAt || receipt.CompletedAt >= authority.ExpiresAt)
            throw new InvalidOperationException("Football IQ result confirmation mismatch.");
        return new(receipt, verified);
    }
}
