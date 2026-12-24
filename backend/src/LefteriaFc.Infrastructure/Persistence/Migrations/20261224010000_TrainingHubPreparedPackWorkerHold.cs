using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261224010000_TrainingHubPreparedPackWorkerHold")]
public sealed class TrainingHubPreparedPackWorkerHold : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql(Patch(false));
    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql(Patch(true));

    private static string Patch(bool down)=>"""
      DO $patch$
      DECLARE p record;definition text;anchor CONSTANT text:='INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)';
        hold text;needle text;is_down boolean:=
      """+(down?"true":"false")+"""
      ;
      BEGIN
        FOR p IN SELECT * FROM (VALUES
          ('hub.process_due_training_academy_auto_release(integer)','EXIT decision','training_school_player_release_permitted(q.learner_id,true)','v_issued:=true'),
          ('hub.process_due_training_fan_auto_release(integer)','CONTINUE','training_auto_fan_authority','v_count:=v_count+1')
        ) AS targets(signature,exit_command,guard,witness)
        LOOP
          SELECT pg_get_functiondef(p.signature::regprocedure) INTO STRICT definition;
          IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
            OR strpos(definition,'v_id:=hub.current_training_unit_version(')=0
            OR strpos(definition,'v_unit.unit_number+1) IS DISTINCT FROM v_id')=0
            OR strpos(definition,'pg_try_advisory_xact_lock')=0
            OR strpos(definition,p.guard)=0 OR strpos(definition,p.witness)=0
            THEN RAISE EXCEPTION 'training_pack_worker_anchor_changed: %',p.signature; END IF;
          hold:='IF EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes s WHERE s.unit_version_id=v_id AND s.delivery_mode=''pack_prepared'') THEN '
            ||p.exit_command||'; END IF;'||E'\n              ';
          needle:=hold||anchor;
          IF is_down THEN
            IF (length(definition)-length(replace(definition,needle,'')))/length(needle)<>1
              THEN RAISE EXCEPTION 'training_pack_worker_restore_anchor_changed: %',p.signature; END IF;
            EXECUTE replace(definition,needle,anchor);
          ELSE
            IF strpos(definition,'training_unit_delivery_shapes')<>0
              THEN RAISE EXCEPTION 'training_pack_worker_existing_guard: %',p.signature; END IF;
            EXECUTE replace(definition,anchor,needle);
          END IF;
        END LOOP;
      END $patch$;
      """;
}
