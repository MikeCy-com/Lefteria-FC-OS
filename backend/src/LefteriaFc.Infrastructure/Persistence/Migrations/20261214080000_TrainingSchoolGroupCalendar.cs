using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Additional prospective native Academy lesson restrictions for exact
/// canonical groups. Existing assignments, clocks and replacement history are
/// unchanged. No group decision or delivery activation is seeded.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214080000_TrainingSchoolGroupCalendar")]
public sealed class TrainingSchoolGroupCalendar : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE hub.training_school_group_calendar (
        group_id varchar(128) COLLATE "C" PRIMARY KEY,
        organization_id varchar(32) NOT NULL DEFAULT 'lefteria_fc_academy'
          CHECK(organization_id='lefteria_fc_academy'),
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 2147483646),
        mode text NOT NULL CHECK(mode IN ('normal','paused','not_before')),
        not_before timestamptz,
        reason text NOT NULL CHECK(length(reason) BETWEEN 8 AND 250
          AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        changed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        changed_at timestamptz NOT NULL CHECK(isfinite(changed_at)),
        FOREIGN KEY(organization_id,group_id)
          REFERENCES club.academy_groups(organization_id,id) ON DELETE RESTRICT,
        CHECK((mode='not_before' AND not_before IS NOT NULL AND isfinite(not_before))
          OR (mode<>'not_before' AND not_before IS NULL))
      );
      CREATE TABLE hub.training_school_group_calendar_events (
        request_id uuid PRIMARY KEY CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        group_id varchar(128) COLLATE "C" NOT NULL
          REFERENCES hub.training_school_group_calendar(group_id) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 2147483646),
        mode text NOT NULL CHECK(mode IN ('normal','paused','not_before')),
        not_before timestamptz,
        reason text NOT NULL CHECK(length(reason) BETWEEN 8 AND 250
          AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at)),
        CHECK((mode='not_before' AND not_before IS NOT NULL AND isfinite(not_before))
          OR (mode<>'not_before' AND not_before IS NULL)),
        UNIQUE(group_id,revision)
      );
      ALTER TABLE hub.training_school_group_calendar ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_school_group_calendar_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_school_group_calendar,hub.training_school_group_calendar_events FROM PUBLIC;
      CREATE TRIGGER training_school_group_calendar_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_school_group_calendar_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_school_group_calendar_event_no_truncate BEFORE TRUNCATE
        ON hub.training_school_group_calendar_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- Internal restriction, not a new identity or eligibility authority.
      -- The canonical player is the roster writer's serialization anchor.
      -- Reacquire compatible player/membership/geography locks so every insert
      -- path evaluates the complete current primary/additional membership set.
      CREATE FUNCTION hub.training_school_group_release_permitted(_learner uuid,_nonblocking boolean)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $group_calendar$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_player text;v_primary text;v_groups text[];v_group text;v_allowed boolean;
      BEGIN
        -- A lock cannot refresh a REPEATABLE READ/SERIALIZABLE snapshot of
        -- an absent first rule. Fail closed instead of silently bypassing it.
        IF _learner IS NULL OR _nonblocking IS NULL
          OR current_setting('transaction_isolation')<>'read committed' THEN RETURN false; END IF;
        IF _nonblocking THEN
          SELECT p.id,p.primary_academy_group_id INTO v_player,v_primary
            FROM hub.training_learners l JOIN club.players p
              ON p.organization_id=l.organization_id AND p.id=l.academy_player_id
            WHERE l.id=_learner AND l.organization_id=v_owner AND l.kind='academy_player'
              AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            FOR SHARE OF l,p NOWAIT;
        ELSE
          SELECT p.id,p.primary_academy_group_id INTO v_player,v_primary
            FROM hub.training_learners l JOIN club.players p
              ON p.organization_id=l.organization_id AND p.id=l.academy_player_id
            WHERE l.id=_learner AND l.organization_id=v_owner AND l.kind='academy_player'
              AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            FOR SHARE OF l,p;
        END IF;
        IF NOT FOUND THEN RETURN false; END IF;
        IF _nonblocking THEN
          PERFORM 1 FROM club.player_academy_groups m
            WHERE m.organization_id=v_owner AND m.player_id=v_player FOR SHARE NOWAIT;
        ELSE
          PERFORM 1 FROM club.player_academy_groups m
            WHERE m.organization_id=v_owner AND m.player_id=v_player FOR SHARE;
        END IF;
        SELECT array_agg(m.group_id ORDER BY m.group_id COLLATE "C") INTO v_groups FROM (
          SELECT v_primary AS group_id WHERE v_primary IS NOT NULL
          UNION
          SELECT a.academy_group_id::text FROM club.player_academy_groups a
            WHERE a.organization_id=v_owner AND a.player_id=v_player
        ) m;
        IF coalesce(cardinality(v_groups),0)=0 THEN RETURN false; END IF;
        FOREACH v_group IN ARRAY v_groups LOOP
          IF _nonblocking THEN
            PERFORM 1 FROM club.academy_group_location_assignments a
              JOIN club.academy_groups g ON g.organization_id=a.organization_id AND g.id=a.group_id
              JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
              JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
              JOIN club.football_operational_scopes s ON s.id=a.scope_id
                AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
              WHERE a.organization_id=v_owner AND a.group_id=v_group
              FOR SHARE OF a,g,c,l,s NOWAIT;
          ELSE
            PERFORM 1 FROM club.academy_group_location_assignments a
              JOIN club.academy_groups g ON g.organization_id=a.organization_id AND g.id=a.group_id
              JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
              JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
              JOIN club.football_operational_scopes s ON s.id=a.scope_id
                AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
              WHERE a.organization_id=v_owner AND a.group_id=v_group
              FOR SHARE OF a,g,c,l,s;
          END IF;
          IF NOT FOUND THEN RETURN false; END IF;
          -- Stable even when there is no settings row yet. Canonical group
          -- locks stay SHARE on both paths; no SHARE-to-UPDATE upgrade.
          IF _nonblocking THEN
            IF NOT pg_try_advisory_xact_lock_shared(hashtextextended(
              'training-school-group-calendar:'||v_owner||':'||v_group,0)) THEN RETURN false; END IF;
          ELSE
            PERFORM pg_advisory_xact_lock_shared(hashtextextended(
              'training-school-group-calendar:'||v_owner||':'||v_group,0));
          END IF;
        END LOOP;
        -- Keep this a separate statement after ALL advisory locks. At READ
        -- COMMITTED its fresh snapshot observes a first save that completed
        -- while lock acquisition waited. Do not combine lock/read in a CTE.
        SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_group_calendar r
          WHERE r.group_id=ANY(v_groups) AND (r.mode='paused'
            OR (r.mode='not_before' AND r.not_before>clock_timestamp()))) INTO v_allowed;
        RETURN v_allowed;
      EXCEPTION WHEN lock_not_available THEN RETURN false;
      END $group_calendar$;
      REVOKE ALL ON FUNCTION hub.training_school_group_release_permitted(uuid,boolean) FROM PUBLIC;

      -- Preserve the exact replacement-only exemption and every existing
      -- school/band guard. A next-unit recovery and first native cutover have
      -- no replaces_assignment_id and remain inside this insertion boundary.
      DO $patch$
      DECLARE definition text;anchor text;
      BEGIN
        SELECT pg_get_functiondef('hub.enforce_training_school_calendar()'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_band) THEN';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
          OR strpos(definition,'OR NEW.replaces_assignment_id IS NOT NULL THEN RETURN NEW;')=0
          OR strpos(definition,'training_school_group_release_permitted')<>0
          THEN RAISE EXCEPTION 'training_school_group_guard_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,
          'IF NOT hub.training_school_release_permitted(v_band) OR NOT hub.training_school_group_release_permitted(NEW.learner_id,false) THEN');
        SELECT pg_get_functiondef('hub.process_due_training_academy_auto_release(integer)'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_next.age_band) THEN EXIT decision; END IF;';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
          OR strpos(definition,'training_school_group_release_permitted')<>0
          OR strpos(definition,'training_academy_youth_cutoff_enabled')=0
          OR strpos(definition,'school_next_hours')=0
          THEN RAISE EXCEPTION 'training_school_group_worker_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,
          'IF NOT hub.training_school_release_permitted(v_next.age_band) OR NOT hub.training_school_group_release_permitted(q.learner_id,true) THEN EXIT decision; END IF;');
      END $patch$;

      CREATE FUNCTION hub.admin_training_school_group_calendar(
        _digest text,_operation text,_group_id text,_expected integer,_mode text,
        _not_before timestamptz,_reason text,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $admin$
      DECLARE v_actor uuid;v_role text;v_row hub.training_school_group_calendar%ROWTYPE;
        v_replay hub.training_school_group_calendar_events%ROWTYPE;v_now timestamptz;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN
          RAISE EXCEPTION 'training_school_group_calendar_denied' USING ERRCODE='42501'; END IF;
        IF _group_id IS NULL OR length(_group_id) NOT BETWEEN 1 AND 128
          OR _group_id<>btrim(_group_id) OR _group_id ~ '[[:cntrl:]]' THEN
          RAISE EXCEPTION 'training_school_group_calendar_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='read' THEN
          IF _expected IS NOT NULL OR _mode IS NOT NULL OR _not_before IS NOT NULL
            OR _reason IS NOT NULL OR _request IS NOT NULL THEN
            RAISE EXCEPTION 'training_school_group_calendar_invalid' USING ERRCODE='22023'; END IF;
        ELSIF _operation='save' THEN
          IF _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
            OR _mode IS NULL OR _mode NOT IN ('normal','paused','not_before')
            OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250
            OR _reason<>btrim(_reason) OR _reason ~ '[[:cntrl:]]'
            OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
            OR (_mode='not_before' AND (_not_before IS NULL OR NOT isfinite(_not_before)))
            OR (_mode<>'not_before' AND _not_before IS NOT NULL) THEN
            RAISE EXCEPTION 'training_school_group_calendar_invalid' USING ERRCODE='22023'; END IF;
          IF current_setting('transaction_isolation')<>'read committed' THEN
            RAISE EXCEPTION 'training_school_group_calendar_isolation_unavailable' USING ERRCODE='0A000'; END IF;
        ELSE
          RAISE EXCEPTION 'training_school_group_calendar_invalid' USING ERRCODE='22023';
        END IF;
        -- Global Super Admin authority permits inspecting/resetting a group
        -- after its geography is inactive. This cannot grant lesson access.
        PERFORM 1 FROM club.academy_groups g
          WHERE g.organization_id='lefteria_fc_academy' AND g.id=_group_id FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_school_group_calendar_denied' USING ERRCODE='42501'; END IF;
        IF _operation='save' THEN
          PERFORM pg_advisory_xact_lock(hashtextextended(
            'training-school-group-calendar:lefteria_fc_academy:'||_group_id,0));
          -- Separate post-lock statements are required for sparse first saves.
          SELECT * INTO v_row FROM hub.training_school_group_calendar WHERE group_id=_group_id FOR UPDATE;
          SELECT * INTO v_replay FROM hub.training_school_group_calendar_events WHERE request_id=_request;
          IF FOUND THEN
            IF v_replay.actor_id<>v_actor OR v_replay.group_id<>_group_id OR v_replay.revision<>_expected+1
              OR v_replay.mode<>_mode OR v_replay.not_before IS DISTINCT FROM _not_before
              OR v_replay.reason<>_reason THEN
              RAISE EXCEPTION 'training_school_group_calendar_conflict' USING ERRCODE='23505'; END IF;
          ELSE
            IF coalesce(v_row.revision,0)<>_expected THEN
              RAISE EXCEPTION 'training_school_group_calendar_conflict' USING ERRCODE='40001'; END IF;
            v_now:=clock_timestamp();
            IF _mode='not_before' AND (_not_before<=v_now OR _not_before>v_now+interval '730 days') THEN
              RAISE EXCEPTION 'training_school_group_calendar_invalid' USING ERRCODE='22023'; END IF;
            INSERT INTO hub.training_school_group_calendar(group_id,revision,mode,not_before,reason,changed_by,changed_at)
              VALUES(_group_id,_expected+1,_mode,_not_before,_reason,v_actor,v_now)
              ON CONFLICT(group_id) DO UPDATE SET revision=EXCLUDED.revision,mode=EXCLUDED.mode,
                not_before=EXCLUDED.not_before,reason=EXCLUDED.reason,
                changed_by=EXCLUDED.changed_by,changed_at=EXCLUDED.changed_at;
            INSERT INTO hub.training_school_group_calendar_events(request_id,group_id,revision,mode,not_before,reason,actor_id,recorded_at)
              VALUES(_request,_group_id,_expected+1,_mode,_not_before,_reason,v_actor,v_now);
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
              VALUES(gen_random_uuid(),'admin',v_now,v_actor,'admin.training.school_group_calendar.save','succeeded',
                'lefteria_fc_academy','prospective_native_group_lesson_calendar');
          END IF;
        END IF;
        SELECT * INTO v_row FROM hub.training_school_group_calendar WHERE group_id=_group_id;
        RETURN jsonb_build_object('organization_id','lefteria_fc_academy','can_edit',true,'evaluated_at',clock_timestamp(),
          'rule',jsonb_build_object('group_id',_group_id,'revision',coalesce(v_row.revision,0),
            'mode',coalesce(v_row.mode,'normal'),'not_before',v_row.not_before,'reason',v_row.reason,'changed_at',v_row.changed_at));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_school_group_calendar_denied' USING ERRCODE='42501';
      END $admin$;
      ALTER FUNCTION hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid) SET timezone='UTC';
      REVOKE ALL ON FUNCTION hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_school_group_calendar_events)
          OR EXISTS(SELECT 1 FROM hub.training_school_group_calendar) THEN
          RAISE EXCEPTION 'training_school_group_calendar_history_requires_forward_recovery'; END IF;
      END $protect$;
      DO $restore$
      DECLARE definition text;anchor text;
      BEGIN
        SELECT pg_get_functiondef('hub.enforce_training_school_calendar()'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_band) OR NOT hub.training_school_group_release_permitted(NEW.learner_id,false) THEN';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1 THEN
          RAISE EXCEPTION 'training_school_group_guard_restore_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,'IF NOT hub.training_school_release_permitted(v_band) THEN');
        SELECT pg_get_functiondef('hub.process_due_training_academy_auto_release(integer)'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_next.age_band) OR NOT hub.training_school_group_release_permitted(q.learner_id,true) THEN EXIT decision; END IF;';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1 THEN
          RAISE EXCEPTION 'training_school_group_worker_restore_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,'IF NOT hub.training_school_release_permitted(v_next.age_band) THEN EXIT decision; END IF;');
      END $restore$;
      DROP FUNCTION hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid);
      DROP FUNCTION hub.training_school_group_release_permitted(uuid,boolean);
      DROP TABLE hub.training_school_group_calendar_events;
      DROP TABLE hub.training_school_group_calendar;
      """);
}
