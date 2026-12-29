using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.WebAdmin;
using Microsoft.Extensions.Options;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class WebAdminSmsSecondFactorChecks
{
    public static async Task RunAsync()
    {
        foreach (var role in new[] { "super_admin", "manager", "accountant", "coach", "editor", "cashier", "marketing", "matchday_editor" })
            Check.True(WebAdminSmsSecondFactor.EligibleRole(role), "Staff role missing from optional SMS policy.");
        foreach (var role in new string?[] { null, "fan", "parent", "player", "Manager" })
            Check.True(!WebAdminSmsSecondFactor.EligibleRole(role), "Unexpected SMS role policy expansion.");

        var secrets = new WebAdminSecrets(Options.Create(new WebAdminOptions
        {
            ThrottleKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
        }));
        var store = new Store();
        var sender = new Sender();
        var service = new WebAdminSmsSecondFactor(store, secrets, sender);
        var account = new WebAdminCredential(Guid.NewGuid(), "fixture-admin", "Fixture", "manager",
            "$2b$12$" + new string('A', 53), true, false, false);
        var cancellation = CancellationToken.None;

        await RefusedAsync(() => service.BeginAfterPasswordAsync(account with { Otp2faEnabled = true },
            "fixture-client", TimeSpan.FromDays(1), cancellation), 503);
        await RefusedAsync(() => service.BeginAfterPasswordAsync(account with { IsActive = false },
            "fixture-client", TimeSpan.FromDays(1), cancellation), 503);
        Check.Equal(0, sender.Calls, "Ineligible account triggered SMS.");

        store.Enrolled = false;
        await RefusedAsync(() => service.BeginAfterPasswordAsync(account, "fixture-client", TimeSpan.FromDays(1), cancellation), 503);
        Check.Equal(0, sender.Calls, "Unenrolled account triggered SMS.");
        store.Enrolled = true;
        sender.Accept = false;
        await RefusedAsync(() => service.BeginAfterPasswordAsync(account, "fixture-client", TimeSpan.FromDays(1), cancellation), 503);
        Check.True(!store.Delivered, "Provider refusal activated a challenge.");
        sender.Accept = true;

        var pending = await service.BeginAfterPasswordAsync(account, "fixture-client", TimeSpan.FromDays(30), cancellation);
        Check.True(secrets.IsToken(pending.ChallengeToken) && pending.ToString().Contains("redacted", StringComparison.Ordinal),
            "Pending login token was malformed or not redacted.");
        Check.True(sender.Code is { Length: 6 } && sender.Code.All(c => c is >= '0' and <= '9'),
            "SMS code was not six ASCII digits.");
        Check.True(sender.Destination == "+35799000017" && sender.Role is null, "SMS destination or sender selection changed.");
        Check.True(store.Digest == secrets.TokenDigest(pending.ChallengeToken) &&
            store.CodeDigest == secrets.Fingerprint("admin-sms-code-v1", store.Digest + "\n" + sender.Code) &&
            store.Lifetime == 30, "Challenge was not bound to a separate keyed digest or lifetime.");
        Check.True(!store.Completed, "Password/SMS dispatch created a session before verification.");

        var settingsCookie = secrets.NewToken();
        var optIn = await service.BeginSettingChangeAsync(account, "fixture-client", settingsCookie, true, cancellation);
        await RefusedAsync(() => service.CompleteAsync(optIn.ChallengeToken, sender.Code, "fixture-client", cancellation), 401);
        await RefusedAsync(() => service.CompleteSettingChangeAsync(optIn.ChallengeToken, sender.Code, "fixture-client",
            secrets.NewToken(), true, cancellation), 401);
        await RefusedAsync(() => service.CompleteSettingChangeAsync(optIn.ChallengeToken, sender.Code, "fixture-client",
            settingsCookie, false, cancellation), 401);
        await service.CompleteSettingChangeAsync(optIn.ChallengeToken, sender.Code, "fixture-client", settingsCookie, true, cancellation);
        Check.True((await service.ReadOwnSettingAsync(settingsCookie, cancellation)).Enabled, "Staff opt-in was not recorded.");
        var optOut = await service.BeginSettingChangeAsync(account, "fixture-client", settingsCookie, false, cancellation);
        await service.CompleteSettingChangeAsync(optOut.ChallengeToken, sender.Code, "fixture-client", settingsCookie, false, cancellation);
        Check.True(!(await service.ReadOwnSettingAsync(settingsCookie, cancellation)).Enabled, "Staff opt-out was not recorded.");
        pending = await service.BeginAfterPasswordAsync(account, "fixture-client", TimeSpan.FromDays(30), cancellation);
        var wrong = sender.Code == "000000" ? "000001" : "000000";
        await RefusedAsync(() => service.CompleteAsync(pending.ChallengeToken, wrong, "fixture-client", cancellation), 401);
        await RefusedAsync(() => service.CompleteAsync(pending.ChallengeToken, sender.Code, "other-client", cancellation), 401);
        await RefusedAsync(() => service.CompleteAsync("invalid", sender.Code, "fixture-client", cancellation), 401);
        var verified = await service.CompleteAsync(pending.ChallengeToken, sender.Code, "fixture-client", cancellation);
        Check.True(store.Completed && secrets.IsToken(verified.SessionToken) &&
            verified.SessionToken != pending.ChallengeToken && verified.ToString().Contains("redacted", StringComparison.Ordinal),
            "Verification failed to produce a separate, redacted session token.");
        await RefusedAsync(() => service.CompleteAsync(pending.ChallengeToken, sender.Code, "fixture-client", cancellation), 401);
    }

    private static async Task RefusedAsync(Func<Task> action, int status)
    {
        try { await action(); }
        catch (WebAdminException error) when (error.Status == status) { return; }
        throw new InvalidOperationException("SMS refusal did not fail closed.");
    }

    private sealed class Sender : ISmsSender
    {
        public int Calls { get; private set; }
        public string? Code { get; private set; }
        public string? Destination { get; private set; }
        public MobileRole? Role { get; private set; }
        public bool Accept { get; set; } = true;
        public Task<bool> SendOtpAsync(PhoneNumber phone, string code, MobileRole? detectedRole, CancellationToken cancellationToken)
        {
            Calls++;
            Code = code;
            Destination = phone.WireValue;
            Role = detectedRole;
            return Task.FromResult(Accept);
        }
    }

    private sealed class Store : IWebAdminSmsChallengeStore
    {
        public bool Enrolled { get; set; } = true;
        public bool Delivered { get; private set; }
        public bool Completed { get; private set; }
        public string Digest { get; private set; } = "";
        public string CodeDigest { get; private set; } = "";
        public int Lifetime { get; private set; }
        private string client = "";
        private AdminSmsPurpose purpose;
        private string? authorizing;
        private bool enabled;
        public Task<AdminSmsSetting?> ReadOwnSettingAsync(string authorizingSessionDigest, CancellationToken cancellationToken) =>
            Task.FromResult<AdminSmsSetting?>(new(enabled, Enrolled));

        public Task<PhoneNumber?> IssueAsync(WebAdminCredential account, string challengeDigest, string codeDigest,
            string credentialDigest, string clientDigest, int lifetimeDays, AdminSmsPurpose requestedPurpose,
            string? authorizingSessionDigest, CancellationToken cancellationToken)
        {
            if (!Enrolled) return Task.FromResult<PhoneNumber?>(null);
            Digest = challengeDigest; CodeDigest = codeDigest; client = clientDigest; Lifetime = lifetimeDays;
            purpose=requestedPurpose; authorizing=authorizingSessionDigest;
            Delivered = false; Completed = false;
            return Task.FromResult<PhoneNumber?>(PhoneNumber.Parse("+35799000017"));
        }
        public Task<bool> MarkDeliveredAsync(string challengeDigest, CancellationToken cancellationToken)
        {
            Delivered = challengeDigest == Digest;
            return Task.FromResult(Delivered);
        }
        public Task<bool> CompleteAsync(string challengeDigest, string codeDigest, string clientDigest,
            AdminSmsPurpose requestedPurpose, Guid? sessionId, string? sessionTokenDigest, string? authorizingSessionDigest,
            CancellationToken cancellationToken)
        {
            if (Completed || !Delivered || challengeDigest != Digest || codeDigest != CodeDigest ||
                clientDigest != client || purpose != requestedPurpose || authorizing != authorizingSessionDigest ||
                (purpose == AdminSmsPurpose.Login && (sessionId is null || sessionId == Guid.Empty || sessionTokenDigest == Digest)))
                return Task.FromResult(false);
            Completed = true;
            if (purpose != AdminSmsPurpose.Login) enabled = purpose == AdminSmsPurpose.Enable;
            return Task.FromResult(true);
        }
    }
}
