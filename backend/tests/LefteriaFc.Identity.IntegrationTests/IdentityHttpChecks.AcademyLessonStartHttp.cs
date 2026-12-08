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
        Guid assignment,Guid revision,DateOnly birthdayBirth,DateOnly youngerBirth,Func<Task<int>> count,Func<Task> revoke)
    {
        const string endpoint="/api/mobile/hub/training-delivery/lesson-start";
        const string flag="TrainingHub:AcademyLessonStartEnabled";
        var body=JsonSerializer.Serialize(new{assignment_id=assignment,unit_version_id=revision});
        var oldFlag=configuration[flag];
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
              (SELECT count(*) FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id))::text AS "Value"
            FROM hub.training_learner_units a LEFT JOIN hub.training_lesson_ready_notices n
              ON n.assignment_id=a.id AND n.unit_version_id=a.unit_version_id
            WHERE a.id={assignment} AND a.unit_version_id={revision}
            """).SingleAsync();
        Task<DateTimeOffset> StartedAt()=>db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT started_at AS "Value" FROM hub.training_academy_lesson_starts
            WHERE assignment_id={assignment} AND unit_version_id={revision}
            """).SingleAsync();
        async Task Birth(DateOnly value)=>await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={value}
            WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);

        var before=await Snapshot();
        try
        {
            Check.True(oldFlag is null or "false","Exact start host gate must be off by default.");
            await Probe(body,503);
            configuration[flag]="true";
            await Probe(body,503);
            await Probe(body,401,noSession:true);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=true WHERE approved_by={owner}
                """);
            configuration[flag]="false";
            await Probe(body,503);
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
            Check.Equal(0,await count(),"Denied HTTP starts wrote evidence.");
            await Birth(youngerBirth);
            await Probe(body,204);
            var first=await StartedAt();
            await Probe(body,204);
            Check.Equal(1,await count(),"Successful HTTP retry duplicated evidence.");
            Check.Equal(first,await StartedAt(),"Successful HTTP retry replaced start time.");
            await Birth(birthdayBirth);
            await Probe(body,403);
            Check.Equal(first,await StartedAt(),"Refused birthday retry changed the checkpoint.");
            await Birth(youngerBirth);
            await revoke();
            await Probe(body,403);
            Check.Equal(first,await StartedAt(),"Revoked user changed the checkpoint.");
            Check.Equal(before,await Snapshot(),"Start affected assignment, notice, follow-up, or earned evidence.");
        }
        finally { configuration[flag]=oldFlag; }
    }
}
