using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

// Public changelog storage. Reads go through one fixed function. The migration
// inserts nothing: a public GET must not seed history.
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206103000_PublicChangelog")]
public sealed class PublicChangelog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE FUNCTION public_content.changelog_items_valid(items text[])
            RETURNS boolean
            LANGUAGE sql
            IMMUTABLE
            SET search_path = pg_catalog, pg_temp
            AS $changelog_items$
                SELECT cardinality(items) BETWEEN 0 AND 40
                    AND NOT EXISTS (
                        SELECT 1 FROM unnest(items) AS item
                        WHERE item IS NULL
                           OR length(btrim(item)) NOT BETWEEN 1 AND 300
                           OR item <> btrim(item)
                    );
            $changelog_items$;

            REVOKE ALL ON FUNCTION public_content.changelog_items_valid(text[]) FROM PUBLIC;

            CREATE TABLE public_content.changelog_entries (
                id uuid PRIMARY KEY,
                version text NOT NULL,
                title text NOT NULL,
                summary text NOT NULL,
                items text[] NOT NULL,
                entry_type text NOT NULL,
                status text NOT NULL,
                released_at date NULL,
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL,
                CONSTRAINT ck_public_changelog_version
                    CHECK (length(btrim(version)) BETWEEN 1 AND 40 AND version = btrim(version)),
                CONSTRAINT ck_public_changelog_title
                    CHECK (length(btrim(title)) BETWEEN 1 AND 180 AND title = btrim(title)),
                CONSTRAINT ck_public_changelog_summary
                    CHECK (length(summary) <= 2000),
                CONSTRAINT ck_public_changelog_type
                    CHECK (entry_type IN ('feature', 'improvement', 'fix', 'breaking', 'release')),
                CONSTRAINT ck_public_changelog_status
                    CHECK (status IN ('released', 'wip', 'planned')),
                CONSTRAINT ck_public_changelog_items
                    CHECK (public_content.changelog_items_valid(items))
            );

            ALTER TABLE public_content.changelog_entries ENABLE ROW LEVEL SECURITY;

            CREATE FUNCTION public_content.read_public_changelog()
            RETURNS TABLE (
                id uuid,
                version text,
                title text,
                summary text,
                items text[],
                entry_type text,
                status text,
                released_at date,
                created_at timestamptz,
                updated_at timestamptz
            )
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $public_changelog$
                SELECT
                    entries.id,
                    entries.version,
                    entries.title,
                    entries.summary,
                    entries.items,
                    entries.entry_type,
                    entries.status,
                    entries.released_at,
                    entries.created_at,
                    entries.updated_at
                FROM public_content.changelog_entries AS entries
                WHERE entries.status IN ('released', 'wip')
                ORDER BY entries.released_at DESC NULLS LAST, entries.created_at DESC, entries.id ASC
                LIMIT 100;
            $public_changelog$;

            REVOKE ALL ON FUNCTION public_content.read_public_changelog() FROM PUBLIC;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $public_changelog_down$
            BEGIN
                IF to_regclass('public_content.changelog_entries') IS NOT NULL
                   AND EXISTS (SELECT 1 FROM public_content.changelog_entries) THEN
                    RAISE EXCEPTION 'public_changelog_down_refuses_populated_table';
                END IF;
                DROP FUNCTION IF EXISTS public_content.read_public_changelog();
                DROP TABLE IF EXISTS public_content.changelog_entries;
                DROP FUNCTION IF EXISTS public_content.changelog_items_valid(text[]);
            END
            $public_changelog_down$;
            """);
    }
}
