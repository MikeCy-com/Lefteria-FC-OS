using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyLegacyScheduleCutoffAsync(
        LefteriaDbContext db,HttpClient client,string player,Guid owner,Guid identity,string phone,DateOnly birthday)
    {
        const string schedule="/api/mobile/hub/learning/schedule";
        const string deliveries="/api/mobile/hub/learning/deliveries";
        const string query="?organization_id=lefteria_fc_academy";
        var content=Guid.NewGuid();var rev=Guid.NewGuid();var notice=Guid.NewGuid();
        async Task<JsonElement> Probe(HttpMethod method,string route,int status)
        {
            using var request=new HttpRequestMessage(method,route+query);
            using var response=await client.SendAsync(request);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Legacy schedule escaped private/no-store.");
            var result=await ExpectAsync(response,status);
            if(status!=200)
                foreach(var field in new[]{"items","started_at","next_due_at","content_id","body"})
                    Check.True(!result.TryGetProperty(field,out _),"Denied schedule disclosed private information.");
            return result;
        }

        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<int> Birth(DateOnly value)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={value}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT to_jsonb(s) FROM hub.learning_schedules s WHERE s.identity_id={identity}
                AND s.organization_id='lefteria_fc_academy' AND s.viewer_role='player' AND s.audience='player'),
              (SELECT to_jsonb(n) FROM hub.learning_delivery_inbox n WHERE n.id={notice} AND n.identity_id={identity}))::text AS "Value"
            """).SingleAsync();
        async Task Direct(string sql,bool denied)
        {
            await using var connection=new NpgsqlConnection(db.Database.GetConnectionString());
            await connection.OpenAsync();
            await using var tx=await connection.BeginTransactionAsync();
            await using(var role=new NpgsqlCommand("SET LOCAL ROLE lefteria_identity_tests_app",connection,tx))
                await role.ExecuteNonQueryAsync();
            await using var cmd=new NpgsqlCommand(sql,connection,tx);
            cmd.Parameters.AddWithValue("identity",identity);
            cmd.Parameters.AddWithValue("phone",phone);
            cmd.Parameters.AddWithValue("expires",DateTimeOffset.UtcNow.AddMinutes(15));
            try
            {
                var raw=(string?)await cmd.ExecuteScalarAsync();
                Check.True(!denied && raw is not null,"Direct restricted legacy schedule bypassed its cutoff or lost compatibility.");
            }
            catch(PostgresException e) when(denied&&e.SqlState=="42501") { }
        }

        const string oldRead="SELECT hub.read_mobile_lesson_deliveries(@identity,@phone,'player',@expires,'lefteria_fc_academy')::text";
        const string oldStart="SELECT hub.start_mobile_lesson_schedule(@identity,@phone,'player',@expires,'lefteria_fc_academy')::text";
        const string untrackedRead="SELECT hub.read_mobile_academy_lesson_deliveries(gen_random_uuid(),0,@identity,@phone,@expires)::text";
        const string untrackedStart="SELECT hub.start_mobile_academy_lesson_schedule(gen_random_uuid(),0,@identity,@phone,@expires)::text";
        const string nullScope="SELECT hub.start_mobile_lesson_schedule(@identity,@phone,'player',@expires,NULL)::text";
        const string nullRole="SELECT hub.read_mobile_lesson_deliveries(@identity,@phone,NULL,@expires,'lefteria_fc_academy')::text";
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var empty=await Snapshot();
        try
        {
            await Birth(birthday);
            await Probe(HttpMethod.Get,deliveries,200);
            await Direct(oldRead,false);
            await Direct(oldStart,false); // rolled back, before any committed schedule
            await Direct(untrackedRead,false);
            await Direct(untrackedStart,false);
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE approved_by={owner}
                """);
            await Probe(HttpMethod.Get,deliveries,403);
            await Probe(HttpMethod.Post,schedule,403);
            await Direct(oldRead,true);
            await Direct(oldStart,true);
            Check.Equal(empty,await Snapshot(),"Adult denial created a schedule or disclosure receipt.");

            await Birth(birthday.AddDays(1));
            await Direct(oldRead,true);
            await Direct(oldStart,true);
            await Direct(untrackedRead,true);
            await Direct(untrackedStart,true);
            await Direct(nullScope,true);
            await Direct(nullRole,true);
            var first=await Probe(HttpMethod.Post,schedule,200);
            Check.Equal(7,first.GetProperty("cadence_days").GetInt32(),"Tracked youth schedule cadence differs.");
            var again=await Probe(HttpMethod.Post,schedule,200);
            Check.Equal(first.GetRawText(),again.GetRawText(),"Existing tracked youth schedule was restarted.");
            await Exec($"""
                INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,provenance,approved_by,approved_at,published_at)
                 VALUES({content},'lefteria_fc_academy','article','published','Synthetic schedule lesson',true,'human',{owner},
                   clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
                INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                 VALUES({rev},{content},1,'Synthetic schedule material','passed','passed');
                INSERT INTO hub.learning_delivery_inbox(id,identity_id,organization_id,viewer_role,audience,cycle,content_id,revision_id)
                 VALUES({notice},{identity},'lefteria_fc_academy','player','player',1,{content},{rev});
                """);
            var list=(await Probe(HttpMethod.Get,deliveries,200)).GetProperty("items");
            Check.Equal(1,list.GetArrayLength(),"Tracked youth inbox did not return the exact eligible queued notice.");
            Check.True(list[0].EnumerateObject().Count()==5,"Legacy inbox disclosure grew.");
            Check.Equal(notice,list[0].GetProperty("id").GetGuid(),"Tracked youth inbox returned the wrong notice.");
            Check.Equal(content,list[0].GetProperty("content_id").GetGuid(),"Tracked youth inbox returned the wrong content.");
            await Exec($"""
                UPDATE hub.learning_schedules SET enabled=false WHERE identity_id={identity}
                  AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player'
                """);
            var existing=await Snapshot();
            await Probe(HttpMethod.Post,schedule,403);
            await Birth(birthday.AddDays(-1));
            await Probe(HttpMethod.Post,schedule,403);
            await Probe(HttpMethod.Get,deliveries,403);
            Check.Equal(existing,await Snapshot(),"Cutoff or repeated opt-in altered disabled schedule/notice evidence.");
        }
        finally
        {
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL WHERE approved_by={owner};
                DELETE FROM hub.learning_delivery_inbox WHERE id={notice} AND identity_id={identity};
                DELETE FROM hub.learning_schedules WHERE identity_id={identity} AND organization_id='lefteria_fc_academy'
                  AND viewer_role='player' AND audience='player';
                DELETE FROM hub.revisions WHERE id={rev} AND content_id={content};
                DELETE FROM hub.content WHERE id={content} AND approved_by={owner};
                """);
            await Birth(original);
        }
    }
}
