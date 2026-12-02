using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202065000_TrainingHubLegacyReconciliation")]
public sealed class TrainingHubLegacyReconciliation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The old tables remain authoritative for old attempts and completions.
      -- A reviewed link is not a second grade ledger and copies no answers.
      CREATE TABLE hub.training_legacy_reviews (
        source_identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        organization_id varchar(32) NOT NULL CHECK(organization_id='lefteria_fc_academy'),
        source_role text NOT NULL CHECK(source_role IN ('player','fan')),
        academy_player_id varchar(128) COLLATE "C",
        source_fingerprint text NOT NULL CHECK(source_fingerprint ~ '^[0-9a-f]{64}$'),
        evidence_reference uuid NOT NULL UNIQUE CHECK(evidence_reference<>'00000000-0000-0000-0000-000000000000'),
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(source_identity_id,source_fingerprint),
        FOREIGN KEY(organization_id,academy_player_id) REFERENCES club.players(organization_id,id) ON DELETE RESTRICT,
        CHECK((source_role='player' AND academy_player_id IS NOT NULL)
          OR (source_role='fan' AND academy_player_id IS NULL))
      );
      CREATE TABLE hub.training_legacy_links (
        learner_id uuid PRIMARY KEY REFERENCES hub.training_enrollments(learner_id) ON DELETE RESTRICT,
        source_identity_id uuid NOT NULL UNIQUE,
        source_fingerprint text NOT NULL CHECK(source_fingerprint ~ '^[0-9a-f]{64}$'),
        lesson_started_at timestamptz,
        lesson_next_due_at timestamptz,
        quiz_started_at timestamptz,
        quiz_next_due_at timestamptz,
        next_unit_not_before timestamptz NOT NULL,
        legacy_quiz_id uuid REFERENCES hub.player_quizzes(id) ON DELETE RESTRICT,
        linked_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        FOREIGN KEY(source_identity_id,source_fingerprint)
          REFERENCES hub.training_legacy_reviews(source_identity_id,source_fingerprint) ON DELETE RESTRICT,
        CHECK(next_unit_not_before>=linked_at),
        CHECK(next_unit_not_before>=coalesce(lesson_next_due_at,next_unit_not_before)),
        CHECK(next_unit_not_before>=coalesce(quiz_next_due_at,next_unit_not_before))
      );
      ALTER TABLE hub.training_legacy_reviews ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_legacy_links ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_legacy_reviews,hub.training_legacy_links FROM PUBLIC;
      CREATE TRIGGER training_legacy_review_immutable BEFORE UPDATE OR DELETE ON hub.training_legacy_reviews
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_legacy_link_immutable BEFORE UPDATE OR DELETE ON hub.training_legacy_links
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Private source fingerprint over exact scope, original clocks and
      -- immutable result identities. It deliberately excludes content text,
      -- question choices and answer keys. Current time is not fingerprinted.
      CREATE FUNCTION hub.training_legacy_snapshot(_identity uuid,_role text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $snapshot$
      DECLARE v_owner constant text:='lefteria_fc_academy';
        v_lesson_start timestamptz;v_lesson_due timestamptz;v_quiz_start timestamptz;
        v_quiz_due timestamptz;v_weeks bigint:=0;v_lessons jsonb;v_attempts jsonb:='[]'::jsonb;
        v_source jsonb;v_fingerprint text;
      BEGIN
        IF _identity IS NULL OR _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_legacy_denied' USING ERRCODE='42501'; END IF;
        IF _role='player' THEN
          SELECT s.started_at,s.next_due_at INTO v_lesson_start,v_lesson_due
            FROM hub.learning_schedules s WHERE s.identity_id=_identity AND s.organization_id=v_owner
              AND s.viewer_role='player' AND s.audience='player' FOR SHARE;
          SELECT t.started_at INTO v_quiz_start FROM hub.player_quiz_tracks t
            WHERE t.identity_id=_identity AND t.organization_id=v_owner FOR SHARE;
          SELECT count(DISTINCT q.week_number),
            coalesce(jsonb_agg(jsonb_build_array(a.quiz_id,q.week_number,a.score,a.total,a.submitted_at)
              ORDER BY a.quiz_id),'[]'::jsonb)
            INTO v_weeks,v_attempts
            FROM hub.player_quiz_attempts a JOIN hub.player_quizzes q ON q.id=a.quiz_id
            WHERE a.identity_id=_identity AND a.organization_id=v_owner AND q.organization_id=v_owner;
          SELECT coalesce(jsonb_agg(jsonb_build_array(c.content_id,c.revision_id,c.completed_at)
            ORDER BY c.content_id,c.revision_id),'[]'::jsonb) INTO v_lessons
            FROM hub.education_completions c WHERE c.identity_id=_identity AND c.organization_id=v_owner
              AND c.viewer_role='player' AND c.audience='player';
          IF v_quiz_start IS NOT NULL THEN
            v_quiz_due:=v_quiz_start+v_weeks*interval '168 hours';
          END IF;
        ELSE
          SELECT s.started_at,s.next_due_at INTO v_lesson_start,v_lesson_due
            FROM hub.fan_lesson_schedules s WHERE s.identity_id=_identity AND s.organization_id=v_owner
              AND s.audience='player' FOR SHARE;
          SELECT coalesce(jsonb_agg(jsonb_build_array(c.content_id,c.revision_id,c.completed_at)
            ORDER BY c.content_id,c.revision_id),'[]'::jsonb) INTO v_lessons
            FROM hub.fan_learning_completions c WHERE c.identity_id=_identity AND c.organization_id=v_owner
              AND c.audience='player';
        END IF;
        -- Hash UTC instants so review is independent of connection timezone.
        v_source:=jsonb_build_object('identity',_identity,'role',_role,'organization',v_owner,
          'lesson_started_at',v_lesson_start,'lesson_next_due_at',v_lesson_due,
          'quiz_started_at',v_quiz_start,'quiz_next_due_at',v_quiz_due,
          'lessons',v_lessons,'attempts',v_attempts);
        v_fingerprint:=encode(sha256(convert_to(v_source::text,'UTF8')),'hex');
        RETURN jsonb_build_object('has_history',v_lesson_start IS NOT NULL OR v_quiz_start IS NOT NULL
          OR jsonb_array_length(v_lessons)>0 OR jsonb_array_length(v_attempts)>0,
          'fingerprint',v_fingerprint,'lesson_started_at',v_lesson_start,'lesson_next_due_at',v_lesson_due,
          'quiz_started_at',v_quiz_start,'quiz_next_due_at',v_quiz_due,
          'lesson_count',jsonb_array_length(v_lessons),'attempt_count',jsonb_array_length(v_attempts));
      END $snapshot$;
      ALTER FUNCTION hub.training_legacy_snapshot(uuid,text) SET timezone='UTC';

      -- Explicit human attribution for legacy identity history. Never use
      -- the phone alone, or approve a source claimed by a different player.
      CREATE FUNCTION hub.admin_review_training_legacy(
        _digest text,_identity uuid,_role text,_expected_player text,
        _expected_fingerprint text,_case uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid;v_admin_role text;v_phone text;v_player text;
        v_fan uuid;v_source jsonb;v_owner constant text:='lefteria_fc_academy';
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_admin_role
          FROM club.authorize_admin_football(_digest,v_owner);
        IF v_admin_role<>'super_admin' THEN RAISE EXCEPTION 'training_legacy_denied' USING ERRCODE='42501'; END IF;
        IF _attested IS DISTINCT FROM true OR _case IS NULL OR _case='00000000-0000-0000-0000-000000000000'
          OR _expected_fingerprint IS NULL OR _expected_fingerprint !~ '^[0-9a-f]{64}$'
        THEN RAISE EXCEPTION 'training_legacy_review_invalid' USING ERRCODE='22023'; END IF;
        SELECT i.normalized_phone INTO STRICT v_phone FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.role=_role AND i.is_active FOR SHARE;
        SELECT c.academy_player_id,c.fan_identity_id INTO STRICT v_player,v_fan
          FROM hub.resolve_training_learner_candidate(_identity,v_phone,_role,
            clock_timestamp()+interval '1 minute',v_owner) c;
        IF v_player IS DISTINCT FROM _expected_player OR (_role='fan' AND v_fan IS DISTINCT FROM _identity)
        THEN RAISE EXCEPTION 'training_legacy_subject_mismatch' USING ERRCODE='42501'; END IF;
        v_source:=hub.training_legacy_snapshot(_identity,_role);
        IF (v_source->>'has_history')::boolean IS DISTINCT FROM true
          OR v_source->>'fingerprint' IS DISTINCT FROM _expected_fingerprint
        THEN RAISE EXCEPTION 'training_legacy_review_stale' USING ERRCODE='40001'; END IF;
        INSERT INTO hub.training_legacy_reviews(source_identity_id,organization_id,source_role,academy_player_id,
          source_fingerprint,evidence_reference,reviewed_by)
        VALUES(_identity,v_owner,_role,v_player,_expected_fingerprint,_case,v_actor)
          ON CONFLICT(source_identity_id,source_fingerprint) DO NOTHING;
        IF NOT EXISTS(SELECT 1 FROM hub.training_legacy_reviews r
          WHERE r.source_identity_id=_identity AND r.source_role=_role
            AND r.academy_player_id IS NOT DISTINCT FROM v_player
            AND r.source_fingerprint=_expected_fingerprint AND r.evidence_reference=_case)
        THEN RAISE EXCEPTION 'training_legacy_review_changed' USING ERRCODE='23505'; END IF;
        RETURN jsonb_build_object('status','reviewed');
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_legacy_denied' USING ERRCODE='42501';
      END $review$;

      -- Call after explicit Start has returned the legacy hold. No automatic
      -- backfill; exact live subject, policy, entitlement and reviewer grant
      -- are rechecked. A changed snapshot stays on the legacy workflow.
      CREATE FUNCTION hub.reconcile_training_legacy(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $reconcile$
      DECLARE v_owner constant text:='lefteria_fc_academy';
        v_player text;v_fan uuid;v_policy integer;v_band text;v_position text;
        v_source jsonb;v_review hub.training_legacy_reviews%ROWTYPE;
        v_learner uuid;v_started timestamptz;v_now timestamptz;
        v_lesson_start timestamptz;v_lesson_due timestamptz;v_quiz_start timestamptz;v_quiz_due timestamptz;
        v_quiz uuid;v_due timestamptz;
      BEGIN
        IF _role='player' THEN
          SELECT c.player_id,c.policy_version,c.age_band,c.verified_position
            INTO STRICT v_player,v_policy,v_band,v_position
            FROM hub.resolve_training_academy_classification(_sid,_generation,_identity,_phone,_role,_expires,v_owner) c;
          PERFORM pg_advisory_xact_lock(hashtextextended('training-academy:'||v_player,0));
        ELSIF _role='fan' THEN
          SELECT c.fan_identity_id,c.policy_version,c.age_band INTO STRICT v_fan,v_policy,v_band
            FROM hub.resolve_training_fan_classification(_sid,_generation,_identity,_phone,_role,_expires,v_owner) c;
          v_position:='all';
          PERFORM pg_advisory_xact_lock(hashtextextended('training-fan:'||v_fan::text,0));
        ELSE RAISE EXCEPTION 'training_legacy_denied' USING ERRCODE='42501'; END IF;
        v_source:=hub.training_legacy_snapshot(_identity,_role);
        IF (v_source->>'has_history')::boolean IS DISTINCT FROM true
        THEN RETURN jsonb_build_object('status','legacy_review_required','created',false); END IF;
        SELECT r.* INTO v_review FROM hub.training_legacy_reviews r
          JOIN identity.admin_accounts a ON a.id=r.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.source_identity_id=_identity AND r.organization_id=v_owner AND r.source_role=_role
            AND r.academy_player_id IS NOT DISTINCT FROM v_player
            AND r.source_fingerprint=v_source->>'fingerprint'
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','legacy_review_required','created',false); END IF;
        SELECT l.id INTO v_learner FROM hub.training_learners l WHERE l.organization_id=v_owner
          AND ((_role='player' AND l.kind='academy_player' AND l.academy_player_id=v_player)
            OR (_role='fan' AND l.kind='fan_player' AND l.fan_identity_id=v_fan)) FOR SHARE;
        IF v_learner IS NOT NULL AND EXISTS(SELECT 1 FROM hub.training_enrollments e WHERE e.learner_id=v_learner)
          THEN RETURN jsonb_build_object('status','legacy_review_required','created',false); END IF;
        v_lesson_start:=(v_source->>'lesson_started_at')::timestamptz;
        v_lesson_due:=(v_source->>'lesson_next_due_at')::timestamptz;
        v_quiz_start:=(v_source->>'quiz_started_at')::timestamptz;
        v_quiz_due:=(v_source->>'quiz_next_due_at')::timestamptz;
        IF _role='player' AND v_quiz_start IS NOT NULL THEN
          -- Only keep a reference to the exact already available legacy quiz.
          -- It remains on the original authorized quiz reader/grader.
          v_quiz:=(hub.read_mobile_player_weekly_quiz(_identity,_phone,_role,_expires,v_owner)->'quiz'->>'id')::uuid;
        END IF;
        v_now:=clock_timestamp();
        v_due:=greatest(v_now,v_lesson_due,v_quiz_due);
        IF v_learner IS NULL THEN
          v_learner:=gen_random_uuid();
          INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id,fan_identity_id)
            VALUES(v_learner,v_owner,CASE WHEN _role='player' THEN 'academy_player' ELSE 'fan_player' END,v_player,v_fan);
        END IF;
        -- The new path begins at explicit Start; original independent dates
        -- live in the immutable link, not overwritten with a new common date.
        INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position,started_at)
          VALUES(v_learner,v_policy,v_band,v_position,v_now) RETURNING started_at INTO v_started;
        INSERT INTO hub.training_legacy_links(learner_id,source_identity_id,source_fingerprint,
          lesson_started_at,lesson_next_due_at,quiz_started_at,quiz_next_due_at,next_unit_not_before,legacy_quiz_id,linked_at)
          VALUES(v_learner,_identity,v_review.source_fingerprint,v_lesson_start,v_lesson_due,v_quiz_start,v_quiz_due,
            v_due,v_quiz,v_now);
        RETURN jsonb_build_object('status','enrolled','created',true,'learner_id',v_learner,
          'started_at',v_started,'policy_version',v_policy,'age_band',v_band,'verified_position',v_position,
          'classification_changed',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_legacy_denied' USING ERRCODE='42501';
      END $reconcile$;

      REVOKE ALL ON FUNCTION hub.training_legacy_snapshot(uuid,text),
        hub.admin_review_training_legacy(text,uuid,text,text,text,uuid,boolean),
        hub.reconcile_training_legacy(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      -- The narrow existing Start boundary is the sole application caller.
      -- A legacy hold may become enrollment only after explicit review.
      CREATE OR REPLACE FUNCTION hub.start_training_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $start$
      DECLARE v_result jsonb;
      BEGIN
        IF _role='player' THEN
          v_result:=hub.start_training_academy_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSIF _role='fan' THEN
          v_result:=hub.start_training_fan_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSE RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501'; END IF;
        IF v_result->>'status'='legacy_review_required' THEN
          RETURN hub.reconcile_training_legacy(_sid,_generation,_identity,_phone,_role,_expires);
        END IF;
        RETURN v_result;
      END $start$;
      -- No direct runtime grant or public activation. P3 must honor the
      -- saved due boundary and recheck legacy progress before new release.
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_legacy_reviews) OR EXISTS(SELECT 1 FROM hub.training_legacy_links)
          THEN RAISE EXCEPTION 'training_legacy_history_requires_forward_recovery'; END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.start_training_enrollment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $start$
      BEGIN
        IF _role='player' THEN
          RETURN hub.start_training_academy_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        ELSIF _role='fan' THEN
          RETURN hub.start_training_fan_enrollment(_sid,_generation,_identity,
            _phone,_role,_expires,'lefteria_fc_academy');
        END IF;
        RAISE EXCEPTION 'training_enrollment_denied' USING ERRCODE='42501';
      END $start$;
      DROP FUNCTION hub.reconcile_training_legacy(uuid,bigint,uuid,text,text,timestamptz);
      DROP FUNCTION hub.admin_review_training_legacy(text,uuid,text,text,text,uuid,boolean);
      DROP FUNCTION hub.training_legacy_snapshot(uuid,text);
      DROP TABLE hub.training_legacy_links;
      DROP TABLE hub.training_legacy_reviews;
      """);
}
