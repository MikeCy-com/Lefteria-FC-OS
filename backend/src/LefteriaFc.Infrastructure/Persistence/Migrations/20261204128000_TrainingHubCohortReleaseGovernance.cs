using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204128000_TrainingHubCohortReleaseGovernance")]
public sealed class TrainingHubCohortReleaseGovernance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN cohort_demand_revision integer NOT NULL DEFAULT 0 CHECK(cohort_demand_revision>=0);
      CREATE TABLE hub.training_cohort_release_events(
        revision integer PRIMARY KEY CHECK(revision>0),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approval_reference uuid NOT NULL UNIQUE,
        previous_enabled boolean NOT NULL,
        enabled boolean NOT NULL,
        decided_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK(previous_enabled<>enabled)
      );
      ALTER TABLE hub.training_cohort_release_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_cohort_release_events FROM PUBLIC;
      CREATE TRIGGER training_cohort_release_events_immutable BEFORE UPDATE OR DELETE
        ON hub.training_cohort_release_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_cohort_release(
        _digest text,_operation text,_expected integer,_enabled boolean,_approval uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $cohort_release$
      DECLARE v_actor uuid;v_role text;v_release hub.training_delivery_release%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'training_cohort_release_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','update')
          OR (_operation='read' AND (_expected IS NOT NULL OR _enabled IS NOT NULL OR _approval IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation='update' AND (_expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
              OR _enabled IS NULL OR _approval IS NULL OR _approval='00000000-0000-0000-0000-000000000000'
              OR _attested IS DISTINCT FROM true))
          THEN RAISE EXCEPTION 'training_cohort_release_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='update' THEN
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        ELSE
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR SHARE;
        END IF;
        IF NOT FOUND THEN
          IF _operation='update' THEN RAISE EXCEPTION 'training_cohort_release_unavailable' USING ERRCODE='55000'; END IF;
          RETURN jsonb_build_object('status','unavailable','revision',0,'enabled',false);
        END IF;
        IF _operation='update' THEN
          IF v_release.cohort_demand_revision<>_expected
            THEN RAISE EXCEPTION 'training_cohort_release_stale' USING ERRCODE='40001'; END IF;
          IF v_release.cohort_ai_demand_enabled=_enabled
            THEN RAISE EXCEPTION 'training_cohort_release_unchanged' USING ERRCODE='22023'; END IF;
          -- Human attestation is not external verification of a policy.
          -- Raising requires the existing safeguarding and delivery reviews;
          -- lowering remains possible even after either review is withdrawn.
          IF _enabled THEN
            IF NOT v_release.enabled OR v_release.approved_at>clock_timestamp()
              THEN RAISE EXCEPTION 'training_cohort_release_unavailable' USING ERRCODE='55000'; END IF;
            PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
              ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
              WHERE a.id=v_release.approved_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF a,g;
            IF NOT FOUND OR hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
                IS DISTINCT FROM 'available'
              THEN RAISE EXCEPTION 'training_cohort_release_unavailable' USING ERRCODE='55000'; END IF;
          END IF;
          INSERT INTO hub.training_cohort_release_events(revision,actor_id,approval_reference,previous_enabled,enabled)
            VALUES(_expected+1,v_actor,_approval,v_release.cohort_ai_demand_enabled,_enabled);
          UPDATE hub.training_delivery_release SET cohort_demand_revision=_expected+1,
            cohort_ai_demand_enabled=_enabled WHERE singleton RETURNING * INTO v_release;
          IF NOT _enabled THEN DELETE FROM hub.training_cohort_demand_signals; END IF;
        END IF;
        RETURN jsonb_build_object('status','available','revision',v_release.cohort_demand_revision,
          'enabled',v_release.cohort_ai_demand_enabled);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_release_denied' USING ERRCODE='42501';
      END $cohort_release$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean) FROM PUBLIC;
      -- A live gate, not a cached decision. Lock delivery before safeguarding.
      CREATE FUNCTION hub.training_cohort_release_current()
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $gate$
      BEGIN
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN hub.training_cohort_release_events e ON e.revision=d.cohort_demand_revision AND e.enabled
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,e,a,g;
        IF NOT FOUND THEN RETURN false; END IF;
        PERFORM 1 FROM hub.training_review_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        RETURN FOUND;
      END $gate$;
      REVOKE ALL ON FUNCTION hub.training_cohort_release_current() FROM PUBLIC;
      CREATE OR REPLACE FUNCTION hub.record_training_cohort_demand(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $demand$
      DECLARE v_rec jsonb;v_enrollment jsonb;v_unit hub.training_unit_versions%ROWTYPE;
        v_learner uuid;v_week date;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'player'
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND OR NOT hub.training_cohort_release_current() THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        v_rec:=hub.read_training_passing_recommendation(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_rec->>'status' IS DISTINCT FROM 'optional_practice' OR
          hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires)->>'status' IS DISTINCT FROM 'no_material'
          THEN RETURN '{"status":"not_needed"}'::jsonb; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        SELECT u.* INTO STRICT v_unit FROM hub.training_unit_versions u
          JOIN hub.training_learner_units a ON a.unit_version_id=u.id AND a.learner_id=v_learner
          WHERE a.id=(v_rec->>'assignment_id')::uuid AND u.id=(v_rec->>'unit_version_id')::uuid;
        IF v_unit.policy_version IS DISTINCT FROM (v_enrollment->>'policy_version')::integer
          OR v_unit.age_band IS DISTINCT FROM v_enrollment->>'age_band' OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_week:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        -- One signal per learner/week, regardless of retries or topic changes.
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week AND learner_id=v_learner;
        INSERT INTO hub.training_cohort_demand_signals(learner_id,week_start,policy_version,age_band,locale,focus)
          VALUES(v_learner,v_week,v_unit.policy_version,v_unit.age_band,v_unit.locale,v_rec->>'focus')
          ON CONFLICT(learner_id,week_start) DO NOTHING;
        RETURN '{"status":"recorded"}'::jsonb;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501';
      END $demand$;

      -- The human reviewer can request only an enumerated cohort/topic. The
      -- database chooses the current policy and enforces a five-learner
      -- threshold. Neither exact cohort counts nor learner IDs are returned.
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
            CREATE OR REPLACE FUNCTION hub.claim_ai_education_brief(_lease uuid)
            RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp
            AS $claim_brief$
            DECLARE v_job hub.ai_education_briefs%ROWTYPE;v_cohort_enabled boolean;
            BEGIN
              IF _lease IS NULL THEN
                RAISE EXCEPTION 'invalid_ai_lease' USING ERRCODE='22023';
              END IF;
              -- Serialize claims to enforce global and per-organization caps
              -- even when many worker instances are accidentally started.
              PERFORM pg_advisory_xact_lock(520261112);
              v_cohort_enabled:=hub.training_cohort_release_current();
              UPDATE hub.ai_education_briefs SET
                status='failed',lease_id=NULL,leased_until=NULL,
                last_error='lease_exhausted'
                WHERE status='processing' AND attempts>=3
                  AND leased_until<clock_timestamp();
              SELECT * INTO v_job
                FROM hub.ai_education_briefs b
                WHERE (b.status='pending'
                    OR (b.status='processing' AND b.leased_until<clock_timestamp()))
                  AND b.attempts<3
                  AND (v_cohort_enabled OR NOT EXISTS(SELECT 1 FROM hub.training_cohort_demand_briefs c WHERE c.brief_id=b.id))
                  AND (SELECT count(*)
                       FROM hub.ai_education_job_events e
                       WHERE e.organization_id=b.organization_id
                         AND e.event='claimed'
                         AND e.occurred_at>=date_trunc('day',clock_timestamp())) < 10
                  AND (SELECT count(*)
                       FROM hub.ai_education_job_events e
                       WHERE e.event='claimed'
                         AND e.occurred_at>=date_trunc('day',clock_timestamp())) < 20
                ORDER BY b.created_at,b.id
                LIMIT 1 FOR UPDATE SKIP LOCKED;
              IF NOT FOUND THEN RETURN 'null'::jsonb; END IF;

              UPDATE hub.ai_education_briefs
                SET status='processing',attempts=attempts+1,
                  started_at=clock_timestamp(),lease_id=_lease,
                  leased_until=clock_timestamp()+interval '90 seconds',
                  last_error=NULL
                WHERE id=v_job.id;
              INSERT INTO hub.ai_education_job_events(id,brief_id,organization_id,event)
              VALUES(gen_random_uuid(),v_job.id,v_job.organization_id,'claimed');

              -- Never return requested_by, member/player names, private
              -- rosters, billing info, device tokens, or coach observations.
              RETURN jsonb_build_object('id',v_job.id,
                'organization_id',v_job.organization_id,
                'audience',v_job.audience,
                'age_min',v_job.age_min,'age_max',v_job.age_max,
                'topic',v_job.topic,'language',v_job.language,
                'lease_id',_lease,'attempts',v_job.attempts+1);
            END $claim_brief$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_cohort_release_events)
          THEN RAISE EXCEPTION 'training_cohort_release_history_requires_forward_recovery'; END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.record_training_cohort_demand(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $demand$
      DECLARE v_rec jsonb;v_enrollment jsonb;v_unit hub.training_unit_versions%ROWTYPE;
        v_learner uuid;v_week date;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS DISTINCT FROM 'player'
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        v_rec:=hub.read_training_passing_recommendation(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_rec->>'status' IS DISTINCT FROM 'optional_practice' OR
          hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires)->>'status' IS DISTINCT FROM 'no_material'
          THEN RETURN '{"status":"not_needed"}'::jsonb; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        SELECT u.* INTO STRICT v_unit FROM hub.training_unit_versions u
          JOIN hub.training_learner_units a ON a.unit_version_id=u.id AND a.learner_id=v_learner
          WHERE a.id=(v_rec->>'assignment_id')::uuid AND u.id=(v_rec->>'unit_version_id')::uuid;
        IF v_unit.policy_version IS DISTINCT FROM (v_enrollment->>'policy_version')::integer
          OR v_unit.age_band IS DISTINCT FROM v_enrollment->>'age_band' OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501'; END IF;
        v_week:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        -- One signal per learner/week, regardless of retries or topic changes.
        DELETE FROM hub.training_cohort_demand_signals WHERE week_start<v_week AND learner_id=v_learner;
        INSERT INTO hub.training_cohort_demand_signals(learner_id,week_start,policy_version,age_band,locale,focus)
          VALUES(v_learner,v_week,v_unit.policy_version,v_unit.age_band,v_unit.locale,v_rec->>'focus')
          ON CONFLICT(learner_id,week_start) DO NOTHING;
        RETURN '{"status":"recorded"}'::jsonb;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_cohort_demand_denied' USING ERRCODE='42501';
      END $demand$;

      -- The human reviewer can request only an enumerated cohort/topic. The
      -- database chooses the current policy and enforces a five-learner
      -- threshold. Neither exact cohort counts nor learner IDs are returned.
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
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
          IS DISTINCT FROM 'available' THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.cohort_ai_demand_enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND THEN RETURN '{"status":"disabled"}'::jsonb; END IF;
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
            CREATE OR REPLACE FUNCTION hub.claim_ai_education_brief(_lease uuid)
            RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp
            AS $claim_brief$
            DECLARE v_job hub.ai_education_briefs%ROWTYPE;
            BEGIN
              IF _lease IS NULL THEN
                RAISE EXCEPTION 'invalid_ai_lease' USING ERRCODE='22023';
              END IF;
              -- Serialize claims to enforce global and per-organization caps
              -- even when many worker instances are accidentally started.
              PERFORM pg_advisory_xact_lock(520261112);
              UPDATE hub.ai_education_briefs SET
                status='failed',lease_id=NULL,leased_until=NULL,
                last_error='lease_exhausted'
                WHERE status='processing' AND attempts>=3
                  AND leased_until<clock_timestamp();
              SELECT * INTO v_job
                FROM hub.ai_education_briefs b
                WHERE (b.status='pending'
                    OR (b.status='processing' AND b.leased_until<clock_timestamp()))
                  AND b.attempts<3
                  AND (SELECT count(*)
                       FROM hub.ai_education_job_events e
                       WHERE e.organization_id=b.organization_id
                         AND e.event='claimed'
                         AND e.occurred_at>=date_trunc('day',clock_timestamp())) < 10
                  AND (SELECT count(*)
                       FROM hub.ai_education_job_events e
                       WHERE e.event='claimed'
                         AND e.occurred_at>=date_trunc('day',clock_timestamp())) < 20
                ORDER BY b.created_at,b.id
                LIMIT 1 FOR UPDATE SKIP LOCKED;
              IF NOT FOUND THEN RETURN 'null'::jsonb; END IF;

              UPDATE hub.ai_education_briefs
                SET status='processing',attempts=attempts+1,
                  started_at=clock_timestamp(),lease_id=_lease,
                  leased_until=clock_timestamp()+interval '90 seconds',
                  last_error=NULL
                WHERE id=v_job.id;
              INSERT INTO hub.ai_education_job_events(id,brief_id,organization_id,event)
              VALUES(gen_random_uuid(),v_job.id,v_job.organization_id,'claimed');

              -- Never return requested_by, member/player names, private
              -- rosters, billing info, device tokens, or coach observations.
              RETURN jsonb_build_object('id',v_job.id,
                'organization_id',v_job.organization_id,
                'audience',v_job.audience,
                'age_min',v_job.age_min,'age_max',v_job.age_max,
                'topic',v_job.topic,'language',v_job.language,
                'lease_id',_lease,'attempts',v_job.attempts+1);
            END $claim_brief$;
      DROP FUNCTION hub.training_cohort_release_current();
      DROP FUNCTION hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean);
      DROP TABLE hub.training_cohort_release_events;
      ALTER TABLE hub.training_delivery_release DROP COLUMN cohort_demand_revision;
      """);
}
