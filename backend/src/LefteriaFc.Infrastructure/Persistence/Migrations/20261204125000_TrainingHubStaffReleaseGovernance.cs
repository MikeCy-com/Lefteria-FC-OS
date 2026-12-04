using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204125000_TrainingHubStaffReleaseGovernance")]
public sealed class TrainingHubStaffReleaseGovernance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN delegated_progress_revision integer NOT NULL DEFAULT 0 CHECK(delegated_progress_revision>=0);
      CREATE TABLE hub.training_staff_release_events(
        revision integer PRIMARY KEY CHECK(revision>0),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approval_reference uuid NOT NULL UNIQUE,
        previous_enabled boolean NOT NULL,
        enabled boolean NOT NULL,
        decided_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK(previous_enabled<>enabled)
      );
      ALTER TABLE hub.training_staff_release_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_staff_release_events FROM PUBLIC;
      CREATE TRIGGER training_staff_release_events_immutable BEFORE UPDATE OR DELETE
        ON hub.training_staff_release_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_staff_release(
        _digest text,_operation text,_expected integer,_enabled boolean,_approval uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $staff_release$
      DECLARE v_actor uuid;v_role text;v_release hub.training_delivery_release%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'training_staff_release_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','update')
          OR (_operation='read' AND (_expected IS NOT NULL OR _enabled IS NOT NULL OR _approval IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation='update' AND (_expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
              OR _enabled IS NULL OR _approval IS NULL OR _approval='00000000-0000-0000-0000-000000000000'
              OR _attested IS DISTINCT FROM true))
          THEN RAISE EXCEPTION 'training_staff_release_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='update' THEN
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        ELSE
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR SHARE;
        END IF;
        IF NOT FOUND THEN
          IF _operation='update' THEN RAISE EXCEPTION 'training_staff_release_unavailable' USING ERRCODE='55000'; END IF;
          RETURN jsonb_build_object('status','unavailable','revision',0,'enabled',false);
        END IF;
        IF _operation='update' THEN
          IF v_release.delegated_progress_revision<>_expected
            THEN RAISE EXCEPTION 'training_staff_release_stale' USING ERRCODE='40001'; END IF;
          IF v_release.delegated_educational_progress_enabled=_enabled
            THEN RAISE EXCEPTION 'training_staff_release_unchanged' USING ERRCODE='22023'; END IF;
          -- Human attestation is not external verification of a policy.
          -- Raising requires the existing safeguarding and delivery reviews;
          -- lowering remains possible even after either review is withdrawn.
          IF _enabled THEN
            IF NOT v_release.enabled OR v_release.approved_at>clock_timestamp()
              THEN RAISE EXCEPTION 'training_staff_release_unavailable' USING ERRCODE='55000'; END IF;
            PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
              ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
              WHERE a.id=v_release.approved_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF a,g;
            IF NOT FOUND OR hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
                IS DISTINCT FROM 'available'
              THEN RAISE EXCEPTION 'training_staff_release_unavailable' USING ERRCODE='55000'; END IF;
          END IF;
          INSERT INTO hub.training_staff_release_events(revision,actor_id,approval_reference,previous_enabled,enabled)
            VALUES(_expected+1,v_actor,_approval,v_release.delegated_educational_progress_enabled,_enabled);
          UPDATE hub.training_delivery_release SET delegated_progress_revision=_expected+1,
            delegated_educational_progress_enabled=_enabled WHERE singleton RETURNING * INTO v_release;
        END IF;
        RETURN jsonb_build_object('status','available','revision',v_release.delegated_progress_revision,
          'enabled',v_release.delegated_educational_progress_enabled);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_staff_release_denied' USING ERRCODE='42501';
      END $staff_release$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean) FROM PUBLIC;
      -- No direct runtime grants to the private ledger.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_staff_release_events)
          THEN RAISE EXCEPTION 'training_staff_release_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean);
      DROP TABLE hub.training_staff_release_events;
      ALTER TABLE hub.training_delivery_release DROP COLUMN delegated_progress_revision;
      """);
}
