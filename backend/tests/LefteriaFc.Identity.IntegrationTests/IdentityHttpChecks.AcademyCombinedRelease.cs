using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task WithAcademyCombinedYouthCutoffAsync(
        LefteriaDbContext db,IConfiguration configuration,Guid owner,Func<Task> run)
    {
        var old=configuration[AcademyAgePathwayFlag];
        Check.True(old is null or "false","The age pathway must start default-off.");
        var changed=await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
              academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()
            WHERE singleton AND approved_by={owner} AND NOT academy_youth_cutoff_enabled
              AND academy_youth_cutoff_approved_by IS NULL AND academy_youth_cutoff_approved_at IS NULL
            """);
        Check.Equal(1,changed,"Joint fixture requires the exact synthetic default-off singleton.");
        try
        {
            configuration[AcademyAgePathwayFlag]="true";
            await run();
        }
        finally
        {
            configuration[AcademyAgePathwayFlag]=old;
            var reset=await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL
                WHERE singleton AND approved_by={owner} AND academy_youth_cutoff_approved_by={owner}
                """);
            Check.Equal(1,reset,"Restore only the joint fixture's scoped cutoff.");
        }
    }

    private static async Task VerifyAcademyCombinedReleaseAsync(
        LefteriaDbContext db,HttpClient client,IConfiguration configuration,string player,Guid owner,
        Guid assignment,Guid revision,DateOnly birthday,DateOnly younger,Guid sid,Guid identity,long generation,
        JsonElement reviewed,Func<DateOnly,Task> setFixtureBirth,Func<Task> retryExactStart)
    {
        const string query="?organization_id=lefteria_fc_academy";
        var legacyContent=Guid.NewGuid();
        var legacyRevision=Guid.NewGuid();
        var oldState=configuration[AcademyContinuationStateFlag];
        var oldFinish=configuration[AcademyLessonFinishFlag];

        async Task Denied(HttpMethod method,string path,object? body=null,int version=0)
        {
            using var request=new HttpRequestMessage(method,"/api/mobile/hub/"+path);
            if(body is not null) request.Content=JsonContent.Create(body);
            if(version>0) request.Headers.Add("X-Lefteria-Lesson-Notice",version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var response=await client.SendAsync(request);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"An old route became cacheable after the birthday.");
            Check.Equal(403,(int)response.StatusCode,$"An old route was not denied: {path}.");
            var payload=await response.Content.ReadAsStringAsync();
            if(payload.Length==0) return;
            using var json=JsonDocument.Parse(payload);
            var denied=json.RootElement;
            foreach(var field in new[]{"lesson","items","next","quiz","quizzes","questions","score","assignment_id","unit_version_id"})
                Check.True(!denied.TryGetProperty(field,out _),"An old route disclosed learning data after the birthday.");
        }
        async Task OldRoutes()
        {
            foreach(var version in new[]{0,3})
                await Denied(HttpMethod.Post,"training-delivery",new{operation="read"},version);
            await Denied(HttpMethod.Post,"training-delivery",new{operation="release",locale="el"},3);
            await Denied(HttpMethod.Post,"training-delivery",new{operation="assessment",assignment_id=assignment,unit_version_id=revision},3);
            await Denied(HttpMethod.Post,"training-delivery/lesson-start",new{assignment_id=assignment,unit_version_id=revision});
            await Denied(HttpMethod.Get,"player-classrooms"+query);
            await Denied(HttpMethod.Post,"player-quizzes/start"+query);
            await Denied(HttpMethod.Get,"player-quizzes/next"+query);
            await Denied(HttpMethod.Get,"learning/next"+query);
            await Denied(HttpMethod.Get,"education"+query);
            await Denied(HttpMethod.Post,"learning/complete"+query,new{content_id=legacyContent,revision_id=legacyRevision});
        }

        // Snapshot all Academy learning state for this identity except the separate
        // narrow finish receipt, which the finish fixture verifies independently.
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT jsonb_agg(to_jsonb(x) ORDER BY x.id) FROM hub.training_learner_units x WHERE x.learner_id=l.id),
              (SELECT to_jsonb(s) FROM hub.training_academy_lesson_starts s WHERE s.assignment_id=a.id),
              (SELECT to_jsonb(c) FROM hub.training_unit_lesson_completions c WHERE c.assignment_id=a.id),
              (SELECT to_jsonb(g) FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id),
              (SELECT to_jsonb(n) FROM hub.training_lesson_ready_notices n WHERE n.assignment_id=a.id),
              (SELECT to_jsonb(q) FROM hub.training_quiz_notice_queue q WHERE q.assignment_id=a.id),
              (SELECT jsonb_agg(to_jsonb(m) ORDER BY m.unit_number) FROM hub.training_quiz_reminders m WHERE m.learner_id=l.id),
              (SELECT to_jsonb(t) FROM hub.player_quiz_tracks t WHERE t.identity_id={identity} AND t.organization_id=l.organization_id),
              (SELECT jsonb_agg(to_jsonb(z) ORDER BY z.quiz_id) FROM hub.player_quiz_attempts z
                WHERE z.identity_id={identity} AND z.organization_id=l.organization_id),
              (SELECT jsonb_agg(to_jsonb(e) ORDER BY e.content_id) FROM hub.education_completions e
                WHERE e.identity_id={identity} AND e.organization_id=l.organization_id AND e.viewer_role='player'))::text AS "Value"
            FROM hub.training_learner_units a JOIN hub.training_learners l ON l.id=a.learner_id
            WHERE a.id={assignment} AND a.unit_version_id={revision} AND l.kind='academy_player'
              AND l.organization_id='lefteria_fc_academy' AND l.academy_player_id={player}
            """).SingleAsync();
        Task<string> Receipt()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce((SELECT to_jsonb(f)::text FROM hub.training_academy_lesson_finish_receipts f
              WHERE f.assignment_id={assignment} AND f.unit_version_id={revision}),'absent') AS "Value"
            """).SingleAsync();

        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,provenance,approved_by,approved_at,published_at)
                 VALUES({legacyContent},'lefteria_fc_academy','article','published','Synthetic earned history',true,'human',{owner},
                   clock_timestamp()-interval '3 days',clock_timestamp()-interval '2 days');
                INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                 VALUES({legacyRevision},{legacyContent},1,'Synthetic past lesson','passed','passed');
                """);
            var before=await Snapshot();
            await WithAcademyCombinedYouthCutoffAsync(db,configuration,owner,async ()=>
            {
                // Now keep the same cutoff on through the whole transition.
                // The exact HTTP start was already proven above. A retry as
                // youth must retain that synthetic pre-birthday checkpoint.
                await setFixtureBirth(younger);
                try
                {
                    await ProbeAcademyAgePathwayAsync(client,200,"youth");
                    await retryExactStart();
                }
                finally { await setFixtureBirth(birthday); }
                await ProbeAcademyAgePathwayAsync(client,200,"adult");
                Check.Equal(before,await Snapshot(),"Crossing the birthday rewrote the synthetic start or learning history.");
                var phases=new List<string>();
                string? earnedReceipt=null;
                await VerifyAcademyAdultPathwayHttpAsync(db,client,configuration,player,owner,birthday,younger,sid,identity,generation,
                    async phase=>
                    {
                        phases.Add(phase);
                        await ProbeAcademyAgePathwayAsync(client,200,"adult");
                        if(phase is "unpublished" or "released" or "withdrawn") await OldRoutes();
                        configuration[AcademyContinuationStateFlag]="true";
                        configuration[AcademyLessonFinishFlag]="true";
                        await SetAcademyFinishDbGateAsync(db,owner,true);
                        try
                        {
                            if(phase=="unpublished")
                            {
                                Check.Equal("absent",await Receipt(),"A released lesson was mistaken for a prior finish.");
                                await ProbeAcademyContinuationStateAsync(client,200,assignment,revision);
                                await ProbeAcademyContinuationAsync(client,200,assignment,revision,reviewed);
                            }
                            else await ProbeAcademyContinuationStateAsync(client,200);
                        }
                        finally
                        {
                            configuration[AcademyLessonFinishFlag]=oldFinish;
                            await SetAcademyFinishDbGateAsync(db,owner,false);
                        }
                        if(phase=="unpublished")
                        {
                            await VerifyAcademyFinishBindingHttpAsync(db,client,configuration,owner,assignment,revision,reviewed);
                            earnedReceipt=await Receipt();
                            Check.True(earnedReceipt!="absent","Exact finish did not retain the single authorized receipt.");
                        }
                        Check.Equal(earnedReceipt,await Receipt(),"Adult publication changed exact earned continuation evidence.");
                        Check.Equal(before,await Snapshot(),"Adult transition changed legacy history, weekly work, grades or notice evidence.");
                    });
                Check.True(phases.SequenceEqual(new[]{"unpublished","draft","approved-private","published-no-learner-release","released","withdrawn"}),
                    "The joint release rehearsal did not reach all private editorial states.");
            });
        }
        finally
        {
            configuration[AcademyContinuationStateFlag]=oldState;
            configuration[AcademyLessonFinishFlag]=oldFinish;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.education_completions WHERE identity_id={identity} AND organization_id='lefteria_fc_academy'
                  AND viewer_role='player' AND content_id={legacyContent} AND revision_id={legacyRevision};
                DELETE FROM hub.revisions WHERE id={legacyRevision} AND content_id={legacyContent};
                DELETE FROM hub.content WHERE id={legacyContent} AND organization_id='lefteria_fc_academy' AND approved_by={owner};
                """);
        }
    }
}
