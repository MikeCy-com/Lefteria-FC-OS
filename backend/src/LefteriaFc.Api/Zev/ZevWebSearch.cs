using System.Net;
using System.Text.Json.Serialization;
using System.Text.Json;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

public sealed class ZevWebSearch(IConfiguration config, IHttpClientFactory clients, TimeProvider clock)
{
    private static readonly Uri Target = new("http://zev-web:8090/research");
    private readonly string? key = config["Zev:Web:BridgeToken"];
    private readonly Lock gate = new();
    private readonly Dictionary<Guid, (Guid Actor, DateTimeOffset At)> reservations = [];
    private int inFlight;

    public bool Enabled => string.Equals(config["Zev:Web:Enabled"], "true", StringComparison.OrdinalIgnoreCase) &&
        key is { Length: >= 32 and <= 128 } && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static SocketsHttpHandler Handler() => new() {
        AllowAutoRedirect=false, UseCookies=false, UseProxy=false, ActivityHeadersPropagator=null,
        MaxConnectionsPerServer=2, ConnectTimeout=TimeSpan.FromSeconds(5),
        PooledConnectionLifetime=TimeSpan.FromMinutes(2)
    };

    // Preview only, per process. Keep failures and cancellations charged for 24 hours.
    private void Reserve(Guid actor, Guid id)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            foreach (var old in reservations.Where(x => x.Value.At <= now.AddDays(-1)).Select(x => x.Key).ToArray())
                reservations.Remove(old);
            if (reservations.ContainsKey(id))
                throw new WebAdminException(409, "zev_web_duplicate", "This search was already requested.");
            if (inFlight != 0 || reservations.Count >= 12 || reservations.Values.Count(x => x.Actor == actor) >= 4)
                throw new WebAdminException(429, "zev_web_limit", "Web search limit reached.");
            reservations.Add(id, (actor, now));
            inFlight++;
        }
    }

    public async Task<ZevWebAnswer> SearchAsync(WebAdminIdentityDto user, ZevWebQuestion input,
        Func<Task<WebAdminSessionDto?>> current, CancellationToken ct)
    {
        if (!ZevMonitorPolicy.Allows(user)) throw Denied();
        if (!ZevWebPolicy.Valid(input))
            throw new WebAdminException(422, "zev_web_invalid", "Check the public question and confirmation.");
        if (!Enabled) throw new WebAdminException(503, "zev_web_disabled", "Web search is off.");
        ct.ThrowIfCancellationRequested();
        Reserve(user.Id, input.RequestId);
        ZevWebAnswer answer;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(80));
            using var client = clients.CreateClient("zev-web");
            using var request = new HttpRequestMessage(HttpMethod.Post, Target);
            request.Headers.Authorization = new("Bearer", key);
            // No session, memory, history, executable action or arbitrary target crosses this boundary.
            request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(
                new { question=input.Question, language=input.Language }));
            request.Content.Headers.ContentType = new("application/json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
                throw new InvalidDataException();
            await response.Content.LoadIntoBufferAsync(24 * 1024, timeout.Token);
            answer = Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token), input.RequestId, clock.GetUtcNow());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            throw new WebAdminException(503, "zev_web_unconfirmed", "No confirmed search with usable citations.");
        }
        finally { lock (gate) inFlight--; }
        var session = await current();
        if (session?.User.Id != user.Id || !ZevMonitorPolicy.Allows(session.User)) throw Denied();
        return answer;
    }

    private static WebAdminException Denied() => new(403, "zev_denied", "ZEV access is required.");

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record BridgeResult(string Answer, string[] Sources);

    private static ZevWebAnswer Parse(byte[] bytes, Guid id, DateTimeOffset at)
    {
        var result = JsonSerializer.Deserialize<BridgeResult>(bytes, new JsonSerializerOptions {
            PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower, AllowDuplicateProperties=false, MaxDepth=4
        });
        if (result?.Answer is not { Length: >= 2 and <= 900 } text || string.IsNullOrWhiteSpace(text) ||
            result.Sources is not { Length: >= 1 and <= 3 } urls || urls.Distinct().Count() != urls.Length)
            throw new InvalidDataException();
        // Generate link positions in UTF-16 here, without trusting model-provided URLs or offsets.
        var citations = new List<ZevWebCitation>();
        foreach (var url in urls)
        {
            var start = text.Length + 1;
            text += $" [{citations.Count+1}]";
            citations.Add(new(start, text.Length, url));
        }
        var answer = new ZevWebAnswer(id, at, text, citations.ToArray());
        return ZevWebPolicy.Valid(answer) ? answer : throw new InvalidDataException();
    }
}
