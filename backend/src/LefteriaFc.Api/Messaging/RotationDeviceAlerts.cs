using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Api.Messaging;

public static class RotationDeviceAlerts
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record AlertRequest(string Operation,string Endpoint);

    public static IEndpointRouteBuilder MapRotationDeviceAlerts(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/mobile/calendar/match/{event_id}/rotation-alerts",
            (string event_id,AlertRequest body,HttpContext context,LefteriaDbContext db,WebPushDeliverySettings settings,CancellationToken ct)=>{
                context.Response.Headers.CacheControl="private, no-store";
                return MobileIdentityEndpoints.Execute(async()=>{
                    var actor=MobilePrincipal.Read(context.User);
                    if(actor.Role!=MobileRole.Coach || actor.TrainingGeneration<=0 || actor.DeviceSessionId==Guid.Empty)
                        throw new MobileAuthException(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Current coach session required.");
                    if(context.Request.Query.Count!=0 || event_id.Length is <1 or >128 ||
                        body.Operation is not ("status" or "enable" or "disable") || !WebPushEndpointPolicy.TryEndpoint(body.Endpoint,out _))
                        throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid rotation alert request.");
                    if(body.Operation=="enable" && !settings.Enabled)
                        throw new MobileAuthException(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.AccountUnavailable,"Device alerts are unavailable.");
                    var hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body.Endpoint)));
                    try
                    {
                        var saved=await db.Database.SqlQuery<bool>($"""
                            SELECT club.mobile_rotation_alert({actor.DeviceSessionId},{actor.TrainingGeneration},{actor.IdentityId},
                              {actor.NormalizedPhone},{actor.ExpiresAt},{event_id},{body.Operation},{hash},
                              {(body.Operation=="enable"?body.Endpoint:null)}::text) AS "Value"
                            """).SingleAsync(ct);
                        return new { enabled=saved };
                    }
                    catch(PostgresException ex) when(ex.SqlState=="42501" || ex.SqlState=="P0002")
                    { throw new MobileAuthException(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Current match assignment required."); }
                    catch(PostgresException ex) when(ex.SqlState=="40001")
                    { throw new MobileAuthException(MobileAuthFaultKind.Conflict,MobileAuthErrorCode.InvalidInput,"The device limit was reached."); }
                },context);
            }).RequireAuthorization(IdentityServices.Policy).ExcludeFromDescription().WithMobileErrors();
        return app;
    }
}

public sealed class RotationAlertWorker(IServiceScopeFactory scopes,WebPushDeliverySettings settings,
    WebPushDeliverySender sender,ILogger<RotationAlertWorker> logger) : BackgroundService
{
    private sealed record Lease(string Hash,Guid Token);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!settings.Enabled)return;
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(5));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await DispatchAsync(stoppingToken); }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){return;}
            catch(Exception){logger.LogWarning("Rotation alert dispatch could not complete.");}
        }
    }

    private async Task DispatchAsync(CancellationToken ct)
    {
        using var scope=scopes.CreateScope();
        var db=scope.ServiceProvider.GetRequiredService<LefteriaDbContext>();
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var connection=(NpgsqlConnection)db.Database.GetDbConnection();
            var leases=new List<Lease>();
            await using(var cmd=new NpgsqlCommand("SELECT endpoint_hash,token FROM club.claim_rotation_alerts(10)",connection))
            await using(var reader=await cmd.ExecuteReaderAsync(ct))
            {
                while(await reader.ReadAsync(ct))leases.Add(new(reader.GetString(0),reader.GetGuid(1)));
            }
            foreach(var lease in leases)
            {
                var endpoint=await db.Database.SqlQuery<string>($"""
                    SELECT coalesce(club.take_rotation_alert({lease.Hash},{lease.Token}),'') AS "Value"
                    """).SingleAsync(ct);
                if(endpoint.Length==0)continue;
                var (outcome,status)=await sender.SendAsync(endpoint,ct,rotationAlert:true);
                var result=status==429?"rate_limited":outcome;
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT club.finish_rotation_alert({lease.Hash},{lease.Token},{result})",ct);
            }
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }
}
