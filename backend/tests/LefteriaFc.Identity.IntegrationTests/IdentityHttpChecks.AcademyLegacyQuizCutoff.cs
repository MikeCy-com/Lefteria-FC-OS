using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyLegacyQuizCutoffAsync(
        LefteriaDbContext db,HttpClient client,string player,Guid owner,Guid identity,string phone,DateOnly birthday)
    {
        const string prefix="/api/mobile/hub/player-quizzes/";
        const string query="?organization_id=lefteria_fc_academy";
        async Task<JsonElement> Probe(HttpMethod method,string operation,int status,object? body=null)
        {
            using var request=new HttpRequestMessage(method,prefix+operation+query);
            if(body is not null)request.Content=JsonContent.Create(body);
            using var response=await client.SendAsync(request);
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Legacy quiz escaped private/no-store.");
            var result=await ExpectAsync(response,status);
            if(status!=200)
                foreach(var field in new[]{"quiz","started_at","score","total","questions","correct_index"})
                    Check.True(!result.TryGetProperty(field,out _),"Denied quiz disclosed private information.");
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
              (SELECT jsonb_agg(to_jsonb(a) ORDER BY a.quiz_id) FROM hub.player_quiz_attempts a WHERE a.identity_id={identity}
                AND a.organization_id='lefteria_fc_academy'))::text AS "Value"
            """).SingleAsync();
        async Task Direct(string sql,bool denied,Guid? quiz=null,string? answers=null)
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
            if(quiz is { } id)cmd.Parameters.AddWithValue("quiz",id);
            if(answers is not null)cmd.Parameters.Add("answers",NpgsqlDbType.Jsonb).Value=answers;
            try
            {
                var raw=(string?)await cmd.ExecuteScalarAsync();
                Check.True(!denied && raw is not null,"Direct restricted legacy quiz bypassed cutoff or lost compatibility.");
            }
            catch(PostgresException e) when(denied&&e.SqlState=="42501") { }
        }
        const string oldRead="SELECT hub.read_mobile_player_weekly_quiz(@identity,@phone,'player',@expires,'lefteria_fc_academy')::text";
        const string oldStart="SELECT hub.start_mobile_player_quiz_track(@identity,@phone,'player',@expires,'lefteria_fc_academy')::text";
        const string oldSubmit="SELECT hub.submit_mobile_player_weekly_quiz(@identity,@phone,'player',@expires,'lefteria_fc_academy',@quiz,@answers)::text";
        const string untrackedRead="SELECT hub.read_mobile_academy_player_weekly_quiz(gen_random_uuid(),0,@identity,@phone,@expires)::text";
        const string untrackedStart="SELECT hub.start_mobile_academy_player_quiz_track(gen_random_uuid(),0,@identity,@phone,@expires)::text";
        const string untrackedSubmit="SELECT hub.submit_mobile_academy_player_weekly_quiz(gen_random_uuid(),0,@identity,@phone,@expires,@quiz,@answers)::text";
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var empty=await Snapshot();
        Guid? testedQuiz=null;
        try
        {
            await Birth(birthday);
            var prior=await Probe(HttpMethod.Get,"next",200);
            Check.True(!prior.GetProperty("started").GetBoolean()&&prior.GetProperty("quiz").ValueKind==JsonValueKind.Null,
                "Default-off classroom fixture was not pristine.");
            await Direct(oldRead,false);
            await Direct(oldStart,false); // disposable transaction rolls back
            await Direct(untrackedRead,false);
            await Direct(untrackedStart,false);
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
                  academy_youth_cutoff_approved_by={owner},academy_youth_cutoff_approved_at=clock_timestamp()
                  WHERE approved_by={owner}
                """);
            await Probe(HttpMethod.Get,"next",403);
            await Probe(HttpMethod.Post,"start",403);
            await Direct(oldRead,true);
            await Direct(oldStart,true);
            Check.Equal(empty,await Snapshot(),"Adult denial made a new legacy quiz track.");

            await Birth(birthday.AddDays(1));
            await Direct(oldRead,true);
            await Direct(oldStart,true);
            await Direct(untrackedRead,true);
            await Direct(untrackedStart,true);
            var start=await Probe(HttpMethod.Post,"start",200);
            var repeat=await Probe(HttpMethod.Post,"start",200);
            Check.Equal(start.GetRawText(),repeat.GetRawText(),"Eligible track restarted on retry.");
            var quiz=(await Probe(HttpMethod.Get,"next",200)).GetProperty("quiz");
            var quizId=quiz.GetProperty("id").GetGuid();testedQuiz=quizId;
            var questions=quiz.GetProperty("questions");
            Check.Equal(3,questions.GetArrayLength(),"Eligible youth quiz has the wrong number of questions.");
            var answers=questions.EnumerateArray().Select(q=>new{question_id=q.GetProperty("id").GetGuid(),selected_index=0}).ToArray();
            foreach(var q in questions.EnumerateArray())
                Check.True(q.EnumerateObject().Count()==4&&!q.TryGetProperty("correct_index",out _)&&
                    !q.TryGetProperty("explanation",out _),"Legacy quiz projection disclosed grading information.");
            var body=new{quiz_id=quizId,answers};
            var answersJson=JsonSerializer.Serialize(answers);
            await Direct(oldSubmit,true,quizId,answersJson);
            await Direct(untrackedSubmit,true,quizId,answersJson);
            await Birth(birthday);
            var ungraded=await Snapshot();
            await Probe(HttpMethod.Get,"next",403);
            await Probe(HttpMethod.Post,"submit",403,body);
            Check.Equal(ungraded,await Snapshot(),"Adult grading denial changed quiz history.");

            await Birth(birthday.AddDays(1));
            var receipt=await Probe(HttpMethod.Post,"submit",200,body);
            Check.Equal(3,receipt.GetProperty("score").GetInt32(),"Verified youth grading changed.");
            Check.Equal(3,receipt.GetProperty("total").GetInt32(),"Verified youth grading total changed.");
            Check.Equal(quizId,receipt.GetProperty("quiz_id").GetGuid(),"Youth graded the wrong quiz.");
            var earned=await Snapshot();
            await Probe(HttpMethod.Post,"submit",409,body);
            await Birth(birthday.AddDays(-1));
            await Probe(HttpMethod.Post,"submit",403,body);
            await Probe(HttpMethod.Get,"next",403);
            Check.Equal(earned,await Snapshot(),"Cutoff or retry changed earned quiz evidence.");
        }
        finally
        {
            await Exec($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
                  academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL WHERE approved_by={owner}
                """);
            if(testedQuiz is { } quiz)
                await Exec($"""
                    DELETE FROM hub.player_quiz_attempts
                      WHERE identity_id={identity} AND organization_id='lefteria_fc_academy' AND quiz_id={quiz}
                    """);
            await Exec($"""
                DELETE FROM hub.player_quiz_tracks WHERE identity_id={identity} AND organization_id='lefteria_fc_academy'
                """);
            await Birth(original);
        }
    }
}
