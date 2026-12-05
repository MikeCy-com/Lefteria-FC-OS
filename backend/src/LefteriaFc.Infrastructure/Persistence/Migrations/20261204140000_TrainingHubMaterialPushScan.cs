using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204140000_TrainingHubMaterialPushScan")]
public sealed class TrainingHubMaterialPushScan : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Owner-only bounded round-robin scan. Persist independent keyset
      -- cursors; a long list of ineligible devices cannot starve later ones.
      -- No runtime grant, no recipient or count in the response, no sends.
      CREATE TABLE hub.training_material_push_scan_state(
        singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
        player_after uuid,
        fan_after uuid,
        queue_after uuid
      );
      INSERT INTO hub.training_material_push_scan_state(singleton) VALUES(true);
      ALTER TABLE hub.training_material_push_scan_state ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_material_push_scan_state FROM PUBLIC;
      CREATE INDEX training_material_push_scan_player
        ON hub.training_material_push_preferences(subscription_id) WHERE enabled;
      CREATE INDEX training_material_push_scan_fan
        ON hub.training_fan_material_push_devices(id) WHERE endpoint IS NOT NULL;
      CREATE INDEX training_material_push_scan_pending
        ON hub.training_material_push_queue(id) WHERE status='pending';

      CREATE FUNCTION hub.scan_training_material_push(_limit integer)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $scan$
      DECLARE v_state hub.training_material_push_scan_state%ROWTYPE;
        v_id uuid;v_last uuid;v_count integer;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 25
          THEN RAISE EXCEPTION 'training_material_push_scan_limit' USING ERRCODE='22023'; END IF;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-material-push-scan',0))
          THEN RETURN true; END IF;
        SELECT * INTO STRICT v_state FROM hub.training_material_push_scan_state WHERE singleton FOR UPDATE;

        v_count:=0;v_last:=NULL;
        FOR v_id IN SELECT p.subscription_id FROM hub.training_material_push_preferences p
          WHERE p.enabled AND (v_state.player_after IS NULL OR p.subscription_id>v_state.player_after)
          ORDER BY p.subscription_id LIMIT _limit
        LOOP
          PERFORM hub.enqueue_training_material_push('player',v_id);
          v_count:=v_count+1;v_last:=v_id;
        END LOOP;
        v_state.player_after:=CASE WHEN v_count=_limit THEN v_last ELSE NULL END;

        v_count:=0;v_last:=NULL;
        FOR v_id IN SELECT d.id FROM hub.training_fan_material_push_devices d
          WHERE d.endpoint IS NOT NULL AND (v_state.fan_after IS NULL OR d.id>v_state.fan_after)
          ORDER BY d.id LIMIT _limit
        LOOP
          PERFORM hub.enqueue_training_material_push('fan',v_id);
          v_count:=v_count+1;v_last:=v_id;
        END LOOP;
        v_state.fan_after:=CASE WHEN v_count=_limit THEN v_last ELSE NULL END;

        v_count:=0;v_last:=NULL;
        FOR v_id IN SELECT q.id FROM hub.training_material_push_queue q
          WHERE q.status='pending' AND (v_state.queue_after IS NULL OR q.id>v_state.queue_after)
          ORDER BY q.id LIMIT _limit
        LOOP
          PERFORM hub.recheck_training_material_push(v_id);
          v_count:=v_count+1;v_last:=v_id;
        END LOOP;
        v_state.queue_after:=CASE WHEN v_count=_limit THEN v_last ELSE NULL END;

        UPDATE hub.training_material_push_scan_state SET player_after=v_state.player_after,
          fan_after=v_state.fan_after,queue_after=v_state.queue_after WHERE singleton;
        RETURN true;
      END $scan$;
      REVOKE ALL ON FUNCTION hub.scan_training_material_push(integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.scan_training_material_push(integer);
      DROP INDEX hub.training_material_push_scan_pending,hub.training_material_push_scan_fan,
        hub.training_material_push_scan_player;
      DROP TABLE hub.training_material_push_scan_state;
      """);
}
