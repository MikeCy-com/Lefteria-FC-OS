using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261223130000_TrainingHubWeeklyPackMembership")]
public sealed class TrainingHubWeeklyPackMembership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The existing immutable unit version and its reviewed quiz remain the
      -- curriculum and capstone authority. This first slice stores a reviewed
      -- ordered lesson membership only; it does not activate pack delivery.
      ALTER TABLE hub.training_unit_versions ADD CONSTRAINT training_unit_pack_version_scope
        UNIQUE(id,policy_version,age_band,locale);

      -- A unique delivery-shape seal serializes legacy release against pack
      -- preparation, even when two transactions race. Legacy markers carry
      -- no new review or completion claim and do not rewrite old evidence.
      CREATE TABLE hub.training_unit_delivery_shapes (
        unit_version_id uuid PRIMARY KEY,
        policy_version integer NOT NULL,
        age_band text NOT NULL,
        locale text NOT NULL,
        delivery_mode text NOT NULL CHECK(delivery_mode IN ('legacy','pack_prepared')),
        item_count integer NOT NULL,
        reviewed_by uuid REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz,
        review_reason text,
        UNIQUE(unit_version_id,policy_version,age_band,locale,delivery_mode,item_count),
        FOREIGN KEY(unit_version_id,policy_version,age_band,locale)
          REFERENCES hub.training_unit_versions(id,policy_version,age_band,locale) ON DELETE RESTRICT,
        CHECK((delivery_mode='legacy' AND item_count=0 AND reviewed_by IS NULL
          AND reviewed_at IS NULL AND review_reason IS NULL) OR
          (delivery_mode='pack_prepared' AND item_count BETWEEN 2 AND 20 AND reviewed_by IS NOT NULL
           AND reviewed_at IS NOT NULL AND isfinite(reviewed_at) AND review_reason IS NOT NULL
           AND length(review_reason) BETWEEN 8 AND 250 AND review_reason=btrim(review_reason)
           AND review_reason !~ '[[:cntrl:]]'))
      );
      CREATE TABLE hub.training_unit_pack_items (
        unit_version_id uuid NOT NULL,
        sequence integer NOT NULL,
        policy_version integer NOT NULL,
        age_band text NOT NULL,
        locale text NOT NULL,
        delivery_mode text NOT NULL DEFAULT 'pack_prepared' CHECK(delivery_mode='pack_prepared'),
        item_count integer NOT NULL CHECK(item_count BETWEEN 2 AND 20),
        lesson_content_id uuid NOT NULL,
        lesson_decision_version integer NOT NULL CHECK(lesson_decision_version>0),
        discipline text NOT NULL CHECK(discipline IN ('technical','tactical','physical')),
        CHECK(sequence BETWEEN 1 AND item_count),
        PRIMARY KEY(unit_version_id,sequence),
        UNIQUE(unit_version_id,lesson_content_id),
        -- The header is inserted last, after all items have been validated.
        -- Its fixed count and the bounded unique sequence slots prevent any
        -- later addition. An incomplete transaction cannot commit an item.
        CONSTRAINT training_unit_pack_item_shape_fk
          FOREIGN KEY(unit_version_id,policy_version,age_band,locale,delivery_mode,item_count)
          REFERENCES hub.training_unit_delivery_shapes(unit_version_id,policy_version,age_band,locale,delivery_mode,item_count)
          ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED,
        FOREIGN KEY(lesson_content_id,policy_version,age_band,locale,lesson_decision_version)
          REFERENCES hub.training_lesson_band_events(content_id,policy_version,age_band,locale,decision_version)
          ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_unit_delivery_shapes ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_unit_pack_items ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_unit_delivery_shapes,hub.training_unit_pack_items FROM PUBLIC;
      CREATE TRIGGER training_unit_delivery_shape_immutable BEFORE UPDATE OR DELETE
        ON hub.training_unit_delivery_shapes FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_unit_pack_item_immutable BEFORE UPDATE OR DELETE
        ON hub.training_unit_pack_items FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_unit_delivery_shape_no_truncate BEFORE TRUNCATE
        ON hub.training_unit_delivery_shapes FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_unit_pack_item_no_truncate BEFORE TRUNCATE
        ON hub.training_unit_pack_items FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Seal only complete ordered memberships for an as-yet-unissued
      -- approved version. The first item is the existing reviewed anchor.
      CREATE FUNCTION hub.validate_training_unit_pack_seal()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $seal$
      DECLARE v_unit hub.training_unit_versions%ROWTYPE;v_count integer;v_min integer;v_max integer;
      BEGIN
        IF NEW.delivery_mode='legacy' THEN RETURN NEW; END IF;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=NEW.unit_version_id;
        IF v_unit.action<>'approved' OR EXISTS(SELECT 1 FROM hub.training_learner_units a
          WHERE a.unit_version_id=NEW.unit_version_id)
          THEN RAISE EXCEPTION 'training_pack_version_unavailable' USING ERRCODE='55000'; END IF;
        SELECT count(*)::integer,min(sequence),max(sequence) INTO v_count,v_min,v_max
          FROM hub.training_unit_pack_items WHERE unit_version_id=NEW.unit_version_id;
        IF v_count<>NEW.item_count OR v_min IS DISTINCT FROM 1 OR v_max IS DISTINCT FROM NEW.item_count
          OR NOT EXISTS(SELECT 1 FROM hub.training_unit_pack_items i
            WHERE i.unit_version_id=NEW.unit_version_id AND i.sequence=1
              AND i.lesson_content_id=v_unit.lesson_content_id AND i.lesson_decision_version=v_unit.lesson_decision_version)
          OR EXISTS(SELECT 1 FROM hub.training_unit_pack_items i
            JOIN hub.training_lesson_band_events e ON e.content_id=i.lesson_content_id
              AND e.policy_version=i.policy_version AND e.age_band=i.age_band AND e.locale=i.locale
              AND e.decision_version=i.lesson_decision_version
            WHERE i.unit_version_id=NEW.unit_version_id AND e.action<>'approved')
          THEN RAISE EXCEPTION 'training_pack_membership_invalid' USING ERRCODE='22023'; END IF;
        RETURN NEW;
      END $seal$;
      REVOKE ALL ON FUNCTION hub.validate_training_unit_pack_seal() FROM PUBLIC;
      CREATE TRIGGER training_unit_pack_seal BEFORE INSERT ON hub.training_unit_delivery_shapes
        FOR EACH ROW EXECUTE FUNCTION hub.validate_training_unit_pack_seal();

      INSERT INTO hub.training_unit_delivery_shapes(unit_version_id,policy_version,age_band,locale,delivery_mode,item_count)
        SELECT DISTINCT v.id,v.policy_version,v.age_band,v.locale,'legacy',0
          FROM hub.training_learner_units a JOIN hub.training_unit_versions v ON v.id=a.unit_version_id;

      -- Existing release paths can still create only legacy assignments.
      -- A prepared pack cannot be consumed as a single-lesson assignment.
      -- No runtime grants or activation path are introduced for pack writes.
      CREATE FUNCTION hub.guard_training_unit_delivery_shape()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $guard$
      BEGIN
        INSERT INTO hub.training_unit_delivery_shapes(unit_version_id,policy_version,age_band,locale,delivery_mode,item_count)
          SELECT v.id,v.policy_version,v.age_band,v.locale,'legacy',0
          FROM hub.training_unit_versions v WHERE v.id=NEW.unit_version_id
          ON CONFLICT(unit_version_id) DO NOTHING;
        IF NOT EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes s
          WHERE s.unit_version_id=NEW.unit_version_id AND s.delivery_mode='legacy')
          THEN RAISE EXCEPTION 'training_pack_delivery_not_enabled' USING ERRCODE='55000'; END IF;
        RETURN NEW;
      END $guard$;
      REVOKE ALL ON FUNCTION hub.guard_training_unit_delivery_shape() FROM PUBLIC;
      CREATE TRIGGER training_00_unit_delivery_shape_guard BEFORE INSERT ON hub.training_learner_units
        FOR EACH ROW EXECUTE FUNCTION hub.guard_training_unit_delivery_shape();

      -- Private preparatory writer: authenticate through the existing Academy
      -- review authority and pin exact current lesson decisions. Array order
      -- defines sequence; discipline is an explicit reviewed classification,
      -- not an inferred mapping from the old lesson topic vocabulary.
      CREATE FUNCTION hub.admin_prepare_training_unit_pack(
        _digest text,_unit_version uuid,_items jsonb,_reason text,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $prepare$
      DECLARE v_actor uuid;v_role text;v_unit hub.training_unit_versions%ROWTYPE;
        v_item jsonb;v_ordinal bigint;v_count integer;v_content uuid;v_decision integer;
        v_event hub.training_lesson_band_events%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_pack_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available' THEN RAISE EXCEPTION 'training_review_disabled' USING ERRCODE='55000'; END IF;
        IF _unit_version IS NULL OR _items IS NULL OR jsonb_typeof(_items)<>'array'
          OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason)
          OR _reason ~ '[[:cntrl:]]' OR _attested IS DISTINCT FROM true
          THEN RAISE EXCEPTION 'training_pack_invalid' USING ERRCODE='22023'; END IF;
        v_count:=jsonb_array_length(_items);
        IF v_count NOT BETWEEN 2 AND 20 THEN RAISE EXCEPTION 'training_pack_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=_unit_version;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||':'||
          v_unit.locale||':'||v_unit.position||':'||v_unit.unit_number,0));
        IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
          v_unit.unit_number) IS DISTINCT FROM v_unit.id
          THEN RAISE EXCEPTION 'training_pack_source_unavailable' USING ERRCODE='42501'; END IF;
        IF EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes WHERE unit_version_id=v_unit.id)
          OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_version_id=v_unit.id)
          THEN RAISE EXCEPTION 'training_pack_version_sealed' USING ERRCODE='55000'; END IF;
        FOR v_item,v_ordinal IN SELECT value,ordinality FROM jsonb_array_elements(_items) WITH ORDINALITY LOOP
          IF jsonb_typeof(v_item) IS DISTINCT FROM 'object'
            THEN RAISE EXCEPTION 'training_pack_invalid' USING ERRCODE='22023'; END IF;
          IF (SELECT array_agg(k ORDER BY k) FROM jsonb_object_keys(v_item) AS keys(k))
                IS DISTINCT FROM ARRAY['discipline','lesson_content_id','lesson_decision_version']::text[]
            OR jsonb_typeof(v_item->'discipline') IS DISTINCT FROM 'string'
            OR v_item->>'discipline' NOT IN ('technical','tactical','physical')
            OR jsonb_typeof(v_item->'lesson_content_id') IS DISTINCT FROM 'string'
            OR (v_item->>'lesson_content_id') !~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
            OR jsonb_typeof(v_item->'lesson_decision_version') IS DISTINCT FROM 'number'
            OR (v_item->>'lesson_decision_version') !~ '^[1-9][0-9]{0,9}$'
            THEN RAISE EXCEPTION 'training_pack_invalid' USING ERRCODE='22023'; END IF;
          IF (v_item->>'lesson_decision_version')::bigint>2147483647
            THEN RAISE EXCEPTION 'training_pack_invalid' USING ERRCODE='22023'; END IF;
          v_content:=(v_item->>'lesson_content_id')::uuid;
          v_decision:=(v_item->>'lesson_decision_version')::integer;
          IF v_ordinal=1 AND (v_content<>v_unit.lesson_content_id OR v_decision<>v_unit.lesson_decision_version)
            THEN RAISE EXCEPTION 'training_pack_anchor_mismatch' USING ERRCODE='22023'; END IF;
          IF EXISTS(SELECT 1 FROM hub.training_unit_pack_items i
            WHERE i.unit_version_id=v_unit.id AND i.lesson_content_id=v_content)
            THEN RAISE EXCEPTION 'training_pack_duplicate_lesson' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM hub.content c WHERE c.id=v_content AND c.organization_id='lefteria_fc_academy' FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_pack_lesson_unavailable' USING ERRCODE='42501'; END IF;
          SELECT * INTO v_event FROM hub.training_lesson_band_events e WHERE e.content_id=v_content
            AND e.policy_version=v_unit.policy_version AND e.age_band=v_unit.age_band AND e.locale=v_unit.locale
            ORDER BY e.decision_version DESC LIMIT 1;
          IF NOT FOUND OR v_event.decision_version<>v_decision OR v_event.action<>'approved'
            OR NOT EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(v_unit.policy_version,v_unit.age_band) e
              WHERE e.content_id=v_content AND e.revision_id=v_event.revision_id AND e.locale=v_unit.locale)
            THEN RAISE EXCEPTION 'training_pack_lesson_unavailable' USING ERRCODE='42501'; END IF;
          INSERT INTO hub.training_unit_pack_items(unit_version_id,sequence,policy_version,age_band,locale,item_count,
            lesson_content_id,lesson_decision_version,discipline)
            VALUES(v_unit.id,v_ordinal::integer,v_unit.policy_version,v_unit.age_band,v_unit.locale,v_count,
              v_content,v_decision,v_item->>'discipline');
        END LOOP;
        INSERT INTO hub.training_unit_delivery_shapes(unit_version_id,policy_version,age_band,locale,delivery_mode,item_count,
          reviewed_by,reviewed_at,review_reason)
          VALUES(v_unit.id,v_unit.policy_version,v_unit.age_band,v_unit.locale,'pack_prepared',v_count,
            v_actor,clock_timestamp(),_reason);
        RETURN jsonb_build_object('status','prepared','unit_version_id',v_unit.id,'item_count',v_count,
          'delivery_enabled',false);
      END $prepare$;
      REVOKE ALL ON FUNCTION hub.admin_prepare_training_unit_pack(text,uuid,jsonb,text,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes WHERE delivery_mode='pack_prepared')
          OR EXISTS(SELECT 1 FROM hub.training_unit_pack_items)
          THEN RAISE EXCEPTION 'training_pack_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP TRIGGER training_00_unit_delivery_shape_guard ON hub.training_learner_units;
      DROP FUNCTION hub.guard_training_unit_delivery_shape();
      DROP FUNCTION hub.admin_prepare_training_unit_pack(text,uuid,jsonb,text,boolean);
      DROP TRIGGER training_unit_pack_seal ON hub.training_unit_delivery_shapes;
      DROP FUNCTION hub.validate_training_unit_pack_seal();
      DROP TABLE hub.training_unit_pack_items;
      DROP TABLE hub.training_unit_delivery_shapes;
      ALTER TABLE hub.training_unit_versions DROP CONSTRAINT training_unit_pack_version_scope;
      """);
}
