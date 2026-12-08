using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyAcademyCohortRecorderCutoffAsync(LefteriaDbContext db,MobileSession actor,
        string player,Guid learner,Guid owner,string digest,Guid article,DateOnly birthday)
    {
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        Check.True(player.StartsWith("ci-training-player-",StringComparison.Ordinal),"Cohort fixture expects only a synthetic learner.");
        var sid=actor.DeviceSessionId;var generation=actor.TrainingGeneration;
        var identity=actor.IdentityId;var phone=actor.NormalizedPhone;var expires=actor.ExpiresAt;
        await using var tx=await db.Database.BeginTransactionAsync();
        try
        {
            // Withdraw only this fixture's article inside the rolled-back
            // transaction. The exact already reviewed recommendation stays.
            Check.Equal(1,await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.content SET published_at=clock_timestamp()+interval '1 day'
                WHERE id={article} AND organization_id='lefteria_fc_academy'
                """),"Fixture article was not present.");
            var revision=await db.Database.SqlQueryRaw<int>("""
                SELECT cohort_demand_revision AS "Value" FROM hub.training_delivery_release WHERE singleton
                """).SingleAsync();
            _=await db.Database.SqlQuery<string>($"""
                SELECT hub.admin_manage_training_cohort_release({digest},'update',{revision},true,{Guid.NewGuid()},true)::text AS "Value"
                """).SingleAsync();
            Task SetCutoff(bool on)=>db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled={on},
                  academy_youth_cutoff_approved_by=CASE WHEN {on} THEN {owner} ELSE NULL END,
                  academy_youth_cutoff_approved_at=CASE WHEN {on} THEN clock_timestamp() ELSE NULL END
                WHERE singleton AND approved_by={owner}
                """);
            Task SetBirth(DateOnly dob)=>db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={dob}
                WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                """);
            Task<string> Signals()=>db.Database.SqlQuery<string>($"""
                SELECT coalesce(jsonb_agg(to_jsonb(s) ORDER BY week_start),'[]'::jsonb)::text AS "Value"
                  FROM hub.training_cohort_demand_signals s WHERE learner_id={learner}
                """).SingleAsync();
            async Task<string> Record()
            {
                await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE lefteria_identity_tests_app");
                var reply=await db.Database.SqlQuery<string>($"""
                    SELECT hub.mobile_training_cohort_demand({sid},{generation},{identity},{phone},'player',{expires})::text AS "Value"
                    """).SingleAsync();
                await db.Database.ExecuteSqlRawAsync("RESET ROLE");
                return reply;
            }
            Check.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT
                  NOT has_function_privilege('lefteria_identity_tests_app',
                    'hub.record_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE') AS "Value"
                """).SingleAsync(),"Mobile role gained private recorder access.");

            const string accepted="{\"status\": \"accepted\"}";
            await SetBirth(birthday);
            await SetCutoff(false);
            Check.Equal("[]",await Signals(),"Expected an empty exact learner fixture.");
            Check.Equal(accepted,await Record(),"Cutoff off must preserve opaque response.");
            var formerlyAllowed=await Signals();
            Check.True(formerlyAllowed.Contains("passing_decisions",StringComparison.Ordinal),
                "Cutoff-off exact-18 fixture was not a truly qualified producer.");
            Check.Equal(1,await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.training_cohort_demand_signals WHERE learner_id={learner}
                """),"Fixture marker write was not exact.");

            await SetCutoff(true);
            Check.Equal(accepted,await Record(),"Verified adult must not reveal signal eligibility.");
            Check.Equal("[]",await Signals(),"Exact-18 adult generated a new cohort marker.");
            await SetBirth(birthday.AddDays(1));
            Check.Equal(accepted,await Record(),"Eligible youth must preserve opaque response.");
            var earned=await Signals();
            Check.True(earned.Contains("passing_decisions",StringComparison.Ordinal),"Eligible youth could not create a marker.");
            Check.Equal(accepted,await Record(),"Same-week retry changed the public response.");
            Check.Equal(earned,await Signals(),"Same-week retry changed exact evidence.");
            await SetBirth(birthday.AddDays(-1));
            Check.Equal(accepted,await Record(),"Corrected adult must remain opaque.");
            Check.Equal(earned,await Signals(),"Birthday correction changed existing cohort evidence.");

            await tx.CreateSavepointAsync("before_revoked_mobile");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp()
                WHERE device_session_id={sid} AND identity_id={identity} AND generation={generation}
                """);
            try
            {
                _=await Record();
                throw new InvalidOperationException("Revoked actor reached cohort recorder.");
            }
            catch(PostgresException e) when(e.SqlState=="42501"){}
            await tx.RollbackToSavepointAsync("before_revoked_mobile");
            Check.Equal(earned,await Signals(),"Revoked actor changed marker evidence.");
        }
        finally{await tx.RollbackAsync();}
    }
}
