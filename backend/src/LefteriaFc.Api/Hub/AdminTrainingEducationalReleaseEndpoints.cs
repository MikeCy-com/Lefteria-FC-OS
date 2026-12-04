using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingEducationalReleaseEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ReleaseRequest(string Operation,int? ExpectedRevision=null,
        bool? AdultEnabled=null,bool? GuardianEnabled=null,Guid? ApprovalReference=null,bool? Attested=null);

    public static IEndpointRouteBuilder MapAdminTrainingEducationalRelease(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/hub/training-educational-release",
            (ReleaseRequest body,WebAdminService auth,WebAdminConnections connections,
             IWebAdminSecrets secrets,IConfiguration configuration,HttpContext context,CancellationToken ct)=>
                Execute(body,auth,connections,secrets,configuration,context,ct))
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingEducationalRelease")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> Execute(ReleaseRequest body,WebAdminService auth,
        WebAdminConnections connections,IWebAdminSecrets secrets,IConfiguration configuration,
        HttpContext context,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        var session=await auth.CurrentAsync(cookie,ct);
        if(session is null)throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role!="super_admin"||!AdminPermissions.Has(session.User.Role,"academy:write")||
            !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy"))
            throw new WebAdminException(403,"training_release_denied","Academy Super Admin required.");
        if(context.Request.Query.Count!=0||body.Operation is not ("read" or "update")||
            (body.Operation=="read"?(body.ExpectedRevision is not null||body.AdultEnabled is not null||
             body.GuardianEnabled is not null||body.ApprovalReference is not null||body.Attested is not null):
             body.ExpectedRevision is null or <0 or >2147483645||body.AdultEnabled is null||body.GuardianEnabled is null||
             body.ApprovalReference is null||body.ApprovalReference==Guid.Empty||body.Attested!=true))
            throw new WebAdminException(422,"training_release_invalid","Invalid release decision.");
        // Read and stop remain possible with the optional approval writer
        // switched off. Enabling requires both the configured writer and SQL gate.
        if(body.Operation=="update"&&(body.AdultEnabled==true||body.GuardianEnabled==true)&&
            configuration["TrainingHub:EducationalReleaseAdminEnabled"]!="true")
            throw new WebAdminException(503,"training_release_disabled","Educational release changes are disabled.");
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand("""
                SELECT hub.admin_manage_training_educational_release(@digest,@operation,@expected,
                  @adult,@guardian,@approval,@attested)::text
                """,connection){CommandTimeout=10};
            void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
            Param("digest",NpgsqlDbType.Text,secrets.TokenDigest(cookie!));
            Param("operation",NpgsqlDbType.Text,body.Operation);
            Param("expected",NpgsqlDbType.Integer,body.ExpectedRevision);
            Param("adult",NpgsqlDbType.Boolean,body.AdultEnabled);
            Param("guardian",NpgsqlDbType.Boolean,body.GuardianEnabled);
            Param("approval",NpgsqlDbType.Uuid,body.ApprovalReference);
            Param("attested",NpgsqlDbType.Boolean,body.Attested);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>512)return Results.Problem(statusCode:503);
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=4||
                !e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||
                status.GetString() is not ("available" or "unavailable")||
                !e.TryGetProperty("revision",out var r)||r.ValueKind!=JsonValueKind.Number||
                !r.TryGetInt32(out var revision)||revision<0||
                !e.TryGetProperty("adult_enabled",out var adult)||adult.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                !e.TryGetProperty("guardian_enabled",out var guardian)||guardian.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return Results.Problem(statusCode:503);
            if(status.GetString()=="unavailable"&&(revision!=0||adult.GetBoolean()||guardian.GetBoolean()))
                return Results.Problem(statusCode:503);
            if(body.Operation=="update"&&(status.GetString()!="available"||revision!=body.ExpectedRevision+1||
                adult.GetBoolean()!=body.AdultEnabled||guardian.GetBoolean()!=body.GuardianEnabled))
                return Results.Problem(statusCode:503);
            return Results.Content(raw,"application/json");
        }
        catch(PostgresException e)when(e.SqlState is "42501" or "23505" or "40001" or "22023" or "55000")
        {
            throw new WebAdminException(e.SqlState switch{
                "42501"=>403,"23505" or "40001"=>409,"55000"=>503,_=>422
            },"training_release_rejected","Release decision rejected or the review has changed.");
        }
        catch(NpgsqlException){return Results.Problem(statusCode:503);}
        catch(JsonException){return Results.Problem(statusCode:503);}
    }
}
