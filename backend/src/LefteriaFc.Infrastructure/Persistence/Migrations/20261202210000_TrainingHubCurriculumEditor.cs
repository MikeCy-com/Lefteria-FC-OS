using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202210000_TrainingHubCurriculumEditor")]
public sealed class TrainingHubCurriculumEditor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A restricted editor facade, never a learner-content endpoint.
      -- Existing reviewed unit writer remains the sole mutation authority.
      CREATE FUNCTION hub.admin_training_curriculum(
        _digest text,_operation text,_policy integer,_band text,_locale text,_position text,_number integer,
        _expected integer,_lesson uuid,_decision integer,_quiz uuid,_fingerprint text,
        _objective text,_minutes integer,_reason text,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $editor$
      DECLARE v_actor uuid;v_role text;v_previous hub.training_unit_versions%ROWTYPE;
        v_source hub.training_lesson_band_events%ROWTYPE;v_quiz hub.player_quizzes%ROWTYPE;
        v_title text;v_body text;v_questions jsonb;v_lessons jsonb;v_quizzes jsonb;v_hash text;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_curriculum_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available'
        THEN RAISE EXCEPTION 'training_review_disabled' USING ERRCODE='55000'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('list','inspect','approve','withdraw')
          OR _policy IS NULL OR _policy<1 OR _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18')
          OR _locale IS NULL OR _locale NOT IN ('el','en') OR _position IS NULL
          OR _position NOT IN ('all','goalkeeper','defender','fullback','midfielder','winger','striker')
          OR _number IS NULL OR _number NOT BETWEEN 1 AND 520
        THEN RAISE EXCEPTION 'training_curriculum_invalid' USING ERRCODE='22023'; END IF;
        IF _operation IN ('approve','withdraw') THEN
          RETURN hub.admin_review_training_unit(_digest,_operation,_policy,_band,_locale,_position,_number,
            _expected,_lesson,_decision,_quiz,_fingerprint,_objective,_minutes,_reason,_attested);
        END IF;
        IF _expected IS NOT NULL OR _decision IS NOT NULL OR _fingerprint IS NOT NULL OR _objective IS NOT NULL
          OR _minutes IS NOT NULL OR _reason IS NOT NULL OR _attested IS NOT NULL
          OR (_operation='list' AND (_lesson IS NOT NULL OR _quiz IS NOT NULL))
          OR (_operation='inspect' AND (_lesson IS NULL OR _quiz IS NULL))
        THEN RAISE EXCEPTION 'training_curriculum_invalid' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||_policy||':'||_band||':'||_locale||':'||_position||':'||_number,0));
        PERFORM 1 FROM hub.training_age_policies p WHERE p.version=_policy FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_curriculum_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO v_previous FROM hub.training_unit_versions
          WHERE policy_version=_policy AND age_band=_band AND locale=_locale AND position=_position
            AND unit_number=_number ORDER BY version DESC LIMIT 1;
        IF _operation='list' THEN
          -- Bounded candidate picker. Exact UUID inspection also supports
          -- material outside the first 50 results.
          SELECT coalesce(jsonb_agg(jsonb_build_object('id',s.id,'title',s.title,'topic',s.topic)
            ORDER BY s.title,s.id),'[]'::jsonb) INTO v_lessons FROM (
              SELECT c.id,c.title,e.topic FROM hub.current_training_lesson_bands(_policy,_band) e
                JOIN hub.content c ON c.id=e.content_id WHERE e.locale=_locale
                ORDER BY c.title,c.id LIMIT 50
            ) s;
          SELECT coalesce(jsonb_agg(jsonb_build_object('id',q.id,'title',q.title,'topic',q.topic)
            ORDER BY q.title,q.id),'[]'::jsonb) INTO v_quizzes
            FROM hub.player_quizzes q WHERE q.organization_id='lefteria_fc_academy'
              AND q.week_number=_number AND q.position=_position AND q.status='published'
              AND q.reviewed_by IS NOT NULL AND q.reviewed_at<=clock_timestamp()
              AND q.published_at<=clock_timestamp();
          RETURN jsonb_build_object('status','curriculum','version',coalesce(v_previous.version,0),
            'previous_action',v_previous.action,'previous_lesson',v_previous.lesson_content_id,
            'previous_quiz',v_previous.quiz_id,'previous_objective',v_previous.objective,
            'previous_minutes',v_previous.estimated_minutes,
            'current_approval',hub.current_training_unit_version(_policy,_band,_locale,_position,_number) IS NOT NULL,
            'lessons',v_lessons,'quizzes',v_quizzes);
        END IF;
        PERFORM 1 FROM hub.content WHERE id=_lesson AND organization_id='lefteria_fc_academy' FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_curriculum_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO STRICT v_source FROM hub.training_lesson_band_events
          WHERE content_id=_lesson AND policy_version=_policy AND age_band=_band AND locale=_locale
          ORDER BY decision_version DESC LIMIT 1;
        IF NOT EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(_policy,_band) e
          WHERE e.content_id=_lesson AND e.revision_id=v_source.revision_id AND e.locale=_locale)
          THEN RAISE EXCEPTION 'training_curriculum_denied' USING ERRCODE='42501'; END IF;
        SELECT q.* INTO STRICT v_quiz FROM hub.player_quizzes q WHERE q.id=_quiz AND
          q.organization_id='lefteria_fc_academy' AND q.week_number=_number AND q.position=_position
          AND q.topic=v_source.topic FOR SHARE;
        v_hash:=hub.training_quiz_fingerprint(_quiz);
        SELECT c.title,r.body_text INTO STRICT v_title,v_body FROM hub.content c
          JOIN hub.revisions r ON r.content_id=c.id AND r.id=v_source.revision_id
          WHERE c.id=_lesson AND c.version=v_source.content_version FOR SHARE OF c,r;
        SELECT jsonb_agg(jsonb_build_object('sequence',q.sequence,'prompt',q.prompt,'choices',q.choices,
          'correct_index',q.correct_index,'explanation',q.explanation) ORDER BY q.sequence)
          INTO v_questions FROM hub.player_quiz_questions q WHERE q.quiz_id=_quiz;
        RETURN jsonb_build_object('status','inspection','version',coalesce(v_previous.version,0),
          'content_id',_lesson,'revision_id',v_source.revision_id,'lesson_decision_version',v_source.decision_version,
          'title',v_title,'body',v_body,'topic',v_source.topic,'quiz_id',_quiz,'quiz_title',v_quiz.title,
          'fingerprint',v_hash,'questions',v_questions);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_curriculum_denied' USING ERRCODE='42501';
      END $editor$;
      REVOKE ALL ON FUNCTION hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean);
      """);
}
