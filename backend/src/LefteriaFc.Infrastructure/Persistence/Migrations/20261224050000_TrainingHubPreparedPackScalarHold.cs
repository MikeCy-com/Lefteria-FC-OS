using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261224050000_TrainingHubPreparedPackScalarHold")]
public sealed class TrainingHubPreparedPackScalarHold : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          -- Absent shapes remain admissible to the existing first-release
          -- legacy shape guard. Prepared shapes are not scalar units.
          CREATE FUNCTION hub.training_scalar_unit_permitted(_unit_version uuid)
          RETURNS boolean LANGUAGE sql VOLATILE SECURITY INVOKER
          SET search_path=pg_catalog,pg_temp AS $scalar$
            SELECT NOT EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes s
              WHERE s.unit_version_id=_unit_version AND s.delivery_mode='pack_prepared');
          $scalar$;
          REVOKE ALL ON FUNCTION hub.training_scalar_unit_permitted(uuid) FROM PUBLIC;

          CREATE FUNCTION hub.guard_training_scalar_lesson_completion()
          RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $guard$
          BEGIN
            IF NOT hub.training_scalar_unit_permitted(NEW.unit_version_id)
              THEN RAISE EXCEPTION 'training_delivery_disabled' USING ERRCODE='55000'; END IF;
            RETURN NEW;
          END $guard$;
          REVOKE ALL ON FUNCTION hub.guard_training_scalar_lesson_completion() FROM PUBLIC;
          CREATE TRIGGER training_00_scalar_lesson_completion_guard BEFORE INSERT
            ON hub.training_unit_lesson_completions FOR EACH ROW
            EXECUTE FUNCTION hub.guard_training_scalar_lesson_completion();
          """);
        migrationBuilder.Sql(Patch(false));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_learner_units IN SHARE ROW EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS(SELECT 1 FROM hub.training_learner_units a
              JOIN hub.training_unit_delivery_shapes s ON s.unit_version_id=a.unit_version_id
              WHERE s.delivery_mode='pack_prepared')
              THEN RAISE EXCEPTION 'training_pack_assignment_requires_forward_recovery' USING ERRCODE='55000'; END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(Patch(true));
        migrationBuilder.Sql("""
          DROP TRIGGER training_00_scalar_lesson_completion_guard ON hub.training_unit_lesson_completions;
          DROP FUNCTION hub.guard_training_scalar_lesson_completion();
          DROP FUNCTION hub.training_scalar_unit_permitted(uuid);
          """);
    }

    // Only alter the installed routines, preserving subsequent authority,
    // cutoff, timing, recovery and release changes. Restore exact matched text.
    private static string Patch(bool down)=>"""
      DO $patch$
      DECLARE p record;definition text;guarded text;needle text;replacement text;is_down boolean:=
      """+(down?"true":"false")+"""
      ;
      BEGIN
        FOR p IN SELECT * FROM (VALUES
          ('hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)',
           'SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_assigned.unit_version_id;',
           'IF NOT hub.training_scalar_unit_permitted(v_assigned.unit_version_id) THEN RAISE EXCEPTION ''training_delivery_disabled'' USING ERRCODE=''55000''; END IF;',
           false),
          ('hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)',
           'SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_candidate;',
           'IF NOT hub.training_scalar_unit_permitted(v_candidate) THEN RAISE EXCEPTION ''training_delivery_disabled'' USING ERRCODE=''55000''; END IF;',
           true),
          ('hub.training_record_lesson_ready()',
           'IF NEW.attempt=0 AND EXISTS(',
           'IF NOT hub.training_scalar_unit_permitted(NEW.unit_version_id) THEN RETURN NEW; END IF;',
           true)
        ) AS targets(signature,anchor,guard_clause,guard_before)
        LOOP
          SELECT pg_get_functiondef(p.signature::regprocedure) INTO STRICT definition;
          guarded:=CASE WHEN p.guard_before THEN p.guard_clause||E'\n          '||p.anchor
            ELSE p.anchor||E'\n          '||p.guard_clause END;
          needle:=CASE WHEN is_down THEN guarded ELSE p.anchor END;
          replacement:=CASE WHEN is_down THEN p.anchor ELSE guarded END;
          IF (length(definition)-length(replace(definition,needle,'')))/length(needle)<>1
            OR (NOT is_down AND strpos(definition,p.guard_clause)<>0)
            THEN RAISE EXCEPTION 'training_pack_scalar_anchor_changed: %',p.signature; END IF;
          EXECUTE replace(definition,needle,replacement);
        END LOOP;
      END $patch$;
      """;
}
