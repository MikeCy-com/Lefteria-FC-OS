using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202193000_TrainingHubWeeklyUnitVersions")]
public sealed class TrainingHubWeeklyUnitVersions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Versioned unit definitions reference existing lesson and quiz sources.
      -- No legacy track is modified and no unit is seeded or released here.
      CREATE TABLE hub.training_unit_versions (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        locale text NOT NULL CHECK(locale IN ('el','en')),
        position text NOT NULL CHECK(position IN ('all','goalkeeper','defender','fullback','midfielder','winger','striker')),
        unit_number integer NOT NULL CHECK(unit_number BETWEEN 1 AND 520),
        version integer NOT NULL CHECK(version>0),
        action text NOT NULL CHECK(action IN ('approved','withdrawn')),
        lesson_content_id uuid NOT NULL,
        lesson_decision_version integer NOT NULL,
        quiz_id uuid NOT NULL REFERENCES hub.player_quizzes(id) ON DELETE RESTRICT,
        quiz_fingerprint text NOT NULL CHECK(quiz_fingerprint ~ '^[0-9a-f]{64}$'),
        objective text NOT NULL CHECK(length(btrim(objective)) BETWEEN 8 AND 500 AND objective=btrim(objective)),
        estimated_minutes integer NOT NULL CHECK(estimated_minutes BETWEEN 1 AND 30),
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        review_reason text NOT NULL CHECK(length(btrim(review_reason)) BETWEEN 8 AND 250 AND review_reason=btrim(review_reason)),
        UNIQUE(policy_version,age_band,locale,position,unit_number,version),
        FOREIGN KEY(lesson_content_id,policy_version,age_band,locale,lesson_decision_version)
          REFERENCES hub.training_lesson_band_events(content_id,policy_version,age_band,locale,decision_version)
          ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_unit_versions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_unit_versions FROM PUBLIC;
      CREATE TRIGGER training_unit_version_immutable BEFORE UPDATE OR DELETE
        ON hub.training_unit_versions FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- A hash covers all quiz content, including the private scoring key.
      -- It is not a mobile DTO and must never be granted to a runtime role.
      CREATE FUNCTION hub.training_quiz_fingerprint(_quiz uuid)
      RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $fingerprint$
      DECLARE v_quiz hub.player_quizzes%ROWTYPE;v_questions jsonb;v_count integer;
      BEGIN
        SELECT q.* INTO STRICT v_quiz FROM hub.player_quizzes q
          WHERE q.id=_quiz AND q.organization_id='lefteria_fc_academy'
            AND q.status='published' AND q.published_at<=clock_timestamp()
            AND q.reviewed_by IS NOT NULL AND q.reviewed_at<=clock_timestamp() FOR SHARE;
        PERFORM 1 FROM hub.player_quiz_questions q WHERE q.quiz_id=_quiz FOR SHARE;
        SELECT count(*)::integer,coalesce(jsonb_agg(jsonb_build_array(q.id,q.sequence,q.prompt,
          q.choices,q.correct_index,q.explanation) ORDER BY q.sequence),'[]'::jsonb)
          INTO v_count,v_questions FROM hub.player_quiz_questions q WHERE q.quiz_id=_quiz;
        IF v_count NOT BETWEEN 3 AND 20 OR EXISTS(
          SELECT 1 FROM hub.player_quiz_questions q WHERE q.quiz_id=_quiz AND (
            q.sequence>v_count OR EXISTS(SELECT 1 FROM jsonb_array_elements(q.choices) c
              WHERE jsonb_typeof(c)<>'string' OR length(btrim(c#>>'{}')) NOT BETWEEN 1 AND 500)))
        THEN RAISE EXCEPTION 'training_quiz_unavailable' USING ERRCODE='42501'; END IF;
        RETURN encode(sha256(convert_to(jsonb_build_array(v_quiz.id,v_quiz.organization_id,
          v_quiz.week_number,v_quiz.topic,v_quiz.position,v_quiz.title,v_quiz.reviewed_by,
          v_quiz.reviewed_at,v_quiz.published_at,v_questions)::text,'UTF8')),'hex');
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_quiz_unavailable' USING ERRCODE='42501';
      END $fingerprint$;
      ALTER FUNCTION hub.training_quiz_fingerprint(uuid) SET timezone='UTC';
      REVOKE ALL ON FUNCTION hub.training_quiz_fingerprint(uuid) FROM PUBLIC;

      -- Resolve only the latest approved version of the requested unit.
      -- General position is NOT an implicit fallback; a caller must apply
      -- a reviewed position-selection rule before invoking this helper.
      CREATE FUNCTION hub.current_training_unit_version(
        _policy integer,_band text,_locale text,_position text,_number integer
      ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $current$
      DECLARE v_unit hub.training_unit_versions%ROWTYPE;v_event hub.training_lesson_band_events%ROWTYPE;
      BEGIN
        SELECT * INTO v_unit FROM hub.training_unit_versions
          WHERE policy_version=_policy AND age_band=_band AND locale=_locale
            AND position=_position AND unit_number=_number ORDER BY version DESC LIMIT 1;
        IF NOT FOUND OR v_unit.action<>'approved' OR v_unit.reviewed_at>clock_timestamp() THEN RETURN NULL; END IF;
        PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          WHERE a.id=v_unit.reviewed_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND g.organization_id='lefteria_fc_academy' FOR SHARE OF a,g;
        IF NOT FOUND THEN RETURN NULL; END IF;
        SELECT * INTO v_event FROM hub.training_lesson_band_events e
          WHERE e.content_id=v_unit.lesson_content_id AND e.policy_version=_policy AND e.age_band=_band
            AND e.locale=_locale ORDER BY e.decision_version DESC LIMIT 1;
        IF NOT FOUND OR v_event.decision_version<>v_unit.lesson_decision_version
          OR NOT EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(_policy,_band) e
            WHERE e.content_id=v_event.content_id AND e.revision_id=v_event.revision_id AND e.locale=_locale)
          THEN RETURN NULL; END IF;
        IF hub.training_quiz_fingerprint(v_unit.quiz_id) IS DISTINCT FROM v_unit.quiz_fingerprint THEN RETURN NULL; END IF;
        RETURN v_unit.id;
      EXCEPTION WHEN insufficient_privilege THEN RETURN NULL;
      END $current$;
      REVOKE ALL ON FUNCTION hub.current_training_unit_version(integer,text,text,text,integer) FROM PUBLIC;

      -- Internal admin boundary, initially migration-owner only. A future
      -- editor adapter must send the exact inspected lesson decision and
      -- quiz fingerprint, not just identifiers from a stale browser.
      CREATE FUNCTION hub.admin_review_training_unit(
        _digest text,_operation text,_policy integer,_band text,_locale text,_position text,_number integer,
        _expected_version integer,_lesson uuid,_lesson_decision integer,_quiz uuid,_quiz_fingerprint text,
        _objective text,_minutes integer,_reason text,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid;v_role text;v_previous hub.training_unit_versions%ROWTYPE;
        v_lesson hub.training_lesson_band_events%ROWTYPE;v_quiz hub.player_quizzes%ROWTYPE;
        v_version integer;v_id uuid;v_fingerprint text;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_unit_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available' THEN RAISE EXCEPTION 'training_review_disabled' USING ERRCODE='55000'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('approve','withdraw')
          OR _policy IS NULL OR _policy<1 OR _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18')
          OR _locale IS NULL OR _locale NOT IN ('el','en') OR _position IS NULL
          OR _position NOT IN ('all','goalkeeper','defender','fullback','midfielder','winger','striker')
          OR _number IS NULL OR _number NOT BETWEEN 1 AND 520 OR _expected_version IS NULL OR _expected_version<0
          OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason)
          OR _reason ~ '[[:cntrl:]]' OR _attested IS DISTINCT FROM true
        THEN RAISE EXCEPTION 'training_unit_invalid' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||_policy||':'||_band||':'||_locale||':'||_position||':'||_number,0));
        SELECT * INTO v_previous FROM hub.training_unit_versions
          WHERE policy_version=_policy AND age_band=_band AND locale=_locale AND position=_position AND unit_number=_number
          ORDER BY version DESC LIMIT 1;
        v_version:=coalesce(v_previous.version,0);
        IF _expected_version<>v_version THEN RAISE EXCEPTION 'training_unit_stale' USING ERRCODE='40001'; END IF;
        IF _operation='withdraw' THEN
          IF v_previous.action IS DISTINCT FROM 'approved' OR _lesson IS NOT NULL OR _lesson_decision IS NOT NULL
            OR _quiz IS NOT NULL OR _quiz_fingerprint IS NOT NULL OR _objective IS NOT NULL OR _minutes IS NOT NULL
          THEN RAISE EXCEPTION 'training_unit_invalid' USING ERRCODE='22023'; END IF;
          INSERT INTO hub.training_unit_versions(policy_version,age_band,locale,position,unit_number,version,action,
            lesson_content_id,lesson_decision_version,quiz_id,quiz_fingerprint,objective,estimated_minutes,reviewed_by,review_reason)
            VALUES(_policy,_band,_locale,_position,_number,v_version+1,'withdrawn',v_previous.lesson_content_id,
              v_previous.lesson_decision_version,v_previous.quiz_id,v_previous.quiz_fingerprint,v_previous.objective,
              v_previous.estimated_minutes,v_actor,_reason) RETURNING id INTO v_id;
        ELSE
          IF _lesson IS NULL OR _lesson_decision IS NULL OR _lesson_decision<1 OR _quiz IS NULL
            OR _quiz_fingerprint IS NULL OR _quiz_fingerprint !~ '^[0-9a-f]{64}$'
            OR _objective IS NULL OR length(_objective) NOT BETWEEN 8 AND 500 OR _objective<>btrim(_objective)
            OR _objective ~ '[[:cntrl:]]' OR _minutes IS NULL OR _minutes NOT BETWEEN 1 AND 30
          THEN RAISE EXCEPTION 'training_unit_invalid' USING ERRCODE='22023'; END IF;
          -- Serialize approval against updates to the lesson review source.
          PERFORM 1 FROM hub.content WHERE id=_lesson AND organization_id='lefteria_fc_academy' FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_unit_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO STRICT v_lesson FROM hub.training_lesson_band_events
            WHERE content_id=_lesson AND policy_version=_policy AND age_band=_band AND locale=_locale
            ORDER BY decision_version DESC LIMIT 1;
          IF v_lesson.decision_version<>_lesson_decision THEN RAISE EXCEPTION 'training_unit_stale' USING ERRCODE='40001'; END IF;
          IF NOT EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(_policy,_band) e
            WHERE e.content_id=_lesson AND e.revision_id=v_lesson.revision_id AND e.locale=_locale)
          THEN RAISE EXCEPTION 'training_unit_denied' USING ERRCODE='42501'; END IF;
          SELECT * INTO STRICT v_quiz FROM hub.player_quizzes WHERE id=_quiz AND organization_id='lefteria_fc_academy' FOR SHARE;
          IF v_quiz.week_number<>_number OR v_quiz.position<>_position OR v_quiz.topic<>v_lesson.topic
            THEN RAISE EXCEPTION 'training_unit_incompatible_quiz' USING ERRCODE='42501'; END IF;
          v_fingerprint:=hub.training_quiz_fingerprint(_quiz);
          IF v_fingerprint<>_quiz_fingerprint THEN RAISE EXCEPTION 'training_unit_stale' USING ERRCODE='40001'; END IF;
          INSERT INTO hub.training_unit_versions(policy_version,age_band,locale,position,unit_number,version,action,
            lesson_content_id,lesson_decision_version,quiz_id,quiz_fingerprint,objective,estimated_minutes,reviewed_by,review_reason)
            VALUES(_policy,_band,_locale,_position,_number,v_version+1,'approved',_lesson,_lesson_decision,_quiz,
              v_fingerprint,_objective,_minutes,v_actor,_reason) RETURNING id INTO v_id;
        END IF;
        RETURN jsonb_build_object('status',CASE WHEN _operation='approve' THEN 'approved' ELSE 'withdrawn' END,
          'unit_version_id',v_id,'version',v_version+1);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'training_unit_denied' USING ERRCODE='42501';
      END $review$;
      REVOKE ALL ON FUNCTION hub.admin_review_training_unit(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean) FROM PUBLIC;

      -- UTC elapsed-time rule; not a client clock or a release endpoint.
      CREATE FUNCTION hub.training_unit_clock(_released timestamptz,_lesson_done timestamptz,
        _assessed timestamptz,_now timestamptz)
      RETURNS jsonb LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $clock$
      BEGIN
        IF _released IS NULL OR _now IS NULL OR NOT isfinite(_released) OR NOT isfinite(_now)
          OR _now<_released OR (_lesson_done IS NOT NULL AND
            (NOT isfinite(_lesson_done) OR _lesson_done<_released OR _lesson_done>_now))
          OR (_assessed IS NOT NULL AND (_lesson_done IS NULL OR NOT isfinite(_assessed)
            OR _assessed<greatest(_lesson_done,_released+interval '96 hours') OR _assessed>_now))
        THEN RAISE EXCEPTION 'training_unit_clock_invalid' USING ERRCODE='22023'; END IF;
        RETURN jsonb_build_object('practice_at',_released+interval '48 hours',
          'quiz_at',_released+interval '96 hours','next_at',_released+interval '168 hours',
          'quiz_ready',_lesson_done IS NOT NULL AND _assessed IS NULL AND _now>=_released+interval '96 hours',
          'next_ready',_assessed IS NOT NULL AND _now>=_released+interval '168 hours');
      END $clock$;
      ALTER FUNCTION hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz) SET timezone='UTC';
      REVOKE ALL ON FUNCTION hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_unit_versions)
          THEN RAISE EXCEPTION 'training_unit_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz);
      DROP FUNCTION hub.admin_review_training_unit(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean);
      DROP FUNCTION hub.current_training_unit_version(integer,text,text,text,integer);
      DROP FUNCTION hub.training_quiz_fingerprint(uuid);
      DROP TABLE hub.training_unit_versions;
      """);
}
