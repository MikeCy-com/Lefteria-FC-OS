using System.Globalization;
using System.Security.Cryptography;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.WebAdmin;

public sealed record AdminSmsPendingLogin(string ChallengeToken)
{
    public override string ToString() => "Administrator SMS challenge (redacted)";
}

public sealed record AdminSmsVerifiedLogin(string SessionToken)
{
    public override string ToString() => "Administrator SMS session (redacted)";
}

public interface IWebAdminSmsChallengeStore
{
    // The destination is selected from the independently approved account
    // enrollment under database locks, never from an HTTP request.
    Task<PhoneNumber?> IssueAsync(WebAdminCredential passwordVerifiedAccount, string challengeDigest,
        string codeDigest, string credentialDigest, string clientDigest, int lifetimeDays, CancellationToken cancellationToken);
    Task<bool> MarkDeliveredAsync(string challengeDigest, CancellationToken cancellationToken);
    // Must atomically consume the challenge, insert the normal web session
    // and record SMS session assurance. Never return a reusable OTP grant.
    Task<bool> CompleteAsync(string challengeDigest, string codeDigest, string clientDigest,
        Guid sessionId, string sessionTokenDigest, CancellationToken cancellationToken);
}

/// <summary>Unexposed foundation for the password-then-SMS flow. Only the
/// web-admin login service may initiate it after verifying the password.
/// Uses the existing Twilio sender; mobile OTP tables and keys stay separate.</summary>
public sealed class WebAdminSmsSecondFactor(IWebAdminSmsChallengeStore store, IWebAdminSecrets secrets, ISmsSender sms)
{
    public static bool RequiresRole(string? role) => role is "super_admin" or "manager" or "accountant";

    public async Task<AdminSmsPendingLogin> BeginAfterPasswordAsync(WebAdminCredential account, string client,
        TimeSpan lifetime, CancellationToken cancellationToken)
    {
        if (!RequiresRole(account.Role) || !account.IsActive || account.InvitePending || account.Otp2faEnabled ||
            account.PasswordHash is not { Length: > 0 } hash)
            throw Unavailable();
        // Preserve current remember-duration choices in this foundation.
        if (lifetime != TimeSpan.FromDays(1) && lifetime != TimeSpan.FromDays(30) &&
            lifetime != TimeSpan.FromDays(60) && lifetime != TimeSpan.FromDays(90))
            throw new WebAdminException(422, "invalid_remember_days", "Choose an allowed session duration.");

        var challenge = secrets.NewToken();
        var digest = secrets.TokenDigest(challenge);
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var phone = await store.IssueAsync(account, digest, CodeDigest(digest, code),
            secrets.CredentialDigest(hash), ClientDigest(client), (int)lifetime.TotalDays, cancellationToken);
        if (phone is null) throw Unavailable();

        bool accepted;
        try
        {
            // No mobile role-specific override; use the configured Twilio sender.
            accepted = await sms.SendOtpAsync(phone, code, null, cancellationToken);
        }
        catch (HttpRequestException) { throw Unavailable(); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw Unavailable(); }

        if (!accepted || !await store.MarkDeliveredAsync(digest, cancellationToken))
            throw Unavailable();
        // Never return the raw code, destination, credentials or a session.
        return new(challenge);
    }

    public async Task<AdminSmsVerifiedLogin> CompleteAsync(string? challenge, string? code, string client,
        CancellationToken cancellationToken)
    {
        if (!secrets.IsToken(challenge) || code is not { Length: 6 } || code.Any(c => c is < '0' or > '9'))
            throw Invalid();
        var digest = secrets.TokenDigest(challenge!);
        var session = secrets.NewToken();
        if (!await store.CompleteAsync(digest, CodeDigest(digest, code), ClientDigest(client),
                Guid.NewGuid(), secrets.TokenDigest(session), cancellationToken))
            throw Invalid();
        return new(session);
    }

    private string CodeDigest(string challengeDigest, string code) =>
        secrets.Fingerprint("admin-sms-code-v1", challengeDigest + "\n" + code);

    private string ClientDigest(string client) => secrets.Fingerprint("admin-sms-client-v1", client);

    private static WebAdminException Unavailable() =>
        new(503, "admin_sms_unavailable", "SMS verification is temporarily unavailable. Contact the club if needed.");

    private static WebAdminException Invalid() =>
        new(401, "admin_sms_invalid", "Invalid or expired verification code.");
}
