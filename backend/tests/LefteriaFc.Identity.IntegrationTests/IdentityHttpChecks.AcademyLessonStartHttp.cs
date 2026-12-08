using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyLessonStartHttpAsync(
        LefteriaDbContext db,HttpClient client,IConfiguration configuration,string player,Guid owner,
        Guid assignment,Guid revision,DateOnly birthdayBirth,DateOnly youngerBirth,string expectedLocale,Guid sid,Guid identity,long generation,Func<Task<int>> count,Func<Task> revoke,Func<Task> verifyFinish)
    {
        const string endpoint="/api/mobile/hub/training-delivery/lesson-start";
        const string flag="TrainingHub:AcademyLessonStartEnabled";
        var body=JsonSerializer.Serialize(new{assignment_id=assignment,unit_version_id=revision});
        var oldFlag=configuration[flag];
        var oldStateFlag=configuration[AcademyLessonStateFlag];
        var oldContinueFlag=configuration[AcademyLessonContinuationFlag];
        var oldFinishFlag=configuration[AcademyLessonFinishFlag];
        async Task Probe(string payload,int code,string query="",bool noSession=false)
        {
            using var request=new HttpRequestMessage(HttpMethod.Post,endpoint+query)
                {Content=new StringContent(payload,Encoding.UTF8,"application/json")};
            if(noSession)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer","synthetic-invalid");
            using var response=await client.SendAsync(request);
            Check.Equal(code,(int)response.StatusCode,"Wrong HTTP Academy start status.");
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Start result is not private/no-store.");
            if(code==204)Check.Equal("",await response.Content.ReadAsStringAsync(),"Start acknowledgement disclosed data.");
        }
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(to_jsonb(a),to_jsonb(n),
              (SELECT count(*) FROM hub.training_learner_units x WHERE x.learner_id=a.learner_id),
              (SELECT count(*) FROM hub.training_unit_lesson_completions c WHERE c.assignment_id=a.id),
              (SELECT count(*) FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id),
              (SELECT to_jsonb(q) FROM hub.training_quiz_notice_queue q WHERE q.assignment_id=a.id),
              (SELECT to_jsonb(m) FROM hub.training_quiz_reminders m WHERE m.learner_id=a.learner_id AND m.unit_number=a.unit_number))::text AS "Value"
            FROM hub.training_learner_units a LEFT JOIN hub.training_lesson_ready_notices n
              ON n.assignment_id=a.id AND n.unit_version_id=a.unit_version_id
            WHERE a.id={assignment} AND a.unit_version_id={revision}
            """).SingleAsync();
        Task<DateTimeOffset> StartedAt()=>db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT started_at AS "Value" FROM hub.training_academy_lesson_starts
            WHERE assignment_id={assignment} AND unit_version_id={revision}
            """).SingleAsync();
        async Task Birth(DateOnly value)
        {
            // Change only the test profile's canonical DOB under the same advisory
            // key as production DOB correction. Do not change the production clock.
            await using var tx=await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hub.training_academy_dob_key({player}))");
            var changed=await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={value}
                WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                """);
            Check.Equal(1,changed,"Only the exact synthetic Academy profile may undergo DOB correction.");
            await tx.CommitAsync();
        }

        var before=await Snapshot();
        try
        {
            Check.True(oldFlag is null or "false","Exact start host gate must be off by default.");
            await Probe(body,503);
            Check.True(oldContinueFlag is null or "false","Continuation host gate must be off by default.");
            await ProbeAcademyContinuationAsync(client,503,assignment,revision);
            await ProbeAcademyContinuationAsync(client,503,assignment,revision,versionHeaders:["2"]);
            configuration[AcademyLessonContinuationFlag]="true";
            await ProbeAcademyContinuationAsync(client,503,assignment,revision);
            await ProbeAcademyContinuationAsync(client,401,assignment,revision,anonymous:true);
            Check.True(oldStateFlag is null or "false","Exact state host gate must be off by default.");
            await ProbeAcademyLessonStateAsync(client,503);
            configuration[AcademyLessonStateFlag]="true";
            await ProbeAcademyLessonStateAsync(client,503);
            await ProbeAcademyLessonStateAsync(client,401,bearer:"synthetic-invalid");
            configuration[flag]="true";
            await Probe(body,503);
            await Probe(body,401,noSession:true);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=true WHERE approved_by={owner}
                """);
            configuration[flag]="false";
            await Probe(body,503);
            configuration[AcademyLessonContinuationFlag]="false";
            await ProbeAcademyContinuationAsync(client,503,assignment,revision);
            configuration[AcademyLessonContinuationFlag]="true";
            await ProbeAcademyContinuationAsync(client,400,assignment,revision,suffix:"?age=18");
            await ProbeAcademyContinuationAsync(client,400,assignment,revision,overrideBody:body+new string(' ',1300));
            await ProbeAcademyContinuationAsync(client,403,assignment,revision);
            configuration[AcademyLessonStateFlag]="false";
            await ProbeAcademyLessonStateAsync(client,503);
            configuration[AcademyLessonStateFlag]="true";
            await ProbeAcademyLessonStateAsync(client,400,suffix:"?assignment_id="+Guid.NewGuid());
            await ProbeAcademyLessonStateAsync(client,400,body:"{}");
            await ProbeAcademyLessonStateAsync(client,200,assignment,revision,false);
            await ProbeAcademyLessonStateAsync(client,200,assignment,revision,false);
            Check.Equal(0,await count(),"Reading the state implicitly started the lesson.");
            configuration[flag]="true";
            await Probe(body,400,"?force=true");
            await Probe("""{"assignment_id":false}""",400);
            await Probe($$"""{"assignmentId":"{{assignment}}","unitVersionId":"{{revision}}"}""",400);
            await Probe($$"""{"assignment_id":"{{assignment}}","assignment_id":"{{assignment}}"}""",400);
            await Probe($$"""{"assignment_id":"{{assignment}}","unit_version_id":"{{revision}}","started_at":"2020-01-01"}""",400);
            await Probe(body+new string(' ',1300),400);
            await Probe(JsonSerializer.Serialize(new{assignment_id=Guid.NewGuid(),unit_version_id=revision}),403);
            await Probe(JsonSerializer.Serialize(new{assignment_id=assignment,unit_version_id=Guid.NewGuid()}),403);
            await Birth(birthdayBirth);
            await Probe(body,403);
            await ProbeAcademyContinuationAsync(client,403,assignment,revision);
            configuration[AcademyLessonFinishFlag]="true";
            await SetAcademyFinishDbGateAsync(db,owner,true);
            try { await ProbeAcademyFinishBindingAsync(client,403,assignment,revision); }
            finally
            {
                await SetAcademyFinishDbGateAsync(db,owner,false);
                configuration[AcademyLessonFinishFlag]=oldFinishFlag;
            }
            await ProbeAcademyLessonStateAsync(client,200,assignment,revision,false);
            await VerifyAcademyContinuationStateHttpAsync(db,client,configuration,owner,assignment,revision,200,boundaries:true);
            Check.Equal(0,await count(),"Denied HTTP starts wrote evidence.");
            await Birth(youngerBirth);
            await VerifyAcademyContinuationStateHttpAsync(db,client,configuration,owner,assignment,revision,403);
            await WithAcademyCombinedYouthCutoffAsync(db,configuration,owner,async ()=>
            {
                await ProbeAcademyAgePathwayAsync(client,200,"youth");
                await Probe(body,204);
            });
            var first=await StartedAt();
            await ProbeAcademyContinuationAsync(client,403,assignment,revision);
            await ProbeAcademyLessonStateAsync(client,200,assignment,revision,true);
            var prior=await PostAsync(client,"/api/mobile/hub/training-delivery",new{operation="read"},200);
            Check.Equal(assignment,prior.GetProperty("assignment_id").GetGuid(),"State read replaced the legacy assignment.");
            Check.True(prior.GetProperty("lesson").GetProperty("body").GetString() is {Length:>0},"Existing delivery stopped serving its lesson.");
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.admin_accounts SET is_active=false WHERE id={owner}");
            try { await ProbeAcademyLessonStateAsync(client,503); }
            finally { await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.admin_accounts SET is_active=true WHERE id={owner}"); }
            await Probe(body,204);
            Check.Equal(1,await count(),"Successful HTTP retry duplicated evidence.");
            Check.Equal(first,await StartedAt(),"Successful HTTP retry replaced start time.");
            await Birth(birthdayBirth);
            await Probe(body,403);
            await ProbeAcademyLessonStateAsync(client,200,assignment,revision,true);
            Check.Equal(first,await StartedAt(),"Refused birthday retry changed the checkpoint.");
            // The same-day checkpoint was valid under the old DOB but now
            // falls at/after the corrected birthday. It is not pre-18 proof.
            await ProbeAcademyContinuationAsync(client,403,assignment,revision);
            await VerifyAcademyContinuationStateHttpAsync(db,client,configuration,owner,assignment,revision,200);
            configuration[AcademyLessonFinishFlag]="true";
            await SetAcademyFinishDbGateAsync(db,owner,true);
            try { await ProbeAcademyFinishBindingAsync(client,403,assignment,revision); }
            finally
            {
                await SetAcademyFinishDbGateAsync(db,owner,false);
                configuration[AcademyLessonFinishFlag]=oldFinishFlag;
            }
            // The deny above used the unmodified HTTP timestamp. Simulate a
            // genuinely pre-birthday start for the same synthetic assignment by
            // moving only this fixture record within its real release window.
            await using(var rehearsal=await db.Database.BeginTransactionAsync())
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_academy_lesson_starts DISABLE TRIGGER training_academy_lesson_start_immutable");
                var aged=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE hub.training_academy_lesson_starts s
                    SET started_at=a.released_at+interval '1 hour'
                    FROM hub.training_learner_units a,hub.training_learners l
                    WHERE s.assignment_id={assignment} AND s.unit_version_id={revision}
                      AND a.id=s.assignment_id AND a.unit_version_id=s.unit_version_id AND l.id=a.learner_id
                      AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player' AND l.academy_player_id={player}
                    """);
                Check.Equal(1,aged,"Only the exact disposable learner checkpoint may be aged.");
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE hub.training_academy_lesson_starts ENABLE TRIGGER training_academy_lesson_start_immutable");
                await rehearsal.CommitAsync();
            }
            first=await StartedAt();
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT ((started_at AT TIME ZONE 'Asia/Nicosia')::date < ({birthdayBirth}::date+interval '18 years')::date) AS "Value"
                FROM hub.training_academy_lesson_starts WHERE assignment_id={assignment} AND unit_version_id={revision}
                """).SingleAsync(),"Fixture must model a checkpoint from before the exact Cyprus birthday.");
            await VerifyAcademyContinuationStateHttpAsync(db,client,configuration,owner,assignment,revision,200,offer:true);
            Check.Equal(expectedLocale,prior.GetProperty("locale").GetString(),"The actual reviewed test lesson has the wrong language.");
            var reviewed=prior.GetProperty("lesson");
            await ProbeAcademyContinuationAsync(client,200,assignment,revision,reviewed);
            await ProbeAcademyContinuationAsync(client,200,assignment,revision,reviewed,versionHeaders:["2"],expectedLocale:expectedLocale);
            foreach(var badVersion in new string[][]{["1"],["02"],["2","2"],["2, 2"]})
                await ProbeAcademyContinuationAsync(client,400,assignment,revision,versionHeaders:badVersion);
            await ProbeAcademyContinuationAsync(client,403,assignment,Guid.NewGuid(),versionHeaders:["2"]);
            await verifyFinish();
            await ProbeAcademyContinuationAsync(client,200,assignment,revision,reviewed);
            await ProbeAcademyContinuationAsync(client,403,Guid.NewGuid(),revision);
            await ProbeAcademyContinuationAsync(client,403,assignment,Guid.NewGuid());
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.admin_accounts SET is_active=false WHERE id={owner}");
            try { await ProbeAcademyContinuationAsync(client,503,assignment,revision); }
            finally { await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.admin_accounts SET is_active=true WHERE id={owner}"); }
            Check.Equal(first,await StartedAt(),"Continuation changed the historical checkpoint.");
            await Birth(youngerBirth.AddYears(8));
            await ProbeAcademyLessonStateAsync(client,200);
            Check.Equal(first,await StartedAt(),"Reclassification erased retained start evidence.");
            await Birth(birthdayBirth);
            await ProbeAcademyContinuationAsync(client,200,assignment,revision,reviewed);
            await VerifyAcademyCombinedReleaseAsync(db,client,configuration,player,owner,assignment,revision,
                birthdayBirth,youngerBirth,sid,identity,generation,reviewed,Birth,()=>Probe(body,204));
            await ProbeAcademyContinuationAsync(client,403,assignment,revision,versionHeaders:["2"]);
            await VerifyAcademyContinuationStateHttpAsync(db,client,configuration,owner,assignment,revision,200);
            configuration[AcademyLessonFinishFlag]="true";
            await SetAcademyFinishDbGateAsync(db,owner,true);
            await revoke();
            await VerifyAcademyContinuationStateHttpAsync(db,client,configuration,owner,assignment,revision,403);
            await ProbeAcademyFinishBindingAsync(client,403,assignment,revision);
            await Probe(body,403);
            await ProbeAcademyLessonStateAsync(client,403);
            await ProbeAcademyContinuationAsync(client,403,assignment,revision);
            await ProbeAcademyContinuationAsync(client,403,assignment,revision,versionHeaders:["2"]);
            Check.Equal(first,await StartedAt(),"Revoked user changed the checkpoint.");
            Check.Equal(before,await Snapshot(),"Start affected assignment, notice, follow-up, or earned evidence.");
        }
        finally
        {
            configuration[flag]=oldFlag;
            configuration[AcademyLessonStateFlag]=oldStateFlag;
            configuration[AcademyLessonContinuationFlag]=oldContinueFlag;
            configuration[AcademyLessonFinishFlag]=oldFinishFlag;
            await SetAcademyFinishDbGateAsync(db,owner,false);
        }
    }
}
