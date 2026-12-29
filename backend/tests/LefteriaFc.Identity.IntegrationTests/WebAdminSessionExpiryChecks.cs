using LefteriaFc.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

// Only the verified disposable owner, before the HTTP suite seeds its sessions.
// Exercise the recorded SQL inside one transaction and leave EF history intact.
internal static class WebAdminSessionExpiryChecks
{
    public static async Task RunAsync(FixtureConfiguration fixture)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var migration = new WebAdminElapsedSessionExpiry();
        var up = (SqlOperation)migration.UpOperations.Single();
        var down = (SqlOperation)migration.DownOperations.Single();
        Check.True(!up.SuppressTransaction && !down.SuppressTransaction, "Session recovery must be transactional.");

        async Task<object?> Query(string sql, params (string Name, object Value)[] parameters)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
            return await command.ExecuteScalarAsync();
        }

        async Task Refuse(string sql, string state, string reason)
        {
            await transaction.SaveAsync("refusal");
            try { await Query(sql); }
            catch (PostgresException error) when (error.SqlState == state &&
                (state == "23514" ? error.ConstraintName : error.MessageText) == reason)
            {
                await transaction.RollbackAsync("refusal");
                await transaction.ReleaseAsync("refusal");
                return;
            }
            throw new InvalidOperationException("Session boundary was not enforced.");
        }

        await Query(down.Sql);
        await Query("""
            INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
            VALUES(gen_random_uuid(),'fixture-elapsed-admin','Synthetic','coach',true,'$2b$12$'||repeat('A',53),false,false);
            INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
            SELECT gen_random_uuid(),repeat('1',64),id,repeat('2',64),
                   timestamptz '2026-03-28 12:00+02',timestamptz '2026-06-26 12:00+03'
              FROM identity.admin_accounts WHERE username='fixture-elapsed-admin';
            SET CONSTRAINTS ALL IMMEDIATE;
            """);
        const string snapshot = "SELECT to_jsonb(s)::text FROM identity.admin_sessions s WHERE token_digest=repeat('1',64)";
        var shorter = await Query(snapshot);
        await Query(up.Sql);
        Check.True(shorter is string && shorter.Equals(await Query(snapshot)), "Short legacy session changed.");
        Check.True(await Query("""
            SELECT convalidated FROM pg_constraint WHERE conrelid='identity.admin_sessions'::regclass
              AND conname='ck_admin_session_expiry'
            """) is true, "Session expiry constraint is not validated.");

        var originalZone = await Query("SHOW TIME ZONE");
        foreach (var zone in new[] { "UTC", "Asia/Nicosia" })
        {
            await Query("SELECT set_config('TimeZone', @zone, true)", ("zone", zone));
            Check.True(zone.Equals(await Query("SHOW TIME ZONE")), "Unexpected transaction time zone.");
            foreach (var (date, offset) in new[] { ("2026-03-28 12:00", -1), ("2026-10-24 12:00", 1) })
            {
                // A calendar day spans 23 or 25 hours in Cyprus at the clock change.
                var calendar = await Query("""
                    SELECT (t + interval '1 day') - t FROM (SELECT @date::timestamp::timestamptz AS t) d
                    """, ("date", date));
                var hours = zone == "UTC" ? 24 : 24 + offset;
                Check.True(calendar is TimeSpan day && day == TimeSpan.FromHours(hours), "DST control did not match.");

                foreach (var days in new[] { 1, 30, 60, 90 })
                {
                    var duration = TimeSpan.FromDays(days);
                    var elapsed = await Query("""
                        UPDATE identity.admin_sessions s
                           SET created_at=start_at, expires_at=start_at+make_interval(secs=>@seconds)
                          FROM (SELECT @date::timestamp::timestamptz AS start_at) t
                         WHERE s.token_digest=repeat('1',64)
                        RETURNING expires_at-created_at
                        """, ("date", date), ("seconds", duration.TotalSeconds));
                    Check.True(elapsed is TimeSpan actual && actual == duration, "Session duration changed across DST.");
                }

                await Refuse("UPDATE identity.admin_sessions SET expires_at=created_at WHERE token_digest=repeat('1',64)", "23514", "ck_admin_session_expiry");
                await Refuse("UPDATE identity.admin_sessions SET expires_at=created_at+interval '2160 hours 1 microsecond' WHERE token_digest=repeat('1',64)",
                    "23514", "ck_admin_session_expiry");
            }
        }
        await Query("UPDATE identity.admin_sessions SET revoked_at=created_at+interval '1 minute' WHERE token_digest=repeat('1',64)");
        var retained = await Query(snapshot);
        await Refuse(down.Sql, "P0001", "admin_session_elapsed_expiry_requires_empty_table");
        Check.True(retained is string && retained.Equals(await Query(snapshot)), "Revoked session changed.");
        await transaction.RollbackAsync();
        await using var restored = new NpgsqlCommand("SHOW TIME ZONE", connection);
        Check.True(originalZone is string && originalZone.Equals(await restored.ExecuteScalarAsync()),
            "Session expiry checks changed the caller's time zone.");
    }
}
