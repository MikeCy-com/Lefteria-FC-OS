using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyLegacyClassroomCutoffAsync(
        LefteriaDbContext db,HttpClient client,string player,Guid owner,Guid identity,string phone,DateOnly birthday)
    {
        const string url="/api/mobile/hub/player-classrooms?organization_id=lefteria_fc_academy";
        var content=Guid.NewGuid();var rev=Guid.NewGuid();
        const string lessonTitle="Synthetic legacy classroom lesson";
        const string privateBody="Synthetic legacy classroom body.";
        async Task<JsonElement> Probe(int status)
        {
            using var response=await client.GetAsync(url);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Legacy classroom escaped private/no-store.");
            var result=await ExpectAsync(response,status);
            if(status!=200)
                foreach(var field in new[]{"lessons","quizzes","verified_position","subjects","questions"})
                    Check.True(!result.TryGetProperty(field,out _),"Denied classroom disclosed private information.");
            return result;
        }
        Task<int> Exec(FormattableString sql)=>db.Database.ExecuteSqlInterpolatedAsync(sql);
        Task<int> Birth(DateOnly value)=>Exec($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={value}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT to_jsonb(t) FROM hub.player_quiz_tracks t WHERE t.identity_id={identity} AND t.organization_id='lefteria_fc_academy'),
              (SELECT jsonb_agg(to_jsonb(c) ORDER BY c.content_id) FROM hub.education_completions c WHERE c.identity_id={identity}
                AND c.organization_id='lefteria_fc_academy' AND c.viewer_role='player' AND c.audience='player'),
              (SELECT jsonb_agg(to_jsonb(a) ORDER BY a.quiz_id) FROM hub.player_quiz_attempts a WHERE a.identity_id={identity}
                AND a.organization_id='lefteria_fc_academy'))::text AS "Value"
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
                Check.True(!denied && raw is not null,"Direct restricted legacy classroom bypassed cutoff or lost compatibility.");
            }
            catch(PostgresException e) when(denied&&e.SqlState=="42501") { }
        }
        const string oldRead="SELECT hub.read_mobile_player_classrooms(@identity,@phone,'player',@expires,'lefteria_fc_academy')::text";
        const string untracked="SELECT hub.read_mobile_academy_player_classrooms(gen_random_uuid(),0,@identity,@phone,@expires)::text";
        const string nullScope="SELECT hub.read_mobile_player_classrooms(@identity,@phone,'player',@expires,NULL)::text";
        const string nullRole="SELECT hub.read_mobile_player_classrooms(@identity,@phone,NULL,@expires,'lefteria_fc_academy')::text";
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        try
        {
            await Exec($"""
                INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,provenance,approved_by,approved_at,published_at)
                 VALUES({content},'lefteria_fc_academy','article','published',{lessonTitle},true,'human',{owner},
                   clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
                INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
                 VALUES({rev},{content},1,{privateBody},'passed','passed');
                INSERT INTO hub.player_quiz_tracks(identity_id,organization_id,started_at)
                 VALUES({identity},'lefteria_fc_academy',clock_timestamp()-interval '1 hour');
                """);
            await Birth(birthday);
            var baseline=await Probe(200);
            Check.Equal(lessonTitle,baseline.GetProperty("lessons").GetProperty("next_title").GetString(),
                "Default-off classroom lost its current authorized lesson.");
            Check.Equal("Fixture assessment",baseline.GetProperty("quizzes").GetProperty("next_quiz_title").GetString(),
                "Default-off classroom lost its current authorized quiz.");
            Check.True(!baseline.GetRawText().Contains(privateBody,StringComparison.Ordinal)&&
                !baseline.GetRawText().Contains("questions",StringComparison.Ordinal),
                "Classroom aggregate disclosed a lesson body or quiz questions.");
            await Direct(oldRead,false);
            await Direct(untracked,false);
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE approved_by={owner}
                """);
            var before=await Snapshot();
            await Probe(403);
            await Direct(oldRead,true);
            Check.Equal(before,await Snapshot(),"Adult classroom denial altered legacy classroom data.");

            await Birth(birthday.AddDays(1));
            await Direct(oldRead,true);
            await Direct(untracked,true);
            await Direct(nullScope,true);
            await Direct(nullRole,true);
            var youth=await Probe(200);
            Check.Equal(baseline.GetRawText(),youth.GetRawText(),"Eligible tracked youth lost the exact classroom aggregate.");
            await Exec($"""
                INSERT INTO hub.education_completions(identity_id,organization_id,viewer_role,audience,content_id,revision_id)
                  VALUES({identity},'lefteria_fc_academy','player','player',{content},{rev})
                """);
            var history=await Probe(200);
            Check.Equal(1,history.GetProperty("lessons").GetProperty("completed").GetInt32(),
                "Tracked youth did not retain the exact earned history in the existing aggregate.");
            var earned=await Snapshot();
            await Birth(birthday.AddDays(-1));
            await Probe(403);
            await Birth(birthday.AddYears(-1));
            await Probe(403);
            Check.Equal(earned,await Snapshot(),"Adult denial changed the tracked recipient's earned history.");
        }
        finally
        {
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL WHERE approved_by={owner};
                DELETE FROM hub.player_quiz_tracks WHERE identity_id={identity} AND organization_id='lefteria_fc_academy';
                DELETE FROM hub.education_completions WHERE identity_id={identity} AND organization_id='lefteria_fc_academy'
                  AND content_id={content} AND revision_id={rev};
                DELETE FROM hub.revisions WHERE id={rev} AND content_id={content};
                DELETE FROM hub.content WHERE id={content} AND approved_by={owner};
                """);
            await Birth(original);
        }
    }
}
