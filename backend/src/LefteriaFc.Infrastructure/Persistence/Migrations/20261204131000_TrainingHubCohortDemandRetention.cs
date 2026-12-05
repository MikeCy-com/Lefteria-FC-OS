using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204131000_TrainingHubCohortDemandRetention")]
public sealed class TrainingHubCohortDemandRetention : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- A fixed, owner-controlled retention boundary: the previous local
      -- weeks are no longer relevant to cohort demand. No arbitrary cutoff,
      -- row count, learner projection or generation authority is exposed.
      CREATE FUNCTION hub.expire_training_cohort_demand()
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $expiry$
      DECLARE v_week date:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
      BEGIN
        -- A concurrent maintenance cycle is harmless. Return only an
        -- acknowledgement, never the number of children or rows removed.
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-cohort-retention',0))
          THEN RETURN true; END IF;
        WITH expired AS (
          SELECT learner_id,week_start FROM hub.training_cohort_demand_signals
          WHERE week_start<v_week ORDER BY week_start,learner_id
          LIMIT 1000 FOR UPDATE SKIP LOCKED
        )
        DELETE FROM hub.training_cohort_demand_signals s USING expired e
          WHERE s.learner_id=e.learner_id AND s.week_start=e.week_start;
        RETURN true;
      END $expiry$;
      REVOKE ALL ON FUNCTION hub.expire_training_cohort_demand() FROM PUBLIC;
      """);

    // Expired signals are intentionally irrecoverable. Removing the
    // maintenance function cannot restore them; use forward recovery.
    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.expire_training_cohort_demand();
      """);
}
