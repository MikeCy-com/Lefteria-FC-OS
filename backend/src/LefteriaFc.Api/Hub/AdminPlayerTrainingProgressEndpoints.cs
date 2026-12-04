using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminPlayerTrainingProgressEndpoints
{
    public static IEndpointRouteBuilder MapAdminPlayerTrainingProgress(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/hub/players/{playerId}/training-progress",ReadAsync)
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminPlayerTrainingProgress")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> ReadAsync(string playerId,HttpContext context,
        WebAdminService auth,WebAdminConnections connections,IWebAdminSecrets secrets,
        IConfiguration configuration,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        var session=await auth.CurrentAsync(cookie,ct);
        if(session is null||!secrets.IsToken(cookie))return Failure(401,"not_authenticated");
        const string owner="lefteria_fc_academy";
        if(session.User.Role!="super_admin"||!AdminPermissions.Has(session.User.Role,"academy:write")||
            !session.User.Organizations.Any(o=>o.Id==owner))
            return Failure(403,"training_progress_denied");
        if(context.Request.Query.Count!=0||context.Request.ContentLength is >0||
            context.Request.Headers.ContainsKey("Transfer-Encoding")||
            playerId.Length is <1 or >128||playerId.Any(char.IsControl))
            return Failure(422,"training_progress_invalid");
        if(configuration["TrainingHub:Player360ProgressEnabled"]!="true"||
           configuration["TrainingHub:EducationalAchievementsEnabled"]!="true"||
           configuration["TrainingHub:DeliveryEnabled"]!="true"||
           configuration["TrainingHub:EnrollmentEnabled"]!="true")
            return Failure(503,"training_progress_disabled");
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.read_admin_player_training_progress(@digest,@owner,@player)::text",connection){CommandTimeout=10};
            command.Parameters.Add("digest",NpgsqlDbType.Text).Value=secrets.TokenDigest(cookie!);
            command.Parameters.Add("owner",NpgsqlDbType.Text).Value=owner;
            command.Parameters.Add("player",NpgsqlDbType.Text).Value=playerId;
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>4096)return Failure(503,"training_progress_unavailable");
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=5||
                !e.TryGetProperty("organization_id",out var org)||org.ValueKind!=JsonValueKind.String||org.GetString()!=owner||
                !e.TryGetProperty("player_id",out var player)||player.ValueKind!=JsonValueKind.String||player.GetString()!=playerId||
                !e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||
                !e.TryGetProperty("catalog_version",out var version)||version.ValueKind!=JsonValueKind.Number||!version.TryGetInt32(out var v)||v!=1||
                !e.TryGetProperty("items",out var items)||items.ValueKind!=JsonValueKind.Array)
                return Failure(503,"training_progress_unavailable");
            if(status.GetString()=="not_enrolled")
            {
                if(items.GetArrayLength()!=0)return Failure(503,"training_progress_unavailable");
            }
            else
            {
                var projection=JsonSerializer.SerializeToElement(new{status=status.GetString(),catalog_version=v,items});
                if(!MobileTrainingAchievementStore.ValidProjection(projection))return Failure(503,"training_progress_unavailable");
            }
            return Results.Content(raw,"application/json");
        }
        catch(PostgresException e)when(e.SqlState=="42501"){return Failure(403,"training_progress_denied");}
        catch(PostgresException e)when(e.SqlState=="22023"){return Failure(422,"training_progress_invalid");}
        catch(NpgsqlException){return Failure(503,"training_progress_unavailable");}
        catch(JsonException){return Failure(503,"training_progress_unavailable");}
    }

    private static IResult Failure(int status,string code)=>
        Results.Json(new WebAdminError("Educational progress unavailable.",code),statusCode:status);
}
