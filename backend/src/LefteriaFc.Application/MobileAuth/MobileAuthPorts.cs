using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;

namespace LefteriaFc.Application.MobileAuth;

public enum MobileAuthThrottleScope { OtpRequest, OtpVerify, LegacyExchange, FamilyInvitation, FamilyInvitationTarget, FootVersHandoff }

public sealed record AuthThrottleDecision(bool IsAllowed, int? RetryAfterSeconds = null);

public interface IAuthThrottle
{
    Task<AuthThrottleDecision> TryAcquireAsync(MobileAuthThrottleScope scope, string clientKey,
        DateTimeOffset now, CancellationToken cancellationToken);
}

public interface ISmsSender
{
    // The code exists only transiently for delivery. Adapters must not log it.
    Task<bool> SendOtpAsync(PhoneNumber phone, string code, MobileRole? detectedRole,
        CancellationToken cancellationToken);
}

public interface IOtpProtector
{
    string CreateSixDigitCode();
    byte[] ComputeDigest(Guid challengeId, PhoneNumber phone, string code);
    byte[] ComputeFootVersDigest(Guid challengeId, PhoneNumber phone, string code) =>
        throw new InvalidOperationException("FootVers OTP is not configured.");
}

public interface IMobileTokenIssuer
{
    // Sign the supplied session without changing its device ID or exact expiration.
    string Issue(MobileSession session);
}

public sealed record ManagementOrganizationGrant(Guid AdminAccountId, bool IsActive,
    IReadOnlyList<string> OrganizationIds, string? ActiveOrganizationId);

// A trusted repository snapshot, never an HTTP request. Management requires an
// explicit admin FK; legacy alias IDs or the first matching phone are not grants.
public sealed record MobileIdentityProfile(
    Guid Id,
    PhoneNumber Phone,
    MobileRole Role,
    string Name,
    bool IsActive,
    string? LinkedPlayerId,
    IReadOnlyList<string> LinkedPlayerIds,
    string? TeamId,
    IReadOnlyList<string> AcademyGroupIds,
    string? AvatarUrl,
    string Platform,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastLogin,
    ManagementOrganizationGrant? Management = null,
    string? FavoriteTeam = null,
    string? FirstName = null,
    string? LastName = null,
    DateOnly? Birthday = null,
    string? FavouritePlayerId = null,
    IReadOnlyDictionary<string, bool>? NotificationPreferences = null,
    string? Email = null,
    DateTimeOffset? UpdatedAt = null);

public sealed record PendingFanRegistration(string FirstName, string LastName, DateOnly Birthday, Guid? EvidenceId = null)
{
    public string FullName => FirstName + " " + LastName;
    public override string ToString() => "Protected pending fan registration";
}

public sealed record LegacyFanRegistrationEvidence(bool IsActive, PendingFanRegistration Registration)
{
    public override string ToString() => "Protected legacy fan registration evidence";
}

public sealed record OtpChallengeSnapshot(Guid Id, PhoneNumber Phone, byte[] CodeDigest,
    DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, int VerificationCalls,
    bool IsConsumed, PendingFanRegistration? PendingFan = null);

public sealed record AuthAuditEntry(string Action, string Outcome, DateTimeOffset OccurredAt,
    Guid? IdentityId = null, Guid? DeviceSessionId = null, Guid? ChallengeId = null,
    string? ReasonCode = null);

public sealed record OrganizationSelectionSnapshot(MobileIdentityProfile? Identity,
    OrganizationScope Scope);

public interface IMobileAuthRepository
{
    Task<bool> FootVersRegistrationEnabledAsync(CancellationToken cancellationToken) => Task.FromResult(false);
    Task<LegacyFanRegistrationEvidence?> GetLegacyFanRegistrationAsync(PhoneNumber phone, CancellationToken cancellationToken) =>
        Task.FromResult<LegacyFanRegistrationEvidence?>(null);
    Task<MobileAvatarContent?> GetPublicAvatarAsync(string fileName, CancellationToken cancellationToken);
    Task<IMobileAuthTransaction> BeginTransactionAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<MobileIdentityProfile>> GetIdentityProfilesAsync(PhoneNumber phone,
        CancellationToken cancellationToken);
    Task<MobileIdentityProfile?> GetIdentityProfileAsync(Guid identityId,
        CancellationToken cancellationToken);

    // Replace by normalized full phone and append audit atomically. Never store a raw code.
    Task IssueOrReplaceChallengeAsync(OtpChallengeSnapshot challenge, AuthAuditEntry audit,
        CancellationToken cancellationToken);

    // A failed older delivery must never delete a newer replacement challenge.
    Task DeleteChallengeIfMatchesAsync(PhoneNumber phone, Guid challengeId, AuthAuditEntry audit,
        CancellationToken cancellationToken);

    // In one DB transaction, re-read identity/admin status and organization grants,
    // validate with OrganizationScope.Select, persist only a Selected result, and
    // append mobile.organization.select audit on success in the same transaction.
    // Lock the relevant identity/admin/grant state so revocation cannot race the write.
    Task<OrganizationSelectionSnapshot> SelectOrganizationAsync(Guid identityId,
        string normalizedPhone, string? requestedOrganizationId, DateTimeOffset now,
        CancellationToken cancellationToken);
}

public interface IMobileAuthTransaction : IAsyncDisposable
{
    Task<bool> FootVersRegistrationEnabledAsync(CancellationToken cancellationToken) => Task.FromResult(false);
    // Exact imported mobile subject mapping only; no same-phone/native fallback.
    Task<Guid?> ResolveLegacyMobileSubjectAsync(string legacySubject,CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(null);
    Task<LegacyFanRegistrationEvidence?> GetLegacyFanRegistrationAsync(PhoneNumber phone, CancellationToken cancellationToken) =>
        Task.FromResult<LegacyFanRegistrationEvidence?>(null);
    // Lock this phone's current challenge (FOR UPDATE) until commit/disposal.
    Task<OtpChallengeSnapshot?> LockChallengeAsync(PhoneNumber phone,
        CancellationToken cancellationToken);

    // Return current status and explicit relational role grants. Lock relevant
    // records for workflows that may issue a session. Include inactive identities.
    Task<IReadOnlyList<MobileIdentityProfile>> LoadIdentityProfilesForUpdateAsync(PhoneNumber phone,
        CancellationToken cancellationToken);

    // Read-only eligibility based on currently valid issued guardian phone
    // permission. It never verifies a phone or grants a session by itself.
    Task<bool> HasCurrentGuardianPhoneGrantAsync(PhoneNumber phone,
        CancellationToken cancellationToken) => Task.FromResult(false);

    // Eligibility never creates access: the OTP must be issued after a
    // separately attested human proof and the Parent account must not be disabled.
    Task<bool> HasPendingAcademyGuardianProofAsync(PhoneNumber phone, Guid challengeId,
        CancellationToken cancellationToken) => Task.FromResult(false);

    // Only called after the challenge's OTP HMAC has been successfully
    // compared. SQL independently checks the same digest and reviewed case,
    // recording an immutable, exact-child claim inside this transaction.
    Task<int> ConfirmAcademyGuardianOtpAsync(PhoneNumber phone, Guid challengeId,
        byte[] verifiedDigest, CancellationToken cancellationToken) => Task.FromResult(0);

    // Must be called ONLY after a successful OTP comparison and inside its
    // locked transaction. Does not reactivate disabled Parent identities.
    Task<MobileIdentityProfile> EnsureGrantedParentIdentityAsync(PhoneNumber phone,
        string platform, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Direct guardian phone login not configured.");


    // Called only after a successful OTP comparison. Neither operation may reactivate
    // a disabled existing fan. Ensure preserves an existing fan's name/preferences.
    // Writes must be visible to subsequent transaction reads (flush without commit,
    // or merge tracked additions into snapshots).
    Task<MobileIdentityProfile> UpsertVerifiedFanAsync(PhoneNumber phone,
        PendingFanRegistration registration, string platform, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<MobileIdentityProfile> EnsureNeutralFanIdentityAsync(PhoneNumber phone,
        string neutralDisplayName, string platform, DateTimeOffset now,
        CancellationToken cancellationToken);

    Task<MobileIdentityProfile> UpdateLastLoginAsync(Guid identityId, string platform,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<MobileIdentityProfile> UpdateFavoriteTeamAsync(Guid identityId, string? favoriteTeam,
        CancellationToken cancellationToken);
    Task<MobileIdentityProfile> UpdateProfileAsync(Guid identityId, MobileProfileUpdate update,
        CancellationToken cancellationToken);
    Task UpdateAvatarAsync(Guid identityId, string fileName, SanitizedMobileAvatar avatar,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task SaveChallengeProgressAsync(Guid challengeId, int verificationCalls, bool isConsumed,
        CancellationToken cancellationToken);
    // Older/non-production repository adapters may omit Training Hub registration;
    // a generation of zero never authorizes a Training Hub operation.
    Task<long> RegisterTrainingSessionAsync(MobileSession session, Guid challengeId, byte[] verifiedDigest,
        CancellationToken cancellationToken) => Task.FromResult(0L);
    Task<long> RotateTrainingSessionAsync(MobileSession current, MobileSession target,
        CancellationToken cancellationToken) => throw new InvalidOperationException("Training session rotation unavailable.");
    Task AssertTrainingSessionAsync(MobileSession session, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Training session verification unavailable.");
    Task RevokeTrainingSessionAsync(MobileSession session, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Training session revocation unavailable.");
    Task AppendAuditAsync(AuthAuditEntry audit, CancellationToken cancellationToken);
    Task CommitAsync(CancellationToken cancellationToken);
}
