using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207235500_TrainingHubAssessmentFeedback")]
public sealed class TrainingHubAssessmentFeedback : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The same statement grades/retries and projects only the submitted
      -- items. The old submit/read contracts and stored evidence stay intact.
      CREATE FUNCTION hub.mobile_training_assessment_feedback(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_version uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $feedback$
      DECLARE v_result jsonb;v_feedback jsonb;v_count integer;v_score integer;
      BEGIN
        v_result:=hub.mobile_training_delivery(_sid,_generation,_identity,_phone,_role,_expires,
          'submit',NULL,_assignment,_version,_answers);
        IF v_result->>'status' IS DISTINCT FROM 'assessed' THEN RETURN v_result; END IF;
        IF (v_result->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_result->>'unit_version_id')::uuid IS DISTINCT FROM _version
        THEN RAISE EXCEPTION 'training_assessment_feedback_denied' USING ERRCODE='42501'; END IF;

        -- The grader already verified the full answer set or the identical
        -- retry digest. Its learner, curriculum and question locks remain
        -- held, including the reviewed fingerprint covering explanations.
        SELECT jsonb_agg(jsonb_build_object('question_id',q.id,'sequence',q.sequence,
            'correct',q.correct_index=(a.entry->>'selected_index')::integer,
            'explanation',q.explanation) ORDER BY q.sequence),
          count(*)::integer,
          count(*) FILTER (WHERE q.correct_index=(a.entry->>'selected_index')::integer)::integer
          INTO v_feedback,v_count,v_score
          FROM hub.training_unit_versions v
          JOIN hub.player_quiz_questions q ON q.quiz_id=v.quiz_id
          JOIN jsonb_array_elements(_answers) AS a(entry) ON q.id=(a.entry->>'question_id')::uuid
          WHERE v.id=_version;
        IF v_count NOT BETWEEN 3 AND 20 OR v_count<>jsonb_array_length(_answers)
          OR v_count IS DISTINCT FROM (v_result->>'total')::integer
          OR v_score IS DISTINCT FROM (v_result->>'score')::integer
        THEN RAISE EXCEPTION 'training_assessment_feedback_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _expires<=clock_timestamp()
        THEN RAISE EXCEPTION 'training_assessment_feedback_denied' USING ERRCODE='42501'; END IF;
        RETURN v_result||jsonb_build_object('feedback',v_feedback);
      END $feedback$;
      REVOKE ALL ON FUNCTION hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb);
      """);
}
