using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Api.Identity;
using LefteriaFc.Api.Release;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TrainingDeliveryAnswer([property:JsonRequired] Guid QuestionId,[property:JsonRequired] int SelectedIndex);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TrainingDeliveryRequest(string Operation,string? Locale=null,Guid? AssignmentId=null,
    Guid? UnitVersionId=null,TrainingDeliveryAnswer[]? Answers=null,bool? RemindersEnabled=null,bool? AutoReleaseEnabled=null);

public sealed class MobileTrainingDeliveryStore(LefteriaDbContext database,IConfiguration configuration)
{
    private static readonly JsonSerializerOptions Json=new(){PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower};
    private static readonly HashSet<string> EmptyStatuses=["not_released","no_approved_unit","legacy_transition_required",
        "classification_review_required","unit_review_required","locked","no_approved_next_unit"];

    public async Task<JsonElement> ExecuteAsync(MobileSession actor,TrainingDeliveryRequest body,int noticeVersion,bool assessmentFeedback,CancellationToken ct)
    {
        if(actor.TrainingGeneration<=0 || actor.Role is not (MobileRole.Player or MobileRole.Fan)) throw Denied();
        if(configuration["TrainingHub:DeliveryEnabled"]!="true" || configuration["TrainingHub:EnrollmentEnabled"]!="true" ||
           (actor.Role==MobileRole.Fan && (configuration["TrainingHub:FanEnrollmentEnabled"]!="true" ||
             AcademyMvpBoundary.Disabled(configuration["LEFTERIA_ACADEMY_MVP_ONLY"])))) throw Unavailable();
        var autoPreference=body.Operation is "read_auto_release" or "set_auto_release";
        if(autoPreference && ((noticeVersion==4&&actor.Role!=MobileRole.Fan) ||
                           (noticeVersion==5&&actor.Role!=MobileRole.Player)))throw Denied();
        Validate(body,noticeVersion);
        if(assessmentFeedback&&(noticeVersion!=3||body.Operation!="submit"))throw Invalid();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                var args=assessmentFeedback?"(@sid,@generation,@identity,@phone,@role,@expires,@assignment,@version,@answers)::text":autoPreference?"(@sid,@generation,@identity,@phone,@role,@expires,@enabled)::text":"(@sid,@generation,@identity,@phone,@role,@expires,@operation,@locale,@assignment,@version,@answers"+
                    (noticeVersion==3?",@enabled":"")+")::text";
                var function=assessmentFeedback?"hub.mobile_training_assessment_feedback":autoPreference
                    ? (noticeVersion==5?"hub.mobile_training_academy_auto_preference":"hub.mobile_training_fan_auto_preference")
                    : noticeVersion switch
                {
                    3=>"hub.mobile_training_delivery_with_reminders",
                    2=>"hub.mobile_training_delivery_with_quiz_notice",
                    1=>"hub.mobile_training_delivery_with_notice",
                    _=>"hub.mobile_training_delivery"
                };
                await using var command=new NpgsqlCommand("SELECT "+function+args,(NpgsqlConnection)database.Database.GetDbConnection());
                void Param(string name,NpgsqlDbType type,object? value)=>command.Parameters.Add(name,type).Value=value??DBNull.Value;
                Param("sid",NpgsqlDbType.Uuid,actor.DeviceSessionId);
                Param("generation",NpgsqlDbType.Bigint,actor.TrainingGeneration);
                Param("identity",NpgsqlDbType.Uuid,actor.IdentityId);
                Param("phone",NpgsqlDbType.Text,actor.NormalizedPhone);
                Param("role",NpgsqlDbType.Text,actor.Role==MobileRole.Player?"player":"fan");
                Param("expires",NpgsqlDbType.TimestampTz,actor.ExpiresAt);
                if(autoPreference)Param("enabled",NpgsqlDbType.Boolean,body.AutoReleaseEnabled);
                else
                {
                    if(!assessmentFeedback)
                    {
                        Param("operation",NpgsqlDbType.Text,body.Operation);
                        Param("locale",NpgsqlDbType.Text,body.Locale);
                        if(noticeVersion==3)Param("enabled",NpgsqlDbType.Boolean,body.RemindersEnabled);
                    }
                    Param("assignment",NpgsqlDbType.Uuid,body.AssignmentId);
                    Param("version",NpgsqlDbType.Uuid,body.UnitVersionId);
                    Param("answers",NpgsqlDbType.Jsonb,body.Answers is null?null:JsonSerializer.Serialize(body.Answers,Json));
                }
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(raw is null || raw.Length>(assessmentFeedback?250000:150000)) throw Unavailable();
                using var doc=JsonDocument.Parse(raw);
                var result=doc.RootElement;
                if(!ValidProjection(result,body,noticeVersion,assessmentFeedback)) throw Unavailable();
                return result.Clone();
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch(PostgresException e) when(e.SqlState=="42501") { throw Denied(); }
        catch(PostgresException e) when(e.SqlState is "22023" or "40001") { throw Invalid(); }
        catch(NpgsqlException) { throw Unavailable(); }
        catch(JsonException) { throw Unavailable(); }
    }

    private static void Validate(TrainingDeliveryRequest b,int noticeVersion)
    {
        if(b.Operation is "read_auto_release" or "set_auto_release")
        {
            if(noticeVersion is not (4 or 5)||b.RemindersEnabled is not null||b.Locale is not null||b.AssignmentId is not null||
              b.UnitVersionId is not null||b.Answers is not null||
              (b.Operation=="set_auto_release")!=(b.AutoReleaseEnabled is not null))throw Invalid();
            return;
        }
        if(noticeVersion is 4 or 5||b.AutoReleaseEnabled is not null)throw Invalid();
        if(b.Operation=="set_reminders")
        {
            if(noticeVersion!=3||b.RemindersEnabled is null||b.Locale is not null||b.AssignmentId is not null||
              b.UnitVersionId is not null||b.Answers is not null)throw Invalid();
            return;
        }
        if(b.RemindersEnabled is not null||b.Operation is not ("read" or "release" or "complete" or "assessment" or "submit" or "advance") ||
          (b.Operation=="release"?b.Locale is not ("el" or "en"):b.Locale is not null) ||
          (b.Operation is "read" or "release" ? b.AssignmentId is not null || b.UnitVersionId is not null :
             b.AssignmentId is null || b.UnitVersionId is null || b.AssignmentId==Guid.Empty || b.UnitVersionId==Guid.Empty) ||
          (b.Operation=="submit" ? b.Answers is null || b.Answers.Length is <3 or >20 ||
            b.Answers.Any(a=>a is null || a.QuestionId==Guid.Empty || a.SelectedIndex is <0 or >3) ||
            b.Answers.Select(a=>a.QuestionId).Distinct().Count()!=b.Answers.Length : b.Answers is not null))
            throw Invalid();
    }

    // Reject unexpected fields at every nesting level, including accidental
    // quiz answer keys. The SQL result never becomes an unrestricted DTO.
    private static bool Shape(JsonElement e,params string[] keys)=>
        e.ValueKind==JsonValueKind.Object && e.EnumerateObject().Count()==keys.Length &&
        e.EnumerateObject().Select(p=>p.Name).Distinct().Count()==keys.Length &&
        keys.All(k=>e.TryGetProperty(k,out _));
    private static bool Text(JsonElement e,int max)=>e.ValueKind==JsonValueKind.String && e.GetString()!.Length is >0 && e.GetString()!.Length<=max;
    private static bool Id(JsonElement e)=>e.ValueKind==JsonValueKind.String&&e.TryGetGuid(out var id)&&id!=Guid.Empty;
    private static bool Time(JsonElement e)=>e.ValueKind==JsonValueKind.String&&e.TryGetDateTimeOffset(out _);
    private static bool Number(JsonElement e,int min,int max)=>e.ValueKind==JsonValueKind.Number&&e.TryGetInt32(out var n)&&n>=min&&n<=max;
    private static bool Bool(JsonElement e)=>e.ValueKind is JsonValueKind.True or JsonValueKind.False;
    private static bool Grade(JsonElement e)=>Number(e.GetProperty("total"),3,20)&&
        Number(e.GetProperty("score"),0,e.GetProperty("total").GetInt32())&&Time(e.GetProperty("submitted_at"));
    private static bool ValidFeedback(JsonElement e,TrainingDeliveryAnswer[] answers)
    {
        var items=e.GetProperty("feedback");var total=e.GetProperty("total").GetInt32();
        if(items.ValueKind!=JsonValueKind.Array||items.GetArrayLength()!=total||answers.Length!=total)return false;
        var submitted=answers.Select(a=>a.QuestionId).ToHashSet();
        var sequence=0;var correct=0;
        foreach(var item in items.EnumerateArray())
        {
            if(!Shape(item,"question_id","sequence","correct","explanation")||!Id(item.GetProperty("question_id"))||
                !submitted.Remove(item.GetProperty("question_id").GetGuid())||
                !Number(item.GetProperty("sequence"),++sequence,sequence)||!Bool(item.GetProperty("correct")))return false;
            var explanation=item.GetProperty("explanation");
            if(explanation.ValueKind!=JsonValueKind.String||explanation.GetString()!.Length>4000)return false;
            if(item.GetProperty("correct").GetBoolean())correct++;
        }
        return submitted.Count==0&&correct==e.GetProperty("score").GetInt32();
    }
    private static bool ValidProjection(JsonElement e,TrainingDeliveryRequest b,int noticeVersion,bool assessmentFeedback)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var status)||!Text(status,40))return false;
        var s=status.GetString()!;
        if(b.Operation is "read_auto_release" or "set_auto_release")
            return s=="auto_release_preferences"&&Shape(e,"status","available","enabled")&&
                Bool(e.GetProperty("available"))&&Bool(e.GetProperty("enabled"))&&
                (b.AutoReleaseEnabled is null||e.GetProperty("enabled").GetBoolean()==b.AutoReleaseEnabled);
        var hasPreference=e.TryGetProperty("quiz_reminders_enabled",out var preference);
        if(hasPreference&&(noticeVersion!=3||!Bool(preference)))return false;
        if(b.Operation=="set_reminders"&&(!hasPreference||preference.GetBoolean()!=b.RemindersEnabled))return false;
        if(EmptyStatuses.Contains(s))return hasPreference?b.Operation is not ("assessment" or "submit")&&
            Shape(e,"status","quiz_reminders_enabled"):Shape(e,"status");
        if(s=="released")
        {
            string[] keys=["status","assignment_id","unit_version_id","unit_number","released_at","locale","objective",
                 "estimated_minutes","lesson","lesson_completed_at","assessment","clock"];
            var hasNotice=e.TryGetProperty("lesson_ready_notice",out var notice);
            var hasQuizNotice=e.TryGetProperty("quiz_ready_notice",out var quizNotice);
            if(noticeVersion>=1)keys=[..keys,"lesson_ready_notice"];
            if(noticeVersion>=2)keys=[..keys,"quiz_ready_notice"];
            if(hasPreference)keys=[..keys,"quiz_reminders_enabled","quiz_reminder"];
            var hasReminder=e.TryGetProperty("quiz_reminder",out var reminder);
            if(b.Operation is "assessment" or "submit" || !Shape(e,keys) ||
              (hasNotice&&(!Bool(notice)||(notice.ValueKind==JsonValueKind.True&&
                e.GetProperty("lesson_completed_at").ValueKind!=JsonValueKind.Null))) ||
              !Id(e.GetProperty("assignment_id"))||!Id(e.GetProperty("unit_version_id"))||
              !Number(e.GetProperty("unit_number"),1,520)||!Time(e.GetProperty("released_at"))||
              !Text(e.GetProperty("locale"),2)||e.GetProperty("locale").GetString() is not ("el" or "en")||
              !Text(e.GetProperty("objective"),500)||!Number(e.GetProperty("estimated_minutes"),1,30))return false;
            if(b.Operation=="complete"&&(e.GetProperty("assignment_id").GetGuid()!=b.AssignmentId||
              e.GetProperty("unit_version_id").GetGuid()!=b.UnitVersionId))return false;
            var lesson=e.GetProperty("lesson");var clock=e.GetProperty("clock");var grade=e.GetProperty("assessment");
            return Shape(lesson,"title","body","revision_id")&&Text(lesson.GetProperty("title"),180)&&
                Text(lesson.GetProperty("body"),20000)&&Id(lesson.GetProperty("revision_id"))&&
                (e.GetProperty("lesson_completed_at").ValueKind==JsonValueKind.Null||Time(e.GetProperty("lesson_completed_at")))&&
                (grade.ValueKind==JsonValueKind.Null||(Shape(grade,"score","total","submitted_at")&&Grade(grade)))&&
                Shape(clock,"practice_at","quiz_at","next_at","quiz_ready","next_ready")&&
                Time(clock.GetProperty("practice_at"))&&Time(clock.GetProperty("quiz_at"))&&Time(clock.GetProperty("next_at"))&&
                Bool(clock.GetProperty("quiz_ready"))&&Bool(clock.GetProperty("next_ready"))&&
                (!hasReminder||(Bool(reminder)&&(!reminder.GetBoolean()||
                    (preference.GetBoolean()&&grade.ValueKind==JsonValueKind.Null))))&&
                (!hasQuizNotice||(Bool(quizNotice)&&(quizNotice.ValueKind!=JsonValueKind.True||clock.GetProperty("quiz_ready").GetBoolean())));
        }
        if(b.Operation is not ("assessment" or "submit"))return false;
        if(s=="assessed")
        {
            string[] keys=["status","assignment_id","unit_version_id","score","total","submitted_at"];
            if(assessmentFeedback)keys=[..keys,"feedback"];
            return Shape(e,keys)&&Matches(e,b)&&Grade(e)&&
                (!assessmentFeedback||(b.Operation=="submit"&&b.Answers is not null&&ValidFeedback(e,b.Answers)));
        }
        if(s!="ready"||b.Operation!="assessment"||!Shape(e,"status","assignment_id","unit_version_id","questions")||!Matches(e,b))
            return false;
        var questions=e.GetProperty("questions");
        if(questions.ValueKind!=JsonValueKind.Array||questions.GetArrayLength() is <3 or >20)return false;
        var ids=new HashSet<Guid>();var sequence=0;
        foreach(var q in questions.EnumerateArray())
        {
            if(!Shape(q,"id","sequence","prompt","choices")||!Id(q.GetProperty("id"))||
              !ids.Add(q.GetProperty("id").GetGuid())||!Number(q.GetProperty("sequence"),++sequence,sequence)||
              !Text(q.GetProperty("prompt"),500))return false;
            var choices=q.GetProperty("choices");
            if(choices.ValueKind!=JsonValueKind.Array||choices.GetArrayLength()!=4||
              choices.EnumerateArray().Any(c=>!Text(c,500)))return false;
        }
        return true;
    }
    private static bool Matches(JsonElement e,TrainingDeliveryRequest b)=>Id(e.GetProperty("assignment_id"))&&
      Id(e.GetProperty("unit_version_id"))&&e.GetProperty("assignment_id").GetGuid()==b.AssignmentId&&
      e.GetProperty("unit_version_id").GetGuid()==b.UnitVersionId;
    private static MobileAuthException Denied()=>new(MobileAuthFaultKind.Forbidden,MobileAuthErrorCode.RoleUnavailable,"Training Hub access denied.");
    private static MobileAuthException Invalid()=>new(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid or stale learning action.");
    private static MobileAuthException Unavailable()=>new(MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.AccountUnavailable,"Training Hub delivery is not available.");
}

public static class MobileTrainingDeliveryEndpoints
{
    public static IEndpointRouteBuilder MapMobileTrainingDelivery(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/mobile/hub/training-delivery",
            (HttpContext context,TrainingDeliveryRequest body,MobileTrainingDeliveryStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(()=>
                {
                    if(context.Request.Query.Count!=0 || context.Request.ContentLength is >16384)
                        throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid learning request.");
                    var capability=context.Request.Headers["X-Lefteria-Lesson-Notice"];
                    var feedback=context.Request.Headers["X-Lefteria-Assessment-Feedback"];
                    if(feedback.Count!=0&&(feedback.Count!=1||feedback[0]!="1"))
                        throw new MobileAuthException(MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid learning request.");
                    return store.ExecuteAsync(MobilePrincipal.Read(context.User),body,
                        capability.Count!=1?0:capability[0] switch {"5"=>5,"4"=>4,"3"=>3,"2"=>2,"1"=>1,_=>0},feedback.Count==1,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingDelivery")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
