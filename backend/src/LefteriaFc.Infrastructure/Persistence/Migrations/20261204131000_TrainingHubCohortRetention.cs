using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204131000_TrainingHubCohortRetention")]
public sealed class TrainingHubCohortRetention : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Separate maintenance authority: only the current Cyprus-local week's
      -- demand may remain. Retention must work even when AI is switched off,
      -- no policy is active, or no administrator is currently signed in.
      CREATE FUNCTION hub.expire_training_cohort_demand()
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $retention$
      DECLARE v_week date;v_removed integer;
      BEGIN
        v_week:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-cohort-retention',0))
          THEN RETURN '{"status":"busy"}'::jsonb; END IF;
        -- Bounded deletion, safe alongside recording, queueing and emergency
        -- purge. No historical learner list, timestamp or count is returned.
        WITH expired AS (
          SELECT learner_id,week_start FROM hub.training_cohort_demand_signals
          WHERE week_start<v_week ORDER BY week_start,learner_id
          LIMIT 1000 FOR UPDATE SKIP LOCKED
        )
        DELETE FROM hub.training_cohort_demand_signals s USING expired e
          WHERE s.learner_id=e.learner_id AND s.week_start=e.week_start;
        GET DIAGNOSTICS v_removed=ROW_COUNT;
        RETURN jsonb_build_object('status',CASE WHEN v_removed=1000 THEN 'more' ELSE 'complete' END);
      END $retention$;
      REVOKE ALL ON FUNCTION hub.expire_training_cohort_demand() FROM PUBLIC;
      -- Owner-only until dedicated maintenance provisioning is reviewed.
      -- Approval, scheduling, editorial and sporting history are untouched.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.expire_training_cohort_demand();
      """);
}
