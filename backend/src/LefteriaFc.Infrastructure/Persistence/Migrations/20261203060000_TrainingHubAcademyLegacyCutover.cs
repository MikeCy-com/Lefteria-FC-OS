using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203060000_TrainingHubAcademyLegacyCutover")]
public sealed class TrainingHubAcademyLegacyCutover : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(CreateAuthority);
        migrationBuilder.Sql(LegacyQuizStart.Replace("@@FENCE_START@@", LegacyStartFence, StringComparison.Ordinal));
        migrationBuilder.Sql(LegacyLessonStart.Replace("@@FENCE_START@@", LegacyStartFence, StringComparison.Ordinal));
        migrationBuilder.Sql(LegacyQuizRead.Replace("@@FENCE_QUIZ@@", LegacyQuizFence, StringComparison.Ordinal));
        migrationBuilder.Sql(LegacyLessonWorker.Replace("@@RESERVATION@@", LegacyWorkerFence, StringComparison.Ordinal));
        migrationBuilder.Sql(LearnerUnit.Replace("@@LEGACY_GATE@@", CutoverGate, StringComparison.Ordinal)
            .Replace("@@CUTOVER_WRITE@@", WriteCutover, StringComparison.Ordinal));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(ProtectHistory);
        migrationBuilder.Sql(LearnerUnit.Replace("@@LEGACY_GATE@@", PriorHold, StringComparison.Ordinal)
            .Replace("@@CUTOVER_WRITE@@", "", StringComparison.Ordinal));
        migrationBuilder.Sql(LegacyQuizStart.Replace("@@FENCE_START@@", "", StringComparison.Ordinal));
        migrationBuilder.Sql(LegacyLessonStart.Replace("@@FENCE_START@@", "", StringComparison.Ordinal));
        migrationBuilder.Sql(LegacyQuizRead.Replace("@@FENCE_QUIZ@@", "", StringComparison.Ordinal));
        migrationBuilder.Sql(LegacyLessonWorker.Replace("@@RESERVATION@@", "", StringComparison.Ordinal));
        migrationBuilder.Sql(DropAuthority);
    }

    private const string CreateAuthority = """
      CREATE TABLE hub.training_academy_legacy_cutovers (
        learner_id uuid PRIMARY KEY REFERENCES hub.training_legacy_links(learner_id) ON DELETE RESTRICT,
        assignment_id uuid NOT NULL UNIQUE,
        unit_version_id uuid NOT NULL,
        source_identity_id uuid NOT NULL UNIQUE,
        source_fingerprint text NOT NULL,
        FOREIGN KEY(assignment_id,unit_version_id)
          REFERENCES hub.training_learner_units(id,unit_version_id) ON DELETE RESTRICT,
        FOREIGN KEY(source_identity_id,source_fingerprint)
          REFERENCES hub.training_legacy_reviews(source_identity_id,source_fingerprint) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_academy_legacy_cutovers ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_legacy_cutovers FROM PUBLIC;
      CREATE TRIGGER training_academy_legacy_cutover_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_legacy_cutovers FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Used only by the already-authorized, per-learner locked delivery
      -- function. No public/runtime grant and no write to either legacy clock.
      CREATE FUNCTION hub.training_academy_legacy_start(_learner uuid,_identity uuid)
      RETURNS TABLE(next_unit integer,source_fingerprint text)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $bridge$
      DECLARE v_link hub.training_legacy_links%ROWTYPE;v_player text;v_source jsonb;
        v_count integer;v_last integer;v_first integer;v_due timestamptz;
      BEGIN
        SELECT l.* INTO v_link FROM hub.training_legacy_links l
          WHERE l.learner_id=_learner AND l.source_identity_id=_identity;
        IF NOT FOUND THEN RETURN; END IF;
        SELECT l.academy_player_id INTO v_player FROM hub.training_learners l
          WHERE l.id=_learner AND l.kind='academy_player' AND l.organization_id='lefteria_fc_academy';
        IF NOT FOUND THEN RETURN; END IF;
        v_source:=hub.training_legacy_snapshot(_identity,'player');
        IF (v_source->>'has_history')::boolean IS DISTINCT FROM true THEN RETURN; END IF;
        PERFORM 1 FROM hub.training_legacy_reviews r
          JOIN identity.admin_accounts a ON a.id=r.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=r.organization_id
          WHERE r.source_identity_id=_identity AND r.source_role='player'
            AND r.organization_id='lefteria_fc_academy' AND r.academy_player_id=v_player
            AND r.source_fingerprint=v_source->>'fingerprint' AND r.reviewed_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RETURN; END IF;
        v_due:=greatest(v_link.next_unit_not_before,(v_source->>'lesson_next_due_at')::timestamptz,
          (v_source->>'quiz_next_due_at')::timestamptz);
        IF v_due>clock_timestamp() THEN RETURN; END IF;
        -- Never replace an already available legacy quiz with the new D4 gate.
        -- Its week must have been completed in the old authorized grader.
        IF v_link.legacy_quiz_id IS NOT NULL AND NOT EXISTS(
          SELECT 1 FROM hub.player_quizzes old_quiz
          JOIN hub.player_quizzes graded ON graded.organization_id=old_quiz.organization_id
            AND graded.week_number=old_quiz.week_number
          JOIN hub.player_quiz_attempts a ON a.quiz_id=graded.id
            AND a.organization_id=graded.organization_id AND a.identity_id=_identity
          WHERE old_quiz.id=v_link.legacy_quiz_id AND old_quiz.organization_id='lefteria_fc_academy')
        THEN RETURN; END IF;
        SELECT count(DISTINCT q.week_number)::integer,min(q.week_number),max(q.week_number)
          INTO v_count,v_first,v_last
          FROM hub.player_quiz_attempts a JOIN hub.player_quizzes q
            ON q.id=a.quiz_id AND q.organization_id=a.organization_id
          WHERE a.identity_id=_identity AND a.organization_id='lefteria_fc_academy';
        -- An inconsistent import must be reconciled, not guessed over.
        IF v_count>=520 OR (v_count>0 AND (v_first<>1 OR v_last<>v_count)) THEN RETURN; END IF;
        RETURN QUERY SELECT v_count+1,v_source->>'fingerprint';
      END $bridge$;
      REVOKE ALL ON FUNCTION hub.training_academy_legacy_start(uuid,uuid) FROM PUBLIC;
""";

    private const string ProtectHistory = """
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers)
          THEN RAISE EXCEPTION 'training_legacy_cutover_requires_forward_recovery'; END IF;
      END $protect$;
""";

    private const string DropAuthority = """
      DROP FUNCTION hub.training_academy_legacy_start(uuid,uuid);
      DROP TABLE hub.training_academy_legacy_cutovers;
""";

    private const string PriorHold = """
        -- Do not start a parallel weekly clock on top of a legacy track.
        -- Even a reviewed link waits for explicit transition implementation.
        v_legacy:=hub.training_legacy_snapshot(_identity,_role);
        IF (v_legacy->>'has_history')::boolean IS DISTINCT FROM false
          OR EXISTS(SELECT 1 FROM hub.training_legacy_links l WHERE l.learner_id=v_learner)
        THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
""";

    private const string CutoverGate = """
        IF _role='player' THEN
          -- A legacy clock cannot be created between this snapshot and cutover.
          PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||_identity::text,0));
        END IF;
        v_legacy:=hub.training_legacy_snapshot(_identity,_role);
        IF (v_legacy->>'has_history')::boolean IS DISTINCT FROM false
          OR EXISTS(SELECT 1 FROM hub.training_legacy_links l WHERE l.learner_id=v_learner)
        THEN
          IF _role<>'player' THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
          IF EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers c WHERE c.learner_id=v_learner) THEN
            IF NOT EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers c
              WHERE c.learner_id=v_learner AND c.source_identity_id=_identity)
            THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
          ELSE
            -- Do not change the path of a learner who already has a current
            -- assignment and has subsequently started an unrelated old track.
            IF EXISTS(SELECT 1 FROM hub.training_learner_units u WHERE u.learner_id=v_learner)
            THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
            SELECT c.next_unit,c.source_fingerprint INTO v_first_unit,v_cutover_fingerprint
              FROM hub.training_academy_legacy_start(v_learner,_identity) c;
            IF NOT FOUND THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
          END IF;
        END IF;
""";

    private const string WriteCutover = """
          IF v_cutover_fingerprint IS NOT NULL THEN
            INSERT INTO hub.training_academy_legacy_cutovers(learner_id,assignment_id,unit_version_id,
              source_identity_id,source_fingerprint)
            VALUES(v_learner,v_assigned.id,v_unit.id,_identity,v_cutover_fingerprint);
            -- Preserve due/start dates and prior inbox records, but stop the
            -- migrated Academy player's parallel legacy notification clock.
            UPDATE hub.learning_schedules SET enabled=false WHERE identity_id=_identity
              AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player' AND enabled;
          END IF;
""";

    private const string LearnerUnit = """
      CREATE OR REPLACE FUNCTION hub.training_learner_unit(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $learner$
      DECLARE v_enrollment jsonb;v_learner uuid;v_policy integer;v_band text;v_position text;
        v_assigned hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;
        v_lesson hub.training_lesson_band_events%ROWTYPE;v_candidate uuid;v_now timestamptz;
        v_completed timestamptz;v_title text;v_body text;v_legacy jsonb;
        v_assessed hub.training_unit_assessments%ROWTYPE;
        v_first_unit integer:=1;v_cutover_fingerprint text;
      BEGIN
        IF _operation IS NULL OR _operation NOT IN ('read','release','complete')
          OR (_operation='release' AND (_locale IS NULL OR _locale NOT IN ('el','en')))
          OR (_operation<>'release' AND _locale IS NOT NULL)
          OR (_operation='complete' AND (_assignment IS NULL OR _expected_version IS NULL))
          OR (_operation<>'complete' AND (_assignment IS NOT NULL OR _expected_version IS NOT NULL))
        THEN RAISE EXCEPTION 'training_assignment_invalid' USING ERRCODE='22023'; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        -- Recheck after waiting for a competing write.
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_enrollment->>'learner_id')::uuid IS DISTINCT FROM v_learner
          THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        IF (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RETURN jsonb_build_object('status','classification_review_required'); END IF;
@@LEGACY_GATE@@
        v_policy:=(v_enrollment->>'policy_version')::integer;
        v_band:=v_enrollment->>'age_band';v_position:=v_enrollment->>'verified_position';
        SELECT * INTO v_assigned FROM hub.training_learner_units
          WHERE learner_id=v_learner ORDER BY unit_number DESC LIMIT 1;
        IF FOUND THEN
          SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_assigned.unit_version_id;
          IF _operation='release' AND _locale<>v_unit.locale
            THEN RAISE EXCEPTION 'training_assignment_locale_conflict' USING ERRCODE='40001'; END IF;
          IF _operation='complete' AND (_assignment<>v_assigned.id OR _expected_version<>v_unit.id)
            THEN RAISE EXCEPTION 'training_assignment_stale' USING ERRCODE='40001'; END IF;
        ELSE
          IF _operation='complete' THEN RAISE EXCEPTION 'training_assignment_stale' USING ERRCODE='40001'; END IF;
          IF _operation='read' THEN RETURN jsonb_build_object('status','not_released'); END IF;
          -- For a new track this is always Unit 1. A reviewed Academy legacy
          -- transfer can start at the first unassessed week, never skip it.
          PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_policy||':'||v_band||':'||_locale||':'||v_position||':'||v_first_unit,0));
          v_candidate:=hub.current_training_unit_version(v_policy,v_band,_locale,v_position,v_first_unit);
          IF v_candidate IS NULL THEN RETURN jsonb_build_object('status','no_approved_unit'); END IF;
          SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_candidate;
        END IF;
        IF v_unit.policy_version<>v_policy OR v_unit.age_band<>v_band OR v_unit.position<>v_position
          THEN RETURN jsonb_build_object('status','classification_review_required'); END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_policy||':'||v_band||':'||v_unit.locale||':'||v_position||':'||v_unit.unit_number,0));
        -- Lock the parent source first, then recheck the current decision.
        -- Withdrawal and source replacement stop delivery without deleting evidence.
        PERFORM 1 FROM hub.content WHERE id=v_unit.lesson_content_id FOR SHARE;
        IF hub.current_training_unit_version(v_policy,v_band,v_unit.locale,v_position,v_unit.unit_number)
          IS DISTINCT FROM v_unit.id
          THEN RETURN jsonb_build_object('status','unit_review_required'); END IF;
        SELECT * INTO STRICT v_lesson FROM hub.training_lesson_band_events
          WHERE content_id=v_unit.lesson_content_id AND policy_version=v_policy AND age_band=v_band
            AND locale=v_unit.locale AND decision_version=v_unit.lesson_decision_version;
        SELECT c.title,r.body_text INTO STRICT v_title,v_body FROM hub.content c
          JOIN hub.revisions r ON r.content_id=c.id AND r.id=v_lesson.revision_id
          WHERE c.id=v_lesson.content_id AND c.version=v_lesson.content_version FOR SHARE OF c,r;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        IF v_assigned.id IS NULL THEN
          INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
            VALUES(v_learner,v_unit.id,v_first_unit,v_now) RETURNING * INTO v_assigned;
@@CUTOVER_WRITE@@
        END IF;
        IF _operation='complete' THEN
          INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
            VALUES(v_assigned.id,v_unit.id,v_now) ON CONFLICT(assignment_id) DO NOTHING;
        END IF;
        SELECT completed_at INTO v_completed FROM hub.training_unit_lesson_completions
          WHERE assignment_id=v_assigned.id AND unit_version_id=v_unit.id;
        SELECT * INTO v_assessed FROM hub.training_unit_assessments WHERE assignment_id=v_assigned.id;
        RETURN jsonb_build_object('status','released','assignment_id',v_assigned.id,
          'unit_version_id',v_unit.id,'unit_number',v_assigned.unit_number,'released_at',v_assigned.released_at,
          'locale',v_unit.locale,'objective',v_unit.objective,'estimated_minutes',v_unit.estimated_minutes,
          'lesson',jsonb_build_object('title',v_title,'body',v_body,'revision_id',v_lesson.revision_id),
          'lesson_completed_at',v_completed,'assessment',CASE WHEN v_assessed.assignment_id IS NULL THEN NULL
            ELSE jsonb_build_object('score',v_assessed.score,'total',v_assessed.total,'submitted_at',v_assessed.submitted_at) END,
          'clock',hub.training_unit_clock(v_assigned.released_at,v_completed,v_assessed.submitted_at,v_now));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501';
      END $learner$;
""";

    private const string LegacyStartFence = """
            IF _owner='lefteria_fc_academy' AND _role='player' THEN
              PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||_identity::text,0));
              IF EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE source_identity_id=_identity)
                THEN RAISE EXCEPTION 'academy_learning_has_transferred' USING ERRCODE='42501'; END IF;
            END IF;
""";

    private const string LegacyQuizFence = """
            -- The legacy grader uses this reader under its track row lock.
            -- After cutover no old future quiz can bypass the new clock.
            IF _owner='lefteria_fc_academy' AND _role='player' AND EXISTS(
              SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE source_identity_id=_identity)
            THEN RETURN jsonb_build_object('organization_id',_owner,'started',v_started IS NOT NULL,'quiz',NULL); END IF;
""";

    private const string LegacyQuizStart = """
          CREATE OR REPLACE FUNCTION hub.start_mobile_player_quiz_track(
            _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp
          AS $quiz_start$
          DECLARE v_started timestamptz;
          BEGIN
            PERFORM hub.assert_current_quiz_player(
              _identity,_phone,_role,_expires,_owner);
@@FENCE_START@@
            INSERT INTO hub.player_quiz_tracks(identity_id,organization_id)
              VALUES(_identity,_owner) ON CONFLICT DO NOTHING;
            SELECT started_at INTO v_started FROM hub.player_quiz_tracks
              WHERE identity_id=_identity AND organization_id=_owner;
            RETURN jsonb_build_object('organization_id',_owner,
              'started_at',v_started);
          END $quiz_start$;
""";

    private const string LegacyLessonStart = """
          CREATE OR REPLACE FUNCTION hub.start_mobile_lesson_schedule(
            _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $schedule_start$
          DECLARE v_lesson jsonb; v_started timestamptz; v_due timestamptz;
          BEGIN
            -- Performs current identity, roster/guardian and organization
            -- authorization before creating a schedule. No role from client.
            v_lesson:=hub.current_mobile_education_lesson(
              _identity,_phone,_role,_expires,_owner);
            IF _role NOT IN ('parent','player') THEN
              RAISE EXCEPTION 'invalid_learning_role' USING ERRCODE='42501';
            END IF;
@@FENCE_START@@
            INSERT INTO hub.learning_schedules(
              identity_id,organization_id,viewer_role,audience)
              VALUES(_identity,_owner,_role,_role)
              ON CONFLICT DO NOTHING;
            SELECT started_at,next_due_at INTO v_started,v_due
              FROM hub.learning_schedules WHERE identity_id=_identity
                AND organization_id=_owner AND viewer_role=_role
                AND audience=_role AND enabled;
            IF NOT FOUND THEN
              RAISE EXCEPTION 'schedule_disabled' USING ERRCODE='42501';
            END IF;
            RETURN jsonb_build_object('organization_id',_owner,
              'audience',_role,'started_at',v_started,'next_due_at',v_due,
              'cadence_days',7);
          END $schedule_start$;
""";

    private const string LegacyQuizRead = """
          CREATE OR REPLACE FUNCTION hub.read_mobile_player_weekly_quiz(
            _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp
          AS $quiz_read$
          DECLARE v_started timestamptz; v_quiz jsonb; v_position text;
          BEGIN
            v_position:=hub.assert_current_quiz_player(
              _identity,_phone,_role,_expires,_owner);
            SELECT started_at INTO v_started FROM hub.player_quiz_tracks
              WHERE identity_id=_identity AND organization_id=_owner;
@@FENCE_QUIZ@@
            IF v_started IS NULL THEN
              RETURN jsonb_build_object('organization_id',_owner,
                'started',false,'quiz',NULL);
            END IF;
            SELECT jsonb_build_object(
                'id',q.id,'title',q.title,'topic',q.topic,
                'position',q.position,'week_number',q.week_number,
                'questions',(
                  SELECT jsonb_agg(jsonb_build_object(
                    'id',qq.id,'sequence',qq.sequence,'prompt',qq.prompt,
                    'choices',qq.choices) ORDER BY qq.sequence)
                  FROM hub.player_quiz_questions qq WHERE qq.quiz_id=q.id))
              INTO v_quiz
              FROM hub.player_quizzes q
              WHERE q.organization_id=_owner AND q.status='published'
                AND q.reviewed_by IS NOT NULL AND q.reviewed_at IS NOT NULL
                AND q.published_at IS NOT NULL AND q.published_at<=clock_timestamp()
                AND (q.position=v_position OR
                     (q.position='all' AND NOT EXISTS (
                       SELECT 1 FROM hub.player_quizzes specialized
                       WHERE specialized.organization_id=_owner
                         AND specialized.week_number=q.week_number
                         AND specialized.position=v_position
                         AND specialized.status='published'
                         AND specialized.reviewed_by IS NOT NULL
                         AND specialized.reviewed_at IS NOT NULL
                         AND specialized.published_at<=clock_timestamp()
                         AND (SELECT count(*) FROM hub.player_quiz_questions sq
                              WHERE sq.quiz_id=specialized.id) BETWEEN 3 AND 20
                     )))
                -- No player can skip an unpublished or withdrawn Week 1.
                -- Completion count, not public release dates or other players,
                -- determines the exact next curriculum step.
                AND q.week_number=1+(
                  SELECT count(DISTINCT completed.week_number)::integer
                  FROM hub.player_quiz_attempts a
                  JOIN hub.player_quizzes completed ON completed.id=a.quiz_id
                  WHERE a.identity_id=_identity AND a.organization_id=_owner
                    AND completed.organization_id=_owner)
                -- Only this learner's own weekly clock unlocks the next step.
                AND q.week_number<=1+floor(extract(epoch from
                  (clock_timestamp()-v_started))/604800)::integer
                AND (SELECT count(*) FROM hub.player_quiz_questions qq
                     WHERE qq.quiz_id=q.id) BETWEEN 3 AND 20
                -- One private graded quiz per curriculum week, even if a
                -- manager later publishes a new position-specific variant.
                AND NOT EXISTS(
                  SELECT 1 FROM hub.player_quiz_attempts a
                  JOIN hub.player_quizzes completed ON completed.id=a.quiz_id
                  WHERE a.identity_id=_identity AND a.organization_id=_owner
                    AND completed.organization_id=_owner
                    AND completed.week_number=q.week_number)
              ORDER BY q.week_number ASC,q.published_at ASC,q.id ASC
              LIMIT 1;
            RETURN jsonb_build_object('organization_id',_owner,
              'started',true,'quiz',v_quiz);
          END $quiz_read$;
""";

    private const string LegacyWorkerFence = """
                -- The link is created only by the learner's explicit Start
                -- after exact source review. It reserves the prior dates while
                -- grandfathered grading and any fresh review finish.
                AND NOT (s.organization_id='lefteria_fc_academy'
                  AND s.viewer_role='player' AND s.audience='player'
                  AND EXISTS(SELECT 1 FROM hub.training_delivery_release gate
                    JOIN identity.admin_accounts reviewer ON reviewer.id=gate.approved_by
                    JOIN identity.admin_organization_grants grant_row ON grant_row.admin_account_id=reviewer.id
                      AND grant_row.organization_id='lefteria_fc_academy'
                    WHERE gate.singleton AND gate.enabled AND gate.approved_at<=v_now
                      AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending)
                  AND EXISTS(
                    SELECT 1 FROM hub.training_legacy_links l
                    JOIN hub.training_legacy_reviews r ON r.source_identity_id=l.source_identity_id
                      AND r.source_fingerprint=l.source_fingerprint
                    WHERE l.source_identity_id=s.identity_id AND r.organization_id=s.organization_id
                      AND r.source_role='player'))
""";

    private const string LegacyLessonWorker = """
          CREATE OR REPLACE FUNCTION hub.process_due_mobile_lesson_schedules(_limit integer)
          RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $schedule_work$
          DECLARE item record; v_phone text; v_page jsonb; v_next jsonb;
            processed integer:=0; v_now timestamptz:=clock_timestamp();
          BEGIN
            IF _limit NOT BETWEEN 1 AND 50 THEN
              RAISE EXCEPTION 'invalid_schedule_batch' USING ERRCODE='22023';
            END IF;
            FOR item IN
              SELECT s.* FROM hub.learning_schedules s
              WHERE s.enabled AND s.next_due_at<=v_now AND s.cycle<5200
@@RESERVATION@@
              ORDER BY s.next_due_at,s.identity_id
              LIMIT _limit FOR UPDATE SKIP LOCKED
            LOOP
              SELECT i.normalized_phone INTO v_phone
                FROM identity.mobile_identities i
                WHERE i.id=item.identity_id AND i.role=item.viewer_role
                  AND i.is_active;
              IF v_phone IS NULL THEN
                UPDATE hub.learning_schedules SET enabled=false
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
                CONTINUE;
              END IF;
              BEGIN
                v_page:=hub.current_mobile_education_lesson(
                  item.identity_id,v_phone,item.viewer_role,
                  v_now+interval '1 minute',item.organization_id);
                v_next:=v_page->'next';
              EXCEPTION WHEN insufficient_privilege THEN
                -- Roster, guardian delegation, or role was revoked.
                UPDATE hub.learning_schedules SET enabled=false
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
                CONTINUE;
              END;
              IF v_next IS NOT NULL AND v_next<>'null'::jsonb THEN
                INSERT INTO hub.learning_delivery_inbox(
                  id,identity_id,organization_id,viewer_role,audience,
                  cycle,content_id,revision_id)
                VALUES(gen_random_uuid(),item.identity_id,item.organization_id,
                  item.viewer_role,item.audience,item.cycle+1,
                  (v_next->>'id')::uuid,(v_next->>'revision_id')::uuid)
                ON CONFLICT DO NOTHING;
                UPDATE hub.learning_schedules
                  SET cycle=cycle+1,
                    next_due_at=greatest(next_due_at+interval '7 days',
                      v_now+interval '7 days')
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
                processed:=processed+1;
              ELSE
                -- No newly approved eligible lesson; check again tomorrow,
                -- not once per process restart and never skip lessons.
                UPDATE hub.learning_schedules
                  SET next_due_at=v_now+interval '1 day'
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
              END IF;
            END LOOP;
            RETURN processed;
          END $schedule_work$;
""";
}
