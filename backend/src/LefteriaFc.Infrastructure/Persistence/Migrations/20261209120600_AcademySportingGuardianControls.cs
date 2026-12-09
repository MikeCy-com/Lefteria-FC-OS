using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate owner-controlled intake gate for new sporting-publication
/// decisions. Read and withdrawal remain possible when intake is closed.
/// This migration never enables publication or grants guardian authority.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120600_AcademySportingGuardianControls")]
public sealed class AcademySportingGuardianControls : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.academy_sporting_control_release (
        id text PRIMARY KEY CHECK(id='guardian_staff'),
        enabled boolean NOT NULL DEFAULT false,
        policy_version integer NOT NULL CHECK(policy_version=1),
        reviewed_by uuid REFERENCES identity.admin_accounts(id),
        reviewed_at timestamptz,
        CHECK((NOT enabled AND reviewed_by IS NULL AND reviewed_at IS NULL)
          OR (enabled AND reviewed_by IS NOT NULL AND reviewed_at IS NOT NULL))
      );
      INSERT INTO club.academy_sporting_control_release(id,enabled,policy_version)
        VALUES('guardian_staff',false,1);
      ALTER TABLE club.academy_sporting_control_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.academy_sporting_control_release FROM PUBLIC;

      -- This exact private facade is the only new Mobile runtime operation.
      -- Lock the release decision and current reviewer grant before accepting
      -- a new opt-in. The original authority then revalidates the live session,
      -- proof, player, consent policy and optimistic revision.
      CREATE FUNCTION club.mobile_academy_sporting_consent(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _player text,_operation text,_policy integer,_expected integer,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $mobile$
      DECLARE v_enabled boolean;v_reply jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'parent' THEN RAISE EXCEPTION 'sporting_consent_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','grant','withdraw')
          THEN RAISE EXCEPTION 'sporting_consent_invalid' USING ERRCODE='22023'; END IF;
        SELECT true INTO v_enabled FROM club.academy_sporting_control_release r
          JOIN identity.admin_accounts a ON a.id=r.reviewed_by AND a.is_active
            AND a.role='super_admin' AND NOT a.invite_pending
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.id='guardian_staff' AND r.enabled AND r.policy_version=1
            AND r.reviewed_at<=clock_timestamp()
          FOR SHARE OF r,a,g;
        v_enabled:=coalesce(v_enabled,false);
        IF _operation='grant' AND NOT v_enabled
          THEN RAISE EXCEPTION 'sporting_consent_intake_closed' USING ERRCODE='55000'; END IF;
        v_reply:=club.academy_sporting_guardian_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,_operation,_policy,_expected,_request);
        RETURN v_reply||jsonb_build_object('player_id',_player,'can_grant',v_enabled);
      END $mobile$;
      REVOKE ALL ON FUNCTION club.mobile_academy_sporting_consent(
        uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_sporting_control_release WHERE enabled OR reviewed_by IS NOT NULL)
          THEN RAISE EXCEPTION 'sporting_control_release_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid);
      DROP TABLE club.academy_sporting_control_release;
      """);
}
