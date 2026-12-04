using System.Text.Json;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminScopedTrainingProgressEndpoints
{
    public static IEndpointRouteBuilder MapAdminScopedTrainingProgress(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/hub/groups/{groupId}/players/{playerId}/training-progress",ReadAsync)
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminScopedTrainingProgress")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> ReadAsync(string groupId,string playerId,HttpContext context,
        WebAdminService auth,WebAdminConnections connections,IWebAdminSecrets secrets,
        IConfiguration configuration,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        var session=await auth.CurrentAsync(cookie,ct);
        if(session is null||!secrets.IsToken(cookie))return Failure(401,"not_authenticated");
        var role=session.User.Role;
        if(role is not ("manager" or "coach")||
           !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy")||
           !AdminPermissions.Has(role,role=="coach"?"training:read_assigned":"training:read"))
            return Failure(403,"scoped_training_progress_denied");
        if(context.Request.Query.Count!=0||context.Request.ContentLength is >0||
           context.Request.Headers.ContainsKey("Transfer-Encoding")||
           groupId.Length is <1 or >128||groupId.Any(char.IsControl)||
           playerId.Length is <1 or >128||playerId.Any(char.IsControl))
            return Failure(422,"scoped_training_progress_invalid");
        if(configuration["TrainingHub:DelegatedProgressEnabled"]!="true"||
           configuration["TrainingHub:DeliveryEnabled"]!="true"||
           configuration["TrainingHub:EnrollmentEnabled"]!="true")
            return Failure(503,"scoped_training_progress_disabled");
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.read_admin_scoped_training_progress(@digest,@group,@player)::text",connection){CommandTimeout=10};
            command.Parameters.Add("digest",NpgsqlDbType.Text).Value=secrets.TokenDigest(cookie!);
            command.Parameters.Add("group",NpgsqlDbType.Text).Value=groupId;
            command.Parameters.Add("player",NpgsqlDbType.Text).Value=playerId;
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>2048)return Failure(503,"scoped_training_progress_unavailable");
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=9||
               !Matches(e,"organization_id","lefteria_fc_academy")||!Matches(e,"player_id",playerId)||
               !Matches(e,"group_id",groupId)||!Matches(e,"status","available")||
               !Matches(e,"scope",role=="coach"?"group":"location")||
               !Count(e,"released_units",out var released)||!Count(e,"completed_lessons",out var lessons)||
               !Count(e,"assessed_units",out var assessed)||!Count(e,"practice_units",out var practice)||
               lessons>released||assessed>lessons||practice>released)
                return Failure(503,"scoped_training_progress_unavailable");
            return Results.Content(raw,"application/json");
        }
        catch(PostgresException e)when(e.SqlState=="42501"){return Failure(403,"scoped_training_progress_denied");}
        catch(PostgresException e)when(e.SqlState=="22023"){return Failure(422,"scoped_training_progress_invalid");}
        catch(NpgsqlException){return Failure(503,"scoped_training_progress_unavailable");}
        catch(JsonException){return Failure(503,"scoped_training_progress_unavailable");}
    }

    private static bool Matches(JsonElement e,string key,string expected)=>
        e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String&&v.GetString()==expected;
    private static bool Count(JsonElement e,string key,out int n)
    {
        n=0;
        return e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out n)&&n is >=0 and <=520;
    }
    private static IResult Failure(int status,string code)=>
        Results.Json(new WebAdminError("Scoped educational progress unavailable.",code),statusCode:status);
}
