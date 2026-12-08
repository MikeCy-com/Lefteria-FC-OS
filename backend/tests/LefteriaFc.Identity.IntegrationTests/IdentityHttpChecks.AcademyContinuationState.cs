using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string AcademyContinuationStateFlag="TrainingHub:AcademyLessonContinuationStateEnabled";

    private static async Task ProbeAcademyContinuationStateAsync(HttpClient client,int code,
        Guid? assignment=null,Guid? revision=null,string suffix="",string? bearer=null,string? body=null)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,"/api/mobile/hub/training-delivery/lesson-continue/state"+suffix);
        if(bearer is not null) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
        if(body is not null) request.Content=new StringContent(body,Encoding.UTF8,"application/json");
        using var response=await client.SendAsync(request);
        Check.Equal(code,(int)response.StatusCode,"Wrong private Academy continuation state status.");
        Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},
            "Academy continuation state was not private/no-store.");
        var payload=await response.Content.ReadAsStringAsync();
        if(code==401)
        {
            using var challenge=JsonDocument.Parse(payload);
            Check.Equal(2,challenge.RootElement.EnumerateObject().Count(),"Authentication challenge disclosed additional fields.");
            Check.Equal("not_authenticated",challenge.RootElement.GetProperty("code").GetString(),"Unexpected challenge code.");
        }
        else if(code!=200)
            Check.Equal("",payload,"Academy continuation state denial disclosed private data.");
        else
        {
            using var document=JsonDocument.Parse(payload);
            var value=document.RootElement;
            if(assignment is { } exact)
            {
                Check.Equal(3,value.EnumerateObject().Count(),"Continuation metadata exposed fields outside the safe projection.");
                Check.Equal("can_continue",value.GetProperty("status").GetString(),"Exact authorized lesson was not offered.");
                Check.Equal(exact,value.GetProperty("assignment_id").GetGuid(),"Wrong scoped continuation assignment.");
                Check.Equal(revision!.Value,value.GetProperty("unit_version_id").GetGuid(),"Wrong scoped continuation revision.");
            }
            else
            {
                Check.Equal(1,value.EnumerateObject().Count(),"Unfinished/terminal refusal exposed private metadata.");
                Check.Equal("no_continuation",value.GetProperty("status").GetString(),"Unexpected continuation absence state.");
            }
        }
    }

    private static async Task VerifyAcademyContinuationStateHttpAsync(LefteriaDbContext db,HttpClient client,
        IConfiguration configuration,Guid owner,Guid assignment,Guid revision,int expected,bool offer=false,bool boundaries=false)
    {
        var oldState=configuration[AcademyContinuationStateFlag];
        var oldRead=configuration[AcademyLessonContinuationFlag];
        var oldFinish=configuration[AcademyLessonFinishFlag];
        var priorFinish=await db.Database.SqlQuery<bool>($"""
            SELECT academy_lesson_continuation_finish_enabled AS "Value" FROM hub.training_delivery_release
            WHERE approved_by={owner}
            """).SingleAsync();
        Check.True(!await db.Database.SqlQuery<bool>($"""
            SELECT academy_youth_cutoff_enabled AS "Value" FROM hub.training_delivery_release WHERE approved_by={owner}
            """).SingleAsync(),"Continuation fixture needs an untouched global cutoff beforehand.");
        Task<int> Cutoff(bool enabled)=>db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled={enabled},
              academy_youth_cutoff_approved_by=CASE WHEN {enabled} THEN {owner} ELSE NULL END,
              academy_youth_cutoff_approved_at=CASE WHEN {enabled} THEN clock_timestamp() ELSE NULL END
            WHERE singleton AND approved_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(to_jsonb(a),to_jsonb(s),to_jsonb(f),to_jsonb(n),to_jsonb(q),
              (SELECT count(*) FROM hub.training_learner_units x WHERE x.learner_id=a.learner_id),
              (SELECT count(*) FROM hub.training_unit_lesson_completions c WHERE c.assignment_id=a.id),
              (SELECT count(*) FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id))::text AS "Value"
            FROM hub.training_learner_units a
              LEFT JOIN hub.training_academy_lesson_starts s ON s.assignment_id=a.id AND s.unit_version_id=a.unit_version_id
              LEFT JOIN hub.training_academy_lesson_finish_receipts f ON f.assignment_id=a.id AND f.unit_version_id=a.unit_version_id
              LEFT JOIN hub.training_lesson_ready_notices n ON n.assignment_id=a.id AND n.unit_version_id=a.unit_version_id
              LEFT JOIN hub.training_quiz_notice_queue q ON q.assignment_id=a.id AND q.unit_version_id=a.unit_version_id
            WHERE a.id={assignment} AND a.unit_version_id={revision}
            """).SingleAsync();
        var before=await Snapshot();
        try
        {
            if(boundaries)
            {
                Check.True(oldState is null or "false","Continuation state host gate must be off by default.");
                await ProbeAcademyContinuationStateAsync(client,503);
                await ProbeAcademyContinuationStateAsync(client,401,bearer:"synthetic-invalid");
                configuration[AcademyContinuationStateFlag]="True";
                await ProbeAcademyContinuationStateAsync(client,503);
            }
            configuration[AcademyContinuationStateFlag]="true";
            configuration[AcademyLessonContinuationFlag]="true";
            configuration[AcademyLessonFinishFlag]="true";
            if(boundaries)
            {
                await ProbeAcademyContinuationStateAsync(client,403); // SQL cutoff and finish controls default off.
                await ProbeAcademyContinuationStateAsync(client,400,suffix:"?assignment_id="+Guid.NewGuid());
                await ProbeAcademyContinuationStateAsync(client,400,body:"{}");
            }
            await Cutoff(true);
            if(boundaries) await ProbeAcademyContinuationStateAsync(client,403); // cutoff alone does not permit finish
            await SetAcademyFinishDbGateAsync(db,owner,true);
            if(boundaries)
            {
                configuration[AcademyLessonFinishFlag]="false";
                await ProbeAcademyContinuationStateAsync(client,503);
                configuration[AcademyLessonFinishFlag]="true";
                configuration[AcademyLessonContinuationFlag]="false";
                await ProbeAcademyContinuationStateAsync(client,503);
                configuration[AcademyLessonContinuationFlag]="true";
            }
            await ProbeAcademyContinuationStateAsync(client,expected,offer?assignment:null,offer?revision:null);
            if(offer)
            {
                // Invalidate only the exact synthetic unit's lesson
                // publication, then restore its original time unchanged.
                var publishedAt=await db.Database.SqlQuery<DateTimeOffset>($"""
                    SELECT c.published_at AS "Value" FROM hub.content c JOIN hub.training_unit_versions v ON v.lesson_content_id=c.id
                    WHERE v.id={revision} AND c.organization_id='lefteria_fc_academy'
                    AND c.approved_by={owner} AND c.status='published'
                    """).SingleAsync();
                var changed=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE hub.content c SET status='approved',published_at=NULL FROM hub.training_unit_versions v
                    WHERE v.id={revision} AND c.id=v.lesson_content_id AND c.organization_id='lefteria_fc_academy'
                      AND c.approved_by={owner} AND c.status='published'
                    """);
                Check.Equal(1,changed,"Withdrawal probe must touch only the fixture's reviewed publication.");
                try
                {
                    await ProbeAcademyContinuationStateAsync(client,200);
                    await ProbeAcademyContinuationAsync(client,403,assignment,revision,versionHeaders:["2"]);
                }
                finally
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE hub.content c SET status='published',published_at={publishedAt.ToUniversalTime()}
                        FROM hub.training_unit_versions v WHERE v.id={revision} AND c.id=v.lesson_content_id
                          AND c.organization_id='lefteria_fc_academy' AND c.approved_by={owner} AND c.status='approved'
                        """);
                }
                await ProbeAcademyContinuationStateAsync(client,200,assignment,revision);
                var location=await db.Database.SqlQuery<Guid>($"""
                    SELECT site.id AS "Value" FROM hub.training_learner_units a
                    JOIN hub.training_learners l ON l.id=a.learner_id
                    JOIN club.players p ON p.id=l.academy_player_id AND p.organization_id=l.organization_id
                    JOIN club.academy_group_location_assignments g ON g.organization_id=p.organization_id
                      AND g.group_id=p.primary_academy_group_id
                    JOIN club.football_locations site ON site.id=g.location_id AND site.is_active
                    WHERE a.id={assignment} AND a.unit_version_id={revision} AND l.kind='academy_player'
                      AND l.organization_id='lefteria_fc_academy'
                    """).SingleAsync();
                var removed=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE club.football_locations SET is_active=false WHERE id={location} AND is_active
                    """);
                Check.Equal(1,removed,"Scope test must affect the exact synthetic current location only.");
                try { await ProbeAcademyContinuationStateAsync(client,403); }
                finally
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE club.football_locations SET is_active=true WHERE id={location} AND NOT is_active
                        """);
                }
                await ProbeAcademyContinuationStateAsync(client,200,assignment,revision);
                await VerifyAcademyContinuationStateDobWaitAsync(db,client,owner,assignment,revision);
                await ProbeAcademyContinuationStateAsync(client,200,assignment,revision);
            }
            Check.Equal(before,await Snapshot(),"Continuation discovery mutated lesson, receipt, grade or notice evidence.");
        }
        finally
        {
            configuration[AcademyContinuationStateFlag]=oldState;
            configuration[AcademyLessonContinuationFlag]=oldRead;
            configuration[AcademyLessonFinishFlag]=oldFinish;
            await SetAcademyFinishDbGateAsync(db,owner,priorFinish);
            await Cutoff(false);
        }
    }

    private static async Task VerifyAcademyContinuationStateDobWaitAsync(LefteriaDbContext db,HttpClient client,
        Guid owner,Guid assignment,Guid revision)
    {
        var player=await db.Database.SqlQuery<string>($"""
            SELECT l.academy_player_id AS "Value" FROM hub.training_learner_units a
              JOIN hub.training_learners l ON l.id=a.learner_id
            WHERE a.id={assignment} AND a.unit_version_id={revision} AND l.kind='academy_player'
              AND l.organization_id='lefteria_fc_academy'
            """).SingleAsync();
        var adultBirth=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var correctedBirth=adultBirth.AddDays(1);
        await using var correction=new NpgsqlConnection(db.Database.GetConnectionString());
        await correction.OpenAsync();
        await using var transaction=await correction.BeginTransactionAsync();
        await using(var key=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hub.training_academy_dob_key(@player))",
            correction,transaction){CommandTimeout=5})
        {
            key.Parameters.AddWithValue("player",player);
            await key.ExecuteNonQueryAsync();
        }
        var pending=ProbeAcademyContinuationStateAsync(client,403);
        var committed=false;
        try
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while(true)
            {
                if(pending.IsCompleted) throw new InvalidOperationException("Continuation state ignored the current DOB lock.");
                var blocked=await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM pg_stat_activity r WHERE r.datname=current_database()
                      AND r.wait_event='advisory' AND {correction.ProcessID}=ANY(pg_blocking_pids(r.pid))
                      AND strpos(r.query,'mobile_training_academy_lesson_continue_state')>0) AS "Value"
                    """).SingleAsync(timeout.Token);
                if(blocked) break;
                await Task.Delay(TimeSpan.FromMilliseconds(20),timeout.Token);
            }
            // Exact disposable profile. Use the same production advisory
            // key as #884; the change itself is a fixture-only write.
            await using var update=new NpgsqlCommand("""
                UPDATE club.academy_player_private_profiles SET birth_date_override=@corrected
                WHERE player_id=@player AND organization_id='lefteria_fc_academy' AND updated_by=@owner
                  AND birth_date_override=@adult
                """,correction,transaction){CommandTimeout=5};
            update.Parameters.AddWithValue("corrected",NpgsqlDbType.Date,correctedBirth);
            update.Parameters.AddWithValue("adult",NpgsqlDbType.Date,adultBirth);
            update.Parameters.AddWithValue("player",player);
            update.Parameters.AddWithValue("owner",owner);
            Check.Equal(1,await update.ExecuteNonQueryAsync(),"Only the exact synthetic DOB may be corrected.");
            await transaction.CommitAsync();
            committed=true;
            await pending.WaitAsync(TimeSpan.FromSeconds(12));
        }
        finally
        {
            if(!committed)
            {
                if(transaction.Connection is not null) await transaction.RollbackAsync();
                try { await pending.WaitAsync(TimeSpan.FromSeconds(12)); } catch (Exception) { }
            }
            else
            {
                var repaired=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE club.academy_player_private_profiles SET birth_date_override={adultBirth}
                    WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                      AND birth_date_override={correctedBirth}
                    """);
                Check.Equal(1,repaired,"Test must restore only the original synthetic DOB.");
            }
        }
    }

}
