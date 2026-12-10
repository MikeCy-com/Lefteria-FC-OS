using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Exact Academy Super Admin publication-review facade. It never grants
/// guardian permission or enables the independent public website release.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120700_AcademySportingStaffControls")]
public sealed class AcademySportingStaffControls : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.webadmin_academy_sporting_publication(
        _digest text,_player text,_operation text,_expected integer,_consent_revision uuid,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $staff$
      DECLARE v_enabled boolean;v_reply jsonb;v_recorded boolean;
      BEGIN
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128 OR _player ~ '[[:cntrl:]]'
          OR _operation IS NULL OR _operation NOT IN ('read','approve','withdraw')
          OR (_operation='read' AND (_expected IS NOT NULL OR _consent_revision IS NOT NULL OR _request IS NOT NULL))
          OR (_operation<>'read' AND (_expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
            OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'))
          OR (_operation='approve' AND (_consent_revision IS NULL OR _consent_revision='00000000-0000-0000-0000-000000000000'))
          OR (_operation='withdraw' AND _consent_revision IS NOT NULL)
          THEN RAISE EXCEPTION 'sporting_staff_invalid' USING ERRCODE='22023'; END IF;

        -- Match the Mobile facade's gate-before-player lock order. No caller
        -- can toggle the release or manufacture a guardian decision.
        SELECT true INTO v_enabled FROM club.academy_sporting_control_release r
          JOIN identity.admin_accounts a ON a.id=r.reviewed_by AND a.is_active
            AND a.role='super_admin' AND NOT a.invite_pending
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.id='guardian_staff' AND r.enabled AND r.policy_version=1
            AND r.reviewed_at<=clock_timestamp()
          FOR SHARE OF r,a,g;
        v_enabled:=coalesce(v_enabled,false);

        -- The original authority validates the current signed staff session,
        -- exact active Academy player and Super Admin role on every call.
        -- Even a closed intake never returns state to an unauthorized actor.
        v_reply:=club.admin_academy_sporting_publication(_digest,_player,'read',NULL,NULL,NULL);
        IF _operation='approve' AND NOT v_enabled
          THEN RAISE EXCEPTION 'sporting_staff_intake_closed' USING ERRCODE='55000'; END IF;
        IF _operation<>'read' THEN
          v_reply:=club.admin_academy_sporting_publication(_digest,_player,_operation,_expected,_consent_revision,_request);
        END IF;
        SELECT coalesce((SELECT r.consent_request_id IS NOT NULL
          FROM club.academy_sporting_publication_reviews r WHERE r.player_id=_player
          ORDER BY r.revision DESC LIMIT 1),false) INTO v_recorded;

        RETURN v_reply||jsonb_build_object(
          'player_id',_player,'organization_id','lefteria_fc_academy','policy_version',1,
          'has_recorded_approval',v_recorded,
          'can_approve',v_enabled AND jsonb_typeof(v_reply->'consent_revision')='string'
            AND NOT (v_reply->>'approved')::boolean AND (v_reply->>'revision')::integer<2147483646,
          'publication_eligible',club.academy_sporting_publication_allowed(_player));
      END $staff$;
      REVOKE ALL ON FUNCTION club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid);
      """);
}
