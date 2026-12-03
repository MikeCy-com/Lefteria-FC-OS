using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203110000_TrainingHubLessonReadyNotice")]
public sealed class TrainingHubLessonReadyNotice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(CreateNotices);
        var delivery=TrainingHubAssignmentRecovery.DeliveryWithRecovery();
        // Keep the existing default-closed authority and validation; decorate
        // only a current, already-authorized unit from those existing routes.
        foreach(var call in new[]{ "recover_training_learner_unit", "training_learner_unit", "advance_training_unit" })
        {
            var start="RETURN hub."+call+"(";
            var at=delivery.IndexOf(start,StringComparison.Ordinal);
            if(at<0||delivery.IndexOf(start,at+start.Length,StringComparison.Ordinal)>=0)
                throw new InvalidOperationException("The pinned Training Hub delivery authority no longer matches.");
            var semicolon=delivery.IndexOf(';',at);
            if(semicolon<0)
                throw new InvalidOperationException("The pinned Training Hub delivery return is incomplete.");
            delivery=delivery.Insert(semicolon,")").Insert(at+"RETURN ".Length,"hub.training_project_lesson_ready(");
        }
        migrationBuilder.Sql(delivery);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_lesson_ready_notices)
            THEN RAISE EXCEPTION 'training_lesson_notice_history_requires_forward_recovery'; END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(TrainingHubAssignmentRecovery.DeliveryWithRecovery());
        migrationBuilder.Sql("""
          DROP TRIGGER training_lesson_ready_on_release ON hub.training_learner_units;
          DROP FUNCTION hub.training_record_lesson_ready(),hub.training_project_lesson_ready(jsonb);
          DROP TABLE hub.training_lesson_ready_notices;
          """);
    }

    private const string CreateNotices = """
      -- This first private in-app event has no copy, phone, title or external
      -- recipient. The existing immutable assignment binds subject and track.
      CREATE TABLE hub.training_lesson_ready_notices (
        assignment_id uuid PRIMARY KEY,
        unit_version_id uuid NOT NULL,
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK (isfinite(recorded_at)),
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_lesson_ready_notices ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_lesson_ready_notices FROM PUBLIC;

      CREATE TRIGGER training_lesson_ready_notice_immutable BEFORE UPDATE OR DELETE
        ON hub.training_lesson_ready_notices FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.training_record_lesson_ready()
      RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $record$
      BEGIN
        -- Emit transactionally on a new week, never on refresh, retry, or
        -- a same-week replacement. No stand-alone worker or outbound push.
        IF NEW.attempt=0 AND EXISTS(
          SELECT 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending)
        THEN
          INSERT INTO hub.training_lesson_ready_notices(assignment_id,unit_version_id)
            VALUES(NEW.id,NEW.unit_version_id) ON CONFLICT(assignment_id) DO NOTHING;
        END IF;
        RETURN NEW;
      END $record$;
      CREATE TRIGGER training_lesson_ready_on_release AFTER INSERT
        ON hub.training_learner_units FOR EACH ROW EXECUTE FUNCTION hub.training_record_lesson_ready();

      -- The narrow internal facade passes only a current authorized page,
      -- not a client-supplied assignment or projection. A held/withdrawn
      -- assignment returns no notice and no stale content.
      CREATE FUNCTION hub.training_project_lesson_ready(_page jsonb)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $project$
      BEGIN
        IF _page->>'status' IS DISTINCT FROM 'released' THEN RETURN _page; END IF;
        RETURN _page||jsonb_build_object('lesson_ready_notice',
          (_page->>'lesson_completed_at') IS NULL AND EXISTS(
            SELECT 1 FROM hub.training_lesson_ready_notices n
            WHERE n.assignment_id=(_page->>'assignment_id')::uuid
              AND n.unit_version_id=(_page->>'unit_version_id')::uuid));
      END $project$;
      REVOKE ALL ON FUNCTION hub.training_record_lesson_ready(),hub.training_project_lesson_ready(jsonb) FROM PUBLIC;
""";
}
