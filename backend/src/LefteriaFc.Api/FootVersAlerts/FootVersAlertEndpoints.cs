using System.Data.Common;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Messaging;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.FootVersAlerts;

namespace LefteriaFc.Api.FootVersAlerts;

public sealed record FootVersAlertStatus(bool Available, bool Subscribed, string? PublicKey,
    bool Messages, bool Meetups, Guid Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FootVersAlertSubscription(
    [property: JsonRequired] string Endpoint,
    [property: JsonRequired] bool Messages,
    [property: JsonRequired] bool Meetups,
    [property: JsonRequired] Guid Revision)
{
    public override string ToString() => "Private FootVers alert subscription";
}

public sealed class FootVersAlertPolicy(IConfiguration config, FootVersRegistry registry, WebPushDeliverySettings web)
{
    public bool Available => registry.Enabled && web.Enabled &&
        string.Equals(config["FootVers:WebPushEnabled"],"true",StringComparison.OrdinalIgnoreCase);
    public string? PublicKey => Available ? web.PublicKey : null;
}

public static class FootVersAlertEndpoints
{
    public static void AddFootVersAlerts(IServiceCollection services)
    {
        services.AddSingleton<FootVersAlertPolicy>();
        services.AddScoped<FootVersAlertStore>();
        services.AddHostedService<FootVersAlertWorker>();
    }

    public static void MapFootVersAlerts(IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/mobile/footvers/alerts")
            .RequireAuthorization(IdentityServices.Policy).WithTags("FootVers");

        Describe(group.MapGet("", (HttpContext http, FootVersAlertPolicy policy, FootVersAlertStore store,
            CancellationToken ct) => Handle(http,policy,store,"status",null,ct)), "ReadFootVersAlerts");
        Describe(group.MapPut("", (HttpContext http, FootVersAlertPolicy policy, FootVersAlertStore store,
            FootVersAlertSubscription request, CancellationToken ct) =>
                Handle(http,policy,store,"subscribe",request,ct)), "EnableFootVersAlerts");
        Describe(group.MapDelete("", (HttpContext http, FootVersAlertPolicy policy, FootVersAlertStore store,
            CancellationToken ct) => Handle(http,policy,store,"remove",null,ct)), "DisableFootVersAlerts");
    }

    private static void Describe(RouteHandlerBuilder route, string name) =>
        route.WithName(name).Produces<FootVersAlertStatus>().Produces(400).Produces(401)
            .Produces(403).Produces(409).Produces(503);

    private static async Task<IResult> Handle(HttpContext http, FootVersAlertPolicy policy,
        FootVersAlertStore store, string operation, FootVersAlertSubscription? request, CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        try
        {
            var actor=MobilePrincipal.Read(http.User);
            if(!actor.IsFootVers || actor.Role!=MobileRole.Fan || actor.TrainingGeneration<1)
                return Results.StatusCode(403);
            if(operation=="subscribe")
            {
                if(request is null || request.Revision == Guid.Empty || !(request.Messages || request.Meetups) ||
                    !WebPushEndpointPolicy.TryEndpoint(request.Endpoint,out var uri) || request.Endpoint!=uri.AbsoluteUri)
                    return Results.BadRequest();
                if(!policy.Available) return Results.StatusCode(503);
            }
            var state=await store.SubscriptionAsync(actor,operation,request?.Endpoint,
                request?.Messages,request?.Meetups,request?.Revision,ct);
            var enabled = policy.Available && state.Enabled;
            return Results.Ok(new FootVersAlertStatus(enabled,state.Messages || state.Meetups,
                enabled ? policy.PublicKey : null,state.Messages,state.Meetups,state.Revision));
        }
        catch(MobileAuthException) { return Results.Unauthorized(); }
        catch(Npgsql.PostgresException e) when (e.SqlState=="42501") { return Results.StatusCode(403); }
        catch(Npgsql.PostgresException e) when (e.SqlState is "23505" or "FV409") { return Results.Conflict(); }
        catch(DbException) { return Results.StatusCode(503); }
    }
}

// Separate queue from OS messages, school reminders and the coach clock.
// Registration determines the client. Never fan out a club subscription to FootVers.
internal sealed class FootVersAlertWorker(IServiceScopeFactory scopes, FootVersAlertPolicy policy,
    WebPushDeliverySender sender, ILogger<FootVersAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!policy.Available) return;
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(20));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!policy.Available) continue;
            try
            {
                using var scope=scopes.CreateScope();
                var store=scope.ServiceProvider.GetRequiredService<FootVersAlertStore>();
                var batch=await store.ClaimAsync(stoppingToken);
                if(batch.Count>5) throw new InvalidOperationException("FootVers batch exceeds limit");
                foreach(var job in batch)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    var endpoint=await store.RecheckAsync(job,stoppingToken);
                    var result="cancelled";
                    if(policy.Available && endpoint is not null)
                        result=(await sender.SendAsync(endpoint,stoppingToken)).Outcome;
                    await store.FinishAsync(job,result,stoppingToken);
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
            catch(Exception) { logger.LogWarning("FootVers notification cycle interrupted. Leases expire automatically."); }
        }
    }
}
