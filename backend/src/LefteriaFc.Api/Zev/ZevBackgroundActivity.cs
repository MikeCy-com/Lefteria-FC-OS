namespace LefteriaFc.Api.Zev;

/// <summary>Only aggregate request activity crosses the private worker boundary.</summary>
public sealed class ZevBackgroundActivitySettings
{
    public bool Enabled { get; }
    public string InstanceId { get; } = "";
    internal string Token { get; } = "";

    public ZevBackgroundActivitySettings(IConfiguration configuration)
    {
        var token = configuration["Zev:Web:BridgeToken"];
        var instance = configuration["Zev:Background:ActivitySource"];
        if (!string.Equals(configuration["Zev:Web:Enabled"], "true", StringComparison.OrdinalIgnoreCase) ||
            token is not { Length: >= 32 and <= 128 } ||
            !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
            instance is not { Length: >= 1 and <= 32 } ||
            !char.IsAsciiLetterLower(instance[0]) ||
            !instance.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')) return;
        Token = token;
        InstanceId = instance;
        Enabled = true;
    }
}

public sealed record ZevBackgroundActivitySnapshot(
    DateTimeOffset ObservedAt, DateTimeOffset QuietSince, int ActiveRequests,
    string InstanceId, string ProcessId);

/// <summary>Counts requests, not people or logged-in sessions. Restart requires a new quiet period.</summary>
public sealed class ZevBackgroundActivity(TimeProvider clock)
{
    private readonly Lock gate = new();
    private readonly string processId = Guid.NewGuid().ToString("N");
    private DateTimeOffset quietSince = clock.GetUtcNow();
    private int activeRequests;
    private DateTimeOffset Now()=>clock.GetUtcNow();

    public IDisposable Enter()
    {
        lock (gate)
        {
            activeRequests++;
            quietSince = clock.GetUtcNow();
        }
        return new RequestLease(this);
    }

    public ObservationLease EnterObservation()
    {
        // Authentication is real active work, but a successful cache read must
        // not repeatedly restart the quiet period. Never restore an old time.
        lock(gate)activeRequests++;
        return new(this);
    }

    public sealed class ObservationLease(ZevBackgroundActivity owner)
    {
        private bool counted=true,confirmed,completed;
        public void Confirm()
        {
            lock(owner.gate)
            {
                if(completed||confirmed)return;
                confirmed=true;counted=false;owner.activeRequests--;
            }
        }
        public void Complete(bool success)
        {
            lock(owner.gate)
            {
                if(completed)return;
                completed=true;
                if(counted)owner.activeRequests--;
                if(!confirmed||!success)owner.quietSince=owner.Now();
            }
        }
    }

    public ZevBackgroundActivitySnapshot Snapshot(string instanceId)
    {
        lock (gate)
            return new(clock.GetUtcNow(), quietSince, activeRequests, instanceId, processId);
    }

    private void Exit()
    {
        lock (gate)
        {
            activeRequests--;
            quietSince = clock.GetUtcNow();
        }
    }

    private sealed class RequestLease(ZevBackgroundActivity owner) : IDisposable
    {
        private ZevBackgroundActivity? current = owner;
        public void Dispose() => Interlocked.Exchange(ref current, null)?.Exit();
    }
}

public sealed class ZevBackgroundActivityMiddleware(RequestDelegate next)
{
    private static readonly object ObservationKey=new();
    public static void ConfirmObservation(HttpContext context)
    {
        if(context.Items[ObservationKey] is ZevBackgroundActivity.ObservationLease lease)lease.Confirm();
    }
    public async Task InvokeAsync(HttpContext context, ZevBackgroundActivity activity)
    {
        // Ordinary reads/writes, auth failures and long-lived requests remain
        // active. Only an exact server-tagged, authorized cache read may downgrade.
        var probe = (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
            (context.Request.Path.Equals("/api/health/live", StringComparison.OrdinalIgnoreCase) ||
             context.Request.Path.Equals("/api/health/ready", StringComparison.OrdinalIgnoreCase));
        if (probe) { await next(context); return; }
        var observer=HttpMethods.IsGet(context.Request.Method)&&context.Request.Path==ZevActivityEndpoints.Path&&
            context.Request.Query.Count==0&&!ZevActivityEndpoints.HasPayload(context)&&ReferenceEquals(context.GetEndpoint()?.Metadata
                .GetMetadata<ZevPassiveObservationMetadata>(),ZevPassiveObservationMetadata.Instance);
        if(observer)
        {
            var lease=activity.EnterObservation();context.Items[ObservationKey]=lease;
            var success=false;
            try
            {
                await next(context);
                success=context.Response.StatusCode==StatusCodes.Status200OK&&!context.RequestAborted.IsCancellationRequested;
            }
            finally { context.Items.Remove(ObservationKey);lease.Complete(success); }
            return;
        }
        using var request = activity.Enter();
        await next(context);
    }
}

public static class ZevBackgroundActivityRegistration
{
    public static IServiceCollection AddZevBackgroundActivity(this IServiceCollection services)
    {
        services.AddSingleton<ZevBackgroundActivitySettings>();
        services.AddSingleton<ZevBackgroundActivity>();
        services.AddSingleton<ZevActivityCache>();
        services.AddSingleton<ZevBackgroundAdmission>();
        services.AddHttpClient("zev-background", client => client.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(ZevBackgroundActivityPublisher.Handler);
        services.AddHostedService<ZevBackgroundActivityPublisher>();
        return services;
    }

    public static IApplicationBuilder UseZevBackgroundActivity(this IApplicationBuilder app)
    {
        if (app.ApplicationServices.GetRequiredService<ZevBackgroundActivitySettings>().Enabled)
            app.UseMiddleware<ZevBackgroundActivityMiddleware>();
        return app;
    }
}
