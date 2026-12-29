using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.FootVersAlerts;
using LefteriaFc.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace LefteriaFc.Api.FootVersAlerts;

// This transport never accepts a destination URL. The OS browser sender and
// its VAPID keys have no role in either enrollment or delivery.
internal sealed class FootVersNativePush(IConfiguration config, FootVersRegistry registry,
    IOptions<MobileAuthOptions> auth, IHttpClientFactory clients, TimeProvider time)
{
    private const string Section = "FootVers:NativePush:";
    private const string Package = "cy.lefteria.footvers";
    private const string ClientName = "footvers-native";
    // Existing private, unique, HTTPS-shaped storage. This reserved name is never resolved.
    // Old Web Push senders reject it, and native dispatch rejects all old destinations.
    private const string Prefix = "https://native.footvers.invalid/v1/";
    private readonly Dictionary<string, DateTimeOffset> resumeAfter = new(StringComparer.Ordinal);

    public static void Register(IServiceCollection services)
    {
        services.AddSingleton<FootVersNativePush>();
        services.AddHttpClient(ClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(6);
            client.MaxResponseContentBufferSize = 8192;
        }).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ActivityHeadersPropagator = null, // the APNs path contains a private device token
            ConnectTimeout = TimeSpan.FromSeconds(3),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10)
        });
    }

    private bool Enabled(string key) =>
        string.Equals(config[Section + key], "true", StringComparison.OrdinalIgnoreCase);

    public bool Configured => registry.Enabled && Enabled("Enabled") &&
        config[Section + "ClubId"] == OrganizationIds.Club;

    public bool Available => Route("ios") != null || Route("ios-sandbox") != null || Route("android") != null;

    private sealed record Provider(string Client, string Project, string Scope, string BearerFile);

    private Provider? Route(string client)
    {
        if (!Configured || registry.SessionAudience(auth.Value.Audience) is not { } audience) return null;
        var project = "";
        switch (client)
        {
            case "ios" when config[Section + "ApnsEnvironment"] == "production":
            case "ios-sandbox" when config[Section + "ApnsEnvironment"] == "sandbox":
                break;
            case "android" when Enabled("FcmEnabled"):
                project = config[Section + "FcmProjectId"] ?? "";
                if (project.Length is < 6 or > 30 || !char.IsAsciiLetterLower(project[0]) ||
                    project[^1] == '-' || !project.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
                    return null;
                break;
            default:
                return null;
        }

        // Match the independently approved deployment to the actual registered issuer and app.
        var app = registry.Require(client == "android" ? "android" : "ios", OrganizationIds.Club);
        if (app.IssuerOrigin != config[Section + "IssuerOrigin"] ||
            app.RedirectUri != $"{config[Section + "AppOrigin"]}/app/footvers/callback/{app.ClientId}") return null;
        var file = $"/run/secrets/footvers-{client}-bearer";
        if (!File.Exists(file)) return null;
        var binding = JsonSerializer.SerializeToUtf8Bytes(new[] { audience, app.ClubId, Package, client, project });
        return new Provider(client, project, Convert.ToHexString(SHA256.HashData(binding)), file);
    }

    // False means malformed input. A null result on valid input means this particular
    // provider isn't available. Never echo the token or internal storage key.
    public bool TryBind(string? value, out string? registration)
    {
        registration = null;
        if (value is not { Length: >= 36 and <= 1808 }) return false;
        int split = value.IndexOf(':');
        if (split <= 0) return false;
        var client = value[..split];
        var token = value[(split + 1)..];
        if (!Valid(client, token)) return false;
        if (Route(client) is { } provider)
            registration = Prefix + provider.Scope + "/" + value;
        return true;
    }

    private static bool Valid(string client, string token) => client switch
    {
        "ios" or "ios-sandbox" => token.Length is >= 32 and <= 256 && token.Length % 2 == 0 &&
            token.All(char.IsAsciiHexDigitLower),
        "android" => token.Length is >= 32 and <= 1800 && token.All(c => char.IsAsciiLetterOrDigit(c) ||
            c is '-' or '_' or ':'),
        _ => false
    };

    // Called serially by the one FootVers worker. Read only the operator-rotated,
    // short-lived bearer for this provider, then recheck the leased device before I/O.
    public async Task<string> SendAsync(FootVersAlertStore store, FootVersDelivery job, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(9));
        var stop = budget.Token;
        try
        {
            var stored = await store.RecheckAsync(job, stop);
            int separator = Prefix.Length + 64;
            if (stored is null || stored.Length <= separator || stored.Length > 2048 ||
                !stored.StartsWith(Prefix, StringComparison.Ordinal) || stored[separator] != '/') return "cancelled";
            var value = stored[(separator + 1)..];
            int split = value.IndexOf(':');
            if (split <= 0 || !Valid(value[..split], value[(split + 1)..])) return "cancelled";
            var provider = Route(value[..split]);
            if (provider == null || provider.Scope != stored[Prefix.Length..separator]) return "cancelled";
            if (resumeAfter.GetValueOrDefault(provider.Client) > time.GetUtcNow()) return "retry";

            var bearer = await ReadBearerAsync(provider.BearerFile, stop);
            if (bearer is null) return "retry";
            using var request = Request(provider, value[(split + 1)..]);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using var http = clients.CreateClient(ClientName);
            if (await store.RecheckAsync(job, stop) != stored || Route(provider.Client) != provider)
                return "cancelled";
            using var response = await http.SendAsync(request, stop);
            if (response.StatusCode == HttpStatusCode.OK) return "accepted";
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                var now = time.GetUtcNow();
                var retry = response.Headers.RetryAfter;
                var after = retry?.Date ?? now.Add(retry?.Delta ?? TimeSpan.Zero);
                resumeAfter[provider.Client] = after > now.AddMinutes(1) ? after : now.AddMinutes(1);
            }
            if (provider.Client != "android" && response.StatusCode == HttpStatusCode.Gone) return "gone";
            if (provider.Client == "android" && response.StatusCode == HttpStatusCode.NotFound &&
                await UnregisteredAsync(response, stop)) return "gone";
            // Project, topic and bearer errors must not erase a user's registration.
            return "retry";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return "retry"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException
            or JsonException or FormatException or ArgumentOutOfRangeException) { return "retry"; }
    }

    private static async Task<string?> ReadBearerAsync(string path, CancellationToken ct)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var bytes = new byte[4097];
        int count = await input.ReadAtLeastAsync(bytes, bytes.Length, false, ct);
        if (count is 0 or > 4096) return null;
        var bearer = Encoding.ASCII.GetString(bytes, 0, count).TrimEnd('\r', '\n');
        return bearer.Length >= 20 && bearer.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~'
            or '+' or '/' or '=') ? bearer : null;
    }

    private static HttpRequestMessage Request(Provider provider, string token)
    {
        if (provider.Client == "android")
        {
            return new HttpRequestMessage(HttpMethod.Post,
                $"https://fcm.googleapis.com/v1/projects/{provider.Project}/messages:send")
            {
                Content = JsonContent.Create(new
                {
                    message = new
                    {
                        token, data = new { kind = "footvers_activity" },
                        android = new { ttl = "0s", restricted_package_name = Package }
                    }
                })
            };
        }
        var host = provider.Client == "ios" ? "api.push.apple.com" : "api.sandbox.push.apple.com";
        var apns = new HttpRequestMessage(HttpMethod.Post, $"https://{host}/3/device/{token}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = JsonContent.Create(new
            {
                aps = new { alert = new { title = "FootVers", body = "Υπάρχει νέα δραστηριότητα." } }
            })
        };
        apns.Headers.Add("apns-topic", Package);
        apns.Headers.Add("apns-push-type", "alert");
        apns.Headers.Add("apns-expiration", "0");
        apns.Headers.Add("apns-collapse-id", "footvers-activity");
        return apns;
    }

    private static async Task<bool> UnregisteredAsync(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var root = document.RootElement;
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error) &&
            error.ValueKind == JsonValueKind.Object && error.TryGetProperty("details", out var details) &&
            details.ValueKind == JsonValueKind.Array && details.EnumerateArray().Any(detail =>
                detail.ValueKind == JsonValueKind.Object && detail.TryGetProperty("@type", out var type) &&
                type.ValueKind == JsonValueKind.String && type.GetString() == "type.googleapis.com/google.firebase.fcm.v1.FcmError" &&
                detail.TryGetProperty("errorCode", out var code) && code.ValueKind == JsonValueKind.String &&
                code.GetString() == "UNREGISTERED");
    }
}
