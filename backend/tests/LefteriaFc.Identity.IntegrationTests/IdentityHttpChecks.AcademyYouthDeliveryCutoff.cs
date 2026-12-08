using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyYouthDeliveryCutoffAsync(
        LefteriaDbContext db,HttpClient client,string player,Guid owner,Guid identity,Guid learner,Guid assignment,Guid revision)
    {
        const string endpoint="/api/mobile/hub/training-delivery";
        static void Status(JsonElement response,string expected)=>
            Check.Equal(expected,response.GetProperty("status").GetString(),"Unexpected youth delivery status.");
        async Task<JsonElement> Deliver(object body,int http,int version=0,bool feedback=false)
        {
            using var request=new HttpRequestMessage(HttpMethod.Post,endpoint){Content=JsonContent.Create(body)};
            if(version>0)request.Headers.Add("X-Lefteria-Lesson-Notice",version.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if(feedback)request.Headers.Add("X-Lefteria-Assessment-Feedback","1");
            using var response=await client.SendAsync(request);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Youth delivery cutoff returned cacheable HTTP.");
            var result=await ExpectAsync(response,http);
            if(http!=200)
                foreach(var field in new[]{"lesson","feedback","questions","assignment_id","unit_version_id"})
                    Check.True(!result.TryGetProperty(field,out _),"Denied youth delivery disclosed private content or identity.");
            return result;
        }
        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<int> Birth(DateOnly value)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={value}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(to_jsonb(a),to_jsonb(n),to_jsonb(q),
               (SELECT count(*) FROM hub.training_learner_units x WHERE x.learner_id={learner}),
               (SELECT count(*) FROM hub.training_academy_lesson_starts s WHERE s.assignment_id=a.id),
               (SELECT count(*) FROM hub.training_unit_lesson_completions c WHERE c.assignment_id=a.id),
               (SELECT count(*) FROM hub.training_unit_assessments g WHERE g.assignment_id=a.id),
               (SELECT count(*) FROM hub.training_quiz_reminders x WHERE x.learner_id={learner}))::text AS "Value"
            FROM hub.training_learner_units a
              LEFT JOIN hub.training_lesson_ready_notices n ON n.assignment_id=a.id
              LEFT JOIN hub.training_quiz_notice_queue q ON q.assignment_id=a.id
            WHERE a.id={assignment} AND a.unit_version_id={revision}
            """).SingleAsync();
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var day=await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync();
        var birthday=day.AddYears(-18);
        var cutoffReviewer=Guid.NewGuid();
        var before=await Snapshot();
        var noPrivilege=await db.Database.SqlQueryRaw<bool>("""
            SELECT NOT (
              has_column_privilege('lefteria_identity_tests_app','hub.training_delivery_release','academy_youth_cutoff_enabled','SELECT,UPDATE')
              OR has_column_privilege('lefteria_identity_tests_app','hub.training_delivery_release','academy_youth_cutoff_approved_by','SELECT,UPDATE')
              OR has_column_privilege('lefteria_identity_tests_app','hub.training_delivery_release','academy_youth_cutoff_approved_at','SELECT,UPDATE')
              OR has_function_privilege('lefteria_identity_tests_app','hub.training_academy_youth_cutoff_enabled()','EXECUTE')
              OR has_function_privilege('lefteria_identity_tests_app','hub.training_academy_youth_cutoff_adult(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
              OR has_function_privilege('lefteria_identity_tests_app','hub.assert_training_academy_youth_delivery(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
              OR has_function_privilege('lefteria_identity_tests_app','hub.try_training_academy_youth_opt_out(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
            ) AS "Value"
            """).SingleAsync();
        Check.True(noPrivilege,"The restricted app unexpectedly received a private cutoff privilege.");
        try
        {
            await Birth(birthday);
            var unguarded=await Deliver(new{operation="read"},200);
            Status(unguarded,"released");
            Check.True(unguarded.GetProperty("lesson").TryGetProperty("body",out _),"Default-off legacy response changed.");
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()+interval '1 hour'
                  WHERE approved_by={owner}
                """);
            await Deliver(new{operation="read"},503);
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE approved_by={owner} AND academy_youth_cutoff_approved_by={owner}
                """);
            await Birth(birthday.AddDays(1));
            for(var version=0;version<=3;version++)
            {
                var current=await Deliver(new{operation="read"},200,version);
                Status(current,"released");
                Check.Equal(assignment,current.GetProperty("assignment_id").GetGuid(),"Youth read lost the exact assignment.");
            }
            await Exec($"""
                UPDATE hub.training_delivery_release SET auto_academy_release_enabled=true WHERE approved_by={owner}
                """);
            static void AvailableAuto(JsonElement result,bool enabled)
            {
                Status(result,"auto_release_preferences");
                Check.True(result.GetProperty("available").GetBoolean()&&result.GetProperty("enabled").GetBoolean()==enabled,
                    "An eligible youth lost the automatic-release toggle after opting out.");
            }
            AvailableAuto(await Deliver(new{operation="set_auto_release",auto_release_enabled=true},200,5),true);
            AvailableAuto(await Deliver(new{operation="set_auto_release",auto_release_enabled=false},200,5),false);
            AvailableAuto(await Deliver(new{operation="read_auto_release"},200,5),false);
            AvailableAuto(await Deliver(new{operation="set_auto_release",auto_release_enabled=true},200,5),true);
            var activeReminder=await Deliver(new{operation="set_reminders",reminders_enabled=true},200,3);
            Status(activeReminder,"released");
            Check.True(activeReminder.GetProperty("quiz_reminders_enabled").GetBoolean(),"Youth reminder opt-in failed.");
            var youthOptOut=await Deliver(new{operation="set_reminders",reminders_enabled=false},200,3);
            Status(youthOptOut,"released");
            Check.True(!youthOptOut.GetProperty("quiz_reminders_enabled").GetBoolean()&&
                youthOptOut.GetProperty("lesson").TryGetProperty("body",out _),"Youth reminder opt-out lost its existing response.");
            Status(await Deliver(new{operation="set_reminders",reminders_enabled=true},200,3),"released");
            await Birth(birthday);
            for(var version=0;version<=3;version++)
                await Deliver(new{operation="read"},403,version);
            await Birth(birthday.AddDays(-1));
            await Deliver(new{operation="read"},403,3);
            await Birth(day.AddYears(-19));
            await Deliver(new{operation="read"},403,3);
            foreach(var operation in new[]{"assessment","complete","advance"})
                await Deliver(new{operation,assignment_id=assignment,unit_version_id=revision},403,3);
            await Deliver(new{operation="release",locale="el"},403,3);
            var answers=Enumerable.Range(0,3).Select(_=>new{question_id=Guid.NewGuid(),selected_index=0}).ToArray();
            await Deliver(new{operation="submit",assignment_id=assignment,unit_version_id=revision,answers},403,3,feedback:true);
            await Deliver(new{operation="set_reminders",reminders_enabled=true},403,3);
            await Deliver(new{operation="set_auto_release",auto_release_enabled=true},403,5);
            await Exec($"""
                INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
                VALUES({cutoffReviewer},{cutoffReviewer.ToString("N")},'Synthetic cutoff approver','super_admin',true,'fixture_only',false,false);
                INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
                VALUES({cutoffReviewer},'lefteria_fc_academy');
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_approved_by={cutoffReviewer},
                  academy_youth_cutoff_approved_at=clock_timestamp() WHERE approved_by={owner};
                """);
            await Deliver(new{operation="read"},403,3);
            await Exec($"""
                DELETE FROM identity.admin_organization_grants
                  WHERE admin_account_id={cutoffReviewer} AND organization_id='lefteria_fc_academy'
                """);
            await Deliver(new{operation="read"},503,3);
            await Deliver(new{operation="set_reminders",reminders_enabled=true},503,3);
            await Deliver(new{operation="set_auto_release",auto_release_enabled=true},503,5);
            await Birth(birthday.AddDays(1));
            await Deliver(new{operation="set_reminders",reminders_enabled=false},503,3);
            await Deliver(new{operation="set_auto_release",auto_release_enabled=false},503,5);
            await Birth(day.AddYears(-19));
            var quiet=await Deliver(new{operation="set_reminders",reminders_enabled=false},200,3);
            Status(quiet,"locked");
            Check.True(quiet.EnumerateObject().Count()==2&&!quiet.GetProperty("quiz_reminders_enabled").GetBoolean(),
                "Quiz opt-out widened the body-free response.");
            var off=await Deliver(new{operation="set_auto_release",auto_release_enabled=false},200,5);
            Status(off,"auto_release_preferences");
            Check.True(off.EnumerateObject().Count()==3&&!off.GetProperty("enabled").GetBoolean()
                &&!off.GetProperty("available").GetBoolean(),"Automatic opt-out widened the body-free response.");
            Check.True(await db.Database.SqlQuery<bool>($"""
                SELECT (NOT r.enabled AND NOT a.enabled) AS "Value"
                  FROM hub.training_quiz_reminder_preferences r
                  JOIN hub.training_academy_auto_release a USING(learner_id)
                  WHERE r.learner_id={learner} AND a.identity_id={identity}
                """).SingleAsync(),"The exact learner preferences were not disabled.");
            Check.Equal(before,await Snapshot(),"Generic cutoff changed private assignment, notice or learning evidence.");
        }
        finally
        {
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL,
                  auto_academy_release_enabled=false WHERE approved_by={owner};
                DELETE FROM hub.training_quiz_reminder_preferences WHERE learner_id={learner};
                DELETE FROM hub.training_academy_auto_release WHERE learner_id={learner} AND identity_id={identity};
                DELETE FROM identity.admin_organization_grants
                  WHERE admin_account_id={cutoffReviewer} AND organization_id='lefteria_fc_academy';
                DELETE FROM identity.admin_accounts WHERE id={cutoffReviewer};
                """);
            await Birth(original);
        }
    }
}
