using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobileTrainingGuardianShareStore(LefteriaDbContext database,IConfiguration configuration)
{
    internal sealed record Request(string Player,string Operation,int? Revision,Guid? RequestId,string? Code,string? Format);
    private static bool ValidCode(string? code)=>code is "first_lesson" or "first_assessment" or "learning_consistency" or
        "football_scholar" or "first_football_iq" or "football_iq_explorer" or "football_iq_scholar";
    private static bool ValidFormat(string? format)=>format is "story" or "square";
    internal static async Task<Request> ReadAsync(HttpRequest request,bool export,CancellationToken ct,bool list=false)
    {
        const int limit=1024;
        if(request.QueryString.HasValue||!request.HasJsonContentType()||request.ContentLength is >limit)
            throw MobilePassingGameStore.Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw MobilePassingGameStore.Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=3});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("player_id",out var p)||p.ValueKind!=JsonValueKind.String||
                p.GetString() is not {Length:>0 and <=128} player||string.IsNullOrWhiteSpace(player))
                throw MobilePassingGameStore.Invalid();
            if(list)
            {
                if(e.EnumerateObject().Count()!=1)throw MobilePassingGameStore.Invalid();
                return new(player,"list",null,null,null,null);
            }
            if(export)
            {
                if(e.EnumerateObject().Count()!=3||!e.TryGetProperty("code",out var c)||c.ValueKind!=JsonValueKind.String||
                    !e.TryGetProperty("format",out var f)||f.ValueKind!=JsonValueKind.String||
                    !ValidCode(c.GetString())||!ValidFormat(f.GetString()))throw MobilePassingGameStore.Invalid();
                return new(player,"export",null,null,c.GetString(),f.GetString());
            }
            if(!e.TryGetProperty("operation",out var op)||op.ValueKind!=JsonValueKind.String)
                throw MobilePassingGameStore.Invalid();
            if(op.GetString()=="read"&&e.EnumerateObject().Count()==2)return new(player,"read",null,null,null,null);
            if(op.GetString() is not ("grant" or "withdraw")||e.EnumerateObject().Count()!=4||
                !e.TryGetProperty("revision",out var rev)||rev.ValueKind!=JsonValueKind.Number||
                !rev.TryGetInt32(out var revision)||revision<0||revision>2147483645||
                !e.TryGetProperty("request_id",out var rid)||rid.ValueKind!=JsonValueKind.String||
                !rid.TryGetGuid(out var id)||id==Guid.Empty)throw MobilePassingGameStore.Invalid();
            return new(player,op.GetString()!,revision,id,null,null);
        }
        catch(JsonException){throw MobilePassingGameStore.Invalid();}
    }
    internal static bool ValidProjection(JsonElement e,Request request)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var s)||s.ValueKind!=JsonValueKind.String)return false;
        if(request.Operation=="list")
        {
            if(e.EnumerateObject().Count()!=3||s.GetString()!="available"||
                !e.TryGetProperty("catalog_version",out var cv)||cv.ValueKind!=JsonValueKind.Number||!cv.TryGetInt32(out var catalog)||catalog!=1||
                !e.TryGetProperty("earned",out var earned)||earned.ValueKind!=JsonValueKind.Array||earned.GetArrayLength()>7)return false;
            string[] codes=["first_lesson","first_assessment","learning_consistency","football_scholar","first_football_iq","football_iq_explorer","football_iq_scholar"];
            var previous=-1;
            foreach(var item in earned.EnumerateArray())
            {
                if(item.ValueKind!=JsonValueKind.String)return false;
                var index=Array.IndexOf(codes,item.GetString());
                if(index<=previous)return false;
                previous=index;
            }
            return true;
        }
        if(request.Operation=="export")
            return e.EnumerateObject().Count()==4&&s.GetString()=="authorized"&&
                e.TryGetProperty("catalog_version",out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out var version)&&version==1&&
                e.TryGetProperty("code",out var c)&&c.ValueKind==JsonValueKind.String&&c.GetString()==request.Code&&
                e.TryGetProperty("format",out var f)&&f.ValueKind==JsonValueKind.String&&f.GetString()==request.Format;
        return e.EnumerateObject().Count()==3&&s.GetString() is ("granted" or "not_granted")&&
            e.TryGetProperty("policy_version",out var policy)&&policy.ValueKind==JsonValueKind.Number&&policy.TryGetInt32(out var pv)&&pv==1&&
            e.TryGetProperty("revision",out var r)&&r.ValueKind==JsonValueKind.Number&&r.TryGetInt32(out var revision)&&revision>=0&&
            (revision>0||s.GetString()=="not_granted");
    }

    internal async Task<JsonElement> ExecuteAsync(MobileSession actor,Request request,CancellationToken ct)
    {
        if(actor.TrainingGeneration<=0||actor.Role!=MobileRole.Parent)throw MobilePassingGameStore.Denied();
        // Withdrawal must remain possible when sharing or delivery is disabled.
        if(request.Operation is not ("withdraw" or "read")&&(configuration["TrainingHub:GuardianEducationalSharingEnabled"]!="true"||
           configuration["TrainingHub:EducationalAchievementsEnabled"]!="true"||
           configuration["TrainingHub:DeliveryEnabled"]!="true"||
           configuration["TrainingHub:EnrollmentEnabled"]!="true"))throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                var export=request.Operation=="export";
                var list=request.Operation=="list";
                await using var command=new NpgsqlCommand(list?
                    "SELECT hub.mobile_training_guardian_earned_badges(@sid,@generation,@identity,@phone,'parent',@expires,@player)::text":export?
                    "SELECT hub.mobile_training_guardian_educational_share(@sid,@generation,@identity,@phone,'parent',@expires,@player,@code,@format)::text":
                    "SELECT hub.mobile_training_guardian_share_consent(@sid,@generation,@identity,@phone,'parent',@expires,@player,@operation,@revision,@request)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("player",NpgsqlDbType.Text).Value=request.Player;
                if(export)
                {
                    command.Parameters.Add("code",NpgsqlDbType.Text).Value=request.Code!;
                    command.Parameters.Add("format",NpgsqlDbType.Text).Value=request.Format!;
                }
                else if(!list)
                {
                    command.Parameters.Add("operation",NpgsqlDbType.Text).Value=request.Operation;
                    command.Parameters.Add("revision",NpgsqlDbType.Integer).Value=(object?)request.Revision??DBNull.Value;
                    command.Parameters.Add("request",NpgsqlDbType.Uuid).Value=(object?)request.RequestId??DBNull.Value;
                }
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>512)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
                if(!ValidProjection(doc.RootElement,request))throw MobilePassingGameStore.Unavailable();
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"||e.SqlState=="23505"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }
}

public static class MobileTrainingGuardianShareEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingGuardianShare(this IEndpointRouteBuilder endpoints)
    {
        foreach(var mode in new[]{"consent","share","earned"})
        {
            endpoints.MapPost("/api/mobile/hub/training-achievements/guardian/"+mode,
                (HttpContext context,MobileTrainingGuardianShareStore store,CancellationToken ct)=>
                {
                    context.Response.Headers.CacheControl="private, no-store";
                    context.Response.Headers.Pragma="no-cache";
                    return MobileIdentityEndpoints.Execute(async ()=>
                    {
                        var actor=MobilePrincipal.Read(context.User);
                        var request=await MobileTrainingGuardianShareStore.ReadAsync(context.Request,mode=="share",ct,mode=="earned");
                        return await store.ExecuteAsync(actor,request,ct);
                    },context);
                }).RequireAuthorization(IdentityServices.Policy)
                .WithName(mode=="share"?"MobileTrainingGuardianEducationalShare":mode=="earned"?"MobileTrainingGuardianEarnedBadges":"MobileTrainingGuardianShareConsent")
                .ExcludeFromDescription().WithMobileErrors();
        }
        return endpoints;
    }
}
