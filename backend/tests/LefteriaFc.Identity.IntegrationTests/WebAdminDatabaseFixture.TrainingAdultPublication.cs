using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task VerifyAdultPublicationEmptyAsync(Account actor)
    {
        RequireOwned(actor);
        await using var connection=await OwnerAsync();
        await using var q=new NpgsqlCommand("""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_publication_events)
              AND EXISTS(SELECT 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
                ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
                WHERE a.id=@actor AND a.username=@username AND a.role='super_admin' AND a.is_active)
            """,connection);
        q.Parameters.AddWithValue("actor",actor.Id);
        q.Parameters.AddWithValue("username",actor.Username);
        Check.True(await q.ExecuteScalarAsync() is true,"Adult publication needs an empty isolated store and an exact synthetic admin.");
    }

    public async Task VerifyAdultPublicationRowsAsync(Account original,Account steward,string firstDigest,string thirdDigest)
    {
        RequireOwned(original);
        RequireOwned(steward);
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        await using(var q=new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM hub.training_academy_adult_publication_events)=4 AND NOT EXISTS(
                SELECT 1 FROM (VALUES(1,'publish',1,@firstDigest,@original),
                    (2,'withdraw',1,@firstDigest,@original),(3,'publish',3,@thirdDigest,@steward),
                    (4,'withdraw',3,@thirdDigest,@steward)) AS e(sequence,operation,revision,digest,reviewer)
                LEFT JOIN hub.training_academy_adult_publication_events p ON p.sequence=e.sequence AND p.operation=e.operation
                  AND p.revision=e.revision AND p.digest=e.digest AND p.actor_id=@steward
                LEFT JOIN hub.training_academy_adult_lesson_approvals a ON a.revision=p.revision AND a.digest=p.digest
                  AND a.approval_reference=p.approval_reference AND a.reviewed_by=e.reviewer
                LEFT JOIN identity.admin_sessions s ON s.id=p.actor_session_id AND s.admin_account_id=@steward
                WHERE p.sequence IS NULL OR a.revision IS NULL OR s.id IS NULL)
            """,connection,tx))
        {
            q.Parameters.AddWithValue("original",original.Id);
            q.Parameters.AddWithValue("steward",steward.Id);
            q.Parameters.AddWithValue("firstDigest",firstDigest);
            q.Parameters.AddWithValue("thirdDigest",thirdDigest);
            Check.True(await q.ExecuteScalarAsync() is true,"Exact digest, approval, decision actor or session evidence did not match.");
        }

        foreach(var sql in new[]
        {
            "UPDATE hub.training_academy_adult_publication_events SET occurred_at=clock_timestamp() WHERE sequence=1 AND actor_id=@actor",
            "DELETE FROM hub.training_academy_adult_publication_events WHERE sequence=1 AND actor_id=@actor",
            // Include the complete explicit FK closure without CASCADE;
            // exercise publication's trigger, not a dependent table's trigger.
            "TRUNCATE hub.training_academy_adult_publication_events,hub.training_academy_adult_learner_release,hub.training_academy_adult_learner_release_events,hub.training_academy_paired_cutoff_events"
        })
        {
            await tx.SaveAsync("publication_immutability");
            try
            {
                if(sql.StartsWith("TRUNCATE ",StringComparison.Ordinal))
                {
                    await using var prepare=new NpgsqlCommand("""
                        ALTER TABLE hub.training_academy_adult_learner_release_events DISABLE TRIGGER training_academy_adult_learner_release_event_no_truncate;
                        ALTER TABLE hub.training_academy_paired_cutoff_events DISABLE TRIGGER training_academy_paired_cutoff_event_no_truncate;
                        """,connection,tx);
                    await prepare.ExecuteNonQueryAsync();
                }
                await using var q=new NpgsqlCommand(sql,connection,tx);
                q.Parameters.AddWithValue("actor",steward.Id);
                await q.ExecuteNonQueryAsync();
                throw new InvalidOperationException("Publication evidence must be append-only even for the fixture owner.");
            }
            catch(PostgresException e) when(e.SqlState=="42501") { }
            finally { await tx.RollbackAsync("publication_immutability"); }
            await tx.ReleaseAsync("publication_immutability");
        }
        await tx.RollbackAsync();
    }

    public async Task CleanupAdultPublicationAsync(Account original,Account steward)
    {
        RequireOwned(original);
        RequireOwned(steward);
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        await using var q=new NpgsqlCommand("""
            ALTER TABLE hub.training_academy_adult_publication_events DISABLE TRIGGER training_academy_adult_publication_event_immutable;
            DELETE FROM hub.training_academy_adult_publication_events WHERE actor_id=ANY(@actors);
            ALTER TABLE hub.training_academy_adult_publication_events ENABLE TRIGGER training_academy_adult_publication_event_immutable;
            ALTER TABLE hub.training_academy_adult_lesson_approvals DISABLE TRIGGER training_academy_adult_lesson_approval_immutable;
            DELETE FROM hub.training_academy_adult_lesson_approvals WHERE reviewed_by=ANY(@actors);
            ALTER TABLE hub.training_academy_adult_lesson_approvals ENABLE TRIGGER training_academy_adult_lesson_approval_immutable;
            ALTER TABLE hub.training_academy_adult_lesson_revisions DISABLE TRIGGER training_academy_adult_lesson_revision_immutable;
            DELETE FROM hub.training_academy_adult_lesson_revisions WHERE created_by=ANY(@actors);
            ALTER TABLE hub.training_academy_adult_lesson_revisions ENABLE TRIGGER training_academy_adult_lesson_revision_immutable;
            """,connection,tx);
        q.Parameters.AddWithValue("actors",new[]{original.Id,steward.Id});
        await q.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }
}
