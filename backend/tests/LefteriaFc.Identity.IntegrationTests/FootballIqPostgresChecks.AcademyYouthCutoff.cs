using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Application.TrainingHub;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using LefteriaFc.Infrastructure.TrainingHub;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Identity.IntegrationTests;

internal static partial class FootballIqPostgresChecks
{
    private static async Task VerifyAcademyPassingYouthCutoffAsync(LefteriaDbContext db,HttpClient submitClient,
        string appConnection,Guid owner,MobileSession actor,PassingSubmissionTarget target,Guid requestId,
        NpgsqlDataSource verifier,Func<object,int,Task<JsonElement>> game,Func<object,int,Task<JsonElement>> submit)
    {
        var player=await db.Database.SqlQuery<string>($"""
            SELECT l.academy_player_id AS "Value" FROM hub.training_learner_units a
              JOIN hub.training_learners l ON l.id=a.learner_id
            WHERE a.id={target.AssignmentId} AND a.unit_version_id={target.UnitVersionId}
              AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
            """).SingleAsync();
        var original=await db.Database.SqlQuery<DateOnly>($"""
            SELECT birth_date_override AS "Value" FROM club.academy_player_private_profiles
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """).SingleAsync();
        var birthday=(await db.Database.SqlQueryRaw<DateOnly>(
            "SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS \"Value\"").SingleAsync()).AddYears(-18);
        Check.Equal(birthday.AddDays(1),original,"Expected the exact synthetic pre-birthday holder.");
        Task<int> Birth(DateOnly birth)=>db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={birth}
              WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        Task<int> Cutoff(bool enabled)=>db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled={enabled},
              academy_youth_cutoff_approved_by=CASE WHEN {enabled} THEN {owner} ELSE NULL END,
              academy_youth_cutoff_approved_at=CASE WHEN {enabled} THEN clock_timestamp() ELSE NULL END
            WHERE singleton AND approved_by={owner}
            """);
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT coalesce(jsonb_agg(jsonb_build_array(to_jsonb(r),to_jsonb(e)) ORDER BY r.id),'[]'::jsonb)::text AS "Value"
            FROM hub.training_passing_runs r LEFT JOIN hub.training_passing_results e ON e.run_id=r.id
            WHERE r.identity_id={actor.IdentityId} AND r.assignment_id={target.AssignmentId} AND r.unit_version_id={target.UnitVersionId}
            """).SingleAsync();
        async Task<JsonElement> History()
        {
            using var response=await submitClient.GetAsync("/api/mobile/hub/football-iq/passing/history");
            Check.Equal(200,(int)response.StatusCode,"Earned Football IQ history unexpectedly closed at 18.");
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},"Earned history became cacheable.");
            using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement.Clone();
        }

        object Start(Guid id)=>new{operation="start",assignment_id=target.AssignmentId,unit_version_id=target.UnitVersionId,request_id=id};
        object Read(Guid id)=>new{operation="read",assignment_id=target.AssignmentId,unit_version_id=target.UnitVersionId,run_id=id};
        using var commands=JsonDocument.Parse(Commands);
        object Submit(Guid id)=>new{assignment_id=target.AssignmentId,unit_version_id=target.UnitVersionId,run_id=id,commands=commands.RootElement};
        static void Denied(JsonElement value)=>Check.True(value.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal)
            .SequenceEqual(new[]{"code","detail"}),"Football IQ denial exposed run, definition, or result evidence.");
        async Task<string?> DirectOldWrapper(string operation,Guid? request,Guid? run)
        {
            await using var connection=new NpgsqlConnection(appConnection);
            await connection.OpenAsync();
            await using var q=new NpgsqlCommand("""
                SELECT hub.mobile_training_passing_game(@sid,@generation,@identity,@phone,'player',@expiry,
                  @operation,@assignment,@version,@request,@run)->>'status'
                """,connection){CommandTimeout=10};
            q.Parameters.AddWithValue("sid",actor.DeviceSessionId);
            q.Parameters.AddWithValue("generation",actor.TrainingGeneration);
            q.Parameters.AddWithValue("identity",actor.IdentityId);
            q.Parameters.AddWithValue("phone",actor.NormalizedPhone);
            q.Parameters.AddWithValue("expiry",actor.ExpiresAt.ToUniversalTime());
            q.Parameters.AddWithValue("operation",operation);
            q.Parameters.AddWithValue("assignment",target.AssignmentId);
            q.Parameters.AddWithValue("version",target.UnitVersionId);
            q.Parameters.Add("request",NpgsqlDbType.Uuid).Value=(object?)request??DBNull.Value;
            q.Parameters.Add("run",NpgsqlDbType.Uuid).Value=(object?)run??DBNull.Value;
            try { return await q.ExecuteScalarAsync() as string; }
            catch(PostgresException e) { return e.SqlState; }
        }

        var store=new PostgresPassingResultStore(verifier);
        try
        {
            await Cutoff(true);
            Check.Equal(target.RunId,(await game(Start(requestId),200)).GetProperty("run_id").GetGuid(),
                "The enabled fence changed a genuine under-18 start retry.");
            Check.Equal("issued",(await game(Read(target.RunId),200)).GetProperty("status").GetString(),
                "Under-18 exact run read was refused.");
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            var earned=await submit(Submit(target.RunId),200);
            Check.Equal("completed",earned.GetProperty("status").GetString(),"Real verifier did not record the under-18 result.");
            Check.True(JsonElement.DeepEquals(earned,await submit(Submit(target.RunId),200)),"Eligible replay retry modified the receipt.");
            var earnedHistory=await History();
            Check.Equal(1,earnedHistory.GetProperty("samples").GetArrayLength(),"No genuine earned evidence was available to preserve.");

            var openRequest=Guid.NewGuid();
            var issued=await game(Start(openRequest),200);
            Check.Equal("issued",issued.GetProperty("status").GetString(),"Eligible youth could not start a fresh reviewed run.");
            var openRun=issued.GetProperty("run_id").GetGuid();
            var openTarget=target with {RunId=openRun};
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            var authority=await store.ReadAuthorityAsync(actor,openTarget,default);
            var verified=PassingReplayVerifier.Verify(authority,Commands,TimeProvider.System.GetUtcNow());
            var before=await Snapshot();
            await Birth(birthday);
            await Cutoff(false);
            // The old authorized route must actually read the adult's open
            // run with the pinned U18 season/review and return the earned retry.
            Check.Equal("issued",await DirectOldWrapper("read",null,openRun),
                "Gate-off baseline was already blocked by changed age classification or review.");
            Check.True(JsonElement.DeepEquals(earned,await submit(Submit(target.RunId),200)),
                "Gate-off birthday baseline could not retry the exact already-earned result.");
            await Cutoff(true);

            foreach(var dob in new[]{birthday,birthday.AddDays(-1)})
            {
                await Birth(dob);
                Denied(await game(Start(openRequest),403));
                Denied(await game(Start(Guid.NewGuid()),403));
                Denied(await game(Read(openRun),403));
                Denied(await submit(Submit(openRun),403));
                Denied(await submit(Submit(target.RunId),403));
                Check.Equal("42501",await DirectOldWrapper("start",Guid.NewGuid(),null),
                    "The pre-existing restricted SQL game start bypassed the age fence.");
                Check.Equal("42501",await DirectOldWrapper("read",null,openRun),
                    "The pre-existing restricted SQL game read bypassed the age fence.");
                await Reject<UnauthorizedAccessException>(()=>store.ReadAuthorityAsync(actor,openTarget,default));
                // Reuses a genuine engine-verified command envelope obtained
                // before the trusted DOB correction, on the separate DB writer.
                await Reject<UnauthorizedAccessException>(()=>store.RecordAsync(actor,openTarget,verified,default));
                Check.Equal(before,await Snapshot(),"Adult denial changed immutable runs/evidence or recorded new results.");
                Check.True(JsonElement.DeepEquals(earnedHistory,await History()),"Age cutoff changed earned history.");
            }
            await Birth(original);
            await Reject<UnauthorizedAccessException>(()=>store.ReadAuthorityAsync(actor with {Role=MobileRole.Fan},openTarget,default));
            var revoked=await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE identity.training_mobile_sessions SET revoked_at=expires_at
                WHERE device_session_id={actor.DeviceSessionId} AND identity_id={actor.IdentityId}
                  AND generation={actor.TrainingGeneration} AND revoked_at IS NULL
                """);
            Check.Equal(1,revoked,"Only the exact synthetic game-holder session may be revoked.");
            try
            {
                Denied(await game(Read(openRun),403));
                Denied(await submit(Submit(openRun),403));
                await Reject<UnauthorizedAccessException>(()=>store.RecordAsync(actor,openTarget,verified,default));
                Check.Equal(before,await Snapshot(),"Revoked session changed game evidence.");
            }
            finally
            {
                var repaired=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE identity.training_mobile_sessions SET revoked_at=NULL
                      WHERE device_session_id={actor.DeviceSessionId} AND identity_id={actor.IdentityId}
                        AND generation={actor.TrainingGeneration} AND revoked_at=expires_at
                    """);
                Check.Equal(1,repaired,"Test must restore exactly its synthetic session.");
            }
        }
        finally
        {
            await Birth(original);
            await Cutoff(false);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET passing_game_enabled=false WHERE approved_by={owner}
                """);
        }
    }
}
