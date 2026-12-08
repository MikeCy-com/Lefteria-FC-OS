using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209011000_TrainingHubAcademyYouthDeliveryCutoff")]
public sealed class TrainingHubAcademyYouthDeliveryCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(GateSql);
        migrationBuilder.Sql(Amend(DeliverySql,
            "  BEGIN", "  DECLARE v_gate boolean;v_result jsonb;\n  BEGIN",
            "  IF _operation='release' THEN", BeforeDispatch + "\n  IF _operation='release' THEN",
            "    RETURN hub.recover_training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,_locale);",
            "    v_result:=hub.recover_training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,_locale);",
            "  END IF;\n        IF _operation IN ('read','release','complete') THEN",
            "  ELSIF _operation IN ('read','complete') THEN",
            "    RETURN hub.training_learner_unit(", "    v_result:=hub.training_learner_unit(",
            "    RETURN hub.training_unit_assessment(", "    v_result:=hub.training_unit_assessment(",
            "  END IF;\n        RETURN hub.advance_training_unit(_sid,_generation,_identity,_phone,_role,_expires,_assignment,_version);",
            """
              ELSE
                v_result:=hub.advance_training_unit(_sid,_generation,_identity,_phone,_role,_expires,_assignment,_version);
              END IF;
              IF v_gate THEN
                PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
              END IF;
              RETURN v_result;
            """));
        migrationBuilder.Sql(Amend(NoticeSql,
            "  BEGIN", "  DECLARE v_page jsonb;\n  BEGIN",
            "RETURN hub.training_project_lesson_ready(", "v_page:=hub.training_project_lesson_ready(",
            "  END $notice$;", TailGuard + "\n    RETURN v_page;\n  END $notice$;"));
        migrationBuilder.Sql(Amend(QuizSql,
            "    RETURN v_page||jsonb_build_object('quiz_ready_notice',coalesce(v_show,false));",
            TailGuard + "\n    RETURN v_page||jsonb_build_object('quiz_ready_notice',coalesce(v_show,false));"));
        migrationBuilder.Sql(Amend(RemindersSql,
            "    v_page:=hub.mobile_training_delivery_with_quiz_notice(", OptOutReminder + "\n    v_page:=hub.mobile_training_delivery_with_quiz_notice(",
            "    v_page:=v_page||jsonb_build_object('quiz_reminders_enabled',coalesce(v_preference,false));",
            TailGuard + "\n    v_page:=v_page||jsonb_build_object('quiz_reminders_enabled',coalesce(v_preference,false));",
            "    RETURN v_page||jsonb_build_object('quiz_reminder',v_show);",
            TailGuard + "\n    RETURN v_page||jsonb_build_object('quiz_reminder',v_show);"));
        migrationBuilder.Sql(Amend(FeedbackSql,
            "    RETURN v_result||jsonb_build_object('feedback',v_feedback);",
            TailGuard + "\n    RETURN v_result||jsonb_build_object('feedback',v_feedback);"));
        migrationBuilder.Sql(Amend(AutoSql,
            "v_enabled boolean;v_now timestamptz;", "v_enabled boolean;v_now timestamptz;v_result jsonb;",
            "    -- Reuse the primary release gate and session/eligibility boundary.", OptOutAuto,
            "    RETURN jsonb_build_object('status','auto_release_preferences','available',v_available,'enabled',coalesce(v_enabled,false));",
            TailGuard + "\n    RETURN jsonb_build_object('status','auto_release_preferences','available',v_available,'enabled',coalesce(v_enabled,false));"));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never reopen the generic youth contract as a side effect of rollback.
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
              THEN RAISE EXCEPTION 'training_academy_youth_cutoff_disable_before_rollback';
            END IF;
          END $protect$;
          """);
        foreach (var sql in new[] { AutoSql, FeedbackSql, RemindersSql, QuizSql, NoticeSql, DeliverySql })
            migrationBuilder.Sql(sql);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.try_training_academy_youth_opt_out(uuid,bigint,uuid,text,text,timestamptz,boolean);
          DROP FUNCTION hub.assert_training_academy_youth_delivery(uuid,bigint,uuid,text,text,timestamptz);
          DROP FUNCTION hub.training_academy_youth_cutoff_adult(uuid,bigint,uuid,text,text,timestamptz);
          DROP FUNCTION hub.training_academy_youth_cutoff_enabled();
          ALTER TABLE hub.training_delivery_release
            DROP COLUMN academy_youth_cutoff_enabled,
            DROP COLUMN academy_youth_cutoff_approved_by,
            DROP COLUMN academy_youth_cutoff_approved_at;
          """);
    }

    private static string Amend(string sql, params string[] edits)
    {
        sql = sql.ReplaceLineEndings("\n");
        for (var i = 0; i < edits.Length; i += 2)
        {
            var first = sql.IndexOf(edits[i], StringComparison.Ordinal);
            if (first < 0 || sql.IndexOf(edits[i], first + edits[i].Length, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("The pinned youth delivery routine no longer matches.");
            sql = sql.Replace(edits[i], edits[i + 1], StringComparison.Ordinal);
        }
        return sql;
    }

    private static string DeliverySql => Amend(TrainingHubProspectiveClassification.Delivery(true),
        "RETURN hub.release_training_reclassified_unit(", "RETURN hub.recover_training_learner_unit(");

    private const string BeforeDispatch = """
          v_gate:=false;
          IF _role='player' THEN
            v_gate:=hub.training_academy_youth_cutoff_enabled();
            IF v_gate THEN
              PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
            END IF;
          END IF;
    """;

    private const string TailGuard = """
          IF _role='player' THEN
            IF hub.training_academy_youth_cutoff_enabled() THEN
              PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,_role,_expires);
            END IF;
          END IF;
    """;

    private const string OptOutReminder = """
          IF _role='player' AND _operation='set_reminders' AND _enabled IS FALSE THEN
            v_page:=hub.try_training_academy_youth_opt_out(_sid,_generation,_identity,_phone,_role,_expires,false);
            IF v_page IS NOT NULL THEN RETURN v_page; END IF;
          END IF;
    """;

    private const string OptOutAuto = """
          IF _enabled IS FALSE THEN
            v_result:=hub.try_training_academy_youth_opt_out(_sid,_generation,_identity,_phone,_role,_expires,true);
            IF v_result IS NOT NULL THEN RETURN v_result; END IF;
          END IF;
          -- Reuse the primary release gate and session/eligibility boundary.
    """;

    private const string GateSql = """
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN academy_youth_cutoff_enabled boolean NOT NULL DEFAULT false,
        ADD COLUMN academy_youth_cutoff_approved_by uuid REFERENCES identity.admin_accounts(id),
        ADD COLUMN academy_youth_cutoff_approved_at timestamptz,
        ADD CONSTRAINT training_academy_youth_cutoff_review_shape CHECK (
          (NOT academy_youth_cutoff_enabled AND academy_youth_cutoff_approved_by IS NULL
            AND academy_youth_cutoff_approved_at IS NULL)
          OR (academy_youth_cutoff_enabled AND academy_youth_cutoff_approved_by IS NOT NULL
            AND academy_youth_cutoff_approved_at IS NOT NULL AND isfinite(academy_youth_cutoff_approved_at))
        );

      CREATE FUNCTION hub.training_academy_youth_cutoff_enabled()
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $gate$
      DECLARE v_enabled boolean;v_reviewer uuid;v_approved timestamptz;
      BEGIN
        SELECT r.academy_youth_cutoff_enabled,r.academy_youth_cutoff_approved_by,r.academy_youth_cutoff_approved_at
          INTO v_enabled,v_reviewer,v_approved FROM hub.training_delivery_release r WHERE r.singleton FOR SHARE;
        IF v_enabled IS DISTINCT FROM true THEN RETURN false; END IF;
        PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
          ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE a.id=v_reviewer AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND v_approved<=clock_timestamp() FOR SHARE OF a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_academy_youth_cutoff_unavailable' USING ERRCODE='55000'; END IF;
        RETURN true;
      END $gate$;

      CREATE FUNCTION hub.training_academy_youth_cutoff_adult(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $youth$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_player text;v_birth date;v_now timestamptz;v_today date;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _expires IS NULL OR NOT isfinite(_expires) THEN
          RAISE EXCEPTION 'training_academy_youth_delivery_denied' USING ERRCODE='42501'; END IF;
        SELECT c.academy_player_id INTO STRICT v_player
          FROM hub.resolve_training_session_candidate(_sid,_generation,_identity,_phone,_role,_expires,v_owner) c
          WHERE c.kind='academy_player';
        -- #884: establish the shared first-correction gate before any tuple
        -- lock or old classifier call. The same lock is held through egress.
        PERFORM hub.lock_training_academy_dob_read(v_player);
        SELECT p.birth_date_override INTO v_birth
          FROM club.academy_player_private_profiles p
          WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        IF v_birth IS NULL THEN
          SELECT r.applicant_birth_date INTO STRICT v_birth
          FROM academy_intake.registration_placements p
          JOIN academy_intake.registrations r ON r.id=p.registration_id AND r.organization_id=p.organization_id
            AND r.onboarded_player_id=p.player_id AND r.status='approved'
          WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE OF p,r;
        END IF;
        v_now:=clock_timestamp();
        v_today:=(v_now AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_today
          OR extract(year FROM age(v_today,v_birth))<6
          THEN RAISE EXCEPTION 'training_academy_youth_delivery_denied' USING ERRCODE='42501'; END IF;
        RETURN extract(year FROM age(v_today,v_birth))>=18;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_academy_youth_delivery_denied' USING ERRCODE='42501';
      END $youth$;

      CREATE FUNCTION hub.assert_training_academy_youth_delivery(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $guard$
      BEGIN
        IF hub.training_academy_youth_cutoff_adult(_sid,_generation,_identity,_phone,_role,_expires) THEN
          RAISE EXCEPTION 'training_academy_youth_delivery_denied' USING ERRCODE='42501'; END IF;
      END $guard$;

      CREATE FUNCTION hub.try_training_academy_youth_opt_out(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_auto boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $opt$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_cutoff boolean;v_player text;v_learner uuid;v_now timestamptz;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _auto IS NULL THEN
          RAISE EXCEPTION 'training_academy_youth_opt_out_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        SELECT r.academy_youth_cutoff_enabled INTO v_cutoff
          FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_delivery_disabled' USING ERRCODE='55000'; END IF;
        IF NOT v_cutoff THEN RETURN NULL; END IF;
        -- Eligible youth retain the exact normal preference contract, including
        -- availability, its toggle and the existing content projection.
        -- An ambiguous/revoked/invalid holder is not treated as an adult.
        IF NOT hub.training_academy_youth_cutoff_adult(_sid,_generation,_identity,_phone,_role,_expires)
          THEN RETURN NULL; END IF;

        -- Only a verified adult uses this material-free one-way opt-out.
        -- It relies on the still-current primary release authority above,
        -- not on curriculum or the separate cutoff reviewer. Revocation of
        -- that review must not prevent a verified adult from disabling notices.
        SELECT DISTINCT s.player_id INTO STRICT v_player
          FROM hub.resolve_training_academy_scopes(_sid,_generation,_identity,_phone,_role,_expires,v_owner) s;
        SELECT l.id INTO STRICT v_learner
          FROM hub.training_learners l JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.organization_id=v_owner AND l.kind='academy_player' AND l.academy_player_id=v_player
          FOR SHARE OF l,e;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_academy_youth_opt_out_denied' USING ERRCODE='42501'; END IF;
        IF _auto THEN
          UPDATE hub.training_academy_auto_release SET enabled=false,changed_at=v_now,next_check_at=v_now
            WHERE learner_id=v_learner AND identity_id=_identity AND enabled;
          RETURN jsonb_build_object('status','auto_release_preferences','available',false,'enabled',false);
        END IF;
        UPDATE hub.training_quiz_reminder_preferences SET enabled=false,changed_at=v_now
          WHERE learner_id=v_learner AND enabled;
        RETURN jsonb_build_object('status','locked','quiz_reminders_enabled',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_academy_youth_opt_out_denied' USING ERRCODE='42501';
      END $opt$;

      REVOKE ALL ON FUNCTION hub.training_academy_youth_cutoff_enabled(),
        hub.training_academy_youth_cutoff_adult(uuid,bigint,uuid,text,text,timestamptz),
        hub.assert_training_academy_youth_delivery(uuid,bigint,uuid,text,text,timestamptz),
        hub.try_training_academy_youth_opt_out(uuid,bigint,uuid,text,text,timestamptz,boolean) FROM PUBLIC;
    """;

    private const string NoticeSql = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_delivery_with_notice(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_version uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $notice$
      BEGIN
        RETURN hub.training_project_lesson_ready(hub.mobile_training_delivery(
          _sid,_generation,_identity,_phone,_role,_expires,_operation,_locale,_assignment,_version,_answers));
      END $notice$;
    """;

    private const string QuizSql = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_delivery_with_quiz_notice(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_version uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $notice$
      DECLARE v_page jsonb;v_show boolean:=false;
      BEGIN
        v_page:=hub.mobile_training_delivery_with_notice(
          _sid,_generation,_identity,_phone,_role,_expires,_operation,_locale,_assignment,_version,_answers);
        IF v_page->>'status' IS DISTINCT FROM 'released' THEN RETURN v_page; END IF;
        IF (v_page->'clock'->>'quiz_ready')::boolean IS TRUE AND hub.training_quiz_notice_gate() THEN
          -- The core delivery call holds the per-learner lock. Consume the
          -- per-week slot only when a ready notice is actually surfaced by
          -- this fresh authorized read, not while the worker prepares it.
          SELECT n.surfaced_at IS NOT NULL INTO v_show FROM hub.training_quiz_notice_queue n
            WHERE n.assignment_id=(v_page->>'assignment_id')::uuid
              AND n.unit_version_id=(v_page->>'unit_version_id')::uuid AND n.ready_at<=clock_timestamp();
          IF v_show IS FALSE THEN
            UPDATE hub.training_quiz_notice_queue n SET surfaced_at=clock_timestamp()
              WHERE n.assignment_id=(v_page->>'assignment_id')::uuid AND n.unit_version_id=(v_page->>'unit_version_id')::uuid
                AND n.surfaced_at IS NULL AND n.ready_at<=clock_timestamp()
                AND NOT EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue prior
                  WHERE prior.learner_id=n.learner_id AND prior.unit_number=n.unit_number AND prior.surfaced_at IS NOT NULL)
              RETURNING true INTO v_show;
          END IF;
        END IF;
        RETURN v_page||jsonb_build_object('quiz_ready_notice',coalesce(v_show,false));
      END $notice$;
    """;

    private const string RemindersSql = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_delivery_with_reminders(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_locale text,_assignment uuid,_version uuid,_answers jsonb,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $reminder$
      DECLARE v_page jsonb;v_enrollment jsonb;v_learner uuid;v_assignment uuid;v_version uuid;
        v_unit integer;v_preference boolean:=false;v_show boolean:=false;v_now timestamptz;
      BEGIN
        IF (_operation='set_reminders' AND
            (_enabled IS NULL OR _locale IS NOT NULL OR _assignment IS NOT NULL OR _version IS NOT NULL OR _answers IS NOT NULL))
           OR (_operation IS DISTINCT FROM 'set_reminders' AND _enabled IS NOT NULL)
          THEN RAISE EXCEPTION 'training_reminder_invalid' USING ERRCODE='22023'; END IF;
        v_page:=hub.mobile_training_delivery_with_quiz_notice(_sid,_generation,_identity,_phone,_role,_expires,
          CASE WHEN _operation='set_reminders' THEN 'read' ELSE _operation END,_locale,_assignment,_version,_answers);
        IF _operation IN ('assessment','submit') THEN RETURN v_page; END IF;
        -- The base facade validates the session and locks the approved release
        -- and its reviewers; prefer a separate opt-in for this in-app feature.
        IF NOT EXISTS(SELECT 1 FROM hub.training_delivery_release r WHERE r.singleton AND r.quiz_reminders_enabled) THEN
          IF _operation='set_reminders' THEN RAISE EXCEPTION 'training_reminders_disabled' USING ERRCODE='55000'; END IF;
          RETURN v_page;
        END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled' THEN
          IF _operation='set_reminders' THEN RAISE EXCEPTION 'training_reminder_denied' USING ERRCODE='42501'; END IF;
          RETURN v_page;
        END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_reminder_denied' USING ERRCODE='42501'; END IF;
        IF _operation='set_reminders' THEN
          INSERT INTO hub.training_quiz_reminder_preferences AS p(learner_id,enabled,changed_at)
            VALUES(v_learner,_enabled,v_now) ON CONFLICT(learner_id) DO UPDATE
            SET enabled=EXCLUDED.enabled,changed_at=EXCLUDED.changed_at WHERE p.enabled IS DISTINCT FROM EXCLUDED.enabled;
        END IF;
        SELECT p.enabled INTO v_preference FROM hub.training_quiz_reminder_preferences p WHERE p.learner_id=v_learner;
        v_page:=v_page||jsonb_build_object('quiz_reminders_enabled',coalesce(v_preference,false));
        IF v_page->>'status' IS DISTINCT FROM 'released' THEN RETURN v_page; END IF;
        -- In-app only, so no worker wakes an inactive learner or contacts a
        -- provider. The same fresh authorized read that verifies assignment,
        -- current material and assessment also creates the single notice.
        IF v_preference IS TRUE AND v_page->'assessment'='null'::jsonb
            AND v_now >= (v_page->>'released_at')::timestamptz+interval '144 hours' THEN
          v_assignment:=(v_page->>'assignment_id')::uuid;
          v_version:=(v_page->>'unit_version_id')::uuid;
          v_unit:=(v_page->>'unit_number')::integer;
          INSERT INTO hub.training_quiz_reminders(learner_id,unit_number,assignment_id,unit_version_id,surfaced_at)
            SELECT a.learner_id,a.unit_number,a.id,a.unit_version_id,v_now FROM hub.training_learner_units a
              WHERE a.id=v_assignment AND a.unit_version_id=v_version
                AND a.learner_id=v_learner AND a.unit_number=v_unit
            ON CONFLICT(learner_id,unit_number) DO NOTHING;
          v_show:=EXISTS(SELECT 1 FROM hub.training_quiz_reminders n WHERE n.learner_id=v_learner
            AND n.unit_number=v_unit AND n.assignment_id=v_assignment AND n.unit_version_id=v_version);
        END IF;
        RETURN v_page||jsonb_build_object('quiz_reminder',v_show);
      END $reminder$;
    """;

    private const string FeedbackSql = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_assessment_feedback(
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
    """;

    private const string AutoSql = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_academy_auto_preference(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $consent$
      DECLARE v_enrollment jsonb;v_learner uuid;v_available boolean;v_enabled boolean;v_now timestamptz;
      BEGIN
        IF _role IS DISTINCT FROM 'player' THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        -- Reuse the primary release gate and session/eligibility boundary.
        PERFORM hub.mobile_training_delivery(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL,NULL);
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||_identity::text,0));
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        v_available:=hub.training_academy_auto_release_gate()
          AND hub.training_academy_auto_legacy_clear(v_learner,_identity)
          AND (v_enrollment->>'classification_changed')::boolean IS FALSE;
        IF _enabled IS TRUE AND NOT v_available
          THEN RAISE EXCEPTION 'training_auto_release_unavailable' USING ERRCODE='55000'; END IF;
        IF _enabled IS NOT NULL THEN
          INSERT INTO hub.training_academy_auto_release AS pref(learner_id,identity_id,enabled,changed_at,next_check_at)
            VALUES(v_learner,_identity,_enabled,v_now,v_now) ON CONFLICT(learner_id) DO UPDATE
            SET identity_id=EXCLUDED.identity_id,enabled=EXCLUDED.enabled,changed_at=EXCLUDED.changed_at,next_check_at=EXCLUDED.next_check_at
            WHERE pref.identity_id IS DISTINCT FROM EXCLUDED.identity_id OR pref.enabled IS DISTINCT FROM EXCLUDED.enabled;
        END IF;
        SELECT p.enabled INTO v_enabled FROM hub.training_academy_auto_release p WHERE p.learner_id=v_learner AND p.identity_id=_identity;
        RETURN jsonb_build_object('status','auto_release_preferences','available',v_available,'enabled',coalesce(v_enabled,false));
      END $consent$;
    """;
}
