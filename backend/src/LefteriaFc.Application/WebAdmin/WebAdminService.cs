using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.WebAdmin;

public sealed class WebAdminService(IWebAdminSettings settings, IWebAdminRepository repository,
    IWebAdminPasswordVerifier passwords, IWebAdminSecrets secrets, WebAdminSmsSecondFactor? sms = null)
{
    public async Task<WebAdminLoginOutcome> LoginAsync(WebAdminLoginCommand command, string client,
        CancellationToken cancellationToken)
    {
        var (candidate,lifetime,subject) = await VerifyPasswordAsync(command,client,cancellationToken);
        // Retain the existing password-login contract for accounts that are OFF.
        if (candidate.SmsEnabled)
        {
            if (!command.SmsCapable)
                throw new WebAdminException(403,"admin_sms_required","Confirm sign-in with your SMS code.");
            return await Sms().BeginAfterPasswordAsync(candidate,client,lifetime,cancellationToken);
        }
        var token = secrets.NewToken();
        var digest = secrets.TokenDigest(token);
        if (!await repository.CreateSessionAsync(Guid.NewGuid(), candidate, digest,
                secrets.CredentialDigest(candidate.PasswordHash!), lifetime, subject, cancellationToken))
            throw Invalid();
        var session = await CurrentAsync(token, cancellationToken) ?? throw Invalid();
        return new WebAdminLoginResult(session, token);
    }

    public async Task<AdminSmsPendingLogin> BeginSmsLoginAsync(WebAdminLoginCommand command,string client,CancellationToken cancellationToken)
    {
        var (candidate,lifetime,_) = await VerifyPasswordAsync(command,client,cancellationToken);
        if (!candidate.SmsEnabled) throw Invalid();
        return await Sms().BeginAfterPasswordAsync(candidate,client,lifetime,cancellationToken);
    }

    public async Task<WebAdminLoginResult> CompleteSmsLoginAsync(string? challenge,string? code,string client,CancellationToken cancellationToken)
    {
        RequireEnabled();
        var result=await Sms().CompleteAsync(challenge,code,client,cancellationToken);
        var session=await CurrentAsync(result.SessionToken,cancellationToken) ?? throw Invalid();
        return new(session,result.SessionToken);
    }

    public async Task<AdminSmsSetting> ReadOwnSmsSettingAsync(string? cookie,CancellationToken cancellationToken)
    {
        if (await CurrentAsync(cookie,cancellationToken) is null || cookie is null) throw Unauthenticated();
        return await Sms().ReadOwnSettingAsync(cookie,cancellationToken);
    }

    public async Task<AdminSmsPendingLogin> BeginOwnSmsSettingChangeAsync(string? cookie,string? password,
        bool enabled,string client,CancellationToken cancellationToken)
    {
        var session=await CurrentAsync(cookie,cancellationToken);
        if (session is null || cookie is null) throw Unauthenticated();
        if (password is not { Length: > 0 and <= 4096 })
            throw new WebAdminException(422,"current_password_required","Enter your current password.");
        var subject=secrets.Fingerprint("admin-sms-setting-subject",session.User.Id.ToString("D"));
        if (!await repository.AcquireLoginRateAsync(secrets.Fingerprint("admin-sms-setting-client",client),subject,cancellationToken))
            throw new WebAdminException(429,"login_rate_limited","Too many attempts. Try again later.");
        var candidate=await repository.FindCredentialAsync(session.User.Username,cancellationToken);
        var verified=await passwords.VerifyAsync(password,candidate?.PasswordHash,cancellationToken);
        if (!verified || candidate is null || candidate.Id!=session.User.Id || !candidate.IsActive ||
            candidate.InvitePending || candidate.Otp2faEnabled || candidate.PasswordHash is null ||
            !AdminPermissions.IsKnownRole(candidate.Role))
        {
            await repository.AuditDeniedAsync(subject,"credentials_invalid",cancellationToken);
            throw new WebAdminException(403,"current_password_invalid","Current password could not be verified.");
        }
        if (candidate.SmsEnabled==enabled)
            throw new WebAdminException(422,"admin_sms_setting_unchanged","The SMS setting has already changed.");
        return await Sms().BeginSettingChangeAsync(candidate,client,cookie,enabled,cancellationToken);
    }

    public async Task CompleteOwnSmsSettingChangeAsync(string? cookie,string? challenge,string? code,
        bool enabled,string client,CancellationToken cancellationToken)
    {
        if (await CurrentAsync(cookie,cancellationToken) is null || cookie is null) throw Unauthenticated();
        await Sms().CompleteSettingChangeAsync(challenge,code,client,cookie,enabled,cancellationToken);
    }

    private WebAdminSmsSecondFactor Sms() => sms ??
        throw new WebAdminException(503,"admin_sms_unavailable","SMS verification is temporarily unavailable.");
    private static WebAdminException Unauthenticated() => new(401,"not_authenticated","Sign in again.");

    private async Task<(WebAdminCredential Account,TimeSpan Lifetime,string Subject)> VerifyPasswordAsync(
        WebAdminLoginCommand command,string client,CancellationToken cancellationToken)
    {
        RequireEnabled();
        if (command.Username is not { Length: > 0 and <= 80 } username ||
            command.Password is not { Length: > 0 and <= 4096 } password)
            throw new WebAdminException(400, "invalid_login_input", "Enter a username and password.");
        TimeSpan lifetime;
        try { lifetime = RememberDevicePolicy.Resolve(SessionRealm.Admin, true, command.RememberDays); }
        catch (ArgumentOutOfRangeException) { throw new WebAdminException(422, "invalid_remember_days", "Choose an allowed session duration."); }
        var subject = secrets.Fingerprint("admin-username", username);
        if (!await repository.AcquireLoginRateAsync(secrets.Fingerprint("admin-client", client), subject, cancellationToken))
            throw new WebAdminException(429, "login_rate_limited", "Too many attempts. Try again later.");
        var candidate = await repository.FindCredentialAsync(username, cancellationToken);
        var verified = await passwords.VerifyAsync(password, candidate?.PasswordHash, cancellationToken);
        if (!verified || candidate is null || !candidate.IsActive || candidate.InvitePending || !AdminPermissions.IsKnownRole(candidate.Role))
        {
            await repository.AuditDeniedAsync(subject, "credentials_invalid", cancellationToken);
            throw Invalid();
        }
        if (candidate.Otp2faEnabled)
        {
            await repository.AuditDeniedAsync(subject, "two_factor_unavailable", cancellationToken);
            throw new WebAdminException(503, "two_factor_unavailable", "This account requires two-factor authentication, which is not configured here.");
        }
        return (candidate,lifetime,subject);
    }

    public async Task<WebAdminSessionDto?> CurrentAsync(string? token, CancellationToken cancellationToken)
    {
        if (!settings.Enabled || !secrets.IsToken(token)) return null;
        var session = await repository.FindSessionAsync(secrets.TokenDigest(token!), cancellationToken);
        if (session is null || !session.Account.IsActive || session.Account.InvitePending || session.Account.Otp2faEnabled ||
            !AdminPermissions.IsKnownRole(session.Account.Role) || session.Account.PasswordHash is null ||
            !secrets.SameDigest(session.CredentialDigest, secrets.CredentialDigest(session.Account.PasswordHash))) return null;
        var account = session.Account;
        return new(new(account.Id, account.Username, account.Name, account.Role,
            AdminPermissions.ForRole(account.Role), session.Organizations), session.ExpiresAt);
    }

    public async Task LogoutAsync(string? token, CancellationToken cancellationToken)
    {
        RequireEnabled();
        if (secrets.IsToken(token)) await repository.RevokeSessionAsync(secrets.TokenDigest(token!), cancellationToken);
    }

    public void RequireEnabled()
    {
        if (!settings.Enabled) throw new WebAdminException(503, "admin_auth_unavailable", "Admin authentication is not configured here.");
    }
    private static WebAdminException Invalid() => new(401, "credentials_invalid", "Invalid username or password.");
}
