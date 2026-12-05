using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingCohortScheduleEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ScheduleRequest(string Operation,int? ReleaseRevision=null,
        Guid? ApprovalReference=null,bool? Attested=null);

    public static IEndpointRouteBuilder MapAdminTrainingCohortSchedule(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/hub/training-cohort-schedule",
            (ScheduleRequest body,WebAdminService auth,WebAdminConnections connections,
             IWebAdminSecrets secrets,IConfiguration configuration,HttpContext context,CancellationToken ct)=>
                Execute(body,auth,connections,secrets,configuration,context,ct))
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingCohortSchedule")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> Execute(ScheduleRequest body,WebAdminService auth,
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
            throw new WebAdminException(403,"training_cohort_schedule_denied","Academy Super Admin required.");
        if(context.Request.Query.Count!=0||body.Operation is not ("read" or "approve" or "revoke")||
            (body.Operation=="read"?(body.ReleaseRevision is not null||body.ApprovalReference is not null||body.Attested is not null):
             body.ReleaseRevision is null or <1||body.ApprovalReference is null||
             body.ApprovalReference==Guid.Empty||body.Attested!=true))
            throw new WebAdminException(422,"training_cohort_schedule_invalid","Invalid schedule decision.");
        if(body.Operation=="approve"&&configuration["TrainingHub:CohortScheduleAdminEnabled"]!="true")
            throw new WebAdminException(503,"training_cohort_schedule_disabled","Schedule approvals are disabled.");
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.admin_manage_training_cohort_schedule(@digest,@operation,@revision,@reference,@attested)::text",connection){CommandTimeout=10};
            void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
            Param("digest",NpgsqlDbType.Text,secrets.TokenDigest(cookie!));
            Param("operation",NpgsqlDbType.Text,body.Operation);
            Param("revision",NpgsqlDbType.Integer,body.ReleaseRevision);
            Param("reference",NpgsqlDbType.Uuid,body.ApprovalReference);
            Param("attested",NpgsqlDbType.Boolean,body.Attested);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>512)return Results.Problem(statusCode:503);
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=5||
                !e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||
                status.GetString() is not ("available" or "unavailable")||
                !e.TryGetProperty("release_revision",out var revision)||revision.ValueKind!=JsonValueKind.Number||
                !revision.TryGetInt32(out var n)||n<0||
                !e.TryGetProperty("approval",out var approval)||approval.ValueKind!=JsonValueKind.String||
                approval.GetString() is not ("not_approved" or "approved" or "revoked")||
                !e.TryGetProperty("eligible",out var eligible)||eligible.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                !e.TryGetProperty("evaluated_today",out var today)||today.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return Results.Problem(statusCode:503);
            if((eligible.GetBoolean()&&approval.GetString()!="approved")||
                (status.GetString()=="unavailable"&&(n!=0||approval.GetString()!="not_approved"||eligible.GetBoolean()||today.GetBoolean())))
                return Results.Problem(statusCode:503);
            if(body.Operation!="read"&&(status.GetString()!="available"||n!=body.ReleaseRevision||
                approval.GetString()!=(body.Operation=="approve"?"approved":"revoked")))
                return Results.Problem(statusCode:503);
            return Results.Content(raw,"application/json");
        }
        catch(PostgresException e)when(e.SqlState is "42501" or "23505" or "40001" or "22023" or "55000")
        {
            throw new WebAdminException(e.SqlState switch{
                "42501"=>403,"23505" or "40001"=>409,"55000"=>503,_=>422
            },"training_cohort_schedule_rejected","Schedule decision rejected or the release changed.");
        }
        catch(NpgsqlException){return Results.Problem(statusCode:503);}
        catch(JsonException){return Results.Problem(statusCode:503);}
    }
}
