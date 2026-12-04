using System.Text.Json;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Release;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobileTrainingShareStore(LefteriaDbContext database,IConfiguration configuration)
{
    internal static bool ValidCode(string? code)=>code is "first_lesson" or "first_assessment" or "learning_consistency" or
        "football_scholar" or "first_football_iq" or "football_iq_explorer" or "football_iq_scholar";
    internal static bool ValidFormat(string? format)=>format is "story" or "square";
    internal static async Task<(string Code,string Format)> ReadRequestAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=256;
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
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=2||
                !e.TryGetProperty("code",out var c)||c.ValueKind!=JsonValueKind.String||
                !e.TryGetProperty("format",out var f)||f.ValueKind!=JsonValueKind.String||
                !ValidCode(c.GetString())||!ValidFormat(f.GetString()))throw MobilePassingGameStore.Invalid();
            return(c.GetString()!,f.GetString()!);
        }
        catch(JsonException){throw MobilePassingGameStore.Invalid();}
    }

    internal static bool ValidProjection(JsonElement e,string code,string format)=>
        e.ValueKind==JsonValueKind.Object&&e.EnumerateObject().Count()==4&&
        e.TryGetProperty("status",out var s)&&s.ValueKind==JsonValueKind.String&&s.GetString()=="authorized"&&
        e.TryGetProperty("catalog_version",out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out var version)&&version==1&&
        e.TryGetProperty("code",out var c)&&c.ValueKind==JsonValueKind.String&&c.GetString()==code&&ValidCode(code)&&
        e.TryGetProperty("format",out var f)&&f.ValueKind==JsonValueKind.String&&f.GetString()==format&&ValidFormat(format);

    public async Task<JsonElement> ExecuteAsync(MobileSession actor,string code,string format,CancellationToken ct)
    {
        // Only independently reviewed adult Fan learners can use this route.
        // Guardian-operated sharing will use a separate endpoint and scope.
        if(actor.TrainingGeneration<=0||actor.Role!=MobileRole.Fan)throw MobilePassingGameStore.Denied();
        if(!ValidCode(code)||!ValidFormat(format))throw MobilePassingGameStore.Invalid();
        if(configuration["TrainingHub:EducationalSharingEnabled"]!="true"||
           configuration["TrainingHub:EducationalAchievementsEnabled"]!="true"||
           configuration["TrainingHub:DeliveryEnabled"]!="true"||
           configuration["TrainingHub:EnrollmentEnabled"]!="true"||
           configuration["TrainingHub:FanEnrollmentEnabled"]!="true"||
           AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"]))throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_educational_share(@sid,@generation,@identity,@phone,'fan',@expires,@code,@format)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("code",NpgsqlDbType.Text).Value=code;
                command.Parameters.Add("format",NpgsqlDbType.Text).Value=format;
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>512)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
                if(!ValidProjection(doc.RootElement,code,format))throw MobilePassingGameStore.Unavailable();
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }
}

public static class MobileTrainingShareEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingShare(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/hub/training-achievements/share",
            (HttpContext context,MobileTrainingShareStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var (code,format)=await MobileTrainingShareStore.ReadRequestAsync(context.Request,ct);
                    return await store.ExecuteAsync(actor,code,format,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingEducationalShare")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
