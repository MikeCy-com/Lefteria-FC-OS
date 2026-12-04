using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204126000_TrainingHubAiCohortDemand")]
public sealed class TrainingHubAiCohortDemand : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN cohort_ai_demand_enabled boolean NOT NULL DEFAULT false;

      -- Internal, short-lived, deduplicated demand signals. No identity,
      -- answers, raw events, scores, birth dates or free text in worker briefs.
      CREATE TABLE hub.training_cohort_demand_signals(
        learner_id uuid NOT NULL REFERENCES hub.training_learners(id) ON DELETE CASCADE,
        week_start date NOT NULL CHECK(extract(isodow FROM week_start)=1),
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        locale text NOT NULL CHECK(locale IN ('el','en')),
        focus text NOT NULL CHECK(focus IN ('passing_decisions','passing_execution')),
        PRIMARY KEY(learner_id,week_start)
      );
      CREATE INDEX ix_training_cohort_demand ON hub.training_cohort_demand_signals
        (week_start,policy_version,age_band,locale,focus);
      CREATE TABLE hub.training_cohort_demand_briefs(
        week_start date NOT NULL CHECK(extract(isodow FROM week_start)=1),
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        locale text NOT NULL CHECK(locale IN ('el','en')),
        focus text NOT NULL CHECK(focus IN ('passing_decisions','passing_execution')),
        brief_id uuid NOT NULL UNIQUE REFERENCES hub.ai_education_briefs(id) ON DELETE RESTRICT,
        PRIMARY KEY(week_start,policy_version,age_band,locale,focus)
      );
      ALTER TABLE hub.training_cohort_demand_signals ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_cohort_demand_briefs ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_cohort_demand_signals,hub.training_cohort_demand_briefs FROM PUBLIC;
      CREATE TRIGGER training_cohort_demand_briefs_immutable BEFORE UPDATE OR DELETE
        ON hub.training_cohort_demand_briefs FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.record_training_cohort_demand(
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
      CREATE FUNCTION hub.admin_queue_training_cohort_brief(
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
      REVOKE ALL ON FUNCTION hub.record_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz),
        hub.admin_queue_training_cohort_brief(text,text,text,text) FROM PUBLIC;
      -- No runtime EXECUTE, scheduler or provider activation yet.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_briefs)
          THEN RAISE EXCEPTION 'training_cohort_briefs_require_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_queue_training_cohort_brief(text,text,text,text);
      DROP FUNCTION hub.record_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz);
      DROP TABLE hub.training_cohort_demand_briefs;
      DROP TABLE hub.training_cohort_demand_signals;
      ALTER TABLE hub.training_delivery_release DROP COLUMN cohort_ai_demand_enabled;
      """);
}
