using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingCohortQueueEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record QueueRequest(string AgeBand,string Locale,string Focus,bool Attested);

    public static IEndpointRouteBuilder MapAdminTrainingCohortQueue(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/hub/training-cohort-brief",
            (QueueRequest body,WebAdminService auth,WebAdminConnections connections,
             IWebAdminSecrets secrets,IConfiguration configuration,HttpContext context,CancellationToken ct)=>
                Execute(body,auth,connections,secrets,configuration,context,ct))
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingCohortQueue")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> Execute(QueueRequest body,WebAdminService auth,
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
            throw new WebAdminException(403,"training_cohort_queue_denied","Academy Super Admin required.");
        if(context.Request.Query.Count!=0||body.AgeBand is not ("U6" or "U8" or "U10" or "U12" or "U14" or "U16" or "U18")||
            body.Locale is not ("el" or "en")||body.Focus is not ("passing_decisions" or "passing_execution")||!body.Attested)
            throw new WebAdminException(422,"training_cohort_queue_invalid","Invalid cohort editorial request.");
        if(configuration["TrainingHub:CohortQueueAdminEnabled"]!="true"||
           configuration["TrainingHub:CohortDemandEnabled"]!="true"||
           configuration["TrainingHub:DeliveryEnabled"]!="true")
            throw new WebAdminException(503,"training_cohort_queue_disabled","Cohort editorial requests are disabled.");
        try
        {
            await using var connection=await connections.OpenAsync(ct);
            await using var command=new NpgsqlCommand(
                "SELECT hub.admin_queue_training_cohort_brief(@digest,@band,@locale,@focus)::text",connection){CommandTimeout=10};
            command.Parameters.Add("digest",NpgsqlDbType.Text).Value=secrets.TokenDigest(cookie!);
            command.Parameters.Add("band",NpgsqlDbType.Text).Value=body.AgeBand;
            command.Parameters.Add("locale",NpgsqlDbType.Text).Value=body.Locale;
            command.Parameters.Add("focus",NpgsqlDbType.Text).Value=body.Focus;
            var raw=await command.ExecuteScalarAsync(ct) as string;
            if(string.IsNullOrEmpty(raw)||raw.Length>128)return Results.Problem(statusCode:503);
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=1||
                !e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||
                status.GetString() is not ("queued" or "already_requested" or "insufficient_demand" or "material_available" or "disabled" or "unavailable"))
                return Results.Problem(statusCode:503);
            return Results.Content(raw,"application/json");
        }
        catch(PostgresException e)when(e.SqlState is "42501" or "22023" or "23505" or "40001" or "55000")
        {
            throw new WebAdminException(e.SqlState switch{
                "42501"=>403,"22023"=>422,"23505" or "40001"=>409,_=>503
            },"training_cohort_queue_rejected","Cohort request rejected or the review changed.");
        }
        catch(NpgsqlException){return Results.Problem(statusCode:503);}
        catch(JsonException){return Results.Problem(statusCode:503);}
    }
}
