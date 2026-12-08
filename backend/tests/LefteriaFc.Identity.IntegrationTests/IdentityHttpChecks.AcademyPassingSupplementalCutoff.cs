using System.Net.Http.Json;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private Task TrainingAcademyPassingSupplementalCutoffAsync()=>
        TrainingEnrollmentAcceptanceAsync(false,academyPassingSupplemental:true);

    private async Task VerifyAcademyPassingSupplementalAsync(LefteriaDbContext db,HttpClient client,string player,
        Guid owner,string digest,int policy,string position,Guid identity,string phone,Guid learner,Guid assignment,
        Guid unit,Guid scenario,Guid article,Guid revision,Guid brief)
    {
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        Check.True(player.StartsWith("ci-training-player-",StringComparison.Ordinal),"Expected only a synthetic learner.");
        var sid=await db.Database.SqlQuery<Guid>($"""
            SELECT device_session_id AS "Value" FROM identity.training_mobile_sessions WHERE identity_id={identity}
            AND revoked_at IS NULL
            """).SingleAsync();
        var generation=await db.Database.SqlQuery<long>($"""
            SELECT generation AS "Value" FROM identity.training_mobile_sessions WHERE identity_id={identity}
              AND device_session_id={sid} AND revoked_at IS NULL
            """).SingleAsync();
        var expires=await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT expires_at AS "Value" FROM identity.training_mobile_sessions WHERE identity_id={identity}
              AND device_session_id={sid} AND generation={generation} AND revoked_at IS NULL
            """).SingleAsync();
        Check.True(await db.Database.SqlQueryRaw<bool>("""
            SELECT NOT (
                has_function_privilege('lefteria_identity_tests_app','hub.training_academy_passing_supplemental_cutoff(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE') OR
                has_function_privilege('lefteria_identity_tests_app','hub.read_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE') OR
                has_function_privilege('lefteria_identity_tests_app','hub.read_training_passing_material(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE') OR
                has_function_privilege('lefteria_identity_tests_app','hub.training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid)','EXECUTE')
            ) AS "Value"
            """).SingleAsync(),"Restricted HTTP app can directly call a private supplemental helper.");
        var actor=new MobileSession(sid,identity,phone,MobileRole.Player,expires){TrainingGeneration=generation};
        var fixture=await FanMaterialAuthorityFixture.SeedAsync(db,actor,learner,assignment,unit,owner,digest,policy,
            scenario,article,revision,brief,position);
        const string prefix="/api/mobile/hub/football-iq/passing";
        string[] routes=["/recommendation","/material","/material/availability","/material/acknowledgment"];
        async Task<JsonElement> Request(string suffix,int status,bool mark=false)
        {
            using var response=mark?await client.PostAsJsonAsync(prefix+suffix,
                new{assignment_id=assignment,unit_version_id=unit,revision_id=revision}):await client.GetAsync(prefix+suffix);
            Check.True(response.Headers.CacheControl?.NoStore==true,"Supplemental reply must not be cached.");
            var raw=await response.Content.ReadAsStringAsync();
            Check.Equal(status,(int)response.StatusCode,"Wrong supplemental authority: "+suffix);
            if(status!=200)
            {
                foreach(var secret in new[]{fixture.Title,fixture.Body,assignment.ToString(),unit.ToString(),
                    article.ToString(),revision.ToString(),fixture.ScenarioVersion.ToString()})
                    Check.True(!raw.Contains(secret,StringComparison.OrdinalIgnoreCase),"Denied supplemental reply leaked private evidence.");
                return default;
            }
            using var json=JsonDocument.Parse(raw);
            return json.RootElement.Clone();
        }
        async Task<JsonElement[]> ReadReviewed(bool acknowledged)
        {
            List<JsonElement> replies=[];
            foreach(var route in routes)replies.Add(await Request(route,200));
            Check.Equal("optional_practice",replies[0].GetProperty("status").GetString(),"No approved supplemental recommendation.");
            Check.Equal(fixture.ScenarioVersion,replies[0].GetProperty("scenario_version_id").GetGuid(),"Wrong reviewed scenario.");
            Check.Equal(fixture.Body,replies[1].GetProperty("body").GetString(),"Wrong reviewed body.");
            Check.Equal(fixture.Title,replies[2].GetProperty("title").GetString(),"Wrong availability title.");
            Check.True(!replies[2].TryGetProperty("body",out _),"Availability returned a full body.");
            Check.Equal(revision,replies[2].GetProperty("revision_id").GetGuid(),"Wrong available material revision.");
            Check.Equal(acknowledged,replies[3].GetProperty("acknowledged").GetBoolean(),"Wrong seen evidence.");
            foreach(var reply in replies)
                Check.Equal(assignment,reply.GetProperty("assignment_id").GetGuid(),"Wrong assignment in supplemental projection.");
            return replies.ToArray();
        }
        Task<string> Snapshot()=>db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_array(
              (SELECT coalesce(jsonb_agg(to_jsonb(k) ORDER BY k.revision_id),'[]'::jsonb)
                 FROM hub.training_material_acknowledgments k WHERE k.assignment_id={assignment}),
              (SELECT coalesce(jsonb_agg(jsonb_build_array(to_jsonb(p),to_jsonb(r)) ORDER BY p.id),'[]'::jsonb)
                 FROM hub.training_passing_runs p LEFT JOIN hub.training_passing_results r ON r.run_id=p.id
                 WHERE p.assignment_id={assignment})
            )::text AS "Value"
            """).SingleAsync();
        Task Gate(bool enabled)=>db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled={enabled},
              academy_youth_cutoff_approved_by=CASE WHEN {enabled} THEN {owner} ELSE NULL END,
              academy_youth_cutoff_approved_at=CASE WHEN {enabled} THEN clock_timestamp() ELSE NULL END
            WHERE singleton AND approved_by={owner}
            """);
        var birthday=await db.Database.SqlQueryRaw<DateOnly>(
            """SELECT ((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date AS "Value" """).SingleAsync();
        Task SetBirthday(DateOnly birth)=>db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.academy_player_private_profiles SET birth_date_override={birth}
            WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
            """);
        await VerifyAcademyMaterialPushYouthCutoffAsync(db,actor,player,owner,birthday,assignment,unit,revision);
        await VerifyAcademyCohortRecorderCutoffAsync(db,actor,player,learner,owner,digest,article,birthday);
        var before=await ReadReviewed(false);
        var unread=await Snapshot();
        await Gate(true);
        var reviewed=await ReadReviewed(false);
        for(var i=0;i<routes.Length;i++)
            Check.True(JsonElement.DeepEquals(before[i],reviewed[i]),"Under-18 cutoff changed a reviewed projection.");
        try
        {
            // Hold the exact #884 canonical writer lock; rollback preserves the
            // under-18 row until this fixture commits the explicit correction.
            await using var writer=new NpgsqlConnection(db.Database.GetConnectionString());
            await writer.OpenAsync();
            await using(var change=await writer.BeginTransactionAsync())
            {
                await using var lockDob=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hub.training_academy_dob_key(@player))",writer,change);
                lockDob.Parameters.AddWithValue("player",player);
                await lockDob.ExecuteNonQueryAsync();
                var read=Request("/material",403);
                Check.True(await Task.WhenAny(read,Task.Delay(300))!=read,"Supplemental read bypassed canonical DOB serialization.");
                await using var update=new NpgsqlCommand("""
                    UPDATE club.academy_player_private_profiles SET birth_date_override=@birth
                    WHERE player_id=@player AND organization_id='lefteria_fc_academy' AND updated_by=@owner
                    """,writer,change);
                update.Parameters.AddWithValue("birth",birthday);
                update.Parameters.AddWithValue("player",player);
                update.Parameters.AddWithValue("owner",owner);
                Check.Equal(1,await update.ExecuteNonQueryAsync(),"Birthday correction touched another learner.");
                await change.CommitAsync();
                await read;
            }
            foreach(var route in routes)await Request(route,403);
            await Request(routes[^1],403,true);
            Check.Equal(unread,await Snapshot(),"Adult denial changed unread status or earned run history.");
            await Gate(false);
            await ReadReviewed(false); // Same reviewed U18 season classification.
            await SetBirthday(birthday.AddDays(1));
            await Gate(true);
            Check.True((await Request(routes[^1],200,true)).GetProperty("acknowledged").GetBoolean(),
                "Verified Academy youth could not acknowledge the exact material.");
            var earned=await Snapshot();
            Check.True(earned!=unread,"Youth acknowledgment did not add exact seen evidence.");
            await SetBirthday(birthday);
            foreach(var route in routes)await Request(route,403);
            await Request(routes[^1],403,true);
            Check.Equal(earned,await Snapshot(),"Aging out changed previously earned or seen evidence.");
            await using(var invalid=await db.Database.BeginTransactionAsync())
            {
                try
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        UPDATE hub.training_delivery_release
                        SET academy_youth_cutoff_approved_at=clock_timestamp()+interval '1 day'
                        WHERE singleton AND approved_by={owner}
                        """);
                    var invalidApproval=await db.Database.SqlQueryRaw<bool>("""
                        SELECT academy_youth_cutoff_approved_at>clock_timestamp() AS "Value"
                        FROM hub.training_delivery_release WHERE singleton
                        """).SingleAsync();
                    Check.True(invalidApproval,"Failed to prepare invalid reviewed cutoff.");
                    try
                    {
                        await db.Database.SqlQuery<string>($"""
                            SELECT hub.mobile_training_passing_material({sid},{generation},{identity},{phone},'player',
                                {expires})::text AS "Value"
                            """).SingleAsync();
                        throw new InvalidOperationException("Adult material appeal bypassed the invalid cutoff approval.");
                    }
                    catch(PostgresException e) when(e.SqlState=="42501"){ }
                }
                finally{await invalid.RollbackAsync();}
            }
            Check.Equal(earned,await Snapshot(),"Invalid cutoff review changed adult evidence.");
        }
        finally
        {
            await Gate(false);
            await SetBirthday(birthday.AddDays(1));
        }
    }
}
