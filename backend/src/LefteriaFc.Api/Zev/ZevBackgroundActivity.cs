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

    public IDisposable Enter()
    {
        lock (gate)
        {
            activeRequests++;
            quietSince = clock.GetUtcNow();
        }
        return new RequestLease(this);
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
    public async Task InvokeAsync(HttpContext context, ZevBackgroundActivity activity)
    {
        // Only these exact deployment probes are excluded. Admin health, failed auth,
        // public reads and long-lived requests still hold or restart the quiet period.
        var probe = (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
            (context.Request.Path.Equals("/api/health/live", StringComparison.OrdinalIgnoreCase) ||
             context.Request.Path.Equals("/api/health/ready", StringComparison.OrdinalIgnoreCase));
        if (probe) { await next(context); return; }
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
