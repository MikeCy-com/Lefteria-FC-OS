using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LefteriaFc.Api.Zev;

public sealed class ZevBackgroundActivityPublisher(
    ZevBackgroundActivitySettings settings, ZevBackgroundActivity activity,
    IHttpClientFactory clients, ILogger<ZevBackgroundActivityPublisher> logger,ZevActivityCache cache) : BackgroundService
{
    private static readonly Uri Target = new("http://zev-web:8090/activity");
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static SocketsHttpHandler Handler() => new()
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
        ActivityHeadersPropagator = null, MaxConnectionsPerServer = 2,
        ConnectTimeout = TimeSpan.FromSeconds(1), PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    };

    public async Task<bool> PublishAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!settings.Enabled) return false;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(2));
        using var request = new HttpRequestMessage(HttpMethod.Post, Target);
        request.Headers.Authorization = new("Bearer", settings.Token);
        request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(activity.Snapshot(settings.InstanceId), Wire));
        request.Content.Headers.ContentType = new("application/json");
        using var client = clients.CreateClient("zev-background");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
        if(response.StatusCode==HttpStatusCode.NoContent) { cache.Clear();return true; }
        if(response.StatusCode!=HttpStatusCode.OK) { cache.Clear();return false; }
        if(response.Content.Headers.ContentType?.MediaType!="application/json") { cache.Clear();return true; }
        try
        {
            await response.Content.LoadIntoBufferAsync(8192,budget.Token);
            // An older worker can still acknowledge aggregate activity. Missing
            // metadata closes observation without changing admission authority.
            cache.Observe(await response.Content.ReadAsByteArrayAsync(budget.Token));
        }
        catch(Exception)
        {
            cache.Clear();ct.ThrowIfCancellationRequested();
        }
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled) return;
        var warned = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await PublishAsync(stoppingToken)) throw new InvalidDataException();
                warned = false;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception)
            {
                if (!warned) logger.LogWarning("ZEV background activity signal is unavailable; expired signals close background admission.");
                warned = true;
            }
            try { await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}

/// <summary>All autonomous API research uses the same fresh, idle-only worker admission policy.</summary>
public sealed class ZevBackgroundAdmission(ZevBackgroundActivitySettings settings, IHttpClientFactory clients)
{
    private static readonly Uri Target = new("http://zev-web:8090/eligibility");
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, AllowDuplicateProperties = false, MaxDepth = 2,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };
    private sealed record Decision(bool Allowed, string Reason, int RetryAfterSeconds);

    public async Task<bool> CanRunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!settings.Enabled) return false;
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(2));
            using var request = new HttpRequestMessage(HttpMethod.Get, Target);
            request.Headers.Authorization = new("Bearer", settings.Token);
            using var client = clients.CreateClient("zev-background");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
                return false;
            await response.Content.LoadIntoBufferAsync(2048, budget.Token);
            var decision = JsonSerializer.Deserialize<Decision>(await response.Content.ReadAsByteArrayAsync(budget.Token), Wire);
            return decision is { Allowed: true, Reason: "ready", RetryAfterSeconds: >= 0 and <= 3600 };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return false; }
    }

    public async Task WatchAsync(CancellationTokenSource work, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            if (!await CanRunAsync(ct)) { await work.CancelAsync(); return; }
        }
    }
}
