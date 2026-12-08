using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    public async Task VerifyAdultEditorialEmptyAsync(Account actor)
    {
        RequireOwned(actor);
        await using var connection=await OwnerAsync();
        await using var q=new NpgsqlCommand("""
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_revisions)
              AND NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_approvals)
              AND EXISTS(SELECT 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
                ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
                WHERE a.id=@actor AND a.username=@username AND a.role='super_admin' AND a.is_active)
            """,connection);
        q.Parameters.AddWithValue("actor",actor.Id);
        q.Parameters.AddWithValue("username",actor.Username);
        Check.True(await q.ExecuteScalarAsync() is true,"Adult editorial needs an empty isolated store and exact synthetic owner.");
    }

    public async Task VerifyAdultEditorialRowsAsync(Account actor,string firstDigest,string secondDigest,Guid firstApproval,Guid secondApproval)
    {
        RequireOwned(actor);
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        await using(var q=new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM hub.training_academy_adult_lesson_revisions)=2
              AND (SELECT count(*) FROM hub.training_academy_adult_lesson_approvals)=2
              AND NOT EXISTS(
                SELECT 1 FROM (VALUES(1,@firstDigest,@firstApproval),(2,@secondDigest,@secondApproval)) AS e(revision,digest,reference)
                LEFT JOIN hub.training_academy_adult_lesson_revisions d
                  ON d.revision=e.revision AND d.digest=e.digest AND d.created_by=@actor
                LEFT JOIN identity.admin_sessions cs ON cs.id=d.created_session_id AND cs.admin_account_id=@actor
                LEFT JOIN hub.training_academy_adult_lesson_approvals a
                  ON a.revision=e.revision AND a.digest=e.digest AND a.approval_reference=e.reference AND a.reviewed_by=@actor AND a.attested
                LEFT JOIN identity.admin_sessions rs ON rs.id=a.reviewed_session_id AND rs.admin_account_id=@actor
                WHERE d.revision IS NULL OR a.revision IS NULL OR cs.id IS NULL OR rs.id IS NULL)
            """,connection,tx))
        {
            q.Parameters.AddWithValue("actor",actor.Id);
            q.Parameters.AddWithValue("firstDigest",firstDigest);
            q.Parameters.AddWithValue("secondDigest",secondDigest);
            q.Parameters.AddWithValue("firstApproval",firstApproval);
            q.Parameters.AddWithValue("secondApproval",secondApproval);
            Check.True(await q.ExecuteScalarAsync() is true,"Immutable revision, approval or actor/session evidence did not match.");
        }

        foreach(var sql in new[]
        {
            "UPDATE hub.training_academy_adult_lesson_revisions SET title='Attempted synthetic mutation' WHERE revision=1 AND created_by=@actor",
            "DELETE FROM hub.training_academy_adult_lesson_approvals WHERE revision=1 AND reviewed_by=@actor"
        })
        {
            await tx.SaveAsync("editorial_immutability");
            try
            {
                await using var q=new NpgsqlCommand(sql,connection,tx);
                q.Parameters.AddWithValue("actor",actor.Id);
                await q.ExecuteNonQueryAsync();
                throw new InvalidOperationException("Editorial evidence must be append-only even for the fixture owner.");
            }
            catch(PostgresException e) when(e.SqlState=="42501") { }
            finally { await tx.RollbackAsync("editorial_immutability"); }
            await tx.ReleaseAsync("editorial_immutability");
        }
        await tx.RollbackAsync();
    }

    public async Task CleanupAdultEditorialAsync(Account actor)
    {
        RequireOwned(actor);
        await using var connection=await OwnerAsync();
        await using var tx=await connection.BeginTransactionAsync();
        await using var q=new NpgsqlCommand("""
            ALTER TABLE hub.training_academy_adult_lesson_approvals DISABLE TRIGGER training_academy_adult_lesson_approval_immutable;
            DELETE FROM hub.training_academy_adult_lesson_approvals WHERE reviewed_by=@actor;
            ALTER TABLE hub.training_academy_adult_lesson_approvals ENABLE TRIGGER training_academy_adult_lesson_approval_immutable;
            ALTER TABLE hub.training_academy_adult_lesson_revisions DISABLE TRIGGER training_academy_adult_lesson_revision_immutable;
            DELETE FROM hub.training_academy_adult_lesson_revisions WHERE created_by=@actor;
            ALTER TABLE hub.training_academy_adult_lesson_revisions ENABLE TRIGGER training_academy_adult_lesson_revision_immutable;
            """,connection,tx);
        q.Parameters.AddWithValue("actor",actor.Id);
        await q.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }
}
