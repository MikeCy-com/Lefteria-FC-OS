using System.Globalization;
using System.Security.Cryptography;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.WebAdmin;

public sealed record AdminSmsPendingLogin(string ChallengeToken) : WebAdminLoginOutcome
{
    public override string ToString() => "Administrator SMS challenge (redacted)";
}

public sealed record AdminSmsVerifiedLogin(string SessionToken)
{
    public override string ToString() => "Administrator SMS session (redacted)";
}

public sealed record AdminSmsSetting(bool Enabled, bool PhoneApproved);

public enum AdminSmsPurpose { Login, Enable, Disable }

public interface IWebAdminSmsChallengeStore
{
    Task<AdminSmsSetting?> ReadOwnSettingAsync(string authorizingSessionDigest, CancellationToken cancellationToken);
    // The independently approved account enrollment supplies the destination.
    Task<PhoneNumber?> IssueAsync(WebAdminCredential passwordVerifiedAccount, string challengeDigest,
        string codeDigest, string credentialDigest, string clientDigest, int lifetimeDays,
        AdminSmsPurpose purpose, string? authorizingSessionDigest, CancellationToken cancellationToken);
    Task<bool> MarkDeliveredAsync(string challengeDigest, CancellationToken cancellationToken);
    Task<bool> CompleteAsync(string challengeDigest, string codeDigest, string clientDigest,
        AdminSmsPurpose purpose, Guid? sessionId, string? sessionTokenDigest, string? authorizingSessionDigest,
        CancellationToken cancellationToken);
}

/// <summary>Optional SMS factor for all existing staff roles. No role requires
/// activation by default. Once enabled, the server must enforce it on login.</summary>
public sealed class WebAdminSmsSecondFactor(IWebAdminSmsChallengeStore store, IWebAdminSecrets secrets, ISmsSender sms)
{
    public static bool EligibleRole(string? role) => AdminPermissions.IsKnownRole(role);

    public async Task<AdminSmsSetting> ReadOwnSettingAsync(string cookie, CancellationToken cancellationToken)
    {
        if (!secrets.IsToken(cookie)) throw Invalid();
        return await store.ReadOwnSettingAsync(secrets.TokenDigest(cookie), cancellationToken) ?? throw Invalid();
    }

    public Task<AdminSmsPendingLogin> BeginAfterPasswordAsync(WebAdminCredential account, string client,
        TimeSpan lifetime, CancellationToken cancellationToken) =>
        BeginAsync(account, client, lifetime, AdminSmsPurpose.Login, null, cancellationToken);

    public Task<AdminSmsPendingLogin> BeginSettingChangeAsync(WebAdminCredential account, string client,
        string authorizingCookie, bool enabled, CancellationToken cancellationToken)
    {
        if (!secrets.IsToken(authorizingCookie)) throw Invalid();
        return BeginAsync(account, client, TimeSpan.FromDays(1), enabled ? AdminSmsPurpose.Enable : AdminSmsPurpose.Disable,
            secrets.TokenDigest(authorizingCookie), cancellationToken);
    }

    private async Task<AdminSmsPendingLogin> BeginAsync(WebAdminCredential account, string client,
        TimeSpan lifetime, AdminSmsPurpose purpose, string? authorizingSessionDigest, CancellationToken cancellationToken)
    {
        if (!EligibleRole(account.Role) || !account.IsActive || account.InvitePending || account.Otp2faEnabled ||
            account.PasswordHash is not { Length: > 0 } hash)
            throw Unavailable();
        if (lifetime != TimeSpan.FromDays(1) && lifetime != TimeSpan.FromDays(30) &&
            lifetime != TimeSpan.FromDays(60) && lifetime != TimeSpan.FromDays(90))
            throw new WebAdminException(422, "invalid_remember_days", "Choose an allowed session duration.");

        var challenge = secrets.NewToken();
        var digest = secrets.TokenDigest(challenge);
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var phone = await store.IssueAsync(account, digest, CodeDigest(digest, code),
            secrets.CredentialDigest(hash), ClientDigest(client), (int)lifetime.TotalDays, purpose,
            authorizingSessionDigest, cancellationToken);
        if (phone is null) throw Unavailable();

        bool accepted;
        try { accepted = await sms.SendOtpAsync(phone, code, null, cancellationToken); }
        catch (HttpRequestException) { throw Unavailable(); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw Unavailable(); }

        if (!accepted || !await store.MarkDeliveredAsync(digest, cancellationToken))
            throw Unavailable();
        return new(challenge);
    }

    public async Task<AdminSmsVerifiedLogin> CompleteAsync(string? challenge, string? code, string client,
        CancellationToken cancellationToken)
    {
        var digest = ValidateChallenge(challenge, code);
        var session = secrets.NewToken();
        if (!await store.CompleteAsync(digest, CodeDigest(digest, code!), ClientDigest(client), AdminSmsPurpose.Login,
                Guid.NewGuid(), secrets.TokenDigest(session), null, cancellationToken))
            throw Invalid();
        return new(session);
    }

    public async Task CompleteSettingChangeAsync(string? challenge, string? code, string client,
        string authorizingCookie, bool enabled, CancellationToken cancellationToken)
    {
        if (!secrets.IsToken(authorizingCookie)) throw Invalid();
        var digest = ValidateChallenge(challenge, code);
        if (!await store.CompleteAsync(digest, CodeDigest(digest, code!), ClientDigest(client),
                enabled ? AdminSmsPurpose.Enable : AdminSmsPurpose.Disable, null, null,
                secrets.TokenDigest(authorizingCookie), cancellationToken))
            throw Invalid();
    }

    private string ValidateChallenge(string? challenge, string? code)
    {
        if (!secrets.IsToken(challenge) || code is not { Length: 6 } || code.Any(c => c is < '0' or > '9'))
            throw Invalid();
        return secrets.TokenDigest(challenge!);
    }

    private string CodeDigest(string challengeDigest, string code) =>
        secrets.Fingerprint("admin-sms-code-v1", challengeDigest + "\n" + code);

    private string ClientDigest(string client) => secrets.Fingerprint("admin-sms-client-v1", client);

    private static WebAdminException Unavailable() =>
        new(503, "admin_sms_unavailable", "SMS verification is temporarily unavailable. Contact the club if needed.");

    private static WebAdminException Invalid() =>
        new(401, "admin_sms_invalid", "Invalid or expired verification code.");
}
