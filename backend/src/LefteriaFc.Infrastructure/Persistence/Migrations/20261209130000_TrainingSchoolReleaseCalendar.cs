using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Prospective Academy native lesson-release calendar. Existing
/// curriculum, enrolment, safety and assessment clocks remain authoritative.
/// No rule or release is activated by migration.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209130000_TrainingSchoolReleaseCalendar")]
public sealed class TrainingSchoolReleaseCalendar : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE hub.training_school_calendar (
        scope text PRIMARY KEY CHECK(scope IN ('all','U6','U8','U10','U12','U14','U16','U18')),
        revision integer NOT NULL DEFAULT 0 CHECK(revision BETWEEN 0 AND 2147483646),
        mode text NOT NULL DEFAULT 'normal' CHECK(mode IN ('normal','paused','not_before')),
        not_before timestamptz,
        reason text,
        changed_by uuid REFERENCES identity.admin_accounts(id),
        changed_at timestamptz,
        CHECK((mode='not_before' AND not_before IS NOT NULL AND isfinite(not_before))
          OR (mode<>'not_before' AND not_before IS NULL)),
        CHECK((revision=0 AND mode='normal' AND reason IS NULL AND changed_by IS NULL AND changed_at IS NULL)
          OR (revision>0 AND reason IS NOT NULL AND length(reason) BETWEEN 8 AND 250
            AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]' AND changed_by IS NOT NULL
            AND changed_at IS NOT NULL AND isfinite(changed_at)))
      );
      INSERT INTO hub.training_school_calendar(scope)
        SELECT unnest(ARRAY['all','U6','U8','U10','U12','U14','U16','U18']);
      CREATE TABLE hub.training_school_calendar_events (
        request_id uuid PRIMARY KEY CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        scope text NOT NULL REFERENCES hub.training_school_calendar(scope) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 2147483646),
        mode text NOT NULL CHECK(mode IN ('normal','paused','not_before')),
        not_before timestamptz,
        reason text NOT NULL CHECK(length(reason) BETWEEN 8 AND 250 AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at)),
        CHECK((mode='not_before' AND not_before IS NOT NULL AND isfinite(not_before))
          OR (mode<>'not_before' AND not_before IS NULL)),
        UNIQUE(scope,revision)
      );
      ALTER TABLE hub.training_school_calendar ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_school_calendar_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_school_calendar,hub.training_school_calendar_events FROM PUBLIC;
      CREATE TRIGGER training_school_calendar_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_school_calendar_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_school_calendar_event_no_truncate BEFORE TRUNCATE
        ON hub.training_school_calendar_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- A release must satisfy both the all-school and exact age-band rules.
      -- Lock existing rows rather than rely on an unlocked snapshot. This
      -- also detects stale snapshots at stricter transaction isolation.
      CREATE FUNCTION hub.training_school_release_permitted(_band text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $calendar$
      DECLARE r record;v_count integer:=0;v_allowed boolean:=true;v_now timestamptz;
      BEGIN
        IF _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18') THEN RETURN false; END IF;
        FOR r IN SELECT scope,mode,not_before FROM hub.training_school_calendar
          WHERE scope IN ('all',_band) ORDER BY scope COLLATE "C" FOR SHARE
        LOOP
          v_count:=v_count+1;
          v_now:=clock_timestamp();
          IF r.mode='paused' OR (r.mode='not_before' AND r.not_before>v_now)
            THEN v_allowed:=false; END IF;
        END LOOP;
        RETURN v_count=2 AND v_allowed;
      END $calendar$;
      REVOKE ALL ON FUNCTION hub.training_school_release_permitted(text) FROM PUBLIC;

      CREATE FUNCTION hub.enforce_training_school_calendar()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $guard$
      DECLARE v_kind text;v_owner text;v_band text;
      BEGIN
        SELECT kind,organization_id INTO STRICT v_kind,v_owner
          FROM hub.training_learners WHERE id=NEW.learner_id;
        -- A same-week replacement restores a previously released assignment.
        -- Never delay a recovery, a completion, or an already issued unit.
        IF v_kind<>'academy_player' OR v_owner<>'lefteria_fc_academy'
          OR NEW.replaces_assignment_id IS NOT NULL THEN RETURN NEW; END IF;
        SELECT age_band INTO STRICT v_band FROM hub.training_unit_versions WHERE id=NEW.unit_version_id;
        IF NOT hub.training_school_release_permitted(v_band) THEN
          RAISE EXCEPTION 'training_school_release_delayed' USING ERRCODE='P1802';
        END IF;
        RETURN NEW;
      END $guard$;
      REVOKE ALL ON FUNCTION hub.enforce_training_school_calendar() FROM PUBLIC;
      CREATE TRIGGER training_school_calendar_release_guard BEFORE INSERT
        ON hub.training_learner_units FOR EACH ROW EXECUTE FUNCTION hub.enforce_training_school_calendar();

      -- Retain the existing manual delivery projection. A rejected release
      -- rolls back the nested operation and returns its already supported
      -- material-free locked state, never an assignment or leaked answers.
      DO $patch$
      DECLARE definition text;anchor text:='RETURN v_result;';
      BEGIN
        SELECT pg_get_functiondef('hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)'::regprocedure)
          INTO STRICT definition;
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
          OR strpos(definition,'hub.assert_training_academy_youth_delivery(')=0
          OR strpos(definition,'P1802')<>0
          THEN RAISE EXCEPTION 'training_school_manual_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,anchor||E'\n      EXCEPTION WHEN SQLSTATE ''P1802'' THEN\n        IF _role IS DISTINCT FROM ''player'' OR _operation NOT IN (''release'',''advance'') THEN RAISE; END IF;\n        RETURN jsonb_build_object(''status'',''locked'');');

        -- The automatic path checks the same locked calendar before inserting.
        -- Its existing 15-minute retry is retained; a paused band must not
        -- abort a worker batch or repeatedly consume the same due queue slot.
        SELECT pg_get_functiondef('hub.process_due_training_academy_auto_release(integer)'::regprocedure)
          INTO STRICT definition;
        anchor:='INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
          OR strpos(definition,'EXIT decision;')=0 OR strpos(definition,'v_next hub.training_unit_versions%ROWTYPE')=0
          OR strpos(definition,'training_school_release_permitted')<>0
          THEN RAISE EXCEPTION 'training_school_worker_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,'IF NOT hub.training_school_release_permitted(v_next.age_band) THEN EXIT decision; END IF;'||E'\n              '||anchor);
      END $patch$;

      -- This control cannot broaden eligibility or grant access. School-wide
      -- writes remain Super Admin only. Territory managers may read the
      -- non-personal calendar, but are not given school-wide write authority.
      CREATE FUNCTION hub.admin_training_school_calendar(
        _digest text,_operation text,_scope text,_expected integer,_mode text,
        _not_before timestamptz,_reason text,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $admin$
      DECLARE v_actor uuid;v_role text;v_row hub.training_school_calendar%ROWTYPE;
        v_replay hub.training_school_calendar_events%ROWTYPE;v_now timestamptz;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role NOT IN ('super_admin','manager') THEN
          RAISE EXCEPTION 'training_school_calendar_denied' USING ERRCODE='42501'; END IF;
        IF _operation='read' THEN
          IF _scope IS NOT NULL OR _expected IS NOT NULL OR _mode IS NOT NULL OR _not_before IS NOT NULL
            OR _reason IS NOT NULL OR _request IS NOT NULL
            THEN RAISE EXCEPTION 'training_school_calendar_invalid' USING ERRCODE='22023'; END IF;
        ELSIF _operation='save' THEN
          IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_school_calendar_denied' USING ERRCODE='42501'; END IF;
          IF _scope IS NULL OR _scope NOT IN ('all','U6','U8','U10','U12','U14','U16','U18')
            OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
            OR _mode IS NULL OR _mode NOT IN ('normal','paused','not_before')
            OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason) OR _reason ~ '[[:cntrl:]]'
            OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
            OR (_mode='not_before' AND (_not_before IS NULL OR NOT isfinite(_not_before)))
            OR (_mode<>'not_before' AND _not_before IS NOT NULL)
            THEN RAISE EXCEPTION 'training_school_calendar_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO STRICT v_row FROM hub.training_school_calendar WHERE scope=_scope FOR UPDATE;
          SELECT * INTO v_replay FROM hub.training_school_calendar_events WHERE request_id=_request;
          IF FOUND THEN
            IF v_replay.actor_id<>v_actor OR v_replay.scope<>_scope OR v_replay.revision<>_expected+1
              OR v_replay.mode<>_mode OR v_replay.not_before IS DISTINCT FROM _not_before OR v_replay.reason<>_reason
              THEN RAISE EXCEPTION 'training_school_calendar_conflict' USING ERRCODE='23505'; END IF;
          ELSE
            IF v_row.revision<>_expected THEN RAISE EXCEPTION 'training_school_calendar_conflict' USING ERRCODE='40001'; END IF;
            v_now:=clock_timestamp();
            IF _mode='not_before' AND (_not_before<=v_now OR _not_before>v_now+interval '730 days')
              THEN RAISE EXCEPTION 'training_school_calendar_invalid' USING ERRCODE='22023'; END IF;
            UPDATE hub.training_school_calendar SET revision=_expected+1,mode=_mode,not_before=_not_before,
              reason=_reason,changed_by=v_actor,changed_at=v_now WHERE scope=_scope;
            INSERT INTO hub.training_school_calendar_events(request_id,scope,revision,mode,not_before,reason,actor_id,recorded_at)
              VALUES(_request,_scope,_expected+1,_mode,_not_before,_reason,v_actor,v_now);
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
              VALUES(gen_random_uuid(),'admin',v_now,v_actor,'admin.training.school_calendar.save','succeeded',
                'lefteria_fc_academy','prospective_native_lesson_calendar');
          END IF;
        ELSE
          RAISE EXCEPTION 'training_school_calendar_invalid' USING ERRCODE='22023';
        END IF;
        RETURN jsonb_build_object('organization_id','lefteria_fc_academy','can_edit',v_role='super_admin',
          'evaluated_at',clock_timestamp(),'rules',(SELECT jsonb_agg(jsonb_build_object('scope',r.scope,'revision',r.revision,'mode',r.mode,
            'not_before',r.not_before,'reason',CASE WHEN v_role='super_admin' THEN r.reason END,
            'changed_at',r.changed_at) ORDER BY array_position(ARRAY['all','U6','U8','U10','U12','U14','U16','U18'],r.scope))
            FROM hub.training_school_calendar r));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_school_calendar_denied' USING ERRCODE='42501';
      END $admin$;
      ALTER FUNCTION hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid) SET timezone='UTC';
      REVOKE ALL ON FUNCTION hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_school_calendar_events) OR EXISTS(SELECT 1 FROM hub.training_school_calendar WHERE revision<>0)
          THEN RAISE EXCEPTION 'training_school_calendar_history_requires_forward_recovery'; END IF;
      END $protect$;
      DO $restore$
      DECLARE definition text;anchor text;
      BEGIN
        SELECT pg_get_functiondef('hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)'::regprocedure)
          INTO STRICT definition;
        anchor:=E'\n      EXCEPTION WHEN SQLSTATE ''P1802'' THEN\n        IF _role IS DISTINCT FROM ''player'' OR _operation NOT IN (''release'',''advance'') THEN RAISE; END IF;\n        RETURN jsonb_build_object(''status'',''locked'');';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1 THEN RAISE EXCEPTION 'training_school_manual_restore_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,'');
        SELECT pg_get_functiondef('hub.process_due_training_academy_auto_release(integer)'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_next.age_band) THEN EXIT decision; END IF;'||E'\n              ';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1 THEN RAISE EXCEPTION 'training_school_worker_restore_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,'');
      END $restore$;
      DROP TRIGGER training_school_calendar_release_guard ON hub.training_learner_units;
      DROP FUNCTION hub.enforce_training_school_calendar();
      DROP FUNCTION hub.training_school_release_permitted(text);
      DROP FUNCTION hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid);
      DROP TABLE hub.training_school_calendar_events;
      DROP TABLE hub.training_school_calendar;
      """);
}
