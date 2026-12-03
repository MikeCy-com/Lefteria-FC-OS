using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203070000_TrainingHubFanLegacyCutover")]
public sealed class TrainingHubFanLegacyCutover : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(CreateAuthority);
        migrationBuilder.Sql(FanScheduleStart.Replace("@@FAN_START@@", FanScheduleFence, StringComparison.Ordinal));
        migrationBuilder.Sql(FanScheduleWorker.Replace("@@FAN_RESERVE@@", FanWorkerFence, StringComparison.Ordinal));
        migrationBuilder.Sql(DeliverySql(true));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(ProtectHistory);
        migrationBuilder.Sql(DeliverySql(false));
        migrationBuilder.Sql(FanScheduleStart.Replace("@@FAN_START@@", "", StringComparison.Ordinal));
        migrationBuilder.Sql(FanScheduleWorker.Replace("@@FAN_RESERVE@@", "", StringComparison.Ordinal));
        migrationBuilder.Sql(DropAuthority);
    }

    internal static string DeliverySql(bool migrate) => LearnerUnit
        .Replace("@@FAN_LOCK@@", migrate ? FanLock : "", StringComparison.Ordinal)
        .Replace("@@FAN_GATE@@", migrate ? FanAndAcademyGate : PriorAcademyGate, StringComparison.Ordinal)
        .Replace("@@FAN_WRITE@@", migrate ? FanAndAcademyWrite : PriorAcademyWrite, StringComparison.Ordinal);

    private const string CreateAuthority = """
      CREATE TABLE hub.training_fan_legacy_cutovers (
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
      ALTER TABLE hub.training_fan_legacy_cutovers ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_fan_legacy_cutovers FROM PUBLIC;
      CREATE TRIGGER training_fan_legacy_cutover_immutable BEFORE UPDATE OR DELETE
        ON hub.training_fan_legacy_cutovers FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- The old Fan journey had lessons but no assessed quiz. Keep old evidence
      -- in its original tables; never infer a grade or skip an assessed week.
      CREATE FUNCTION hub.training_fan_legacy_start(_learner uuid,_identity uuid)
      RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $bridge$
      DECLARE v_due timestamptz;v_source jsonb;v_fingerprint text;
      BEGIN
        SELECT l.next_unit_not_before INTO v_due
        FROM hub.training_legacy_links l JOIN hub.training_learners fan_learner ON fan_learner.id=l.learner_id
        WHERE l.learner_id=_learner AND l.source_identity_id=_identity AND l.legacy_quiz_id IS NULL
          AND fan_learner.kind='fan_player' AND fan_learner.fan_identity_id=_identity
          AND fan_learner.organization_id='lefteria_fc_academy';
        IF NOT FOUND THEN RETURN NULL; END IF;
        v_source:=hub.training_legacy_snapshot(_identity,'fan');
        IF (v_source->>'has_history')::boolean IS DISTINCT FROM true
          OR greatest(v_due,(v_source->>'lesson_next_due_at')::timestamptz)>clock_timestamp()
        THEN RETURN NULL; END IF;
        v_fingerprint:=v_source->>'fingerprint';
        PERFORM 1 FROM hub.training_legacy_reviews r
          JOIN identity.admin_accounts a ON a.id=r.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=r.organization_id
          WHERE r.source_identity_id=_identity AND r.source_role='fan' AND r.academy_player_id IS NULL
            AND r.organization_id='lefteria_fc_academy' AND r.source_fingerprint=v_fingerprint
            AND r.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RETURN NULL; END IF;
        RETURN v_fingerprint;
      END $bridge$;
      REVOKE ALL ON FUNCTION hub.training_fan_legacy_start(uuid,uuid) FROM PUBLIC;
""";

    private const string ProtectHistory = """
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_fan_legacy_cutovers)
          THEN RAISE EXCEPTION 'training_fan_cutover_requires_forward_recovery'; END IF;
      END $protect$;
""";

    private const string DropAuthority = """
      DROP FUNCTION hub.training_fan_legacy_start(uuid,uuid);
      DROP TABLE hub.training_fan_legacy_cutovers;
""";

    private const string FanLock = """
        IF _role='fan' THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('training-fan-legacy-source:'||_identity::text,0));
          BEGIN
            -- Old completion locks the identity for update; the old worker
            -- locks its schedule before checking payment. Do not wait on
            -- either row while holding the current entitlement locks.
            PERFORM 1 FROM identity.mobile_identities WHERE id=_identity AND role='fan' AND is_active
              FOR SHARE NOWAIT;
            IF NOT FOUND THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
            PERFORM 1 FROM hub.fan_lesson_schedules WHERE identity_id=_identity
              AND organization_id='lefteria_fc_academy' AND audience='player' FOR SHARE NOWAIT;
          EXCEPTION WHEN lock_not_available THEN
            RETURN jsonb_build_object('status','legacy_transition_required');
          END;
        END IF;
""";

    private const string PriorAcademyGate = """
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

    private const string FanAndAcademyGate = """
          IF _role='fan' THEN
            IF EXISTS(SELECT 1 FROM hub.training_fan_legacy_cutovers c WHERE c.learner_id=v_learner) THEN
              IF NOT EXISTS(SELECT 1 FROM hub.training_fan_legacy_cutovers c
                WHERE c.learner_id=v_learner AND c.source_identity_id=_identity)
              THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
            ELSE
              IF EXISTS(SELECT 1 FROM hub.training_learner_units u WHERE u.learner_id=v_learner)
                THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
              v_cutover_fingerprint:=hub.training_fan_legacy_start(v_learner,_identity);
              IF v_cutover_fingerprint IS NULL THEN RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
            END IF;
          ELSIF _role='player' THEN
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
          ELSE RETURN jsonb_build_object('status','legacy_transition_required'); END IF;
        END IF;
""";

    private const string PriorAcademyWrite = """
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

    private const string FanAndAcademyWrite = """
          IF v_cutover_fingerprint IS NOT NULL AND _role='fan' THEN
            INSERT INTO hub.training_fan_legacy_cutovers(learner_id,assignment_id,unit_version_id,
              source_identity_id,source_fingerprint)
            VALUES(v_learner,v_assigned.id,v_unit.id,_identity,v_cutover_fingerprint);
            UPDATE hub.fan_lesson_schedules SET enabled=false WHERE identity_id=_identity
              AND organization_id='lefteria_fc_academy' AND audience='player' AND enabled;
          ELSIF v_cutover_fingerprint IS NOT NULL THEN
            INSERT INTO hub.training_academy_legacy_cutovers(learner_id,assignment_id,unit_version_id,
              source_identity_id,source_fingerprint)
            VALUES(v_learner,v_assigned.id,v_unit.id,_identity,v_cutover_fingerprint);
            -- Preserve due/start dates and prior inbox records, but stop the
            -- migrated Academy player's parallel legacy notification clock.
            UPDATE hub.learning_schedules SET enabled=false WHERE identity_id=_identity
              AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player' AND enabled;
          END IF;
""";

    private const string FanScheduleFence = """
            IF _owner='lefteria_fc_academy' AND _role='fan' AND _audience='player' THEN
              PERFORM pg_advisory_xact_lock(hashtextextended('training-fan-legacy-source:'||_identity::text,0));
              IF EXISTS(SELECT 1 FROM hub.training_fan_legacy_cutovers WHERE source_identity_id=_identity)
                THEN RAISE EXCEPTION 'fan_learning_has_transferred' USING ERRCODE='42501'; END IF;
            END IF;
""";

    private const string FanWorkerFence = """
                AND NOT (s.organization_id='lefteria_fc_academy' AND s.audience='player'
                  AND EXISTS(SELECT 1 FROM hub.training_delivery_release gate
                    JOIN identity.admin_accounts reviewer ON reviewer.id=gate.approved_by
                    JOIN identity.admin_organization_grants grant_row ON grant_row.admin_account_id=reviewer.id
                      AND grant_row.organization_id='lefteria_fc_academy'
                    WHERE gate.singleton AND gate.enabled AND gate.approved_at<=v_now
                      AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending)
                  AND EXISTS(SELECT 1 FROM hub.training_legacy_links l
                    JOIN hub.training_legacy_reviews r ON r.source_identity_id=l.source_identity_id
                      AND r.source_fingerprint=l.source_fingerprint
                    JOIN hub.training_enrollments e ON e.learner_id=l.learner_id
                    JOIN hub.training_age_policies policy ON policy.version=e.policy_version
                    JOIN hub.training_fan_age_reviews age ON age.fan_identity_id=s.identity_id
                      AND age.policy_version=policy.version AND age.age_band=e.age_band
                    JOIN identity.admin_accounts reviewer ON reviewer.id=policy.reviewed_by
                    JOIN identity.admin_organization_grants grant_row ON grant_row.admin_account_id=reviewer.id
                      AND grant_row.organization_id=s.organization_id
                    JOIN identity.admin_accounts age_reviewer ON age_reviewer.id=age.reviewed_by
                    JOIN identity.admin_organization_grants age_grant ON age_grant.admin_account_id=age_reviewer.id
                      AND age_grant.organization_id=s.organization_id
                    WHERE l.source_identity_id=s.identity_id AND r.organization_id=s.organization_id
                      AND r.source_role='fan' AND e.position='all'
                      AND policy.enabled AND policy.fan_enrollment_enabled AND policy.reviewed_at<=v_now
                      AND (v_now AT TIME ZONE 'Asia/Nicosia')::date BETWEEN policy.season_start AND policy.season_end
                      AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending
                      AND age_reviewer.is_active AND age_reviewer.role='super_admin' AND NOT age_reviewer.invite_pending
                      AND age.reviewed_at<=v_now AND age.valid_until>v_now AND age.revoked_at IS NULL
                      AND EXISTS(SELECT 1 FROM hub.training_age_policy_bands band WHERE band.policy_version=policy.version AND band.age_band=age.age_band)
                      AND (SELECT count(*) FROM hub.training_age_policy_bands band WHERE band.policy_version=policy.version)=13
                      AND EXISTS(SELECT 1 FROM hub.training_fan_review_events evidence
                        WHERE evidence.fan_identity_id=age.fan_identity_id AND evidence.policy_version=age.policy_version
                          AND evidence.event_type='verified' AND evidence.actor_id=age.reviewed_by
                          AND evidence.evidence_reference=age.evidence_reference)
                      AND NOT EXISTS(SELECT 1 FROM hub.training_fan_review_events evidence
                        WHERE evidence.fan_identity_id=age.fan_identity_id AND evidence.policy_version=age.policy_version
                          AND evidence.event_type='revoked'))
                  AND EXISTS(SELECT 1 FROM hub.fan_subscriptions sub
                    JOIN hub.fan_checkout_links checkout ON checkout.subscription_id=sub.id
                    JOIN finance.payment_requests payment ON payment.id=checkout.payment_request_id
                    WHERE sub.subscriber_identity_id=s.identity_id AND sub.organization_id=s.organization_id
                      AND sub.status='active' AND sub.cancelled_at IS NULL AND sub.verified_at IS NOT NULL
                      AND sub.expires_at>v_now AND sub.provider='payabl' AND sub.audience_player
                      AND checkout.track IN ('player','both') AND payment.actor_id=s.identity_id
                      AND payment.organization_id=s.organization_id AND payment.status='paid'
                      AND payment.captured_transaction_id IS NOT NULL AND payment.captured_transaction_id=sub.provider_reference
                      AND payment.currency='EUR' AND payment.purpose='fan_hub_'||checkout.track
                      AND payment.amount_cents BETWEEN 100 AND 1000000
                      AND NOT EXISTS(SELECT 1 FROM finance.payment_notifications notice WHERE notice.request_id=payment.id
                        AND notice.event_type IN ('refund','reversal') AND notice.error_code=0)))
""";

    private const string FanScheduleStart = """
          CREATE OR REPLACE FUNCTION hub.start_mobile_fan_lesson_schedule(
            _identity uuid,_phone text,_role text,_expires timestamptz,
            _owner text,_audience text
          ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $fan_schedule_start$
          DECLARE v_check jsonb; v_started timestamptz; v_due timestamptz;
          BEGIN
            -- The first request is possible only with current paid access.
            v_check:=hub.current_mobile_fan_lesson(
              _identity,_phone,_role,_expires,_owner,_audience);
@@FAN_START@@
            INSERT INTO hub.fan_lesson_schedules(
              identity_id,organization_id,audience)
              VALUES(_identity,_owner,_audience) ON CONFLICT DO NOTHING;
            SELECT started_at,next_due_at INTO v_started,v_due
              FROM hub.fan_lesson_schedules
              WHERE identity_id=_identity AND organization_id=_owner
                AND audience=_audience AND enabled;
            IF NOT FOUND THEN
              RAISE EXCEPTION 'fan_schedule_disabled' USING ERRCODE='42501';
            END IF;
            RETURN jsonb_build_object('organization_id',_owner,
              'audience',_audience,'started_at',v_started,'next_due_at',v_due,
              'cadence_days',7);
          END $fan_schedule_start$;
""";

    private const string FanScheduleWorker = """
          CREATE OR REPLACE FUNCTION hub.process_due_fan_lesson_schedules(_limit integer)
          RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $fan_schedule_work$
          DECLARE v_schedule record; v_phone text; v_page jsonb; v_next jsonb;
            v_processed integer:=0; v_now timestamptz:=clock_timestamp();
          BEGIN
            IF _limit NOT BETWEEN 1 AND 50 THEN
              RAISE EXCEPTION 'invalid_fan_delivery_batch' USING ERRCODE='22023';
            END IF;
            FOR v_schedule IN
              SELECT s.* FROM hub.fan_lesson_schedules s
              WHERE s.enabled AND s.next_due_at<=v_now AND s.cycle<5200
@@FAN_RESERVE@@
              ORDER BY s.next_due_at,s.identity_id,s.audience
              LIMIT _limit FOR UPDATE SKIP LOCKED
            LOOP
              SELECT i.normalized_phone INTO v_phone
                FROM identity.mobile_identities i
                WHERE i.id=v_schedule.identity_id AND i.role='fan' AND i.is_active;
              IF v_phone IS NULL THEN
                UPDATE hub.fan_lesson_schedules SET enabled=false
                  WHERE identity_id=v_schedule.identity_id
                    AND organization_id=v_schedule.organization_id
                    AND audience=v_schedule.audience;
                CONTINUE;
              END IF;
              BEGIN
                v_page:=hub.current_mobile_fan_lesson(
                  v_schedule.identity_id,v_phone,'fan',v_now+interval '1 minute',
                  v_schedule.organization_id,v_schedule.audience);
                v_next:=v_page->'next';
              EXCEPTION WHEN insufficient_privilege THEN
                -- Subscription may expire or be withdrawn. Keep schedule
                -- for possible renewal, but do not send unauthorized reminders.
                UPDATE hub.fan_lesson_schedules
                  SET next_due_at=v_now+interval '1 day'
                  WHERE identity_id=v_schedule.identity_id
                    AND organization_id=v_schedule.organization_id
                    AND audience=v_schedule.audience;
                CONTINUE;
              END;
              IF v_next IS NULL OR v_next='null'::jsonb THEN
                UPDATE hub.fan_lesson_schedules
                  SET next_due_at=v_now+interval '1 day'
                  WHERE identity_id=v_schedule.identity_id
                    AND organization_id=v_schedule.organization_id
                    AND audience=v_schedule.audience;
                CONTINUE;
              END IF;
              INSERT INTO hub.fan_lesson_delivery_inbox(
                id,identity_id,organization_id,audience,cycle,content_id,revision_id)
              VALUES(gen_random_uuid(),v_schedule.identity_id,
                v_schedule.organization_id,v_schedule.audience,v_schedule.cycle+1,
                (v_next->>'id')::uuid,(v_next->>'revision_id')::uuid)
              ON CONFLICT DO NOTHING;
              UPDATE hub.fan_lesson_schedules
                SET cycle=cycle+1,
                  next_due_at=greatest(next_due_at+interval '7 days',
                    v_now+interval '7 days')
                WHERE identity_id=v_schedule.identity_id
                  AND organization_id=v_schedule.organization_id
                  AND audience=v_schedule.audience;
              v_processed:=v_processed+1;
            END LOOP;
            RETURN v_processed;
          END $fan_schedule_work$;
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
        IF _role='player' THEN
          -- A legacy clock cannot be created between this snapshot and cutover.
          PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||_identity::text,0));
        END IF;
@@FAN_LOCK@@
        v_legacy:=hub.training_legacy_snapshot(_identity,_role);
        IF (v_legacy->>'has_history')::boolean IS DISTINCT FROM false
          OR EXISTS(SELECT 1 FROM hub.training_legacy_links l WHERE l.learner_id=v_learner)
        THEN
@@FAN_GATE@@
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
@@FAN_WRITE@@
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
}
