using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Release;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobileTrainingCelebrationStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,string? code,CancellationToken ct)
    {
        if(actor.TrainingGeneration<=0||actor.Role is not (MobileRole.Player or MobileRole.Fan))throw MobilePassingGameStore.Denied();
        if(configuration["TrainingHub:EducationalCelebrationsEnabled"]!="true"||configuration["TrainingHub:EducationalAchievementsEnabled"]!="true"||configuration["TrainingHub:DeliveryEnabled"]!="true"||
           configuration["TrainingHub:EnrollmentEnabled"]!="true"||
           (actor.Role==MobileRole.Fan&&(configuration["TrainingHub:FanEnrollmentEnabled"]!="true"||
            AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"]))))throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_educational_celebrations(@sid,@generation,@identity,@phone,@role,@expires,@operation,@code)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value=actor.Role==MobileRole.Player?"player":"fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("operation",NpgsqlDbType.Text).Value=code is null?"read":"ack";
                command.Parameters.Add("code",NpgsqlDbType.Text).Value=(object?)code??DBNull.Value;
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>4096)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
                if(!ValidProjection(doc.RootElement))throw MobilePassingGameStore.Unavailable();
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState is "22023" or "40001"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    private static readonly string[] Catalog=["first_lesson","first_assessment","learning_consistency","football_scholar","first_football_iq","football_iq_explorer","football_iq_scholar"];
    internal static bool ValidProjection(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=3||
            !e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||status.GetString()!="available"||
            !e.TryGetProperty("catalog_version",out var version)||version.ValueKind!=JsonValueKind.Number||
            !version.TryGetInt32(out var v)||v!=1||
            !e.TryGetProperty("unseen",out var items)||items.ValueKind!=JsonValueKind.Array||items.GetArrayLength()>Catalog.Length)return false;
        int previous=-1;
        foreach(var item in items.EnumerateArray())
        {
            if(item.ValueKind!=JsonValueKind.String)return false;
            var index=Array.IndexOf(Catalog,item.GetString());
            if(index<=previous)return false;
            previous=index;
        }
        return true;
    }
    internal static async Task<string> ReadCode(HttpRequest request,CancellationToken ct)
    {
        if(request.Query.Count!=0||!request.HasJsonContentType()||request.ContentLength is >256)throw MobilePassingGameStore.Invalid();
        var buffer=new byte[257];var total=0;
        while(total<buffer.Length){var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);if(n==0)break;total+=n;}
        if(total==0||total>256)throw MobilePassingGameStore.Invalid();
        try{
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=1||
                !e.TryGetProperty("code",out var code)||code.ValueKind!=JsonValueKind.String||!Catalog.Contains(code.GetString()))
                throw MobilePassingGameStore.Invalid();
            return code.GetString()!;
        }catch(JsonException){throw MobilePassingGameStore.Invalid();}
    }
}

public static class MobileTrainingCelebrationEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingCelebration(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/hub/training-celebrations",
            (HttpContext context,MobileTrainingCelebrationStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),null,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingEducationalCelebrations")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapPost("/api/mobile/hub/training-celebrations",
            (HttpContext context,MobileTrainingCelebrationStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var code=await MobileTrainingCelebrationStore.ReadCode(context.Request,ct);
                    return await store.ExecuteAsync(actor,code,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("AcknowledgeMobileTrainingEducationalCelebration")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
