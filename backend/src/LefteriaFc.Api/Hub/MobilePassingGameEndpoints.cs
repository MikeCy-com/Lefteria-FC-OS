using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Release;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.TrainingHub;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed record PassingGameRequest(string Operation,Guid AssignmentId,Guid UnitVersionId,Guid? RequestId,Guid? RunId);

public sealed class MobilePassingGameStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,PassingGameRequest body,CancellationToken ct)
    {
        Authorize(actor,configuration);
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_passing_game(@sid,@generation,@identity,@phone,@role,@expires,@operation,@assignment,@version,@request,@run)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
                Param("sid",NpgsqlDbType.Uuid,actor.DeviceSessionId);
                Param("generation",NpgsqlDbType.Bigint,actor.TrainingGeneration);
                Param("identity",NpgsqlDbType.Uuid,actor.IdentityId);
                Param("phone",NpgsqlDbType.Text,actor.NormalizedPhone);
                Param("role",NpgsqlDbType.Text,actor.Role==MobileRole.Player?"player":"fan");
                Param("expires",NpgsqlDbType.TimestampTz,actor.ExpiresAt.ToUniversalTime());
                Param("operation",NpgsqlDbType.Text,body.Operation);
                Param("assignment",NpgsqlDbType.Uuid,body.AssignmentId);
                Param("version",NpgsqlDbType.Uuid,body.UnitVersionId);
                Param("request",NpgsqlDbType.Uuid,body.RequestId);
                Param("run",NpgsqlDbType.Uuid,body.RunId);
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>20000)throw Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=12});
                var result=doc.RootElement;
                if(!ValidProjection(result,body))throw Unavailable();
                return result.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw Denied();}
        catch(PostgresException e)when(e.SqlState is "22023" or "40001"){throw Invalid();}
        catch(NpgsqlException){throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        catch(ArgumentException){throw Unavailable();}
        catch(InvalidOperationException){throw Unavailable();}
    }

    internal static void Authorize(MobileSession actor,IConfiguration configuration)
    {
        if(actor.TrainingGeneration<=0||actor.Role is not (MobileRole.Player or MobileRole.Fan))throw Denied();
        if(configuration["TrainingHub:PassingGameEnabled"]!="true"||configuration["TrainingHub:DeliveryEnabled"]!="true"||
           configuration["TrainingHub:EnrollmentEnabled"]!="true"||
           (actor.Role==MobileRole.Fan&&(configuration["TrainingHub:FanEnrollmentEnabled"]!="true"||
            AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"]))))throw Unavailable();
    }

    private static bool ValidProjection(JsonElement e,PassingGameRequest body)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String)return false;
        if(status.GetString() is "locked" or "no_approved_scenario" or "run_in_progress" or "practice_limit")
            return e.EnumerateObject().Count()==1;
        string[] fields=["status","run_id","scenario_version_id","fingerprint","definition","title","objective","issued_at","expires_at"];
        if(status.GetString()!="issued"||e.EnumerateObject().Count()!=fields.Length||fields.Any(k=>!e.TryGetProperty(k,out _)))return false;
        if(!Id(e.GetProperty("run_id"),out var run)||!Id(e.GetProperty("scenario_version_id"),out _)||
           (body.RunId is not null&&body.RunId!=run)||e.GetProperty("fingerprint").GetString() is not {Length:64} fingerprint||
           fingerprint.Any(c=>c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))||
           !Text(e.GetProperty("title"),120)||!Text(e.GetProperty("objective"),500)||
           !e.GetProperty("issued_at").TryGetDateTimeOffset(out var issued)||
           !e.GetProperty("expires_at").TryGetDateTimeOffset(out var expires)||expires<=issued||
           expires-issued>TimeSpan.FromMinutes(15))return false;
        _=PassingReplayVerifier.DecodeDefinition(e.GetProperty("definition").GetRawText());
        return true;
    }

    internal static bool Id(JsonElement e,out Guid id)
    {id=Guid.Empty;return e.ValueKind==JsonValueKind.String&&e.TryGetGuid(out id)&&id!=Guid.Empty;}
    private static bool Text(JsonElement e,int max)=>e.ValueKind==JsonValueKind.String&&e.GetString() is {Length:>0} s&&s.Length<=max;
    internal static MobileAuthException Invalid()=>new(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid Football IQ request.");
    internal static MobileAuthException Denied()=>new(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Football IQ access denied.");
    internal static MobileAuthException Unavailable()=>new(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.AccountUnavailable,"Football IQ unavailable.");

    internal static async Task<PassingGameRequest> ReadRequestAsync(HttpRequest request,CancellationToken ct)
    {
        if(request.Query.Count!=0||!request.HasJsonContentType()||request.ContentLength is >4096)throw Invalid();
        // Bound both declared and chunked bodies before parsing. No unknown or
        // repeated property, score, identity or client authority is accepted.
        var buffer=new byte[4097];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>4096)throw Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=3});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=4||
               !e.TryGetProperty("operation",out var op)||op.ValueKind!=JsonValueKind.String||
               !e.TryGetProperty("assignment_id",out var a)||!Id(a,out var assignment)||
               !e.TryGetProperty("unit_version_id",out var v)||!Id(v,out var version))throw Invalid();
            var operation=op.GetString();
            if(operation=="start"&&e.TryGetProperty("request_id",out var requestId)&&Id(requestId,out var rid))
                return new(operation,assignment,version,rid,null);
            if(operation=="read"&&e.TryGetProperty("run_id",out var runId)&&Id(runId,out var run))
                return new(operation,assignment,version,null,run);
            throw Invalid();
        }
        catch(JsonException){throw Invalid();}
    }
}

public static class MobilePassingGameEndpoints
{
    public static IEndpointRouteBuilder MapMobilePassingGame(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/hub/football-iq/passing",
            (HttpContext context,MobilePassingGameStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var body=await MobilePassingGameStore.ReadRequestAsync(context.Request,ct);
                    return await store.ExecuteAsync(actor,body,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingGame")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
