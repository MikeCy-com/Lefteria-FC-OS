using System.Data;
using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

// Run only on an empty disposable fixture at each of the two SMS revisions.
internal static class AdminSmsDownChecks
{
    public static async Task RunAsync(FixtureConfiguration fixture)
    {
        await using var writer = new NpgsqlConnection(fixture.AdminConnectionString);
        await using var reader = new NpgsqlConnection(fixture.AdminConnectionString);
        await writer.OpenAsync();
        await reader.OpenAsync();
        async Task<object?> Query(string sql) => await new NpgsqlCommand(sql, writer).ExecuteScalarAsync();
        var revision = (string?)await Query("""SELECT max("MigrationId") FROM "__EFMigrationsHistory" """);
        Migration migration = revision switch
        {
            "20261227161000_AdminSmsEnrollmentOperator" => new AdminSmsEnrollmentOperator(),
            "20261227160000_AdminSmsSecondFactorFoundation" => new AdminSmsSecondFactorFoundation(),
            _ => throw new InvalidOperationException("Expected an SMS migration at the tip.")
        };
        var isOperator = migration is AdminSmsEnrollmentOperator;
        var table = isOperator ? "identity.admin_sms_operator_events" : "identity.admin_sms_enrollments";
        var message = isOperator
            ? "Preserve administrator SMS operator recovery evidence; use forward recovery"
            : "Preserve administrator SMS enrollments and authentication evidence; use forward recovery";
        var down = (SqlOperation)migration.DownOperations.Single();
        if (down.SuppressTransaction || await Query("SELECT EXISTS(SELECT FROM identity.admin_accounts)") is not false)
            throw new InvalidOperationException("Requires transactional Down and an empty disposable database.");

        var id = Guid.NewGuid();
        await using var insert = await writer.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await Query($"""
            INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
            VALUES ('{id}','fixture-sms-down','Fixture SMS','coach',true,'$2b$12$'||repeat('A',53),false,false);
            INSERT INTO identity.admin_sms_enrollments(id,admin_account_id,phone,approved_at)
            VALUES ('{id}','{id}','+35799000017',statement_timestamp());
            """);
        if (isOperator)
            await Query($"""
                INSERT INTO identity.admin_sms_operator_events(case_id,admin_account_id,action,next_enrollment_id,
                    enabled_before,enabled_after,phone_possession_confirmed,database_operator,occurred_at)
                VALUES ('{id}','{id}','approve','{id}',false,false,true,current_user,statement_timestamp());
                """);

        async Task RefuseAsync(bool concurrent)
        {
            await using var transaction = await reader.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using var command = new NpgsqlCommand(down.Sql, reader, transaction);
            var execution = command.ExecuteNonQueryAsync();
            try
            {
                if (concurrent)
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    while (await Query($"""
                        SELECT EXISTS(SELECT FROM pg_locks WHERE pid={reader.ProcessID}
                            AND relation='{table}'::regclass AND mode='AccessExclusiveLock' AND NOT granted
                            AND pg_backend_pid()=ANY(pg_blocking_pids(pid)))
                        """) is not true)
                    {
                        if (execution.IsCompleted)
                        {
                            await execution;
                            throw new InvalidOperationException("Down never waited for the pending insert.");
                        }
                        await Task.Delay(20, deadline.Token);
                    }
                    Console.WriteLine($"Observed AccessExclusiveLock wait on {table}");
                    await insert.CommitAsync();
                }
                try
                {
                    await execution;
                    throw new InvalidOperationException($"Stale guard allowed Down on {table}.");
                }
                catch (PostgresException error) when (error.SqlState == "P0001" && error.MessageText == message)
                {
                    Console.WriteLine($"Refused Down: {error.SqlState} {error.MessageText}");
                }
            }
            finally
            {
                if (!execution.IsCompleted)
                {
                    command.Cancel();
                    try { await execution; } catch (OperationCanceledException) { }
                }
                await transaction.RollbackAsync();
            }
            if (await Query($"SELECT count(*) FROM {table} WHERE admin_account_id='{id}'") is not 1L)
                throw new InvalidOperationException("Rollback lost SMS evidence.");
        }

        await RefuseAsync(true);
        await RefuseAsync(false);
        Console.WriteLine($"PASS concurrent and retained evidence at {revision}");
    }
}
