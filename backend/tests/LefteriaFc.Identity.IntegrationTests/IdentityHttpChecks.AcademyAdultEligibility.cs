using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task VerifyPrivateAcademyAdultEligibilityAsync(LefteriaDbContext db,
        string player,Guid owner,Guid identity,string phone,Guid session,long generation,DateTimeOffset expiry,DateOnly today)
    {
        const string signature="hub.assert_training_academy_adult(uuid,bigint,uuid,text,text,timestamptz)";
        var denied=await db.Database.SqlQuery<bool>($"""
            SELECT (NOT has_function_privilege('lefteria_identity_tests_app',{signature},'EXECUTE')
                AND NOT EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
                  aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
                  WHERE p.oid=to_regprocedure({signature}) AND acl.grantee=0 AND acl.privilege_type='EXECUTE')) AS "Value"
            """).SingleAsync();
        Check.True(denied,"The unexposed adult authority unexpectedly received a restricted or PUBLIC grant.");

        await using var test=await db.Database.BeginTransactionAsync();
        Task Probe(string role="player",Guid? key=null,DateTimeOffset? expires=null)=>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT hub.assert_training_academy_adult({session},{generation},{key??identity},{phone},{role},{expires??expiry})
                """);
        async Task Birth(DateOnly? birth)
        {
            var changed=await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_player_private_profiles SET birth_date_override={birth}
                WHERE player_id={player} AND organization_id='lefteria_fc_academy' AND updated_by={owner}
                """);
            Check.Equal(1,changed,"Adult fixture must affect only its own synthetic profile.");
        }
        async Task Refuse(Func<Task> attempt)
        {
            await test.CreateSavepointAsync("adult_denial");
            try
            {
                await attempt();
                throw new InvalidOperationException("Adult authority should have refused the fixture.");
            }
            catch(PostgresException e) when(e.SqlState=="42501") { }
            catch(InvalidOperationException e) when(e.InnerException is PostgresException pg&&pg.SqlState=="42501") { }
            finally { await test.RollbackToSavepointAsync("adult_denial"); }
            await test.ReleaseSavepointAsync("adult_denial");
        }

        // These are synthetic private data on the exact guarded fixture. Adult
        // access must not depend on the presence of an enabled youth policy.
        var disabled=await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE hub.training_age_policies SET enabled=false WHERE reviewed_by={owner} AND enabled
            """);
        Check.Equal(1,disabled,"The fixture must disable its own youth policy for this probe.");
        var birthday=today.AddYears(-18);
        await Birth(birthday.AddDays(1));
        await Refuse(()=>Probe());
        await Birth(birthday);
        await Probe();
        await Birth(birthday.AddDays(-1));
        await Probe();
        await Birth(today.AddYears(-19));
        await Probe();
        await Refuse(()=>Probe("fan"));
        await Refuse(()=>Probe(key:Guid.NewGuid()));
        await Refuse(()=>Probe(expires:DateTimeOffset.UtcNow.AddMinutes(-1)));
        await Birth(today.AddDays(1));
        await Refuse(()=>Probe());
        await Birth(null);
        await Refuse(()=>Probe());
        await Birth(birthday);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.football_locations x SET is_active=false
            FROM club.academy_group_location_assignments a,club.players p
            WHERE p.id={player} AND p.organization_id='lefteria_fc_academy'
              AND a.group_id=p.primary_academy_group_id AND a.organization_id=p.organization_id
              AND x.id=a.location_id
            """);
        await Refuse(()=>Probe());
        await test.RollbackAsync();
    }
}
