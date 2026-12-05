using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    // Called only inside the isolated, populated Training Hub fixture. The
    // deliberately unbound device is never eligible for a real notification.
    private async Task CheckTrainingMaterialPushClaimContentionAsync(Guid assignment,Guid unit,Guid revision)
    {
        await using var lockOwner=database.CreateContext();
        await using var contender=database.CreateContext();
        Check.True(!await lockOwner.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE status='pending') AS "Value"
            """).SingleAsync(),"Push contention check requires an empty pending queue in the disposable fixture.");
        var entry=Guid.NewGuid();
        var nonexistentDevice=Guid.NewGuid();
        var nonexistentSession=Guid.NewGuid();
        try
        {
            await lockOwner.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.training_material_push_queue(id,device_kind,device_id,device_session_id,generation,
                    assignment_id,unit_version_id,revision_id,expires_at)
                VALUES({entry},'player',{nonexistentDevice},{nonexistentSession},1,{assignment},{unit},{revision},
                    clock_timestamp()+interval '1 hour')
                """);
            Task<int> Claim()=>contender.Database.SqlQueryRaw<int>("""
                SELECT count(*)::integer AS "Value" FROM hub.claim_training_material_push(1)
                """).SingleAsync();
            Task<string> Status()=>contender.Database.SqlQuery<string>($"""
                SELECT status AS "Value" FROM hub.training_material_push_queue WHERE id={entry}
                """).SingleAsync();
            await using(var firstSession=await lockOwner.Database.BeginTransactionAsync())
            {
                await lockOwner.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_xact_lock(hashtextextended('training-material-push-scan',0))");
                Check.Equal(0,await Claim(),"A competing session returned a lease under the scanner lock.");
                Check.Equal("pending",await Status(),"The contender rechecked or mutated the queue while the scanner owned it.");
                await firstSession.RollbackAsync();
            }
            Check.Equal(0,await Claim(),"The deliberately unbound device was leased.");
            Check.Equal("cancelled",await Status(),"Once unlocked, claim did not freshly reject the unbound device.");
        }
        finally
        {
            // The UUID and assignment were created by this disposable test.
            await lockOwner.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.training_material_push_queue WHERE id={entry} AND assignment_id={assignment}
                """);
        }
    }
}
