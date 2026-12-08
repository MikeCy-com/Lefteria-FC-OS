using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208180000_TrainingHubAcademyLessonStartBoundary")]
public sealed class TrainingHubAcademyLessonStartBoundary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN academy_lesson_start_enabled boolean NOT NULL DEFAULT false;

      CREATE FUNCTION hub.mobile_training_academy_lesson_start(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $start$
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);

        -- Rely on current reviewed delivery authority; keep the same locked
        -- release row through the owner-only checkpoint call.
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.academy_lesson_start_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_lesson_start_disabled' USING ERRCODE='55000'; END IF;

        PERFORM hub.start_training_academy_lesson(_sid,_generation,_identity,_phone,_role,_expires,
          _assignment,_expected_version);
      END $start$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_start(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_lesson_start_enabled)
          THEN RAISE EXCEPTION 'training_academy_lesson_start_disable_before_rollback'; END IF;
      END $protect$;
      DROP FUNCTION hub.mobile_training_academy_lesson_start(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
      ALTER TABLE hub.training_delivery_release DROP COLUMN academy_lesson_start_enabled;
      """);
}
