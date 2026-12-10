using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Versioned, prospective Academy lesson cadence. Existing assignments,
/// Fan tracks, assessment clocks and the existing minimum delays are preserved.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209131000_TrainingSchoolUnitCadence")]
public sealed class TrainingSchoolUnitCadence : Migration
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
            IF EXISTS(SELECT 1 FROM hub.training_school_cadence_events)
              OR EXISTS(SELECT 1 FROM hub.training_school_cadence WHERE revision<>0)
              OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE school_next_hours<>168 OR school_practice_hours<>48
                OR school_cadence_band IS NOT NULL OR school_cadence_all_revision<>0 OR school_cadence_band_revision<>0)
              THEN RAISE EXCEPTION 'training_school_cadence_history_requires_forward_recovery'; END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(PatchRoutines(true));
        migrationBuilder.Sql("""
          DROP TRIGGER training_school_unit_cadence_guard ON hub.training_learner_units;
          DROP FUNCTION hub.pin_training_school_cadence();
          DROP FUNCTION hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz);
          DROP FUNCTION hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid);
          ALTER TABLE hub.training_learner_units DROP CONSTRAINT training_school_cadence_pin_shape,
            DROP COLUMN school_next_hours,DROP COLUMN school_practice_hours,DROP COLUMN school_cadence_band,
            DROP COLUMN school_cadence_all_revision,DROP COLUMN school_cadence_band_revision;
          DROP TABLE hub.training_school_cadence_events;
          DROP TABLE hub.training_school_cadence;
          """);
    }

    private const string Schema = """
      CREATE TABLE hub.training_school_cadence (
        scope text PRIMARY KEY CHECK(scope IN ('all','U6','U8','U10','U12','U14','U16','U18')),
        revision integer NOT NULL DEFAULT 0 CHECK(revision BETWEEN 0 AND 2147483646),
        next_days integer NOT NULL DEFAULT 7 CHECK(next_days BETWEEN 7 AND 28),
        practice_hours integer NOT NULL DEFAULT 48 CHECK(practice_hours BETWEEN 48 AND 168),
        reason text,changed_by uuid REFERENCES identity.admin_accounts(id),changed_at timestamptz,
        CHECK((revision=0 AND next_days=7 AND practice_hours=48 AND reason IS NULL AND changed_by IS NULL AND changed_at IS NULL)
          OR (revision>0 AND reason IS NOT NULL AND length(reason) BETWEEN 8 AND 250
            AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]' AND changed_by IS NOT NULL
            AND changed_at IS NOT NULL AND isfinite(changed_at)))
      );
      INSERT INTO hub.training_school_cadence(scope)
        SELECT unnest(ARRAY['all','U6','U8','U10','U12','U14','U16','U18']);
      CREATE TABLE hub.training_school_cadence_events (
        request_id uuid PRIMARY KEY CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        scope text NOT NULL REFERENCES hub.training_school_cadence(scope) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 2147483646),
        next_days integer NOT NULL CHECK(next_days BETWEEN 7 AND 28),
        practice_hours integer NOT NULL CHECK(practice_hours BETWEEN 48 AND 168),
        reason text NOT NULL CHECK(length(reason) BETWEEN 8 AND 250 AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at)),UNIQUE(scope,revision)
      );
      ALTER TABLE hub.training_school_cadence ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_school_cadence_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_school_cadence,hub.training_school_cadence_events FROM PUBLIC;
      CREATE TRIGGER training_school_cadence_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_school_cadence_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_school_cadence_event_no_truncate BEFORE TRUNCATE
        ON hub.training_school_cadence_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- The default is the existing 168 elapsed hours, including every
      -- historical assignment. No historical release instant is rewritten.
      ALTER TABLE hub.training_learner_units
        ADD COLUMN school_next_hours integer NOT NULL DEFAULT 168 CHECK(school_next_hours BETWEEN 168 AND 672 AND school_next_hours%24=0),
        ADD COLUMN school_practice_hours integer NOT NULL DEFAULT 48 CHECK(school_practice_hours BETWEEN 48 AND 168),
        ADD COLUMN school_cadence_band text,
        ADD COLUMN school_cadence_all_revision integer NOT NULL DEFAULT 0 CHECK(school_cadence_all_revision BETWEEN 0 AND 2147483646),
        ADD COLUMN school_cadence_band_revision integer NOT NULL DEFAULT 0 CHECK(school_cadence_band_revision BETWEEN 0 AND 2147483646),
        ADD CONSTRAINT training_school_cadence_pin_shape CHECK(
          (school_cadence_band IS NULL AND school_next_hours=168 AND school_practice_hours=48 AND school_cadence_all_revision=0 AND school_cadence_band_revision=0)
          OR (school_cadence_band IS NOT NULL AND school_cadence_band IN ('U6','U8','U10','U12','U14','U16','U18')
            AND (school_cadence_all_revision>0 OR school_cadence_band_revision>0)));

      CREATE FUNCTION hub.pin_training_school_cadence()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $pin$
      DECLARE v_kind text;v_owner text;v_band text;v_prior hub.training_learner_units%ROWTYPE;
        v_rule record;v_count integer:=0;v_hours integer:=168;v_practice integer:=48;v_all integer:=0;v_category integer:=0;
      BEGIN
        SELECT kind,organization_id INTO STRICT v_kind,v_owner FROM hub.training_learners WHERE id=NEW.learner_id;
        -- Never accept caller-supplied cadence fields. A recovery keeps the
        -- exact original elapsed-time anchor and timing evidence, including
        -- after a reviewed change of the learner's age band.
        NEW.school_next_hours:=168;NEW.school_practice_hours:=48;NEW.school_cadence_band:=NULL;
        NEW.school_cadence_all_revision:=0;NEW.school_cadence_band_revision:=0;
        IF v_kind<>'academy_player' OR v_owner<>'lefteria_fc_academy' THEN RETURN NEW; END IF;
        IF NEW.replaces_assignment_id IS NOT NULL THEN
          SELECT * INTO STRICT v_prior FROM hub.training_learner_units
            WHERE id=NEW.replaces_assignment_id AND learner_id=NEW.learner_id
              AND unit_number=NEW.unit_number AND released_at=NEW.released_at;
          NEW.school_next_hours:=v_prior.school_next_hours;
          NEW.school_practice_hours:=v_prior.school_practice_hours;
          NEW.school_cadence_band:=v_prior.school_cadence_band;
          NEW.school_cadence_all_revision:=v_prior.school_cadence_all_revision;
          NEW.school_cadence_band_revision:=v_prior.school_cadence_band_revision;
          RETURN NEW;
        END IF;
        -- All native successor paths share this insertion boundary. The
        -- existing learner lock and approval/progression checks remain.
        -- Do not accidentally bypass a longer pinned cycle on reclassification.
        SELECT * INTO v_prior FROM hub.training_learner_units
          WHERE learner_id=NEW.learner_id AND unit_number<NEW.unit_number
          ORDER BY unit_number DESC,attempt DESC LIMIT 1;
        IF FOUND AND v_prior.school_next_hours>168
          AND (NEW.released_at<v_prior.released_at+make_interval(hours=>v_prior.school_next_hours)
            OR clock_timestamp()<v_prior.released_at+make_interval(hours=>v_prior.school_next_hours))
          THEN RAISE EXCEPTION 'training_school_cadence_delayed' USING ERRCODE='P1802'; END IF;
        SELECT age_band INTO STRICT v_band FROM hub.training_unit_versions WHERE id=NEW.unit_version_id;
        FOR v_rule IN SELECT scope,revision,next_days,practice_hours FROM hub.training_school_cadence
          WHERE scope IN ('all',v_band) ORDER BY scope COLLATE "C" FOR SHARE
        LOOP
          v_count:=v_count+1;v_hours:=greatest(v_hours,v_rule.next_days*24);
          v_practice:=greatest(v_practice,v_rule.practice_hours);
          IF v_rule.scope='all' THEN v_all:=v_rule.revision; ELSE v_category:=v_rule.revision; END IF;
        END LOOP;
        IF v_count<>2 THEN RAISE EXCEPTION 'training_school_cadence_unavailable' USING ERRCODE='55000'; END IF;
        NEW.school_next_hours:=v_hours;NEW.school_practice_hours:=v_practice;
        IF v_all>0 OR v_category>0 THEN NEW.school_cadence_band:=v_band; END IF;
        NEW.school_cadence_all_revision:=v_all;NEW.school_cadence_band_revision:=v_category;
        RETURN NEW;
      END $pin$;
      REVOKE ALL ON FUNCTION hub.pin_training_school_cadence() FROM PUBLIC;
      CREATE TRIGGER training_school_unit_cadence_guard BEFORE INSERT
        ON hub.training_learner_units FOR EACH ROW EXECUTE FUNCTION hub.pin_training_school_cadence();

      CREATE FUNCTION hub.training_school_assignment_clock(_assignment uuid,_lesson_done timestamptz,
        _assessed timestamptz,_now timestamptz)
      RETURNS jsonb LANGUAGE plpgsql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $clock$
      DECLARE a hub.training_learner_units%ROWTYPE;v_clock jsonb;v_next timestamptz;
      BEGIN
        SELECT * INTO STRICT a FROM hub.training_learner_units WHERE id=_assignment;
        v_clock:=hub.training_unit_clock(a.released_at,_lesson_done,_assessed,_now);
        v_next:=a.released_at+make_interval(hours=>a.school_next_hours);
        RETURN v_clock||jsonb_build_object('practice_at',a.released_at+make_interval(hours=>a.school_practice_hours),
          'next_at',v_next,'next_ready',_assessed IS NOT NULL AND _now>=v_next);
      END $clock$;
      REVOKE ALL ON FUNCTION hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz) FROM PUBLIC;

      CREATE FUNCTION hub.admin_training_school_cadence(
        _digest text,_operation text,_scope text,_expected integer,_days integer,_practice integer,_reason text,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $admin$
      DECLARE v_actor uuid;v_role text;v_row hub.training_school_cadence%ROWTYPE;
        v_replay hub.training_school_cadence_events%ROWTYPE;v_now timestamptz;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role NOT IN ('super_admin','manager') THEN RAISE EXCEPTION 'training_school_cadence_denied' USING ERRCODE='42501'; END IF;
        IF _operation='read' THEN
          IF _scope IS NOT NULL OR _expected IS NOT NULL OR _days IS NOT NULL OR _practice IS NOT NULL OR _reason IS NOT NULL OR _request IS NOT NULL
            THEN RAISE EXCEPTION 'training_school_cadence_invalid' USING ERRCODE='22023'; END IF;
        ELSIF _operation='save' THEN
          IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_school_cadence_denied' USING ERRCODE='42501'; END IF;
          IF _scope IS NULL OR _scope NOT IN ('all','U6','U8','U10','U12','U14','U16','U18')
            OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645 OR _days IS NULL OR _days NOT BETWEEN 7 AND 28
            OR _practice IS NULL OR _practice NOT BETWEEN 48 AND 168
            OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason) OR _reason ~ '[[:cntrl:]]'
            OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
            THEN RAISE EXCEPTION 'training_school_cadence_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO STRICT v_row FROM hub.training_school_cadence WHERE scope=_scope FOR UPDATE;
          SELECT * INTO v_replay FROM hub.training_school_cadence_events WHERE request_id=_request;
          IF FOUND THEN
            IF v_replay.actor_id<>v_actor OR v_replay.scope<>_scope OR v_replay.revision<>_expected+1
              OR v_replay.next_days<>_days OR v_replay.practice_hours<>_practice OR v_replay.reason<>_reason
              THEN RAISE EXCEPTION 'training_school_cadence_conflict' USING ERRCODE='23505'; END IF;
          ELSE
            IF v_row.revision<>_expected THEN RAISE EXCEPTION 'training_school_cadence_conflict' USING ERRCODE='40001'; END IF;
            v_now:=clock_timestamp();
            UPDATE hub.training_school_cadence SET revision=_expected+1,next_days=_days,practice_hours=_practice,reason=_reason,
              changed_by=v_actor,changed_at=v_now WHERE scope=_scope;
            INSERT INTO hub.training_school_cadence_events(request_id,scope,revision,next_days,practice_hours,reason,actor_id,recorded_at)
              VALUES(_request,_scope,_expected+1,_days,_practice,_reason,v_actor,v_now);
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
              VALUES(gen_random_uuid(),'admin',v_now,v_actor,'admin.training.school_cadence.save','succeeded',
                'lefteria_fc_academy','prospective_native_lesson_cadence');
          END IF;
        ELSE RAISE EXCEPTION 'training_school_cadence_invalid' USING ERRCODE='22023'; END IF;
        RETURN jsonb_build_object('organization_id','lefteria_fc_academy','can_edit',v_role='super_admin',
          'rules',(SELECT jsonb_agg(jsonb_build_object('scope',r.scope,'revision',r.revision,'next_days',r.next_days,
            'practice_hours',r.practice_hours,'reason',CASE WHEN v_role='super_admin' THEN r.reason END,'changed_at',r.changed_at)
            ORDER BY array_position(ARRAY['all','U6','U8','U10','U12','U14','U16','U18'],r.scope))
            FROM hub.training_school_cadence r));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'training_school_cadence_denied' USING ERRCODE='42501';
      END $admin$;
      ALTER FUNCTION hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid) SET timezone='UTC';
      REVOKE ALL ON FUNCTION hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid) FROM PUBLIC;
      """;

    // Every edit has a counted, reversible source anchor. The older function
    // identities, grants, eligibility, assessment/notice clocks and approval checks stay.
    private static string PatchRoutines(bool down) => """
      DO $patch$
      DECLARE p record;definition text;old_text text;new_text text;expected integer;is_down boolean:=@@DOWN@@;
      BEGIN
        FOR p IN SELECT * FROM (VALUES
          (1,'hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)',
            'hub.training_unit_clock(v_assigned.released_at,v_completed,v_assessed.submitted_at,v_now)',
            'hub.training_school_assignment_clock(v_assigned.id,v_completed,v_assessed.submitted_at,v_now)',1),
          (2,'hub.release_training_reclassified_unit(uuid,bigint,uuid,text,text,timestamptz,text)',
            $a$v_previous.released_at+interval '168 hours'$a$,
            'v_previous.released_at+make_interval(hours=>v_previous.school_next_hours)',1),
          (3,'hub.recover_training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text)',
            'hub.training_unit_clock(v_previous.released_at,v_completed,v_assessed,',
            'hub.training_school_assignment_clock(v_previous.id,v_completed,v_assessed,',1),
          (4,'hub.process_due_training_academy_auto_release(integer)',
            $a$v_previous.released_at+interval '168 hours'$a$,
            'v_previous.released_at+make_interval(hours=>v_previous.school_next_hours)',2),
          (5,'hub.process_due_training_academy_auto_release(integer)',
            'hub.training_unit_clock(v_previous.released_at,v_lesson,v_grade,v_now)',
            'hub.training_school_assignment_clock(v_previous.id,v_lesson,v_grade,v_now)',1),
          (6,'hub.process_due_training_academy_auto_release(integer)',
            'v_issued boolean;','v_issued boolean;v_successor_hours integer;',1),
          (7,'hub.process_due_training_academy_auto_release(integer)',
            'VALUES(q.learner_id,v_id,v_unit.unit_number+1,v_now);',
            'VALUES(q.learner_id,v_id,v_unit.unit_number+1,v_now) RETURNING school_next_hours INTO v_successor_hours;',1),
          (8,'hub.process_due_training_academy_auto_release(integer)',
            $a$next_check_at=v_now+interval '168 hours'$a$,
            'next_check_at=v_now+make_interval(hours=>v_successor_hours)',1),
          (9,'hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)',
            $a$v_assignment.released_at+interval '48 hours'$a$,
            'v_assignment.released_at+make_interval(hours=>v_assignment.school_practice_hours)',1),
          (10,'hub.read_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz)',
            $a$v_assignment.released_at+interval '48 hours'$a$,
            'v_assignment.released_at+make_interval(hours=>v_assignment.school_practice_hours)',1)
        ) AS patches(n,signature,original,replacement,occurrences)
        ORDER BY CASE WHEN is_down THEN -n ELSE n END
        LOOP
          SELECT pg_get_functiondef(p.signature::regprocedure) INTO STRICT definition;
          old_text:=CASE WHEN is_down THEN p.replacement ELSE p.original END;
          new_text:=CASE WHEN is_down THEN p.original ELSE p.replacement END;
          expected:=p.occurrences;
          IF (length(definition)-length(replace(definition,old_text,'')))/length(old_text)<>expected
            THEN RAISE EXCEPTION 'training_school_cadence_anchor_changed: % / %',p.signature,p.n; END IF;
          EXECUTE replace(definition,old_text,new_text);
        END LOOP;
      END $patch$;
      """.Replace("@@DOWN@@",down?"true":"false",StringComparison.Ordinal);
}
