using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120200_TrainingHubAcademyLessonContinuationLocale")]
public sealed class TrainingHubAcademyLessonContinuationLocale : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_academy_lesson_continue_read_v2(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $continue_with_locale$
      DECLARE v_current jsonb;v_locale text;
      BEGIN
        -- Existing exact reviewed continuation/terminal authority retains
        -- its learner, session, DOB and review locks in this statement.
        v_current:=hub.mobile_training_academy_lesson_continue_read(_sid,_generation,_identity,
          _phone,_role,_expires,_assignment,_expected_version);
        IF v_current->>'assignment_id' IS DISTINCT FROM _assignment::text
          OR v_current->>'unit_version_id' IS DISTINCT FROM _expected_version::text
          OR jsonb_typeof(v_current->'lesson') IS DISTINCT FROM 'object'
          THEN RAISE EXCEPTION 'training_lesson_continuation_invalid' USING ERRCODE='55000'; END IF;

        -- The immutable exact reviewed unit binds the lesson and its
        -- canonical locale through the lesson-band decision foreign key.
        SELECT v.locale INTO v_locale FROM hub.training_unit_versions v
          WHERE v.id=_expected_version AND v.action='approved' FOR SHARE;
        IF v_locale IS NULL OR v_locale NOT IN ('el','en')
          THEN RAISE EXCEPTION 'training_lesson_continuation_invalid' USING ERRCODE='55000'; END IF;
        IF _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_set(v_current,'{lesson,locale}',to_jsonb(v_locale),true);
      END $continue_with_locale$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_continue_read_v2(
        uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_academy_lesson_continue_read_v2(
        uuid,bigint,uuid,text,text,timestamptz,uuid,uuid);
      """);
}
