using System.Text.Json;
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
        string? LookupKind=null,string? LookupValue=null,
        int? ExpectedActiveVersion=null,DateOnly? SeasonStart=null,DateOnly? SeasonEnd=null,
        DateOnly? AgeReferenceDate=null,string[]? Bands=null,bool? FanRequested=null,Guid? FanCaseReference=null,
        Guid? ContentId=null,Guid? RevisionId=null,long? ContentVersion=null,int? DecisionVersion=null,
        string? Locale=null,string? Topic=null,string? Reason=null,
        string? Position=null,int? UnitNumber=null,int? UnitVersion=null,Guid? QuizId=null,
        string? Objective=null,int? EstimatedMinutes=null);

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
        if(body.Operation is "unit_list" or "unit_inspect" or "unit_approve" or "unit_withdraw")
            return await ManageUnit(body,connections,secrets,cookie!,context,ct);
        if(body.Position is not null || body.UnitNumber is not null || body.UnitVersion is not null ||
           body.QuizId is not null || body.Objective is not null || body.EstimatedMinutes is not null)
            throw new WebAdminException(422,"training_review_invalid","Invalid review request.");
        if(body.Operation is "lesson_read" or "lesson_approve" or "lesson_withdraw")
            return await ManageLesson(body,connections,secrets,cookie!,context,ct);
        if(body.ContentId is not null || body.RevisionId is not null || body.ContentVersion is not null ||
           body.DecisionVersion is not null || body.Locale is not null || body.Topic is not null || body.Reason is not null)
            throw new WebAdminException(422,"training_review_invalid","Invalid review request.");
        if(body.Operation is "policy_list" or "policy_prepare" or "policy_activate" or "policy_disable")
            return await ManagePolicy(body,connections,secrets,cookie!,context,ct);
        if(context.Request.Query.Count!=0 ||
            body.ExpectedActiveVersion is not null || body.SeasonStart is not null || body.SeasonEnd is not null ||
            body.AgeReferenceDate is not null || body.Bands is not null || body.FanRequested is not null || body.FanCaseReference is not null ||
            body.Operation is not ("availability" or "fan_read" or "fan_verify" or "fan_verify_adult" or "fan_revoke" or "legacy_read" or "legacy_verify" or "select_learner") ||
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

    private static async Task<IResult> ManageUnit(ReviewRequest body,WebAdminConnections connections,
        IWebAdminSecrets secrets,string cookie,HttpContext context,CancellationToken ct)
    {
        if(context.Request.Query.Count!=0 || body.IdentityId is not null || body.Role is not null ||
           body.ProofMethod is not null || body.CaseReference is not null || body.ExpectedPlayerId is not null ||
           body.LookupKind is not null || body.LookupValue is not null || body.RevisionId is not null ||
           body.ContentVersion is not null || body.Topic is not null ||
           body.ExpectedActiveVersion is not null || body.SeasonStart is not null || body.SeasonEnd is not null ||
           body.AgeReferenceDate is not null || body.Bands is not null || body.FanRequested is not null ||
           body.FanCaseReference is not null || body.PolicyVersion is not >0 ||
           body.AgeBand is not ("U6" or "U8" or "U10" or "U12" or "U14" or "U16" or "U18") ||
           body.Locale is not ("el" or "en") ||
           body.Position is not ("all" or "goalkeeper" or "defender" or "fullback" or "midfielder" or "winger" or "striker") ||
           body.UnitNumber is null or <1 or >520 || body.ContentId==Guid.Empty || body.QuizId==Guid.Empty ||
           body.Fingerprint is {Length:>64} || body.Objective is {Length:>500} || body.Reason is {Length:>250})
            throw new WebAdminException(422,"training_curriculum_invalid","Invalid curriculum request.");
        await using var connection=await connections.OpenAsync(ct);
        await using var command=new NpgsqlCommand("""
            SELECT hub.admin_training_curriculum(@digest,@operation,@policy,@band,@locale,@position,@number,
              @expected,@lesson,@decision,@quiz,@fingerprint,@objective,@minutes,@reason,@attested)::text
            """,connection);
        void Param(string name,NpgsqlDbType type,object? value)=>
            command.Parameters.Add(name,type).Value=value??DBNull.Value;
        Param("digest",NpgsqlDbType.Text,secrets.TokenDigest(cookie));
        Param("operation",NpgsqlDbType.Text,body.Operation[5..]);
        Param("policy",NpgsqlDbType.Integer,body.PolicyVersion);
        Param("band",NpgsqlDbType.Text,body.AgeBand);
        Param("locale",NpgsqlDbType.Text,body.Locale);
        Param("position",NpgsqlDbType.Text,body.Position);
        Param("number",NpgsqlDbType.Integer,body.UnitNumber);
        Param("expected",NpgsqlDbType.Integer,body.UnitVersion);
        Param("lesson",NpgsqlDbType.Uuid,body.ContentId);
        Param("decision",NpgsqlDbType.Integer,body.DecisionVersion);
        Param("quiz",NpgsqlDbType.Uuid,body.QuizId);
        Param("fingerprint",NpgsqlDbType.Text,body.Fingerprint);
        Param("objective",NpgsqlDbType.Text,body.Objective);
        Param("minutes",NpgsqlDbType.Integer,body.EstimatedMinutes);
        Param("reason",NpgsqlDbType.Text,body.Reason);
        Param("attested",NpgsqlDbType.Boolean,body.Attested);
        try
        {
            var raw=await command.ExecuteScalarAsync(ct) as string;
            return raw is null?Results.Problem(statusCode:503):Results.Content(raw,"application/json");
        }
        catch(PostgresException e) when(e.SqlState=="PX003")
        {
            throw new WebAdminException(409,"repeat_lesson","Choose a different lesson for this unit.");
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "23505" or "23514" or "23503" or "22023" or "40001" or "55000")
        {
            throw new WebAdminException(e.SqlState switch {
                "42501"=>403,"23505" or "23503" or "40001"=>409,"55000"=>503,_=>422
            },"training_curriculum_rejected","Curriculum review not accepted or the source has changed.");
        }
    }

    private static async Task<IResult> ManageLesson(ReviewRequest body,WebAdminConnections connections,
        IWebAdminSecrets secrets,string cookie,HttpContext context,CancellationToken ct)
    {
        if(context.Request.Query.Count!=0 || body.IdentityId is not null || body.Role is not null ||
           body.ProofMethod is not null || body.CaseReference is not null || body.ExpectedPlayerId is not null ||
           body.Fingerprint is not null || body.LookupKind is not null || body.LookupValue is not null ||
           body.ExpectedActiveVersion is not null || body.SeasonStart is not null || body.SeasonEnd is not null ||
           body.AgeReferenceDate is not null || body.Bands is not null || body.FanRequested is not null ||
           body.FanCaseReference is not null || body.ContentId is null || body.ContentId==Guid.Empty ||
           body.PolicyVersion is not >0 || body.AgeBand is not ("U6" or "U8" or "U10" or "U12" or "U14" or "U16" or "U18") ||
           body.Locale is not ("el" or "en") || body.Topic is {Length:>24} || body.Reason is {Length:>250} ||
           (body.Operation=="lesson_read" ? body.RevisionId is not null || body.ContentVersion is not null ||
               body.DecisionVersion is not null || body.Topic is not null || body.Reason is not null || body.Attested is not null
               : body.RevisionId is null || body.RevisionId==Guid.Empty || body.ContentVersion is not >0 ||
                 body.DecisionVersion is null or <0 || body.Topic is null || body.Reason is null || body.Attested!=true))
            throw new WebAdminException(422,"training_lesson_invalid","Invalid lesson review request.");
        await using var connection=await connections.OpenAsync(ct);
        await using var command=new NpgsqlCommand("""
            SELECT hub.admin_manage_training_lesson_band(@digest,@operation,@content,@policy,@band,@locale,
              @revision,@content_version,@expected,@topic,@reason,@attested)::text
            """,connection);
        void Param(string name,NpgsqlDbType type,object? value)=>
            command.Parameters.Add(name,type).Value=value??DBNull.Value;
        Param("digest",NpgsqlDbType.Text,secrets.TokenDigest(cookie));
        Param("operation",NpgsqlDbType.Text,body.Operation[7..]);
        Param("content",NpgsqlDbType.Uuid,body.ContentId);
        Param("policy",NpgsqlDbType.Integer,body.PolicyVersion);
        Param("band",NpgsqlDbType.Text,body.AgeBand);
        Param("locale",NpgsqlDbType.Text,body.Locale);
        Param("revision",NpgsqlDbType.Uuid,body.RevisionId);
        Param("content_version",NpgsqlDbType.Bigint,body.ContentVersion);
        Param("expected",NpgsqlDbType.Integer,body.DecisionVersion);
        Param("topic",NpgsqlDbType.Text,body.Topic);
        Param("reason",NpgsqlDbType.Text,body.Reason);
        Param("attested",NpgsqlDbType.Boolean,body.Attested);
        try
        {
            var raw=await command.ExecuteScalarAsync(ct) as string;
            return raw is null?Results.Problem(statusCode:503):Results.Content(raw,"application/json");
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "23505" or "23514" or "23503" or "22023" or "40001" or "55000")
        {
            throw new WebAdminException(e.SqlState switch {
                "42501"=>403,"23505" or "23503" or "40001"=>409,"55000"=>503,_=>422
            },"training_lesson_rejected","Lesson review not accepted or the source has changed.");
        }
    }

    private static async Task<IResult> ManagePolicy(ReviewRequest body,WebAdminConnections connections,
        IWebAdminSecrets secrets,string cookie,HttpContext context,CancellationToken ct)
    {
        if(context.Request.Query.Count!=0 || body.IdentityId is not null || body.Role is not null ||
           body.AgeBand is not null || body.ProofMethod is not null || body.ExpectedPlayerId is not null ||
           body.Fingerprint is not null || body.LookupKind is not null || body.LookupValue is not null ||
           body.Bands is {Length:>13} || body.Bands?.Any(b=>b is null || b.Length>3)==true)
            throw new WebAdminException(422,"training_policy_invalid","Invalid policy request.");
        await using var connection=await connections.OpenAsync(ct);
        await using var command=new NpgsqlCommand("""
            SELECT hub.admin_manage_training_age_policy(@digest,@operation,@version,@expected,
              @start,@end,@reference,@bands,@fan,@approval,@fan_approval,@attested)::text
            """,connection);
        void Param(string name,NpgsqlDbType type,object? value)=>
            command.Parameters.Add(name,type).Value=value??DBNull.Value;
        Param("digest",NpgsqlDbType.Text,secrets.TokenDigest(cookie));
        Param("operation",NpgsqlDbType.Text,body.Operation[7..]);
        Param("version",NpgsqlDbType.Integer,body.PolicyVersion);
        Param("expected",NpgsqlDbType.Integer,body.ExpectedActiveVersion);
        Param("start",NpgsqlDbType.Date,body.SeasonStart);
        Param("end",NpgsqlDbType.Date,body.SeasonEnd);
        Param("reference",NpgsqlDbType.Date,body.AgeReferenceDate);
        Param("bands",NpgsqlDbType.Jsonb,body.Bands is null?null:JsonSerializer.Serialize(body.Bands));
        Param("fan",NpgsqlDbType.Boolean,body.FanRequested);
        Param("approval",NpgsqlDbType.Uuid,body.CaseReference);
        Param("fan_approval",NpgsqlDbType.Uuid,body.FanCaseReference);
        Param("attested",NpgsqlDbType.Boolean,body.Attested);
        try
        {
            var raw=await command.ExecuteScalarAsync(ct) as string;
            return raw is null?Results.Problem(statusCode:503):Results.Content(raw,"application/json");
        }
        catch(PostgresException e) when(e.SqlState is "42501" or "23505" or "23514" or "23503" or "22023" or "40001" or "55000")
        {
            throw new WebAdminException(e.SqlState switch {
                "42501"=>403,"23505" or "23503" or "40001"=>409,"55000"=>503,_=>422
            },"training_policy_rejected","Policy operation not accepted or the active version has changed.");
        }
    }
}
