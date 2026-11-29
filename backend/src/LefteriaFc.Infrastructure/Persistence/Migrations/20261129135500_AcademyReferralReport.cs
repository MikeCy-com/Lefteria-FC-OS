using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129135500_AcademyReferralReport")]
public sealed class AcademyReferralReport : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION marketing.read_admin_academy_referral_report(
        _digest text,_owner text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $academy_referral_report$
      DECLARE v_role text; v_total integer; v_status jsonb; v_partners jsonb;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
           OR _owner<>'lefteria_fc_academy'
        THEN RAISE EXCEPTION 'crm_scope_invalid' USING ERRCODE='22023'; END IF;

        BEGIN
          PERFORM identity.lock_admin_club_authority(_digest,_owner);
        EXCEPTION WHEN raise_exception THEN
          RAISE EXCEPTION 'crm_authority_revoked' USING ERRCODE='42501';
        END;

        SELECT a.role INTO v_role
          FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL
            AND s.expires_at>clock_timestamp()
            AND a.is_active AND NOT a.invite_pending
            AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL;
        IF NOT FOUND OR v_role NOT IN ('manager','super_admin') THEN
          RAISE EXCEPTION 'crm_access_denied' USING ERRCODE='42501';
        END IF;

        SELECT count(*) INTO v_total
          FROM marketing.public_leads l
          WHERE l.organization_id=_owner AND l.source='partner_referral';

        SELECT coalesce(jsonb_agg(jsonb_build_object(
            'status',s.status,'count',s.count
          ) ORDER BY s.status),'[]'::jsonb)
          INTO v_status
        FROM (
          SELECT l.status,count(*)::integer AS count
          FROM marketing.public_leads l
          WHERE l.organization_id=_owner AND l.source='partner_referral'
          GROUP BY l.status
        ) s;

        SELECT coalesce(jsonb_agg(jsonb_build_object(
            'partner_slug',p.partner_slug,'count',p.count
          ) ORDER BY p.partner_slug),'[]'::jsonb)
          INTO v_partners
        FROM (
          SELECT l.partner_slug,count(*)::integer AS count
          FROM marketing.public_leads l
          WHERE l.organization_id=_owner AND l.source='partner_referral'
          GROUP BY l.partner_slug
        ) p;

        RETURN jsonb_build_object(
          'organization_id',_owner,
          'source','partner_referral',
          'total',v_total,
          'counts_by_status',v_status,
          'counts_by_partner_slug',v_partners);
      END $academy_referral_report$;

      REVOKE ALL ON FUNCTION marketing.read_admin_academy_referral_report(
        text,text) FROM PUBLIC;
    """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION marketing.read_admin_academy_referral_report(text,text);
    """);
}
