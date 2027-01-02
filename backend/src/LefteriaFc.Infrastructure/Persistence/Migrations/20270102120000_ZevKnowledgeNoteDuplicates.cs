using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Reject an exact repeated note creation without merging IDs, audit history or reviews.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270102120000_ZevKnowledgeNoteDuplicates")]
public sealed class ZevKnowledgeNoteDuplicates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Historical duplicates and subsequent edits remain valid. PostgreSQL's hash index
        -- stores a short key and rechecks the full text, including on hash collisions.
        CREATE INDEX ix_zev_new_note_body ON zev.brain_knowledge USING hash (body COLLATE "C")
          WHERE kind='note' AND revision=1 AND state IN ('draft','reviewed');

        CREATE FUNCTION zev.guard_new_note() RETURNS trigger
          LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          -- The API already locks this row. Give it a new tuple version as well so
          -- a waiting REPEATABLE READ writer with a stale snapshot gets SQLSTATE 40001.
          UPDATE zev.brain_control SET singleton=true WHERE singleton;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_brain_control_missing'; END IF;
          -- Let the existing primary key / revision check handle a replay of the same ID.
          IF EXISTS (SELECT 1 FROM zev.brain_knowledge WHERE id=NEW.id) THEN RETURN NEW; END IF;
          IF EXISTS (
            SELECT 1 FROM zev.brain_knowledge k
            WHERE k.kind='note' AND k.revision=1 AND k.state IN ('draft','reviewed')
              AND k.body COLLATE "C"=NEW.body AND k.title COLLATE "C"=NEW.title
              AND k.created_by=NEW.created_by AND k.scope=NEW.scope AND k.state=NEW.state
              AND k.source_url COLLATE "C" IS NOT DISTINCT FROM NEW.source_url
              AND k.expires_on IS NOT DISTINCT FROM NEW.expires_on
          ) THEN
            RAISE EXCEPTION 'zev_duplicate_knowledge_note' USING ERRCODE='23505';
          END IF;
          RETURN NEW;
        END $guard$;
        REVOKE ALL ON FUNCTION zev.guard_new_note() FROM PUBLIC;

        -- Platform assignments can legitimately repeat. Research imports have their own
        -- PMID identity and must retain the exact knowledge UUID allocated by the importer.
        CREATE TRIGGER zev_guard_new_note BEFORE INSERT ON zev.brain_knowledge
          FOR EACH ROW WHEN (NEW.kind='note' AND NEW.revision=1 AND NEW.state IN ('draft','reviewed')
            AND NOT (NEW.scope='platform' AND NEW.title LIKE '[ZEV Task] %'))
          EXECUTE FUNCTION zev.guard_new_note();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TRIGGER zev_guard_new_note ON zev.brain_knowledge;
        DROP FUNCTION zev.guard_new_note();
        DROP INDEX zev.ix_zev_new_note_body;
        """);
}
