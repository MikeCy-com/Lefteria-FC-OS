using System.Text.Json.Serialization;
using LefteriaFc.Api.WebAdmin;
using LefteriaFc.Application.WebAdmin;
using LefteriaFc.Domain.AdminAuth;
using LefteriaFc.Infrastructure.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public static class AdminTrainingReviewEndpoints
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record ReviewRequest(string Operation,Guid? IdentityId=null,string? Role=null,
        int? PolicyVersion=null,string? AgeBand=null,string? ProofMethod=null,Guid? CaseReference=null,
        string? ExpectedPlayerId=null,string? Fingerprint=null,bool? Attested=null,
        string? LookupKind=null,string? LookupValue=null);

    public static IEndpointRouteBuilder MapAdminTrainingReviews(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/hub/training-reviews",
            (ReviewRequest body,WebAdminService auth,WebAdminConnections connections,
             IWebAdminSecrets secrets,IConfiguration configuration,HttpContext context,CancellationToken ct)=>
                Execute(body,auth,connections,secrets,configuration,context,ct))
            .RequireAuthorization(WebAdminServices.Policy).WithName("AdminTrainingReview")
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> Execute(ReviewRequest body,WebAdminService auth,
        WebAdminConnections connections,IWebAdminSecrets secrets,IConfiguration configuration,
        HttpContext context,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="private, no-store";
        context.Response.Headers.Pragma="no-cache";
        var cookie=context.Request.Cookies[WebAdminServices.CookieName];
        var session=await auth.CurrentAsync(cookie,ct);
        if(session is null) throw new WebAdminException(401,"not_authenticated","Sign in again.");
        if(session.User.Role!="super_admin" || !AdminPermissions.Has(session.User.Role,"academy:write") ||
           !session.User.Organizations.Any(o=>o.Id=="lefteria_fc_academy"))
            throw new WebAdminException(403,"training_review_denied","Academy Super Admin required.");
        if(configuration["TrainingHub:AdminReviewEnabled"]!="true")
        {
            if(body.Operation=="availability") return Results.Json(new {status="disabled"});
            throw new WebAdminException(503,"training_review_disabled","Training Hub review is not enabled.");
        }
        if(context.Request.Query.Count!=0 ||
            body.Operation is not ("availability" or "fan_read" or "fan_verify" or "fan_revoke" or "legacy_read" or "legacy_verify" or "select_learner") ||
            body.ExpectedPlayerId is {Length:>128} || body.Fingerprint is {Length:>64} ||
            body.AgeBand is {Length:>3} || body.Role is {Length:>8} || body.ProofMethod is {Length:>32} ||
            body.LookupKind is {Length:>8} || body.LookupValue is {Length:>128} ||
            (body.Operation=="select_learner" ? body.LookupKind is null || body.LookupValue is null ||
                body.Role is not ("player" or "fan") || body.IdentityId is not null || body.PolicyVersion is not null ||
                body.AgeBand is not null || body.ProofMethod is not null || body.CaseReference is not null ||
                body.ExpectedPlayerId is not null || body.Fingerprint is not null || body.Attested is not null
                : body.LookupKind is not null || body.LookupValue is not null))
            throw new WebAdminException(422,"training_review_invalid","Invalid review request.");
        await using var connection=await connections.OpenAsync(ct);
        await using var command=new NpgsqlCommand(body.Operation=="select_learner"
            ? "SELECT hub.admin_select_training_learner(@digest,@role,@lookup_kind,@lookup_value)::text"
            : """
            SELECT hub.admin_training_review(@digest,@operation,@identity,@role,@policy,
              @band,@method,@case,@player,@fingerprint,@attested)::text
            """,connection);
        void Param(string name,NpgsqlDbType type,object? value)=>
            command.Parameters.Add(name,type).Value=value??DBNull.Value;
        Param("digest",NpgsqlDbType.Text,secrets.TokenDigest(cookie!));
        if(body.Operation=="select_learner")
        {
            Param("role",NpgsqlDbType.Text,body.Role);
            Param("lookup_kind",NpgsqlDbType.Text,body.LookupKind);
            Param("lookup_value",NpgsqlDbType.Text,body.LookupValue);
        }
        else
        {
        Param("operation",NpgsqlDbType.Text,body.Operation);
        Param("identity",NpgsqlDbType.Uuid,body.IdentityId);
        Param("role",NpgsqlDbType.Text,body.Role);
        Param("policy",NpgsqlDbType.Integer,body.PolicyVersion);
        Param("band",NpgsqlDbType.Text,body.AgeBand);
        Param("method",NpgsqlDbType.Text,body.ProofMethod);
        Param("case",NpgsqlDbType.Uuid,body.CaseReference);
        Param("player",NpgsqlDbType.Text,body.ExpectedPlayerId);
        Param("fingerprint",NpgsqlDbType.Text,body.Fingerprint);
        Param("attested",NpgsqlDbType.Boolean,body.Attested);
        }
        try
        {
            var raw=await command.ExecuteScalarAsync(ct) as string;
            return raw is null?Results.Problem(statusCode:503):Results.Content(raw,"application/json");
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "23505" or "23514" or "23503" or "22023" or "40001" or "55000")
        {
            throw new WebAdminException(e.SqlState switch {
                "42501"=>403,"23505" or "23503" or "40001"=>409,"55000"=>503,_=>422
            },"training_review_rejected","Review not accepted or the source has changed.");
        }
    }
}
