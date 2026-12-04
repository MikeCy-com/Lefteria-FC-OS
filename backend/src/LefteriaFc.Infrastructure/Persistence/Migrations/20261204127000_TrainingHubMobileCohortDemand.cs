using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204127000_TrainingHubMobileCohortDemand")]
public sealed class TrainingHubMobileCohortDemand : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- The narrow runtime wrapper accepts only an authenticated session.
      -- A live safeguarding review is required even for internal signals.
      CREATE FUNCTION hub.mobile_training_cohort_demand(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $signal$
      DECLARE v_result jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'player'
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        -- Acquire the delivery and safeguarding rows in the same order as
        -- the educational release controls.
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND THEN RETURN '{"status":"accepted"}'::jsonb; END IF;
        PERFORM 1 FROM hub.training_review_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RETURN '{"status":"accepted"}'::jsonb; END IF;
        v_result:=hub.record_training_cohort_demand(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_result->>'status' NOT IN ('recorded','not_needed','disabled') OR v_result->>'status' IS NULL
          THEN RAISE EXCEPTION 'training_cohort_demand_unavailable' USING ERRCODE='55000'; END IF;
        -- Never disclose whether a learner matched a difficulty, whether
        -- a signal exists, or how many learners have contributed.
        RETURN '{"status":"accepted"}'::jsonb;
      END $signal$;
      REVOKE ALL ON FUNCTION hub.mobile_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
