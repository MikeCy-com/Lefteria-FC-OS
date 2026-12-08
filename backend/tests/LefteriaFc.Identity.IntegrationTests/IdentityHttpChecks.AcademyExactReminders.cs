using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private const string ExactReminderHostFlag="TrainingHub:AcademyLessonRemindersExactEnabled";
    private const string ReminderRouteBase="/api/mobile/hub/training-delivery/";

    private static async Task<JsonElement> ProbeAcademyExactReminderAsync(HttpClient client,HttpMethod method,
        string route,int expected,object? body=null,string? invalidJson=null,string? bearer=null)
    {
        using var request=new HttpRequestMessage(method,ReminderRouteBase+route);
        if(body is not null) request.Content=JsonContent.Create(body);
        if(invalidJson is not null) request.Content=new StringContent(invalidJson,Encoding.UTF8,"application/json");
        if(bearer is not null) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
        using var response=await client.SendAsync(request);
        Check.Equal(expected,(int)response.StatusCode,"Wrong protected Academy reminder response.");
        Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Reminder endpoint became cacheable.");
        var payload=await response.Content.ReadAsStringAsync();
        if(expected==401)
        {
            using var auth=JsonDocument.Parse(payload);
            Check.True(auth.RootElement.EnumerateObject().Count()==2&&
                auth.RootElement.GetProperty("code").GetString()=="not_authenticated","Unexpected auth disclosure.");
            return default;
        }
        if(expected!=200)
        {
            Check.Equal("",payload,"Denied reminder response disclosed course or learner or notice information.");
            return default;
        }
        using var doc=JsonDocument.Parse(payload);
        return doc.RootElement.Clone();
    }

    private static async Task VerifyAcademyExactRemindersAsync(LefteriaDbContext db,HttpClient client,
        IConfiguration configuration,string player,Guid owner,Guid site,Guid assignment,Guid revision,Guid learner,
        Func<Task> newReview,Func<Task<JsonElement>> release,Func<Task<JsonElement>> complete,Func<Task<int>> prepareNotices)
    {
        const string startFlag="TrainingHub:AcademyLessonStartEnabled";
        var oldHost=configuration[ExactReminderHostFlag];
        var oldStart=configuration[startFlag];
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
            WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var birthday=(await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync()).AddYears(-18);
        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT to_jsonb(p) FROM hub.training_quiz_reminder_preferences p WHERE p.learner_id={learner}),
              (SELECT jsonb_agg(to_jsonb(d) ORDER BY d.assignment_id) FROM hub.training_lesson_ready_notices d
                JOIN hub.training_learner_units a ON a.id=d.assignment_id WHERE a.learner_id={learner}),
              (SELECT jsonb_agg(to_jsonb(q) ORDER BY q.assignment_id) FROM hub.training_quiz_notice_queue q WHERE q.learner_id={learner}),
              (SELECT jsonb_agg(to_jsonb(n) ORDER BY n.unit_number) FROM hub.training_quiz_reminders n WHERE n.learner_id={learner})
            )::text AS "Value"
            """).SingleAsync();
        async Task Flag(string route,bool enabled)
        {
            var value=await ProbeAcademyExactReminderAsync(client,route.EndsWith("/disable",StringComparison.Ordinal)
                ?HttpMethod.Post:HttpMethod.Get,route,200);
            Check.True(value.EnumerateObject().Count()==1&&value.GetProperty("enabled").GetBoolean()==enabled,
                "Quiet preference exposed excess data or the wrong setting.");
        }
        Task<JsonElement> Exact(Guid id,Guid version,int expected,bool? enabled=null)=>
            ProbeAcademyExactReminderAsync(client,HttpMethod.Post,"lesson-reminders",expected,enabled is null
              ?new{operation="read",assignment_id=id,unit_version_id=version}
              :(object)new{operation="set_reminders",assignment_id=id,unit_version_id=version,reminders_enabled=enabled.Value});
        async Task Start(Guid id,Guid version)
        {
            using var response=await client.PostAsJsonAsync(ReminderRouteBase+"lesson-start",
                new{assignment_id=id,unit_version_id=version});
            Check.Equal(204,(int)response.StatusCode,"Only an actual deliberate learner start may authorize exact reminders.");
        }
        var initial=await Snapshot();
        try
        {
            Check.True(oldHost is null or "false","Exact reminders host gate must be default off.");
            await Exact(assignment,revision,503);
            await ProbeAcademyExactReminderAsync(client,HttpMethod.Get,"reminder-preference",503);
            await ProbeAcademyExactReminderAsync(client,HttpMethod.Get,"reminder-preference",401,bearer:"synthetic-invalid");
            configuration[ExactReminderHostFlag]="True";
            await Exact(assignment,revision,503);
            configuration[ExactReminderHostFlag]="true";
            await Exact(assignment,revision,503);
            await ProbeAcademyExactReminderAsync(client,HttpMethod.Post,"reminder-preference/disable",503);
            configuration[startFlag]="true";
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_exact_reminders_enabled=true,
                  academy_lesson_start_enabled=true,quiz_reminders_enabled=true WHERE approved_by={owner} AND singleton
                """);
            await ProbeAcademyExactReminderAsync(client,HttpMethod.Get,"reminder-preference?enabled=true",400);
            await ProbeAcademyExactReminderAsync(client,HttpMethod.Post,"reminder-preference/disable",400,new{enabled=true});
            await ProbeAcademyExactReminderAsync(client,HttpMethod.Post,"lesson-reminders",400,invalidJson:
                $$"""{"operation":"read","assignment_id":"{{assignment}}","assignment_id":"{{assignment}}","unit_version_id":"{{revision}}"}""");
            await Flag("reminder-preference",false);
            await Flag("reminder-preference/disable",false);
            await Exact(assignment,revision,403);
            await Exact(assignment,revision,403,true);
            Check.Equal(initial,await Snapshot(),"Unstarted exact preflight or quiet disable created preference/notice state.");

            // Older authorized youth clients keep their existing v3 read.
            using(var old=new HttpRequestMessage(HttpMethod.Post,ReminderRouteBase.TrimEnd('/'))
                {Content=JsonContent.Create(new{operation="read"})})
            {
                old.Headers.TryAddWithoutValidation("X-Lefteria-Lesson-Notice","3");
                using var response=await client.SendAsync(old);
                Check.Equal(200,(int)response.StatusCode,"Additive reminder gate changed the older youth v3 route.");
            }

            await Start(assignment,revision);
            var baseline=await Exact(assignment,revision,200);
            Check.True(baseline.GetProperty("lesson_ready_notice").GetBoolean()&&
                !baseline.GetProperty("quiz_reminders_enabled").GetBoolean(),"Exact read did not preserve the current Day 1 projection.");
            var opted=await Exact(assignment,revision,200,true);
            Check.True(opted.GetProperty("quiz_reminders_enabled").GetBoolean()&&opted.GetProperty("quiz_reminder").GetBoolean(),
                "Genuine started pair did not preserve the opted-in Day 6 reminder.");
            await complete();
            Check.Equal(1,await prepareNotices(),"The actual Day 4 readiness job did not prepare the current fixture notice.");
            var unclaimed=await Snapshot();
            await Exact(assignment,Guid.NewGuid(),403,true);
            await Exact(Guid.NewGuid(),revision,403,true);
            await Flag("reminder-preference",true);
            Check.Equal(unclaimed,await Snapshot(),"Stale selectors or metadata read consumed the prepared Day 4 notice.");
            var checkedPage=await Exact(assignment,revision,200);
            Check.True(checkedPage.GetProperty("quiz_ready_notice").GetBoolean()&&
                !checkedPage.GetProperty("lesson_ready_notice").GetBoolean(),"Exact started page did not surface Day 4 only.");
            var claimed=await Snapshot();
            Check.True(claimed!=unclaimed,"An actual exact read did not record the prepared notice as surfaced.");
            await Exact(assignment,revision,200);
            Check.Equal(claimed,await Snapshot(),"Repeat exact reads changed an already-surfaced notice.");

            await newReview();
            var held=await Snapshot();
            await Exact(assignment,revision,403);
            await Exact(assignment,revision,403,true);
            Check.Equal(held,await Snapshot(),"Held revision changed notice or preference evidence.");
            await Flag("reminder-preference",true);
            await Flag("reminder-preference/disable",false);
            var replacement=await release();
            var replacementId=replacement.GetProperty("assignment_id").GetGuid();
            var replacementRevision=replacement.GetProperty("unit_version_id").GetGuid();
            Check.True(replacementId!=assignment&&replacementRevision!=revision,"Expected a real reviewed same-week replacement.");
            var cleanReplacement=await Snapshot();
            await Exact(assignment,revision,403,true);
            await Exact(replacementId,replacementRevision,403,true);
            Check.Equal(cleanReplacement,await Snapshot(),"Older started pair or unstarted replacement caused a notice or preference change.");
            await Start(replacementId,replacementRevision);
            await Exact(replacementId,replacementRevision,200,true);

            // Settings stay available when age and content approval no
            // longer permit a lesson. An ex-member never gets the setting.
            await Exec($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={birthday}
                  WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE singleton AND approved_by={owner};
                """);
            var adult=await Snapshot();
            await Exact(replacementId,replacementRevision,403,true);
            Check.Equal(adult,await Snapshot(),"Adult exact preference attempt changed the settings or notices.");
            await Exec($"UPDATE hub.training_delivery_release SET enabled=false WHERE singleton AND approved_by={owner}");
            await Flag("reminder-preference",true);
            await Exec($"UPDATE club.football_locations SET is_active=false WHERE id={site} AND is_active");
            try
            {
                await ProbeAcademyExactReminderAsync(client,HttpMethod.Get,"reminder-preference",403);
                await ProbeAcademyExactReminderAsync(client,HttpMethod.Post,"reminder-preference/disable",403);
                Check.Equal(adult,await Snapshot(),"Former-scope holder modified reminders.");
            }
            finally { await Exec($"UPDATE club.football_locations SET is_active=true WHERE id={site} AND NOT is_active"); }
            await Flag("reminder-preference/disable",false);
            var off=await Snapshot();
            Check.True(off!=adult,"Quiet disable did not turn off the existing enabled preference.");
            await Flag("reminder-preference/disable",false);
            await Flag("reminder-preference",false);
            Check.Equal(off,await Snapshot(),"Quiet metadata read/repeat disable caused another write.");
        }
        finally
        {
            configuration[ExactReminderHostFlag]=oldHost;
            configuration[startFlag]=oldStart;
            await using var tx=await db.Database.BeginTransactionAsync();
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_exact_reminders_enabled=false,
                  academy_lesson_start_enabled=false,quiz_reminders_enabled=false,enabled=true,
                  academy_youth_cutoff_enabled=false,academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL
                  WHERE approved_by={owner} AND singleton;
                UPDATE club.academy_player_private_profiles SET birth_date_override={original}
                  WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner};
                ALTER TABLE hub.training_academy_lesson_starts DISABLE TRIGGER training_academy_lesson_start_immutable;
                DELETE FROM hub.training_academy_lesson_starts s USING hub.training_learner_units a,hub.training_learners l
                  WHERE s.assignment_id=a.id AND s.unit_version_id=a.unit_version_id AND a.learner_id={learner}
                    AND l.id=a.learner_id AND l.organization_id='lefteria_fc_academy' AND l.academy_player_id={player};
                ALTER TABLE hub.training_academy_lesson_starts ENABLE TRIGGER training_academy_lesson_start_immutable;
                """);
            await tx.CommitAsync();
        }
    }
}
