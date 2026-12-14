using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Additional prospective native-unit restrictions for one canonical
/// Academy player. Enrollment, issued work and reminders remain unchanged.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214120000_TrainingSchoolPlayerCalendar")]
public sealed class TrainingSchoolPlayerCalendar : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE hub.training_school_player_calendar (
        organization_id varchar(32) NOT NULL DEFAULT 'lefteria_fc_academy'
          CHECK(organization_id='lefteria_fc_academy'),
        player_id varchar(128) COLLATE "C" NOT NULL,
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 2147483646),
        mode text NOT NULL CHECK(mode IN ('normal','paused','not_before')),
        not_before timestamptz,
        reason text NOT NULL CHECK(length(reason) BETWEEN 8 AND 250
          AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        changed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        changed_at timestamptz NOT NULL CHECK(isfinite(changed_at)),
        PRIMARY KEY(organization_id,player_id),
        FOREIGN KEY(organization_id,player_id)
          REFERENCES club.players(organization_id,id) ON DELETE RESTRICT,
        CHECK((mode='not_before' AND not_before IS NOT NULL AND isfinite(not_before))
          OR (mode<>'not_before' AND not_before IS NULL))
      );
      CREATE TABLE hub.training_school_player_calendar_events (
        request_id uuid PRIMARY KEY CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
        organization_id varchar(32) NOT NULL DEFAULT 'lefteria_fc_academy'
          CHECK(organization_id='lefteria_fc_academy'),
        player_id varchar(128) COLLATE "C" NOT NULL,
        revision integer NOT NULL CHECK(revision BETWEEN 1 AND 2147483646),
        mode text NOT NULL CHECK(mode IN ('normal','paused','not_before')),
        not_before timestamptz,
        reason text NOT NULL CHECK(length(reason) BETWEEN 8 AND 250
          AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at)),
        FOREIGN KEY(organization_id,player_id)
          REFERENCES hub.training_school_player_calendar(organization_id,player_id) ON DELETE RESTRICT,
        CHECK((mode='not_before' AND not_before IS NOT NULL AND isfinite(not_before))
          OR (mode<>'not_before' AND not_before IS NULL)),
        UNIQUE(organization_id,player_id,revision)
      );
      ALTER TABLE hub.training_school_player_calendar ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_school_player_calendar_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_school_player_calendar,hub.training_school_player_calendar_events FROM PUBLIC;
      CREATE TRIGGER training_school_player_calendar_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_school_player_calendar_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_school_player_calendar_event_no_truncate BEFORE TRUNCATE
        ON hub.training_school_player_calendar_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- A restriction only. Existing manual/worker authority and school/group
      -- predicates still prove eligibility and the complete membership set.
      CREATE FUNCTION hub.training_school_player_release_permitted(_learner uuid,_nonblocking boolean)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $player_calendar$
      DECLARE v_player text;v_allowed boolean;
      BEGIN
        -- A stale stricter-isolation snapshot cannot observe a sparse first
        -- pause merely by waiting for a lock. Fail closed in that case.
        IF _learner IS NULL OR _nonblocking IS NULL
          OR current_setting('transaction_isolation')<>'read committed' THEN RETURN false; END IF;
        IF _nonblocking THEN
          SELECT p.id INTO v_player FROM hub.training_learners l JOIN club.players p
            ON p.organization_id=l.organization_id AND p.id=l.academy_player_id
            WHERE l.id=_learner AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
              AND l.fan_identity_id IS NULL AND p.team_type='Academy'
              AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            FOR SHARE OF l,p NOWAIT;
        ELSE
          SELECT p.id INTO v_player FROM hub.training_learners l JOIN club.players p
            ON p.organization_id=l.organization_id AND p.id=l.academy_player_id
            WHERE l.id=_learner AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
              AND l.fan_identity_id IS NULL AND p.team_type='Academy'
              AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            FOR SHARE OF l,p;
        END IF;
        IF NOT FOUND THEN RETURN false; END IF;
        IF _nonblocking THEN
          IF NOT pg_try_advisory_xact_lock_shared(hashtextextended(
            'training-school-player-calendar:lefteria_fc_academy:'||v_player,0)) THEN RETURN false; END IF;
        ELSE
          PERFORM pg_advisory_xact_lock_shared(hashtextextended(
            'training-school-player-calendar:lefteria_fc_academy:'||v_player,0));
        END IF;
        -- Separate post-lock statement: at READ COMMITTED this sees a first
        -- saved restriction that committed while the advisory lock waited.
        SELECT NOT EXISTS(SELECT 1 FROM hub.training_school_player_calendar r
          WHERE r.organization_id='lefteria_fc_academy' AND r.player_id=v_player
            AND (r.mode='paused' OR (r.mode='not_before' AND r.not_before>clock_timestamp()))) INTO v_allowed;
        RETURN v_allowed;
      EXCEPTION WHEN lock_not_available THEN RETURN false;
      END $player_calendar$;
      REVOKE ALL ON FUNCTION hub.training_school_player_release_permitted(uuid,boolean) FROM PUBLIC;

      DO $patch$
      DECLARE definition text;anchor text;
      BEGIN
        SELECT pg_get_functiondef('hub.enforce_training_school_calendar()'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_band) OR NOT hub.training_school_group_release_permitted(NEW.learner_id,false) THEN';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
          OR strpos(definition,'OR NEW.replaces_assignment_id IS NOT NULL THEN RETURN NEW;')=0
          OR strpos(definition,'training_school_player_release_permitted')<>0 THEN
          RAISE EXCEPTION 'training_school_player_guard_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,
          'IF NOT hub.training_school_release_permitted(v_band) OR NOT hub.training_school_group_release_permitted(NEW.learner_id,false) OR NOT hub.training_school_player_release_permitted(NEW.learner_id,false) THEN');
        SELECT pg_get_functiondef('hub.process_due_training_academy_auto_release(integer)'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_next.age_band) OR NOT hub.training_school_group_release_permitted(q.learner_id,true) THEN EXIT decision; END IF;';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
          OR strpos(definition,'training_school_player_release_permitted')<>0
          OR strpos(definition,'training_academy_youth_cutoff_enabled')=0
          OR strpos(definition,'school_next_hours')=0 THEN
          RAISE EXCEPTION 'training_school_player_worker_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,
          'IF NOT hub.training_school_release_permitted(v_next.age_band) OR NOT hub.training_school_group_release_permitted(q.learner_id,true) OR NOT hub.training_school_player_release_permitted(q.learner_id,true) THEN EXIT decision; END IF;');
      END $patch$;

      CREATE FUNCTION hub.admin_training_school_player_calendar(
        _digest text,_operation text,_player text,_expected integer,_mode text,
        _not_before timestamptz,_reason text,_request uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $admin$
      DECLARE v_actor uuid;v_role text;v_row hub.training_school_player_calendar%ROWTYPE;
        v_replay hub.training_school_player_calendar_events%ROWTYPE;v_now timestamptz;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin' THEN
          RAISE EXCEPTION 'training_school_player_calendar_denied' USING ERRCODE='42501'; END IF;
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _player<>btrim(_player) OR _player ~ '[[:cntrl:]]' THEN
          RAISE EXCEPTION 'training_school_player_calendar_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='read' THEN
          IF _expected IS NOT NULL OR _mode IS NOT NULL OR _not_before IS NOT NULL
            OR _reason IS NOT NULL OR _request IS NOT NULL THEN
            RAISE EXCEPTION 'training_school_player_calendar_invalid' USING ERRCODE='22023'; END IF;
        ELSIF _operation='save' THEN
          IF _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
            OR _mode IS NULL OR _mode NOT IN ('normal','paused','not_before')
            OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250
            OR _reason<>btrim(_reason) OR _reason ~ '[[:cntrl:]]'
            OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
            OR (_mode='not_before' AND (_not_before IS NULL OR NOT isfinite(_not_before)))
            OR (_mode<>'not_before' AND _not_before IS NOT NULL) THEN
            RAISE EXCEPTION 'training_school_player_calendar_invalid' USING ERRCODE='22023'; END IF;
          IF current_setting('transaction_isolation')<>'read committed' THEN
            RAISE EXCEPTION 'training_school_player_calendar_isolation_unavailable' USING ERRCODE='0A000'; END IF;
        ELSE
          RAISE EXCEPTION 'training_school_player_calendar_invalid' USING ERRCODE='22023';
        END IF;
        -- Existing exact canonical private-profile authority, never its
        -- payload. A restriction can be configured before enrollment or with
        -- learning disabled; no learner, enrollment or release lock is taken.
        PERFORM 1 FROM club.authorize_academy_private_profile(_digest,_player,_operation='save')
          WHERE actor_id=v_actor;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_school_player_calendar_denied' USING ERRCODE='42501'; END IF;
        IF _operation='save' THEN
          -- The canonical player stays SHARE, compatible with other savers.
          -- No SHARE-to-UPDATE upgrade or group-calendar advisory lock.
          PERFORM pg_advisory_xact_lock(hashtextextended(
            'training-school-player-calendar:lefteria_fc_academy:'||_player,0));
          SELECT * INTO v_row FROM hub.training_school_player_calendar
            WHERE organization_id='lefteria_fc_academy' AND player_id=_player FOR UPDATE;
          SELECT * INTO v_replay FROM hub.training_school_player_calendar_events WHERE request_id=_request;
          -- Time expiry is not prevented by the held session/player locks.
          PERFORM 1 FROM club.authorize_admin_football(_digest,'lefteria_fc_academy')
            WHERE actor_id=v_actor AND account_role='super_admin';
          IF NOT FOUND THEN RAISE EXCEPTION 'training_school_player_calendar_denied' USING ERRCODE='42501'; END IF;
          IF v_replay.request_id IS NOT NULL THEN
            IF v_replay.actor_id<>v_actor OR v_replay.organization_id<>'lefteria_fc_academy'
              OR v_replay.player_id<>_player OR v_replay.revision<>_expected+1
              OR v_replay.mode<>_mode OR v_replay.not_before IS DISTINCT FROM _not_before
              OR v_replay.reason<>_reason THEN
              RAISE EXCEPTION 'training_school_player_calendar_conflict' USING ERRCODE='23505'; END IF;
          ELSE
            IF coalesce(v_row.revision,0)<>_expected THEN
              RAISE EXCEPTION 'training_school_player_calendar_conflict' USING ERRCODE='40001'; END IF;
            v_now:=clock_timestamp();
            IF _mode='not_before' AND (_not_before<=v_now OR _not_before>v_now+interval '730 days') THEN
              RAISE EXCEPTION 'training_school_player_calendar_invalid' USING ERRCODE='22023'; END IF;
            INSERT INTO hub.training_school_player_calendar(organization_id,player_id,revision,mode,not_before,reason,changed_by,changed_at)
              VALUES('lefteria_fc_academy',_player,_expected+1,_mode,_not_before,_reason,v_actor,v_now)
              ON CONFLICT(organization_id,player_id) DO UPDATE SET revision=EXCLUDED.revision,mode=EXCLUDED.mode,
                not_before=EXCLUDED.not_before,reason=EXCLUDED.reason,changed_by=EXCLUDED.changed_by,changed_at=EXCLUDED.changed_at;
            INSERT INTO hub.training_school_player_calendar_events(request_id,organization_id,player_id,revision,mode,not_before,reason,actor_id,recorded_at)
              VALUES(_request,'lefteria_fc_academy',_player,_expected+1,_mode,_not_before,_reason,v_actor,v_now);
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
              VALUES(gen_random_uuid(),'admin',v_now,v_actor,'admin.training.school_player_calendar.save','succeeded',
                'lefteria_fc_academy','prospective_native_player_lesson_calendar');
          END IF;
        END IF;
        SELECT * INTO v_row FROM hub.training_school_player_calendar
          WHERE organization_id='lefteria_fc_academy' AND player_id=_player;
        PERFORM 1 FROM club.authorize_admin_football(_digest,'lefteria_fc_academy')
          WHERE actor_id=v_actor AND account_role='super_admin';
        IF NOT FOUND THEN RAISE EXCEPTION 'training_school_player_calendar_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('organization_id','lefteria_fc_academy','can_edit',true,'evaluated_at',clock_timestamp(),
          'rule',jsonb_build_object('player_id',_player,'revision',coalesce(v_row.revision,0),'mode',coalesce(v_row.mode,'normal'),
            'not_before',v_row.not_before,'reason',v_row.reason,'changed_at',v_row.changed_at));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_school_player_calendar_denied' USING ERRCODE='42501';
      END $admin$;
      REVOKE ALL ON FUNCTION hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE hub.training_school_player_calendar,hub.training_school_player_calendar_events IN ACCESS EXCLUSIVE MODE;
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_school_player_calendar_events)
          OR EXISTS(SELECT 1 FROM hub.training_school_player_calendar) THEN
          RAISE EXCEPTION 'training_school_player_calendar_history_requires_forward_recovery'; END IF;
      END $protect$;
      DO $restore$
      DECLARE definition text;anchor text;
      BEGIN
        SELECT pg_get_functiondef('hub.enforce_training_school_calendar()'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_band) OR NOT hub.training_school_group_release_permitted(NEW.learner_id,false) OR NOT hub.training_school_player_release_permitted(NEW.learner_id,false) THEN';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1 THEN
          RAISE EXCEPTION 'training_school_player_guard_restore_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,
          'IF NOT hub.training_school_release_permitted(v_band) OR NOT hub.training_school_group_release_permitted(NEW.learner_id,false) THEN');
        SELECT pg_get_functiondef('hub.process_due_training_academy_auto_release(integer)'::regprocedure) INTO STRICT definition;
        anchor:='IF NOT hub.training_school_release_permitted(v_next.age_band) OR NOT hub.training_school_group_release_permitted(q.learner_id,true) OR NOT hub.training_school_player_release_permitted(q.learner_id,true) THEN EXIT decision; END IF;';
        IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1 THEN
          RAISE EXCEPTION 'training_school_player_worker_restore_anchor_changed'; END IF;
        EXECUTE replace(definition,anchor,
          'IF NOT hub.training_school_release_permitted(v_next.age_band) OR NOT hub.training_school_group_release_permitted(q.learner_id,true) THEN EXIT decision; END IF;');
      END $restore$;
      DROP FUNCTION hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid);
      DROP FUNCTION hub.training_school_player_release_permitted(uuid,boolean);
      DROP TABLE hub.training_school_player_calendar_events;
      DROP TABLE hub.training_school_player_calendar;
      """);
}
