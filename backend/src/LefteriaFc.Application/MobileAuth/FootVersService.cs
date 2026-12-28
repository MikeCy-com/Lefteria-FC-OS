using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;

namespace LefteriaFc.Application.MobileAuth;

public sealed record FootVersClient(string ClientId, string ClubId, string ClubName, string IssuerOrigin,
    string RedirectUri, string[] PublicOrganizations);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersApproval(string ClientId, string ClubId, string State, string CodeChallenge)
{
    public override string ToString() => "Protected FootVersApproval";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersExchange(string ClientId, string ClubId, string State, string Code, string CodeVerifier)
{
    public override string ToString() => "Protected FootVersExchange";
}

public sealed record FootVersGrant(string Code, string RedirectUri)
{
    public override string ToString() => "Protected FootVersGrant";
}

public sealed record FootVersLogin(string Token)
{
    public override string ToString() => "Protected FootVersLogin";
}

// Each issuer has one canonical OS club and its own explicit registrations.
// Additional issuers must also supply a reviewed roster and social authority.
public sealed class FootVersRegistry(string? issuerOrigin, string? appOrigin, bool tracked)
{
    // A public source is an editorial feed, never an organization/role grant.
    private sealed record RegisteredClub(string Id, string Name, string[] PublicOrganizations);
    private static readonly RegisteredClub Club = new(OrganizationIds.Club, "ΛΕΥΤΕΡΙΑ FC",
        [OrganizationIds.Club, OrganizationIds.Academy]);

    public bool Enabled { get; } = tracked && Origin(issuerOrigin) && Origin(appOrigin) && issuerOrigin != appOrigin;

    // Both SMS and player handoff use the same registered recipient. Changing
    // either origin or the club requires a fresh login, even with the same OS key.
    public string? SessionAudience(string mobileAudience) => Enabled
        ? $"{mobileAudience}:footvers:{Uri.EscapeDataString(Club.Id)}:{Uri.EscapeDataString(issuerOrigin!)}:{Uri.EscapeDataString(appOrigin!)}"
        : null;

    public FootVersClient Require(string clientId, string clubId = OrganizationIds.Club)
    {
        if (!Enabled) throw Unavailable();
        if (clientId is not ("web" or "ios" or "android") || clubId != Club.Id)
            throw Denied();
        return new(clientId, Club.Id, Club.Name, issuerOrigin!, $"{appOrigin}/app/footvers/callback/{clientId}",
            [.. Club.PublicOrganizations]);
    }

    private static bool Origin(string? value) =>
        value is { Length: > 8 and <= 256 } && Uri.TryCreate(value, UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttps && url.HostNameType == UriHostNameType.Dns && !url.IsLoopback
        && url.IdnHost.Contains('.') && !url.IdnHost.EndsWith('.') && value == $"https://{url.IdnHost}";

    public static MobileAuthException Denied() => new(MobileAuthFaultKind.Forbidden,
        MobileAuthErrorCode.RoleUnavailable, "Η σύνδεση στο FootVers δεν επιτρέπεται.");
    public static MobileAuthException Unavailable() => new(MobileAuthFaultKind.ServiceUnavailable,
        MobileAuthErrorCode.IdentityStateInvalid, "Η σύνδεση στο FootVers δεν είναι διαθέσιμη.");
}

public interface IFootVersStore
{
    Task ApproveAsync(MobileSession player, FootVersClient client, byte[] codeDigest,
        byte[] stateDigest, string challenge, CancellationToken ct);
    Task<MobileSession> RedeemAsync(FootVersClient client, byte[] codeDigest,
        byte[] stateDigest, string challenge, CancellationToken ct);
}

public sealed class FootVersService(FootVersRegistry registry, IFootVersStore store, IAuthThrottle throttle,
    IMobileTokenIssuer issuer, TimeProvider time)
{
    // The OS runs this after the signed-in player explicitly accepts the named destination.
    // The client supplies neither the callback nor an account, role, or phone identifier.
    public async Task<FootVersGrant> ApproveAsync(MobileSession player, FootVersApproval input,
        MobileAuthRequestContext context, CancellationToken ct)
    {
        var client = registry.Require(input.ClientId, input.ClubId);
        if (player.IsFootVers || player.Role != MobileRole.Player || player.TrainingGeneration < 1 ||
            player.ExpiresAt <= time.GetUtcNow() || !Valid(input.State) || !Valid(input.CodeChallenge))
            throw FootVersRegistry.Denied();
        await LimitAsync("approve:" + context.ClientKey, ct);
        await LimitAsync("player:" + player.IdentityId.ToString("N"), ct);
        var code = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        await store.ApproveAsync(player, client, Digest(code), Digest(input.State), input.CodeChallenge, ct);
        return new(code, client.RedirectUri);
    }

    public async Task<FootVersLogin> RedeemAsync(FootVersExchange input, MobileAuthRequestContext context, CancellationToken ct)
    {
        var client = registry.Require(input.ClientId, input.ClubId);
        if (!Valid(input.Code) || !Valid(input.State) || !Valid(input.CodeVerifier)) throw FootVersRegistry.Denied();
        await LimitAsync("exchange:" + context.ClientKey, ct);
        var challenge = Base64Url.EncodeToString(Digest(input.CodeVerifier));
        var fan = await store.RedeemAsync(client, Digest(input.Code), Digest(input.State), challenge, ct);
        if (!fan.IsFootVers) throw FootVersRegistry.Denied();
        return new(issuer.Issue(fan));
    }

    private async Task LimitAsync(string key, CancellationToken ct)
    {
        var limit = await throttle.TryAcquireAsync(MobileAuthThrottleScope.FootVersHandoff, key, time.GetUtcNow(), ct);
        if (!limit.IsAllowed) throw new MobileAuthException(MobileAuthFaultKind.TooManyRequests,
            MobileAuthErrorCode.RateLimited, "Δοκίμασε ξανά σε λίγο.", Math.Max(limit.RetryAfterSeconds ?? 60, 1));
    }

    private static bool Valid(string? input) => input is { Length: 43 } &&
        input.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static byte[] Digest(string input) => SHA256.HashData(Encoding.ASCII.GetBytes(input));
}
