using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Prospective, version-pinned Academy assessment opening. Existing
/// assignments and Fan clocks retain 96 hours; reminders remain in-app only.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214060000_TrainingSchoolAssessmentTiming")]
public sealed class TrainingSchoolAssessmentTiming : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Schema);
        migrationBuilder.Sql(PatchRoutines(false));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          DO $protect$ BEGIN
            IF EXISTS(SELECT 1 FROM hub.training_school_assessment_events)
              OR EXISTS(SELECT 1 FROM hub.training_school_assessment WHERE revision<>0)
              OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE school_assessment_hours<>96
                OR school_assessment_band IS NOT NULL OR school_assessment_all_revision<>0 OR school_assessment_band_revision<>0)
              THEN RAISE EXCEPTION 'training_school_assessment_history_requires_forward_recovery'; END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(PatchRoutines(true));
        migrationBuilder.Sql("""
          DROP TRIGGER training_school_assessment_guard ON hub.training_learner_units;
          DROP FUNCTION hub.pin_training_school_assessment();
          DROP FUNCTION hub.training_school_assessment_at(uuid);
          DROP FUNCTION hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid);
          ALTER TABLE hub.training_learner_units DROP CONSTRAINT training_school_assessment_pin_shape,
            DROP COLUMN school_assessment_hours,DROP COLUMN school_assessment_band,
            DROP COLUMN school_assessment_all_revision,DROP COLUMN school_assessment_band_revision;
          DROP TABLE hub.training_school_assessment_events;
          DROP TABLE hub.training_school_assessment;
          """);
    }

    private const string Schema = """
      CREATE TABLE hub.training_school_assessment (
        scope text PRIMARY KEY CHECK(scope IN ('all','U6','U8','U10','U12','U14','U16','U18')),
        revision integer NOT NULL DEFAULT 0 CHECK(revision BETWEEN 0 AND 2147483646),
        quiz_hours integer NOT NULL DEFAULT 96 CHECK(quiz_hours BETWEEN 96 AND 672),
        reason text,changed_by uuid REFERENCES identity.admin_accounts(id),changed_at timestamptz,
        CHECK((revision=0 AND quiz_hours=96 AND reason IS NULL AND changed_by IS NULL AND changed_at IS NULL)
          OR (revision>0 AND reason IS NOT NULL AND length(reason) BETWEEN 8 AND 250
            AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]' AND changed_by IS NOT NULL
            AND changed_at IS NOT NULL AND isfinite(changed_at)))
      );
      INSERT INTO hub.training_school_assessment(scope)
        SELECT unnest(ARRAY['all','U6','U8','U10','U12','U14','U16','U18']);
      CREATE TABLE hub.training_school_assessment_events (
        request_id uuid PRIMARY KEY CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        scope text NOT NULL REFERENCES hub.training_school_assessment(scope) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 2147483646),
        quiz_hours integer NOT NULL CHECK(quiz_hours BETWEEN 96 AND 672),
        reason text NOT NULL CHECK(length(reason) BETWEEN 8 AND 250 AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at)),UNIQUE(scope,revision)
      );
      ALTER TABLE hub.training_school_assessment ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_school_assessment_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_school_assessment,hub.training_school_assessment_events FROM PUBLIC;
      CREATE TRIGGER training_school_assessment_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_school_assessment_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_school_assessment_event_no_truncate BEFORE TRUNCATE
        ON hub.training_school_assessment_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Constant defaults preserve every issued assignment. Existing decision,
      -- completion, grade and notice evidence is never recalculated or changed.
      ALTER TABLE hub.training_learner_units
        ADD COLUMN school_assessment_hours integer NOT NULL DEFAULT 96 CHECK(school_assessment_hours BETWEEN 96 AND 672),
        ADD COLUMN school_assessment_band text,
        ADD COLUMN school_assessment_all_revision integer NOT NULL DEFAULT 0 CHECK(school_assessment_all_revision BETWEEN 0 AND 2147483646),
        ADD COLUMN school_assessment_band_revision integer NOT NULL DEFAULT 0 CHECK(school_assessment_band_revision BETWEEN 0 AND 2147483646),
        ADD CONSTRAINT training_school_assessment_pin_shape CHECK(
          (school_assessment_band IS NULL AND school_assessment_hours=96 AND school_assessment_all_revision=0 AND school_assessment_band_revision=0)
          OR (school_assessment_band IS NOT NULL AND school_assessment_band IN ('U6','U8','U10','U12','U14','U16','U18')
            AND (school_assessment_all_revision>0 OR school_assessment_band_revision>0)));

      CREATE FUNCTION hub.pin_training_school_assessment()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $pin$
      DECLARE v_kind text;v_owner text;v_band text;v_prior hub.training_learner_units%ROWTYPE;
        v_rule record;v_count integer:=0;v_hours integer:=96;v_all integer:=0;v_category integer:=0;
      BEGIN
        SELECT kind,organization_id INTO STRICT v_kind,v_owner FROM hub.training_learners WHERE id=NEW.learner_id;
        -- This trigger depends on no other insertion trigger. Ignore supplied
        -- timing fields; only current reviewed rules or exact prior evidence
        -- may set an Academy pin. Other native tracks retain their old clock.
        NEW.school_assessment_hours:=96;NEW.school_assessment_band:=NULL;
        NEW.school_assessment_all_revision:=0;NEW.school_assessment_band_revision:=0;
        IF v_kind<>'academy_player' OR v_owner<>'lefteria_fc_academy' THEN RETURN NEW; END IF;
        IF NEW.replaces_assignment_id IS NOT NULL THEN
          SELECT * INTO STRICT v_prior FROM hub.training_learner_units
            WHERE id=NEW.replaces_assignment_id AND learner_id=NEW.learner_id
              AND unit_number=NEW.unit_number AND released_at=NEW.released_at;
          NEW.school_assessment_hours:=v_prior.school_assessment_hours;
          NEW.school_assessment_band:=v_prior.school_assessment_band;
          NEW.school_assessment_all_revision:=v_prior.school_assessment_all_revision;
          NEW.school_assessment_band_revision:=v_prior.school_assessment_band_revision;
          RETURN NEW;
        END IF;
        SELECT age_band INTO STRICT v_band FROM hub.training_unit_versions WHERE id=NEW.unit_version_id;
        FOR v_rule IN SELECT scope,revision,quiz_hours FROM hub.training_school_assessment
          WHERE scope IN ('all',v_band) ORDER BY scope COLLATE "C" FOR SHARE
        LOOP
          v_count:=v_count+1;v_hours:=greatest(v_hours,v_rule.quiz_hours);
          IF v_rule.scope='all' THEN v_all:=v_rule.revision; ELSE v_category:=v_rule.revision; END IF;
        END LOOP;
        IF v_count<>2 THEN RAISE EXCEPTION 'training_school_assessment_unavailable' USING ERRCODE='55000'; END IF;
        NEW.school_assessment_hours:=v_hours;
        IF v_all>0 OR v_category>0 THEN NEW.school_assessment_band:=v_band; END IF;
        NEW.school_assessment_all_revision:=v_all;NEW.school_assessment_band_revision:=v_category;
        RETURN NEW;
      END $pin$;
      REVOKE ALL ON FUNCTION hub.pin_training_school_assessment() FROM PUBLIC;
      CREATE TRIGGER training_school_assessment_guard BEFORE INSERT
        ON hub.training_learner_units FOR EACH ROW EXECUTE FUNCTION hub.pin_training_school_assessment();

      -- One immutable-assignment lookup for learner, completion queue and both
      -- worker paths. It grants no learner, question or notification authority.
      CREATE FUNCTION hub.training_school_assessment_at(_assignment uuid)
      RETURNS timestamptz LANGUAGE plpgsql STABLE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $opening$
      DECLARE v_released timestamptz;v_hours integer;
      BEGIN
        SELECT released_at,school_assessment_hours INTO STRICT v_released,v_hours
          FROM hub.training_learner_units WHERE id=_assignment;
        RETURN v_released+make_interval(hours=>v_hours);
      END $opening$;
      REVOKE ALL ON FUNCTION hub.training_school_assessment_at(uuid) FROM PUBLIC;

      CREATE FUNCTION hub.admin_training_school_assessment(
        _digest text,_operation text,_scope text,_expected integer,_hours integer,_reason text,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $admin$
      DECLARE v_actor uuid;v_role text;v_row hub.training_school_assessment%ROWTYPE;
        v_replay hub.training_school_assessment_events%ROWTYPE;v_now timestamptz;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role NOT IN ('super_admin','manager') THEN RAISE EXCEPTION 'training_school_assessment_denied' USING ERRCODE='42501'; END IF;
        IF _operation='read' THEN
          IF _scope IS NOT NULL OR _expected IS NOT NULL OR _hours IS NOT NULL OR _reason IS NOT NULL OR _request IS NOT NULL
            THEN RAISE EXCEPTION 'training_school_assessment_invalid' USING ERRCODE='22023'; END IF;
        ELSIF _operation='save' THEN
          IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_school_assessment_denied' USING ERRCODE='42501'; END IF;
          IF _scope IS NULL OR _scope NOT IN ('all','U6','U8','U10','U12','U14','U16','U18')
            OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
            OR _hours IS NULL OR _hours NOT BETWEEN 96 AND 672
            OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason) OR _reason ~ '[[:cntrl:]]'
            OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
            THEN RAISE EXCEPTION 'training_school_assessment_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO STRICT v_row FROM hub.training_school_assessment WHERE scope=_scope FOR UPDATE;
          SELECT * INTO v_replay FROM hub.training_school_assessment_events WHERE request_id=_request;
          IF FOUND THEN
            IF v_replay.actor_id<>v_actor OR v_replay.scope<>_scope OR v_replay.revision<>_expected+1
              OR v_replay.quiz_hours<>_hours OR v_replay.reason<>_reason
              THEN RAISE EXCEPTION 'training_school_assessment_conflict' USING ERRCODE='23505'; END IF;
          ELSE
            IF v_row.revision<>_expected THEN RAISE EXCEPTION 'training_school_assessment_conflict' USING ERRCODE='40001'; END IF;
            v_now:=clock_timestamp();
            UPDATE hub.training_school_assessment SET revision=_expected+1,quiz_hours=_hours,reason=_reason,
              changed_by=v_actor,changed_at=v_now WHERE scope=_scope;
            INSERT INTO hub.training_school_assessment_events(request_id,scope,revision,quiz_hours,reason,actor_id,recorded_at)
              VALUES(_request,_scope,_expected+1,_hours,_reason,v_actor,v_now);
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
              VALUES(gen_random_uuid(),'admin',v_now,v_actor,'admin.training.school_assessment.save','succeeded',
                'lefteria_fc_academy','prospective_native_assessment_timing');
          END IF;
        ELSE RAISE EXCEPTION 'training_school_assessment_invalid' USING ERRCODE='22023'; END IF;
        RETURN jsonb_build_object('organization_id','lefteria_fc_academy','can_edit',v_role='super_admin',
          'rules',(SELECT jsonb_agg(jsonb_build_object('scope',r.scope,'revision',r.revision,'quiz_hours',r.quiz_hours,
            'reason',CASE WHEN v_role='super_admin' THEN r.reason END,'changed_at',r.changed_at)
            ORDER BY array_position(ARRAY['all','U6','U8','U10','U12','U14','U16','U18'],r.scope))
            FROM hub.training_school_assessment r));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'training_school_assessment_denied' USING ERRCODE='42501';
      END $admin$;
      REVOKE ALL ON FUNCTION hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid) FROM PUBLIC;
      """;

    // Amend the installed routines, including the later youth facade tail
    // rechecks. Count every exact anchor and reverse in dependency order.
    private static string PatchRoutines(bool down) => """
      DO $patch$
      DECLARE p record;definition text;old_text text;new_text text;is_down boolean:=@@DOWN@@;
      BEGIN
        FOR p IN SELECT * FROM (VALUES
          (1,'hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)',
            'v_clock jsonb;v_next timestamptz;',
            'v_clock jsonb;v_next timestamptz;v_quiz timestamptz;',1),
          (2,'hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)',
            'v_clock:=hub.training_unit_clock(a.released_at,_lesson_done,_assessed,_now);',
            $a$v_clock:=hub.training_unit_clock(a.released_at,_lesson_done,_assessed,_now);
        v_quiz:=hub.training_school_assessment_at(a.id);
        IF _assessed IS NOT NULL AND _assessed<greatest(_lesson_done,v_quiz)
          THEN RAISE EXCEPTION 'training_unit_clock_invalid' USING ERRCODE='22023'; END IF;$a$,1),
          (3,'hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)',
            $a$'next_at',v_next,'next_ready',_assessed IS NOT NULL AND _now>=v_next$a$,
            $a$'quiz_at',v_quiz,'quiz_ready',_lesson_done IS NOT NULL AND _assessed IS NULL AND _now>=v_quiz,
          'next_at',v_next,'next_ready',_assessed IS NOT NULL AND _now>=v_next$a$,1),
          (4,'hub.training_queue_quiz_notice()',
            $a$a.released_at+interval '96 hours'$a$,
            'hub.training_school_assessment_at(a.id)',1),
          (5,'hub.prepare_training_quiz_notices(text,integer)',
            $a$q.released_at+interval '96 hours'$a$,
            'hub.training_school_assessment_at(q.assignment_id)',1),
          (6,'hub.prepare_training_academy_youth_quiz_notices(integer)',
            $a$q.released_at+interval '96 hours'$a$,
            'hub.training_school_assessment_at(q.assignment_id)',1),
          (7,'hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean)',
            $a$(v_page->>'released_at')::timestamptz+interval '144 hours'$a$,
            $a$greatest((v_page->>'released_at')::timestamptz+interval '144 hours',
              hub.training_school_assessment_at((v_page->>'assignment_id')::uuid)+interval '48 hours')$a$,1)
        ) AS patches(n,signature,original,replacement,occurrences)
        ORDER BY CASE WHEN is_down THEN -n ELSE n END
        LOOP
          SELECT pg_get_functiondef(p.signature::regprocedure) INTO STRICT definition;
          old_text:=CASE WHEN is_down THEN p.replacement ELSE p.original END;
          new_text:=CASE WHEN is_down THEN p.original ELSE p.replacement END;
          IF (length(definition)-length(replace(definition,old_text,'')))/length(old_text)<>p.occurrences
            THEN RAISE EXCEPTION 'training_school_assessment_anchor_changed: % / %',p.signature,p.n; END IF;
          EXECUTE replace(definition,old_text,new_text);
        END LOOP;
      END $patch$;
      """.Replace("@@DOWN@@",down?"true":"false",StringComparison.Ordinal);
}
