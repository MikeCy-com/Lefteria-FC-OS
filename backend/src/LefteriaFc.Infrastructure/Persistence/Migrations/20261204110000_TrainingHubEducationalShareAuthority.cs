using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204110000_TrainingHubEducationalShareAuthority")]
public sealed class TrainingHubEducationalShareAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN educational_sharing_enabled boolean NOT NULL DEFAULT false;

      -- Adult-only first slice. A reviewed education age band alone is NOT
      -- proof of adulthood. All academy players and guardian-reviewed fans
      -- remain denied until a distinct verified guardian sharing workflow.
      -- No runtime EXECUTE, public endpoint, or release approval is added.
      CREATE FUNCTION hub.authorize_training_educational_share(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_code text,_format text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $share$
      DECLARE v_fan uuid;v_policy integer;v_band text;v_awards jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'fan' THEN
          RAISE EXCEPTION 'training_share_denied' USING ERRCODE='42501'; END IF;
        IF _code IS NULL OR _code NOT IN ('first_lesson','first_assessment','learning_consistency',
            'football_scholar','first_football_iq','football_iq_explorer','football_iq_scholar')
          OR _format IS NULL OR _format NOT IN ('story','square') THEN
          RAISE EXCEPTION 'training_share_invalid' USING ERRCODE='22023'; END IF;

        -- Fresh paid entitlement, current policy, current review, immutable
        -- review evidence and session checks are already in this resolver.
        SELECT c.fan_identity_id,c.policy_version,c.age_band INTO STRICT v_fan,v_policy,v_band
          FROM hub.resolve_training_fan_classification(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy') c;
        PERFORM 1 FROM hub.training_fan_age_reviews r
          WHERE r.fan_identity_id=v_fan AND r.policy_version=v_policy
            AND r.authorization_kind='reviewed_adult' AND r.age_band='U18'
            AND v_band='U18' AND r.revoked_at IS NULL
            AND r.reviewed_at<=clock_timestamp() AND r.valid_until>clock_timestamp()
          FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_share_denied' USING ERRCODE='42501'; END IF;

        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.educational_sharing_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_share_disabled' USING ERRCODE='55000'; END IF;

        v_awards:=hub.read_training_educational_achievements(_sid,_generation,_identity,_phone,_role,_expires);
        IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_awards->'items') i
          WHERE i->>'code'=_code AND i->'earned'='true'::jsonb) OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_share_denied' USING ERRCODE='42501'; END IF;

        -- Return only the exact authorized badge and format, never the
        -- learner ID, review evidence, private scores or other progress.
        RETURN jsonb_build_object('status','authorized','catalog_version',1,'code',_code,'format',_format);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_share_denied' USING ERRCODE='42501';
      END $share$;
      REVOKE ALL ON FUNCTION hub.authorize_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.authorize_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text);
      ALTER TABLE hub.training_delivery_release DROP COLUMN educational_sharing_enabled;
      """);
}
