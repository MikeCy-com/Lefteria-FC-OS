using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.Application.MobileAuth;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXAuthorization(string Client, string State, string Challenge, bool Consent)
{
    public override string ToString() => "Protected PlayerX authorization";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXExchange(string Client, string State, string Code, string Verifier)
{
    public override string ToString() => "Protected PlayerX exchange";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlayerXOtp(string Phone, string Code)
{
    public override string ToString() => "Protected PlayerX verification";
}

public sealed record PlayerXGrant(string Code, string State, string RedirectUri)
{
    public override string ToString() => "Protected PlayerX grant";
}

public sealed record PlayerXLogin(string Token, string Role, DateTimeOffset ExpiresAt)
{
    public override string ToString() => "Protected PlayerX login";
}

public sealed record PlayerXUser(Guid IdentityId, string Role, DateTimeOffset ExpiresAt, string SchoolCode);
public sealed record PlayerXLogout(bool Revoked);

public sealed class PlayerXRegistration(bool enabled, string clubOrigin, string webOrigin, bool externalEnabled)
{
    // One trusted issuer and one fixed receiving origin. Never read a return URL,
    // a player identifier, an organization or an entitlement from a client.
    public bool Enabled { get; } = enabled && Origin(clubOrigin) && Origin(webOrigin) && clubOrigin != webOrigin;
    public string Audience => clubOrigin + "|" + webOrigin;

    // The verified app link must never take a browser's proof-key exchange
    // away from the tab that initiated it. The grant store binds the client
    // independently of the session's issuer and receiving origin.
    public string RedirectUri(string client) => client switch
    {
        "web" => webOrigin + "/auth/web-callback",
        "ios" or "android" => webOrigin + "/auth/callback",
        _ => throw Denied()
    };

    public void Require(bool external = false)
    {
        if (!Enabled || external && !externalEnabled) throw Unavailable();
    }

    private static bool Origin(string? value) =>
        value is { Length: > 8 and <= 256 } && Uri.TryCreate(value, UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttps && url.HostNameType == UriHostNameType.Dns && !url.IsLoopback
        && url.IdnHost.Contains('.') && !url.IdnHost.EndsWith('.') && value == $"https://{url.IdnHost}";

    public static MobileAuthException Denied() => new(MobileAuthFaultKind.Forbidden,
        MobileAuthErrorCode.RoleUnavailable, "Η σύνδεση στο PlayerX δεν επιτρέπεται.");
    public static MobileAuthException Unavailable() => new(MobileAuthFaultKind.ServiceUnavailable,
        MobileAuthErrorCode.AccountUnavailable, "Η σύνδεση στο PlayerX δεν είναι διαθέσιμη.");
}

public interface IPlayerXSignInStore
{
    Task ApproveAsync(MobileSession player, string audience, string client, byte[] codeDigest,
        byte[] stateDigest, string challenge, CancellationToken ct);
    Task<DateTimeOffset> RedeemAsync(string audience, string client, byte[] codeDigest,
        byte[] stateDigest, string challenge, byte[] tokenDigest, CancellationToken ct);
    Task RegisterExternalAsync(MobileSession fan, string audience, byte[] tokenDigest, CancellationToken ct);
    Task<MobileSession> ResolveAsync(string audience, byte[] tokenDigest, CancellationToken ct);
    Task<string?> SchoolCodeAsync(string audience, byte[] tokenDigest, CancellationToken ct);
    Task RevokeAsync(string audience, byte[] tokenDigest, CancellationToken ct);
}

// Use the same OTP verifier, registration, rate limits and tracked-session
// transaction. This invocation never creates a bearer for the club application.
public sealed partial class MobileAuthService
{
    private sealed class PlayerXSessionCapture : IMobileTokenIssuer
    {
        public MobileSession? Verified { get; private set; }

        public string Issue(MobileSession session)
        {
            if (session.Role != MobileRole.Fan || session.TrainingGeneration != 1)
                throw PlayerXRegistration.Denied();
            Verified = session with { ExpiresAt = DateTimeOffset.FromUnixTimeSeconds(session.ExpiresAt.ToUnixTimeSeconds()) };
            return string.Empty;
        }
    }

    internal async Task<MobileSession> VerifyPlayerXFanAsync(PlayerXOtp request, MobileAuthRequestContext context,
        CancellationToken ct)
    {
        var capture = new PlayerXSessionCapture();
        var verifier = new MobileAuthService(repository, smsSender, throttle, otpProtector, capture, timeProvider);
        var result = await verifier.VerifyOtpAsync(new(request.Phone, request.Code, "fan", null,
            new RememberDeviceSelection(true, null)), context, ct);
        return result is MobileLoginResult { Role: "fan" } && capture.Verified is { } fan
            ? fan : throw PlayerXRegistration.Denied();
    }
}

public sealed class PlayerXSignIn(PlayerXRegistration registration, IPlayerXSignInStore store,
    IAuthThrottle throttle, TimeProvider time, MobileAuthService mobile)
{
    public const string Prefix = "px1.";

    public async Task<PlayerXGrant> ApproveAsync(MobileSession actor, PlayerXAuthorization body,
        MobileAuthRequestContext context, CancellationToken ct)
    {
        registration.Require();
        if (actor.Role != MobileRole.Player || actor.TrainingGeneration < 1 || actor.ExpiresAt <= time.GetUtcNow()
            || !body.Consent || !Client(body.Client) || !Proof(body.State) || !Proof(body.Challenge))
            throw PlayerXRegistration.Denied();
        await LimitAsync("approve:" + context.ClientKey, ct);
        await LimitAsync("player:" + actor.IdentityId.ToString("N"), ct);
        var code = RandomProof();
        await store.ApproveAsync(actor, registration.Audience, body.Client, Digest(code), Digest(body.State),
            body.Challenge, ct);
        return new(code, body.State, registration.RedirectUri(body.Client));
    }

    public async Task<PlayerXLogin> ExchangeAsync(PlayerXExchange body, MobileAuthRequestContext context,
        CancellationToken ct)
    {
        registration.Require();
        if (!Client(body.Client) || !Proof(body.Code) || !Proof(body.State) || !Proof(body.Verifier))
            throw PlayerXRegistration.Denied();
        await LimitAsync("exchange:" + context.ClientKey, ct);
        var token = Prefix + RandomProof();
        var expires = await store.RedeemAsync(registration.Audience, body.Client, Digest(body.Code),
            Digest(body.State), Base64Url.EncodeToString(Digest(body.Verifier)), Digest(token), ct);
        return new(token, "player", expires);
    }

    public async Task<PlayerXLogin> VerifyAsync(PlayerXOtp body, MobileAuthRequestContext context, CancellationToken ct)
    {
        registration.Require(external: true);
        var fan = await mobile.VerifyPlayerXFanAsync(body, context, ct);
        var token = Prefix + RandomProof();
        await store.RegisterExternalAsync(fan, registration.Audience, Digest(token), ct);
        return new(token, "fan", fan.ExpiresAt);
    }

    public async Task<MobileSession> ResolveAsync(string token, CancellationToken ct)
    {
        registration.Require();
        var session = await store.ResolveAsync(registration.Audience, TokenDigest(token), ct);
        if (session.Role is not (MobileRole.Fan or MobileRole.Player) || session.TrainingGeneration != 1
            || session.ExpiresAt <= time.GetUtcNow()) throw PlayerXRegistration.Denied();
        registration.Require(external: session.Role == MobileRole.Fan);
        return session;
    }

    public async Task<PlayerXUser> MeAsync(MobileSession actor, string token, CancellationToken ct)
    {
        var code = await store.SchoolCodeAsync(registration.Audience, TokenDigest(token), ct)
            ?? throw PlayerXRegistration.Denied();
        return new(actor.IdentityId, actor.Role.ToWireValue(), actor.ExpiresAt, code);
    }

    public async Task<PlayerXLogout> LogoutAsync(string token, CancellationToken ct)
    {
        registration.Require();
        await store.RevokeAsync(registration.Audience, TokenDigest(token), ct);
        return new(true);
    }

    private async Task LimitAsync(string key, CancellationToken ct)
    {
        // A separate namespaced bucket with the same distributed 10/minute
        // policy. Exchange attempts do not consume the user's OTP budget.
        var limit = await throttle.TryAcquireAsync(MobileAuthThrottleScope.OtpVerify,
            "playerx:" + key, time.GetUtcNow(), ct);
        if (!limit.IsAllowed) throw new MobileAuthException(MobileAuthFaultKind.TooManyRequests,
            MobileAuthErrorCode.RateLimited, "Δοκίμασε ξανά σε λίγο.", Math.Max(limit.RetryAfterSeconds ?? 60, 1));
    }

    private static bool Client(string? value) => value is "ios" or "android" or "web";
    private static bool Proof(string? input) => input is { Length: 43 }
        && input.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static byte[] TokenDigest(string token) =>
        token.Length == Prefix.Length + 43 && token.StartsWith(Prefix, StringComparison.Ordinal)
        && Proof(token[Prefix.Length..]) ? Digest(token) : throw PlayerXRegistration.Denied();
    private static string RandomProof() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
    private static byte[] Digest(string input) => SHA256.HashData(Encoding.ASCII.GetBytes(input));
}
