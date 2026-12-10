using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Family;

public sealed class MobileAcademySportingConsentStore(LefteriaDbContext database,IConfiguration configuration)
{
    internal sealed record Request(string Player,string Operation,int? Policy,int? Revision,Guid? RequestId);
    private static MobileAuthException Invalid()=>new(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Μη έγκυρο αίτημα δημοσίευσης στατιστικών.");
    private static MobileAuthException Denied()=>new(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Η άδεια δεν είναι διαθέσιμη για αυτή τη σύνδεση.");
    private static MobileAuthException Unavailable()=>new(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.AccountUnavailable,"Η υπηρεσία άδειας δημοσίευσης δεν είναι προσωρινά διαθέσιμη.");

    internal static async Task<Request> ReadAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=1024;
        if(request.QueryString.HasValue||!request.HasJsonContentType()||request.ContentLength is >limit)throw Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=3});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||
                !e.TryGetProperty("player_id",out var p)||p.ValueKind!=JsonValueKind.String||
                p.GetString() is not {Length:>0 and <=128} player||string.IsNullOrWhiteSpace(player)||
                player!=player.Trim()||player.Any(char.IsControl)||
                !e.TryGetProperty("operation",out var op)||op.ValueKind!=JsonValueKind.String)throw Invalid();
            var operation=op.GetString();
            if(operation=="read"&&Exact(e,"player_id","operation"))return new(player,"read",null,null,null);
            if(operation is not ("grant" or "withdraw")||
                !Exact(e,"player_id","operation","policy_version","revision","request_id")||
                !e.TryGetProperty("policy_version",out var pv)||pv.ValueKind!=JsonValueKind.Number||
                !pv.TryGetInt32(out var policy)||policy!=1||
                !e.TryGetProperty("revision",out var rv)||rv.ValueKind!=JsonValueKind.Number||
                !rv.TryGetInt32(out var revision)||revision is <0 or >2147483645||
                !e.TryGetProperty("request_id",out var id)||id.ValueKind!=JsonValueKind.String||
                !id.TryGetGuid(out var requestId)||requestId==Guid.Empty)throw Invalid();
            return new(player,operation!,policy,revision,requestId);
        }
        catch(JsonException){throw Invalid();}
    }

    private static bool Exact(JsonElement e,params string[] fields)=>
        e.ValueKind==JsonValueKind.Object&&e.EnumerateObject().Count()==fields.Length&&
        e.EnumerateObject().Select(p=>p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(fields);

    internal static bool ValidProjection(JsonElement e,string player)=>
        Exact(e,"player_id","status","revision","policy_version","can_grant")&&
        e.GetProperty("player_id").ValueKind==JsonValueKind.String&&e.GetProperty("player_id").GetString()==player&&
        e.GetProperty("status").ValueKind==JsonValueKind.String&&
        e.GetProperty("status").GetString() is ("granted" or "not_granted")&&
        e.GetProperty("revision").ValueKind==JsonValueKind.Number&&
        e.GetProperty("revision").TryGetInt32(out var revision)&&revision is >=0 and <=2147483646&&
        (revision>0||e.GetProperty("status").GetString()=="not_granted")&&
        e.GetProperty("policy_version").ValueKind==JsonValueKind.Number&&
        e.GetProperty("policy_version").TryGetInt32(out var policy)&&policy==1&&
        e.GetProperty("can_grant").ValueKind is (JsonValueKind.True or JsonValueKind.False);

    internal async Task<JsonElement> ExecuteAsync(MobileSession actor,Request request,CancellationToken ct)
    {
        if(actor.Role!=MobileRole.Parent||actor.TrainingGeneration<=0)throw Denied();
        // Existing decisions can always be read or withdrawn. The independent
        // database gate is required for new opt-ins even if the API flag is on.
        var enabled=configuration["AcademySporting:GuardianConsentEnabled"]=="true";
        if(request.Operation=="grant"&&!enabled)throw Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT club.mobile_academy_sporting_consent(@sid,@generation,@identity,@phone,'parent',@expires,@player,@operation,@policy,@revision,@request)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
                Param("sid",NpgsqlDbType.Uuid,actor.DeviceSessionId);
                Param("generation",NpgsqlDbType.Bigint,actor.TrainingGeneration);
                Param("identity",NpgsqlDbType.Uuid,actor.IdentityId);
                Param("phone",NpgsqlDbType.Text,actor.NormalizedPhone);
                Param("expires",NpgsqlDbType.TimestampTz,actor.ExpiresAt.ToUniversalTime());
                Param("player",NpgsqlDbType.Text,request.Player);
                Param("operation",NpgsqlDbType.Text,request.Operation);
                Param("policy",NpgsqlDbType.Integer,request.Policy);
                Param("revision",NpgsqlDbType.Integer,request.Revision);
                Param("request",NpgsqlDbType.Uuid,request.RequestId);
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>1024)throw Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
                var result=doc.RootElement;
                if(!ValidProjection(result,request.Player))throw Unavailable();
                return JsonSerializer.SerializeToElement(new
                {
                    player_id=request.Player,status=result.GetProperty("status").GetString(),
                    revision=result.GetProperty("revision").GetInt32(),policy_version=1,
                    can_grant=enabled&&result.GetProperty("can_grant").GetBoolean()
                });
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState is "22023" or "23505" or "40001"){throw Invalid();}
        catch(PostgresException e)when(e.SqlState=="55000"){throw Unavailable();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }
}

public static class MobileAcademySportingConsentEndpoints
{
    public static IEndpointRouteBuilder MapMobileAcademySportingConsent(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/family/sporting-publication/consent",
            (HttpContext context,MobileAcademySportingConsentStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var request=await MobileAcademySportingConsentStore.ReadAsync(context.Request,ct);
                    return await store.ExecuteAsync(actor,request,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileAcademySportingConsent")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
