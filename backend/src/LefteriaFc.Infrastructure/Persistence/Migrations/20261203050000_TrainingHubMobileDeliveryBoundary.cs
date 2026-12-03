using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203050000_TrainingHubMobileDeliveryBoundary")]
public sealed class TrainingHubMobileDeliveryBoundary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A distinct, default-closed database release gate. API configuration
      -- alone cannot enable delivery. Approval is deliberately not seeded.
      CREATE TABLE hub.training_delivery_release (
        singleton boolean PRIMARY KEY CHECK(singleton),
        approved_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approved_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        enabled boolean NOT NULL DEFAULT false
      );
      ALTER TABLE hub.training_delivery_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_delivery_release FROM PUBLIC;
      CREATE FUNCTION hub.mobile_training_delivery(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_version uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $delivery$
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_delivery_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_delivery_disabled' USING ERRCODE='55000'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','release','complete','assessment','submit','advance')
          OR (_operation='release' AND (_locale IS NULL OR _locale NOT IN ('el','en')))
          OR (_operation<>'release' AND _locale IS NOT NULL)
          OR (_operation IN ('read','release') AND (_assignment IS NOT NULL OR _version IS NOT NULL))
          OR (_operation NOT IN ('read','release') AND (_assignment IS NULL OR _version IS NULL))
          OR (_operation<>'submit' AND _answers IS NOT NULL)
          OR (_operation='submit' AND jsonb_typeof(_answers) IS DISTINCT FROM 'array')
        THEN RAISE EXCEPTION 'training_delivery_invalid' USING ERRCODE='22023'; END IF;
        IF _operation IN ('read','release','complete') THEN
          RETURN hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
            _operation,_locale,_assignment,_version);
        ELSIF _operation IN ('assessment','submit') THEN
          RETURN hub.training_unit_assessment(_sid,_generation,_identity,_phone,_role,_expires,
            CASE WHEN _operation='assessment' THEN 'read' ELSE 'submit' END,_assignment,_version,_answers);
        END IF;
        RETURN hub.advance_training_unit(_sid,_generation,_identity,_phone,_role,_expires,_assignment,_version);
      END $delivery$;
      REVOKE ALL ON FUNCTION hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release)
          THEN RAISE EXCEPTION 'training_delivery_approval_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb);
      DROP TABLE hub.training_delivery_release;
      """);
}
