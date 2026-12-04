using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204120000_TrainingHubEducationalReleaseGovernance")]
public sealed class TrainingHubEducationalReleaseGovernance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN educational_release_revision integer NOT NULL DEFAULT 0 CHECK(educational_release_revision>=0);

      CREATE TABLE hub.training_educational_release_events (
        revision integer PRIMARY KEY CHECK(revision>0),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approval_reference uuid NOT NULL UNIQUE,
        previous_adult boolean NOT NULL,
        previous_guardian boolean NOT NULL,
        adult_enabled boolean NOT NULL,
        guardian_enabled boolean NOT NULL,
        decided_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK(previous_adult<>adult_enabled OR previous_guardian<>guardian_enabled)
      );
      ALTER TABLE hub.training_educational_release_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_educational_release_events FROM PUBLIC;
      CREATE TRIGGER training_educational_release_events_immutable BEFORE UPDATE OR DELETE
        ON hub.training_educational_release_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- A policy reference is an attestation by an authorized human, not
      -- automatic verification of the safeguarding review. No row is seeded.
      CREATE FUNCTION hub.admin_manage_training_educational_release(
        _digest text,_operation text,_expected integer,_adult boolean,_guardian boolean,
        _approval uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $release$
      DECLARE v_actor uuid;v_role text;v_release hub.training_delivery_release%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_educational_release_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','update')
          OR (_operation='read' AND (_expected IS NOT NULL OR _adult IS NOT NULL OR _guardian IS NOT NULL OR _approval IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation='update' AND (_expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
              OR _adult IS NULL OR _guardian IS NULL OR _approval IS NULL
              OR _approval='00000000-0000-0000-0000-000000000000' OR _attested IS DISTINCT FROM true))
          THEN RAISE EXCEPTION 'training_educational_release_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='update' THEN
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        ELSE
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR SHARE;
        END IF;
        IF NOT FOUND THEN
          IF _operation='update' THEN RAISE EXCEPTION 'training_educational_release_unavailable' USING ERRCODE='55000'; END IF;
          RETURN jsonb_build_object('status','unavailable','revision',0,'adult_enabled',false,'guardian_enabled',false);
        END IF;
        IF _operation='update' THEN
          IF v_release.educational_release_revision<>_expected
            THEN RAISE EXCEPTION 'training_educational_release_stale' USING ERRCODE='40001'; END IF;
          IF v_release.educational_sharing_enabled=_adult AND v_release.guardian_educational_sharing_enabled=_guardian
            THEN RAISE EXCEPTION 'training_educational_release_unchanged' USING ERRCODE='22023'; END IF;
          -- Raising either gate requires the existing reviewed delivery and
          -- safeguarding release. Reducing gates remains possible after
          -- their approval is withdrawn, so the club can stop sharing.
          IF (_adult AND NOT v_release.educational_sharing_enabled)
            OR (_guardian AND NOT v_release.guardian_educational_sharing_enabled) THEN
            IF NOT v_release.enabled OR v_release.approved_at>clock_timestamp()
              THEN RAISE EXCEPTION 'training_educational_release_unavailable' USING ERRCODE='55000'; END IF;
            PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
              ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
              WHERE a.id=v_release.approved_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF a,g;
            IF NOT FOUND OR hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
                IS DISTINCT FROM 'available'
              THEN RAISE EXCEPTION 'training_educational_release_unavailable' USING ERRCODE='55000'; END IF;
          END IF;
          INSERT INTO hub.training_educational_release_events(revision,actor_id,approval_reference,
            previous_adult,previous_guardian,adult_enabled,guardian_enabled)
          VALUES(_expected+1,v_actor,_approval,v_release.educational_sharing_enabled,
            v_release.guardian_educational_sharing_enabled,_adult,_guardian);
          UPDATE hub.training_delivery_release SET educational_release_revision=_expected+1,
            educational_sharing_enabled=_adult,guardian_educational_sharing_enabled=_guardian
            WHERE singleton RETURNING * INTO v_release;
        END IF;
        RETURN jsonb_build_object('status','available','revision',v_release.educational_release_revision,
          'adult_enabled',v_release.educational_sharing_enabled,'guardian_enabled',v_release.guardian_educational_sharing_enabled);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_educational_release_denied' USING ERRCODE='42501';
      END $release$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean) FROM PUBLIC;
      -- Owner-only until the reviewed admin API is introduced; never grant
      -- direct access to either the release row or the audit ledger.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_educational_release_events)
          THEN RAISE EXCEPTION 'training_educational_release_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean);
      DROP TABLE hub.training_educational_release_events;
      ALTER TABLE hub.training_delivery_release DROP COLUMN educational_release_revision;
      """);
}
