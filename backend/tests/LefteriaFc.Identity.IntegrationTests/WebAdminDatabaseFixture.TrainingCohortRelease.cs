using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class WebAdminDatabaseFixture
{
    // Do not call the singleton control's global disable on a populated
    // database. In this disposable case the entire cohort data plane is empty.
    private const string EmptyCohortDataPlane = """
        NOT EXISTS (SELECT 1 FROM hub.training_cohort_demand_signals)
        AND NOT EXISTS (SELECT 1 FROM hub.training_cohort_demand_briefs)
        AND NOT EXISTS (SELECT 1 FROM hub.training_cohort_schedule_approvals)
        AND NOT EXISTS (SELECT 1 FROM hub.training_cohort_schedule_runs)
        AND NOT EXISTS (SELECT 1 FROM hub.training_cohort_schedule_revocations)
        AND NOT EXISTS (SELECT 1 FROM hub.ai_education_briefs)
        AND NOT EXISTS (SELECT 1 FROM hub.ai_education_job_events)
        """;

    public async Task PrepareTrainingCohortReleaseAsync(Account actor)
    {
        RequireOwned(actor);
        // OwnerAsync verifies configured and actual owner, database, loopback
        // host and fixture port. Every owner operation below repeats that check.
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var check = CohortCommand(connection, transaction, actor, $"""
            SELECT {EmptyCohortDataPlane}
              AND NOT EXISTS (SELECT 1 FROM hub.training_delivery_release)
              AND NOT EXISTS (SELECT 1 FROM hub.training_review_release)
              AND NOT EXISTS (SELECT 1 FROM hub.training_cohort_release_events)
              AND NOT EXISTS (SELECT 1 FROM identity.admin_accounts WHERE NOT (id=ANY(@accounts)))
              AND EXISTS (
                SELECT 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
                WHERE a.id=@actor AND a.username=@username AND a.role='super_admin' AND a.is_active
                  AND NOT a.invite_pending AND g.organization_id='lefteria_fc_academy')
            """);
        check.Parameters.AddWithValue("accounts", accounts.Concat(preexistingFixtureAdminIds).Distinct().ToArray());
        Check.True(await check.ExecuteScalarAsync() is true,
            "Cohort release HTTP fixture requires empty control and data-plane state and an exact scoped synthetic Academy reviewer.");
        await using var seed = CohortCommand(connection, transaction, actor, """
            INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled)
            VALUES(true,@actor,true)
            """);
        Check.Equal(1, await seed.ExecuteNonQueryAsync(),"Cohort release fixture did not seed exactly one delivery control.");
        await transaction.CommitAsync();
    }

    public async Task SetTrainingCohortSafeguardAsync(Account actor,bool enabled)
    {
        RequireOwned(actor);
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = CohortCommand(connection, transaction, actor, enabled ? """
            INSERT INTO hub.training_review_release(singleton,approved_by,enabled)
            SELECT true,@actor,true FROM hub.training_delivery_release WHERE singleton AND approved_by=@actor
            ON CONFLICT(singleton) DO UPDATE SET enabled=true
            WHERE hub.training_review_release.approved_by=@actor
            """ : """
            UPDATE hub.training_review_release SET enabled=false
            WHERE singleton AND approved_by=@actor AND enabled
              AND EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE singleton AND approved_by=@actor)
            """);
        Check.Equal(1, await command.ExecuteNonQueryAsync(),"Safeguarding fixture change did not match the owned control.");
        await transaction.CommitAsync();
    }

    public async Task AssertTrainingCohortReleaseAsync(Account actor,int revision,bool enabled,bool effective,params Guid[] approvals)
    {
        RequireOwned(actor);
        Check.True(revision==approvals.Length&&approvals.All(id=>id!=Guid.Empty)&&approvals.Distinct().Count()==approvals.Length,
            "Expected one unique review reference per HTTP release revision.");
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = CohortCommand(connection, transaction, actor, $"""
            SELECT {EmptyCohortDataPlane}
              AND EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE singleton AND approved_by=@actor AND enabled
                  AND cohort_demand_revision=@revision AND cohort_ai_demand_enabled=@enabled)
              AND hub.training_cohort_release_current()=@effective
              AND (SELECT count(*) FROM hub.training_cohort_release_events)=@revision
              AND NOT EXISTS (
                SELECT 1 FROM unnest(@approvals) WITH ORDINALITY AS expected(reference,revision)
                LEFT JOIN hub.training_cohort_release_events e ON e.revision=expected.revision
                WHERE e.actor_id IS DISTINCT FROM @actor OR e.approval_reference IS DISTINCT FROM expected.reference
                  OR e.previous_enabled IS DISTINCT FROM (expected.revision % 2 = 0)
                  OR e.enabled IS DISTINCT FROM (expected.revision % 2 = 1))
            """);
        command.Parameters.AddWithValue("revision",revision);
        command.Parameters.AddWithValue("enabled",enabled);
        command.Parameters.AddWithValue("effective",effective);
        command.Parameters.AddWithValue("approvals",approvals);
        Check.True(await command.ExecuteScalarAsync() is true,
            "Cohort release state, append-only HTTP decisions, or zero data-plane activity did not match the fixture.");
        await transaction.CommitAsync();
    }

    public async Task CleanupTrainingCohortReleaseAsync(Account actor,params Guid[] possibleApprovals)
    {
        RequireOwned(actor);
        await using var connection = await OwnerAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var guard = CohortCommand(connection, transaction, actor, $"""
            SELECT {EmptyCohortDataPlane}
              AND NOT EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE approved_by<>@actor)
              AND NOT EXISTS (SELECT 1 FROM hub.training_review_release WHERE approved_by<>@actor)
              AND NOT EXISTS (SELECT 1 FROM hub.training_cohort_release_events
                WHERE actor_id<>@actor OR NOT (approval_reference=ANY(@approvals)))
              AND EXISTS (SELECT 1 FROM pg_trigger
                WHERE tgrelid='hub.training_cohort_release_events'::regclass
                  AND tgname='training_cohort_release_events_immutable' AND tgenabled='O')
            """);
        guard.Parameters.AddWithValue("approvals",possibleApprovals);
        Check.True(await guard.ExecuteScalarAsync() is true,"Cohort fixture cleanup refused unrelated state or an altered immutable trigger.");
        await using var remove = CohortCommand(connection, transaction, actor, """
            ALTER TABLE hub.training_cohort_release_events DISABLE TRIGGER training_cohort_release_events_immutable;
            DELETE FROM hub.training_cohort_release_events WHERE actor_id=@actor AND approval_reference=ANY(@approvals);
            ALTER TABLE hub.training_cohort_release_events ENABLE TRIGGER training_cohort_release_events_immutable;
            DELETE FROM hub.training_review_release WHERE singleton AND approved_by=@actor;
            DELETE FROM hub.training_delivery_release WHERE singleton AND approved_by=@actor;
            """);
        remove.Parameters.AddWithValue("approvals",possibleApprovals);
        await remove.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    private static NpgsqlCommand CohortCommand(NpgsqlConnection connection,NpgsqlTransaction transaction,Account actor,string sql)
    {
        var command = new NpgsqlCommand(sql,connection,transaction);
        command.Parameters.AddWithValue("actor",actor.Id);
        command.Parameters.AddWithValue("username",actor.Username);
        return command;
    }
}
