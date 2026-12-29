using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bound administrator sessions by elapsed time across daylight saving transitions.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227133000_WebAdminElapsedSessionExpiry")]
public sealed class WebAdminElapsedSessionExpiry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE identity.admin_sessions IN ACCESS EXCLUSIVE MODE;
        DO $guard$
        BEGIN
          IF EXISTS (
            SELECT 1 FROM identity.admin_sessions
            WHERE NOT isfinite(created_at) OR NOT isfinite(expires_at)
               OR (expires_at > created_at AND expires_at <= created_at + interval '2160 hours') IS NOT TRUE
          ) THEN
            RAISE EXCEPTION 'admin_session_elapsed_expiry_conflict';
          END IF;
        END $guard$;
        ALTER TABLE identity.admin_sessions DROP CONSTRAINT ck_admin_session_expiry;
        ALTER TABLE identity.admin_sessions ADD CONSTRAINT ck_admin_session_expiry
          CHECK (expires_at > created_at AND expires_at <= created_at + interval '2160 hours');
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE identity.admin_sessions IN ACCESS EXCLUSIVE MODE;
        DO $guard$
        BEGIN
          IF EXISTS (SELECT 1 FROM identity.admin_sessions) THEN
            RAISE EXCEPTION 'admin_session_elapsed_expiry_requires_empty_table';
          END IF;
        END $guard$;
        ALTER TABLE identity.admin_sessions DROP CONSTRAINT ck_admin_session_expiry;
        ALTER TABLE identity.admin_sessions ADD CONSTRAINT ck_admin_session_expiry
          CHECK (expires_at > created_at AND expires_at <= created_at + interval '90 days');
        """);
}
