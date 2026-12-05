using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204129000_TrainingHubCohortScheduleAuthority")]
public sealed class TrainingHubCohortScheduleAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- One explicit scheduling approval per active cohort release revision.
      -- No seed, runtime writer, fake administrator session or provider call.
      CREATE TABLE hub.training_cohort_schedule_approvals(
        release_revision integer PRIMARY KEY REFERENCES hub.training_cohort_release_events(revision) ON DELETE RESTRICT,
        approved_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approval_reference uuid NOT NULL UNIQUE CHECK(approval_reference<>'00000000-0000-0000-0000-000000000000'),
        approved_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      CREATE TABLE hub.training_cohort_schedule_runs(
        run_day date PRIMARY KEY,
        release_revision integer NOT NULL REFERENCES hub.training_cohort_schedule_approvals(release_revision) ON DELETE RESTRICT,
        queued_briefs integer NOT NULL CHECK(queued_briefs BETWEEN 0 AND 28),
        completed_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      ALTER TABLE hub.training_cohort_schedule_approvals ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_cohort_schedule_runs ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_cohort_schedule_approvals,hub.training_cohort_schedule_runs FROM PUBLIC;
      CREATE TRIGGER training_cohort_schedule_approval_immutable BEFORE UPDATE OR DELETE
        ON hub.training_cohort_schedule_approvals FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_cohort_schedule_run_immutable BEFORE UPDATE OR DELETE
        ON hub.training_cohort_schedule_runs FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.queue_training_cohort_brief_internal(
        _actor uuid,_digest text,_band text,_locale text,_focus text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $queue$
      DECLARE v_policy integer;v_min smallint;v_max smallint;
        v_week date;v_count integer;v_brief uuid;
      BEGIN
        -- Both callers authenticate and lock the responsible actor before
        -- entering this owner-only implementation. Never mint a session.
        IF _actor IS NULL THEN RAISE EXCEPTION 'training_cohort_queue_denied' USING ERRCODE='42501'; END IF;
        IF _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18')
          OR _locale IS NULL OR _locale NOT IN ('el','en')
          OR _focus IS NULL OR _focus NOT IN ('passing_decisions','passing_execution')
          THEN RAISE EXCEPTION 'training_cohort_queue_invalid' USING ERRCODE='22023'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND OR NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        SELECT p.version INTO STRICT v_policy FROM hub.training_age_policies p
          JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE p.enabled AND (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF p,a,g;
        IF (SELECT count(*) FROM hub.training_age_policy_bands WHERE policy_version=v_policy)<>13
          THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        SELECT min(age_years)::smallint,max(age_years)::smallint INTO v_min,v_max
          FROM hub.training_age_policy_bands WHERE policy_version=v_policy AND age_band=_band;
        IF v_min IS NULL THEN RETURN '{"status":"unavailable"}'::jsonb; END IF;
        v_week:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-cohort-brief:'||v_policy||':'||_band||':'||_locale||':'||_focus,0));
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week;
        IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_briefs WHERE week_start=v_week
          AND policy_version=v_policy AND age_band=_band AND locale=_locale AND focus=_focus)
          THEN RETURN '{"status":"already_requested"}'::jsonb; END IF;
        IF EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(v_policy,_band) e
          JOIN hub.content c ON c.id=e.content_id
          JOIN hub.ai_education_briefs b ON b.content_id=c.id
          WHERE e.locale=_locale AND e.topic='passing' AND b.organization_id='lefteria_fc_academy'
            AND b.audience='player' AND b.status='completed' AND b.language=_locale AND b.topic=_focus
            AND c.kind='article' AND c.provenance='ai' AND NOT c.audience_parent
            AND c.age_min=b.age_min AND c.age_max=b.age_max AND b.completed_at<=clock_timestamp()
            AND NOT EXISTS(SELECT 1 FROM hub.training_unit_versions u WHERE u.lesson_content_id=c.id)
            AND NOT EXISTS(SELECT 1 FROM hub.media_assets m WHERE m.revision_id=e.revision_id))
          THEN RETURN '{"status":"material_available"}'::jsonb; END IF;
        SELECT count(*)::integer INTO v_count FROM (
          SELECT s.learner_id FROM hub.training_cohort_demand_signals s
          JOIN hub.training_learners l ON l.id=s.learner_id AND l.kind='academy_player' AND l.organization_id='lefteria_fc_academy'
          JOIN hub.training_enrollments e ON e.learner_id=l.id AND e.policy_version=v_policy AND e.age_band=_band
          JOIN club.players p ON p.id=l.academy_player_id AND p.organization_id=l.organization_id AND p.team_type='Academy'
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          WHERE s.week_start=v_week AND s.policy_version=v_policy AND s.age_band=_band AND s.locale=_locale AND s.focus=_focus
          LIMIT 5 FOR SHARE OF s,l,e,p
        ) eligible;
        IF v_count<5 THEN RETURN '{"status":"insufficient_demand"}'::jsonb; END IF;
        -- Reuse a matching existing unfinished editorial job; do not generate
        -- another because a different cohort or administrator clicked again.
        SELECT b.id INTO v_brief FROM hub.ai_education_briefs b
          WHERE b.organization_id='lefteria_fc_academy' AND b.audience='player'
            AND b.age_min=v_min AND b.age_max=v_max AND b.topic=_focus AND b.language=_locale
            AND b.status IN ('pending','processing')
          ORDER BY b.created_at,b.id LIMIT 1 FOR SHARE;
        IF NOT FOUND THEN
          v_brief:=gen_random_uuid();
          IF _digest IS NOT NULL THEN
          PERFORM hub.request_admin_ai_education(_digest,'lefteria_fc_academy',v_brief,'player',v_min,v_max,_focus,_locale);
          ELSE
            -- Scheduled work is attributed to the explicitly approving
            -- administrator, not an invented session or login.
            INSERT INTO hub.ai_education_briefs(id,organization_id,requested_by,audience,age_min,age_max,topic,language)
              VALUES(v_brief,'lefteria_fc_academy',_actor,'player',v_min,v_max,_focus,_locale);
          END IF;
        END IF;
        -- A single pre-existing brief may already be attributed to an earlier
        -- cohort; never duplicate its worker job.
        IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_briefs WHERE brief_id=v_brief)
          THEN RETURN '{"status":"already_requested"}'::jsonb; END IF;
        INSERT INTO hub.training_cohort_demand_briefs(week_start,policy_version,age_band,locale,focus,brief_id)
          VALUES(v_week,v_policy,_band,_locale,_focus,v_brief);
        RETURN '{"status":"queued"}'::jsonb;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_queue_denied' USING ERRCODE='42501';
      END $queue$;
      REVOKE ALL ON FUNCTION hub.queue_training_cohort_brief_internal(uuid,text,text,text,text) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION hub.admin_queue_training_cohort_brief(
        _digest text,_band text,_locale text,_focus text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $manual$
      DECLARE v_actor uuid;v_role text;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'training_cohort_queue_denied' USING ERRCODE='42501'; END IF;

        RETURN hub.queue_training_cohort_brief_internal(v_actor,_digest,_band,_locale,_focus);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_queue_denied' USING ERRCODE='42501';
      END $manual$;

      CREATE FUNCTION hub.run_training_cohort_schedule()
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $schedule$
      DECLARE v_day date;v_week date;v_revision integer;v_actor uuid;v_policy integer;
        v_cohort record;v_result jsonb;v_queued integer:=0;
      BEGIN
        -- Lock release authority first, including the live safeguarding gate.
        IF NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        SELECT d.cohort_demand_revision,a.id INTO STRICT v_revision,v_actor
          FROM hub.training_delivery_release d
          JOIN hub.training_cohort_schedule_approvals s ON s.release_revision=d.cohort_demand_revision
          JOIN identity.admin_accounts a ON a.id=s.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND s.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF d,s,a,g;
        SELECT p.version INTO STRICT v_policy FROM hub.training_age_policies p
          JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE p.enabled AND (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF p,a,g;
        IF (SELECT count(*) FROM hub.training_age_policy_bands WHERE policy_version=v_policy)<>13
          THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        v_day:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_week:=date_trunc('week',v_day::timestamp)::date;
        -- One atomic daily sweep, even with multiple scheduler instances.
        IF NOT pg_try_advisory_xact_lock(hashtextextended('training-cohort-daily-schedule',0))
          THEN RETURN '{"status":"busy"}'::jsonb; END IF;
        IF EXISTS(SELECT 1 FROM hub.training_cohort_schedule_runs WHERE run_day=v_day)
          THEN RETURN '{"status":"already_evaluated"}'::jsonb; END IF;
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week;
        -- At most seven bands × two locales × two focuses; threshold,
        -- current material checks and weekly idempotency are shared with
        -- the manual request path. No per-learner data leaves this function.
        FOR v_cohort IN
          SELECT DISTINCT age_band,locale,focus FROM hub.training_cohort_demand_signals
          WHERE week_start=v_week AND policy_version=v_policy
          ORDER BY age_band,locale,focus
        LOOP
          v_result:=hub.queue_training_cohort_brief_internal(v_actor,NULL,v_cohort.age_band,v_cohort.locale,v_cohort.focus);
          IF v_result->>'status'='queued' THEN v_queued:=v_queued+1;
          ELSIF v_result->>'status' NOT IN ('already_requested','insufficient_demand','material_available','unavailable')
            OR v_result->>'status' IS NULL
          THEN RAISE EXCEPTION 'training_cohort_schedule_unavailable' USING ERRCODE='55000'; END IF;
        END LOOP;
        -- Do not commit across the day boundary. A retry will use the
        -- current date and the shared weekly deduplication rules.
        IF v_day IS DISTINCT FROM (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
          THEN RAISE EXCEPTION 'training_cohort_schedule_day_changed' USING ERRCODE='40001'; END IF;
        INSERT INTO hub.training_cohort_schedule_runs(run_day,release_revision,queued_briefs)
          VALUES(v_day,v_revision,v_queued);
        RETURN jsonb_build_object('status','evaluated','queued_briefs',v_queued);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RETURN '{"status":"disabled"}'::jsonb;
      END $schedule$;
      REVOKE ALL ON FUNCTION hub.run_training_cohort_schedule() FROM PUBLIC;
      -- Owner-only until a dedicated least-privilege scheduler role and
      -- reviewed deployment configuration are available.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_cohort_schedule_approvals)
          OR EXISTS(SELECT 1 FROM hub.training_cohort_schedule_runs)
          THEN RAISE EXCEPTION 'training_cohort_schedule_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.run_training_cohort_schedule();
      CREATE OR REPLACE FUNCTION hub.admin_queue_training_cohort_brief(
        _digest text,_band text,_locale text,_focus text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $queue$
      DECLARE v_actor uuid;v_role text;v_policy integer;v_min smallint;v_max smallint;
        v_week date;v_count integer;v_brief uuid;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'training_cohort_queue_denied' USING ERRCODE='42501'; END IF;
        IF _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18')
          OR _locale IS NULL OR _locale NOT IN ('el','en')
          OR _focus IS NULL OR _focus NOT IN ('passing_decisions','passing_execution')
          THEN RAISE EXCEPTION 'training_cohort_queue_invalid' USING ERRCODE='22023'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND OR NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        SELECT p.version INTO STRICT v_policy FROM hub.training_age_policies p
          JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE p.enabled AND (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
          FOR SHARE OF p,a,g;
        IF (SELECT count(*) FROM hub.training_age_policy_bands WHERE policy_version=v_policy)<>13
          THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        SELECT min(age_years)::smallint,max(age_years)::smallint INTO v_min,v_max
          FROM hub.training_age_policy_bands WHERE policy_version=v_policy AND age_band=_band;
        IF v_min IS NULL THEN RETURN '{"status":"unavailable"}'::jsonb; END IF;
        v_week:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-cohort-brief:'||v_policy||':'||_band||':'||_locale||':'||_focus,0));
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week;
        IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_briefs WHERE week_start=v_week
          AND policy_version=v_policy AND age_band=_band AND locale=_locale AND focus=_focus)
          THEN RETURN '{"status":"already_requested"}'::jsonb; END IF;
        IF EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(v_policy,_band) e
          JOIN hub.content c ON c.id=e.content_id
          JOIN hub.ai_education_briefs b ON b.content_id=c.id
          WHERE e.locale=_locale AND e.topic='passing' AND b.organization_id='lefteria_fc_academy'
            AND b.audience='player' AND b.status='completed' AND b.language=_locale AND b.topic=_focus
            AND c.kind='article' AND c.provenance='ai' AND NOT c.audience_parent
            AND c.age_min=b.age_min AND c.age_max=b.age_max AND b.completed_at<=clock_timestamp()
            AND NOT EXISTS(SELECT 1 FROM hub.training_unit_versions u WHERE u.lesson_content_id=c.id)
            AND NOT EXISTS(SELECT 1 FROM hub.media_assets m WHERE m.revision_id=e.revision_id))
          THEN RETURN '{"status":"material_available"}'::jsonb; END IF;
        SELECT count(*)::integer INTO v_count FROM (
          SELECT s.learner_id FROM hub.training_cohort_demand_signals s
          JOIN hub.training_learners l ON l.id=s.learner_id AND l.kind='academy_player' AND l.organization_id='lefteria_fc_academy'
          JOIN hub.training_enrollments e ON e.learner_id=l.id AND e.policy_version=v_policy AND e.age_band=_band
          JOIN club.players p ON p.id=l.academy_player_id AND p.organization_id=l.organization_id AND p.team_type='Academy'
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          WHERE s.week_start=v_week AND s.policy_version=v_policy AND s.age_band=_band AND s.locale=_locale AND s.focus=_focus
          LIMIT 5 FOR SHARE OF s,l,e,p
        ) eligible;
        IF v_count<5 THEN RETURN '{"status":"insufficient_demand"}'::jsonb; END IF;
        -- Reuse a matching existing unfinished editorial job; do not generate
        -- another because a different cohort or administrator clicked again.
        SELECT b.id INTO v_brief FROM hub.ai_education_briefs b
          WHERE b.organization_id='lefteria_fc_academy' AND b.audience='player'
            AND b.age_min=v_min AND b.age_max=v_max AND b.topic=_focus AND b.language=_locale
            AND b.status IN ('pending','processing')
          ORDER BY b.created_at,b.id LIMIT 1 FOR SHARE;
        IF NOT FOUND THEN
          v_brief:=gen_random_uuid();
          PERFORM hub.request_admin_ai_education(_digest,'lefteria_fc_academy',v_brief,'player',v_min,v_max,_focus,_locale);
        END IF;
        -- A single pre-existing brief may already be attributed to an earlier
        -- cohort; never duplicate its worker job.
        IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_briefs WHERE brief_id=v_brief)
          THEN RETURN '{"status":"already_requested"}'::jsonb; END IF;
        INSERT INTO hub.training_cohort_demand_briefs(week_start,policy_version,age_band,locale,focus,brief_id)
          VALUES(v_week,v_policy,_band,_locale,_focus,v_brief);
        RETURN '{"status":"queued"}'::jsonb;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_queue_denied' USING ERRCODE='42501';
      END $queue$;
      DROP FUNCTION hub.queue_training_cohort_brief_internal(uuid,text,text,text,text);
      DROP TABLE hub.training_cohort_schedule_runs;
      DROP TABLE hub.training_cohort_schedule_approvals;
      """);
}
