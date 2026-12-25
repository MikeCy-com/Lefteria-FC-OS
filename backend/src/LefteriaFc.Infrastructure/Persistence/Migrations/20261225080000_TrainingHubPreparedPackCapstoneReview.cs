using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261225080000_TrainingHubPreparedPackCapstoneReview")]
public sealed class TrainingHubPreparedPackCapstoneReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Owner-only preparatory authority. Reuse the immutable unit version,
      -- ordered lesson membership and its existing quiz fingerprint. This is
      -- not an issuance, learner access, or assessment-completion boundary.
      CREATE FUNCTION hub.current_prepared_training_pack(_unit_version uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $current$
      DECLARE v_unit hub.training_unit_versions%ROWTYPE;
        v_shape hub.training_unit_delivery_shapes%ROWTYPE;
        v_count integer;v_members jsonb;
      BEGIN
        SELECT * INTO v_unit FROM hub.training_unit_versions WHERE id=_unit_version;
        IF NOT FOUND OR v_unit.action<>'approved' THEN RETURN NULL; END IF;
        -- Same unit-slot lock as the existing curriculum review/preparation.
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||':'||
          v_unit.locale||':'||v_unit.position||':'||v_unit.unit_number,0));
        SELECT * INTO v_shape FROM hub.training_unit_delivery_shapes
          WHERE unit_version_id=_unit_version AND delivery_mode='pack_prepared';
        IF NOT FOUND OR v_shape.reviewed_at>clock_timestamp()
          OR EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.unit_version_id=_unit_version)
          THEN RETURN NULL; END IF;
        -- Lesson review locks hub.content FOR UPDATE. Lock the exact member
        -- sources before checking their latest decisions, in stable ID order.
        PERFORM c.id FROM hub.content c JOIN hub.training_unit_pack_items i ON i.lesson_content_id=c.id
          WHERE i.unit_version_id=_unit_version ORDER BY c.id FOR SHARE OF c;
        IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
          v_unit.unit_number) IS DISTINCT FROM _unit_version THEN RETURN NULL; END IF;
        PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          WHERE a.id=v_shape.reviewed_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND g.organization_id='lefteria_fc_academy' FOR SHARE OF a,g;
        IF NOT FOUND THEN RETURN NULL; END IF;
        PERFORM 1 FROM hub.training_age_policies p JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          WHERE p.version=v_unit.policy_version AND p.enabled AND p.reviewed_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND g.organization_id='lefteria_fc_academy' FOR SHARE OF p,a,g;
        IF NOT FOUND THEN RETURN NULL; END IF;
        WITH eligible AS MATERIALIZED (
          SELECT * FROM hub.current_training_lesson_bands(v_unit.policy_version,v_unit.age_band)
        )
        SELECT count(*)::integer,jsonb_agg(jsonb_build_object(
          'sequence',i.sequence,'lesson_content_id',i.lesson_content_id,
          'lesson_decision_version',i.lesson_decision_version,'revision_id',e.revision_id,
          'discipline',i.discipline) ORDER BY i.sequence)
          INTO v_count,v_members
          FROM hub.training_unit_pack_items i
          JOIN LATERAL (
            SELECT x.decision_version,x.revision_id,x.action FROM hub.training_lesson_band_events x
            WHERE x.content_id=i.lesson_content_id AND x.policy_version=i.policy_version
              AND x.age_band=i.age_band AND x.locale=i.locale
            ORDER BY x.decision_version DESC LIMIT 1
          ) e ON e.decision_version=i.lesson_decision_version AND e.action='approved'
          JOIN eligible l ON l.content_id=i.lesson_content_id AND l.revision_id=e.revision_id AND l.locale=i.locale
          WHERE i.unit_version_id=_unit_version;
        IF v_count<>v_shape.item_count OR v_members IS NULL THEN RETURN NULL; END IF;
        RETURN jsonb_build_object('unit_version_id',v_unit.id,'quiz_id',v_unit.quiz_id,
          'quiz_fingerprint',v_unit.quiz_fingerprint,'members',v_members);
      END $current$;
      REVOKE ALL ON FUNCTION hub.current_prepared_training_pack(uuid) FROM PUBLIC;

      -- One explicit whole-pack capstone review pins the already immutable
      -- unit, membership and quiz fingerprint, not a second quiz engine.
      CREATE TABLE hub.training_pack_capstone_reviews (
        unit_version_id uuid PRIMARY KEY REFERENCES hub.training_unit_delivery_shapes(unit_version_id) ON DELETE RESTRICT,
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL CHECK(isfinite(reviewed_at)),
        review_reason text NOT NULL CHECK(length(review_reason) BETWEEN 8 AND 250
          AND review_reason=btrim(review_reason) AND review_reason !~ '[[:cntrl:]]')
      );
      ALTER TABLE hub.training_pack_capstone_reviews ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_pack_capstone_reviews FROM PUBLIC;

      CREATE FUNCTION hub.guard_training_pack_capstone_review()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $guard$
      BEGIN
        IF NEW.reviewed_at IS NOT NULL
          THEN RAISE EXCEPTION 'training_pack_capstone_time_server_only' USING ERRCODE='22023'; END IF;
        IF hub.current_prepared_training_pack(NEW.unit_version_id) IS NULL
          THEN RAISE EXCEPTION 'training_pack_capstone_source_unavailable' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          WHERE a.id=NEW.reviewed_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND g.organization_id='lefteria_fc_academy' FOR SHARE OF a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_pack_capstone_denied' USING ERRCODE='42501'; END IF;
        NEW.reviewed_at:=clock_timestamp();
        RETURN NEW;
      END $guard$;
      REVOKE ALL ON FUNCTION hub.guard_training_pack_capstone_review() FROM PUBLIC;
      CREATE TRIGGER training_pack_capstone_review_guard BEFORE INSERT ON hub.training_pack_capstone_reviews
        FOR EACH ROW EXECUTE FUNCTION hub.guard_training_pack_capstone_review();
      CREATE TRIGGER training_pack_capstone_review_immutable BEFORE UPDATE OR DELETE ON hub.training_pack_capstone_reviews
        FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_pack_capstone_review_no_truncate BEFORE TRUNCATE ON hub.training_pack_capstone_reviews
        FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_review_training_pack_capstone(
        _digest text,_unit_version uuid,_expected jsonb,_reason text,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid;v_role text;v_current jsonb;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_pack_capstone_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available' THEN RAISE EXCEPTION 'training_review_disabled' USING ERRCODE='55000'; END IF;
        IF _unit_version IS NULL OR _expected IS NULL OR jsonb_typeof(_expected)<>'object'
          OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason)
          OR _reason ~ '[[:cntrl:]]' OR _attested IS DISTINCT FROM true
          THEN RAISE EXCEPTION 'training_pack_capstone_invalid' USING ERRCODE='22023'; END IF;
        v_current:=hub.current_prepared_training_pack(_unit_version);
        IF v_current IS NULL THEN RAISE EXCEPTION 'training_pack_capstone_source_unavailable' USING ERRCODE='42501'; END IF;
        IF _expected IS DISTINCT FROM v_current
          THEN RAISE EXCEPTION 'training_pack_capstone_stale' USING ERRCODE='40001'; END IF;
        IF EXISTS(SELECT 1 FROM hub.training_pack_capstone_reviews WHERE unit_version_id=_unit_version)
          THEN RAISE EXCEPTION 'training_pack_capstone_already_reviewed' USING ERRCODE='55000'; END IF;
        INSERT INTO hub.training_pack_capstone_reviews(unit_version_id,reviewed_by,review_reason)
          VALUES(_unit_version,v_actor,_reason);
        RETURN jsonb_build_object('status','capstone_reviewed','unit_version_id',_unit_version,
          'delivery_enabled',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_pack_capstone_denied' USING ERRCODE='42501';
      END $review$;
      REVOKE ALL ON FUNCTION hub.admin_review_training_pack_capstone(text,uuid,jsonb,text,boolean) FROM PUBLIC;

      -- Preparatory evidence only. A true result never removes the worker,
      -- assignment or scalar completion holds, or proves safe pack issuance.
      CREATE FUNCTION hub.training_pack_capstone_current(_unit_version uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $eligible$
      BEGIN
        IF hub.current_prepared_training_pack(_unit_version) IS NULL THEN RETURN false; END IF;
        PERFORM 1 FROM hub.training_pack_capstone_reviews v JOIN identity.admin_accounts a ON a.id=v.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
          WHERE v.unit_version_id=_unit_version AND v.reviewed_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND g.organization_id='lefteria_fc_academy' FOR SHARE OF a,g;
        RETURN FOUND;
      END $eligible$;
      REVOKE ALL ON FUNCTION hub.training_pack_capstone_current(uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      LOCK TABLE hub.training_pack_capstone_reviews IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_pack_capstone_reviews)
          THEN RAISE EXCEPTION 'training_pack_capstone_history_requires_forward_recovery' USING ERRCODE='55000'; END IF;
      END $protect$;
      DROP FUNCTION hub.training_pack_capstone_current(uuid);
      DROP FUNCTION hub.admin_review_training_pack_capstone(text,uuid,jsonb,text,boolean);
      DROP TABLE hub.training_pack_capstone_reviews;
      DROP FUNCTION hub.guard_training_pack_capstone_review();
      DROP FUNCTION hub.current_prepared_training_pack(uuid);
      """);
}
