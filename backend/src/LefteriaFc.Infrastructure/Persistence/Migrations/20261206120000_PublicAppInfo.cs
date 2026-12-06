using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

// Public Android package metadata. The table stores no APK bytes. Reads go
// through one fixed function. The migration inserts nothing.
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206120000_PublicAppInfo")]
public sealed class PublicAppInfo : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE public_content.android_app_packages (
                id uuid PRIMARY KEY,
                status text NOT NULL,
                version text NOT NULL,
                version_code integer NOT NULL,
                size_bytes bigint NOT NULL,
                updated_at timestamptz NOT NULL,
                CONSTRAINT ck_public_app_package_status
                    CHECK (status IN ('published', 'withheld')),
                CONSTRAINT ck_public_app_package_version
                    CHECK (length(btrim(version)) BETWEEN 1 AND 40 AND version = btrim(version)),
                CONSTRAINT ck_public_app_package_code
                    CHECK (version_code BETWEEN 1 AND 2000000000),
                CONSTRAINT ck_public_app_package_size
                    CHECK (size_bytes BETWEEN 1 AND 209715200)
            );

            CREATE UNIQUE INDEX ux_public_app_package_one_published
                ON public_content.android_app_packages (status)
                WHERE status = 'published';

            ALTER TABLE public_content.android_app_packages ENABLE ROW LEVEL SECURITY;
            REVOKE ALL ON TABLE public_content.android_app_packages FROM PUBLIC;

            CREATE FUNCTION public_content.read_public_app_info()
            RETURNS TABLE (
                version text,
                version_code integer,
                size_bytes bigint,
                updated_at timestamptz
            )
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $public_app_info$
                SELECT
                    packages.version,
                    packages.version_code,
                    packages.size_bytes,
                    packages.updated_at
                FROM public_content.android_app_packages AS packages
                WHERE packages.status = 'published';
            $public_app_info$;

            REVOKE ALL ON FUNCTION public_content.read_public_app_info() FROM PUBLIC;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $public_app_info_down$
            BEGIN
                IF to_regclass('public_content.android_app_packages') IS NOT NULL
                   AND EXISTS (SELECT 1 FROM public_content.android_app_packages) THEN
                    RAISE EXCEPTION 'public_app_package_down_refuses_populated_table';
                END IF;
                DROP FUNCTION IF EXISTS public_content.read_public_app_info();
                DROP TABLE IF EXISTS public_content.android_app_packages;
            END
            $public_app_info_down$;
            """);
    }
}
