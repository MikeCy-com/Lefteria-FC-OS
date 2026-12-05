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
        await CheckTrainingMaterialPushExpiryDuringLockAsync(assignment,unit,revision);
    }

    private async Task CheckTrainingMaterialPushExpiryDuringLockAsync(Guid assignment,Guid unit,Guid revision)
    {
        await using var lockOwner=database.CreateContext();
        await using var finisher=database.CreateContext();
        var entry=Guid.NewGuid();
        var token=Guid.NewGuid();
        await finisher.Database.OpenConnectionAsync();
        var finisherPid=await finisher.Database.SqlQueryRaw<int>("""
            SELECT pg_backend_pid() AS "Value"
            """).SingleAsync();
        try
        {
            await lockOwner.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO hub.training_material_push_queue(id,device_kind,device_id,device_session_id,generation,
                    assignment_id,unit_version_id,revision_id,expires_at,lease_token,lease_until,attempt_count)
                VALUES({entry},'player',gen_random_uuid(),gen_random_uuid(),1,{assignment},{unit},{revision},
                    clock_timestamp()+interval '1 hour',{token},clock_timestamp()+interval '5 seconds',1)
                """);
            Task<bool> finish;
            var waitedForQueueLock=false;
            await using(var firstSession=await lockOwner.Database.BeginTransactionAsync())
            {
                await lockOwner.Database.ExecuteSqlInterpolatedAsync($"""
                    SELECT id FROM hub.training_material_push_queue WHERE id={entry} FOR UPDATE
                    """);
                finish=finisher.Database.SqlQuery<bool>($"""
                    SELECT hub.finish_training_material_push({entry},{token},'complete') AS "Value"
                    """).SingleAsync();
                for(var i=0;i<30&&!finish.IsCompleted;i++)
                {
                    if(await lockOwner.Database.SqlQuery<bool>($"""
                        SELECT cardinality(pg_blocking_pids({finisherPid}))>0 AS "Value"
                        """).SingleAsync())
                    {
                        waitedForQueueLock=true;
                        break;
                    }
                    await Task.Delay(50);
                }
                if(waitedForQueueLock)
                    await lockOwner.Database.ExecuteSqlInterpolatedAsync($"""
                        SELECT pg_sleep(greatest(0,extract(epoch FROM
                            (lease_until+interval '200 milliseconds'-clock_timestamp())))::double precision)
                        FROM hub.training_material_push_queue WHERE id={entry}
                        """);
                await firstSession.RollbackAsync();
            }
            Check.True(!await finish,"A token that expired while waiting completed a queue entry.");
            Check.True(waitedForQueueLock,"The finisher never waited on the database row lock.");
            Check.True(await lockOwner.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id={entry} AND status='pending'
                    AND lease_token={token} AND lease_until<=clock_timestamp()) AS "Value"
                """).SingleAsync(),"An expired finisher cancelled or changed the queue entry.");
            Check.True(!await lockOwner.Database.SqlQuery<bool>($"""
                SELECT hub.recheck_training_material_push({entry}) AS "Value"
                """).SingleAsync(),"The scanner accepted a deliberately unbound device after the stale finish.");
        }
        finally
        {
            await lockOwner.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM hub.training_material_push_queue WHERE id={entry} AND assignment_id={assignment}
                """);
        }
    }
}
