using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208023000_MatchRotationClock")]
public sealed class MatchRotationClock : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.match_rotation_clocks (
        kind text NOT NULL DEFAULT 'match' CHECK(kind='match'),
        match_id varchar(128) COLLATE "C" PRIMARY KEY,
        host_id varchar(128) COLLATE "C" NOT NULL,
        status text NOT NULL CHECK(status IN ('running','paused','finished')),
        version integer NOT NULL CHECK(version>0),
        confirmed_step integer NOT NULL DEFAULT 0 CHECK(confirmed_step>=0),
        duration_seconds integer NOT NULL CHECK(duration_seconds BETWEEN 60 AND 10800),
        accumulated interval NOT NULL DEFAULT interval '0' CHECK(accumulated>=interval '0'),
        running_since timestamptz,
        periods jsonb NOT NULL CHECK(jsonb_typeof(periods)='array' AND jsonb_array_length(periods)>0),
        CHECK((status='running')=(running_since IS NOT NULL)),
        FOREIGN KEY(kind,match_id) REFERENCES club.match_workspaces(kind,match_id) ON DELETE RESTRICT
      );
      CREATE TABLE club.match_rotation_events (
        match_id varchar(128) COLLATE "C" NOT NULL REFERENCES club.match_rotation_clocks(match_id),
        version integer NOT NULL, action text NOT NULL CHECK(action IN ('start','pause','resume','confirm','finish')),
        step integer NOT NULL, elapsed_seconds integer NOT NULL CHECK(elapsed_seconds>=0),
        actor uuid NOT NULL REFERENCES identity.mobile_identities(id),
        recorded_at timestamptz NOT NULL,
        PRIMARY KEY(match_id,version)
      );
      ALTER TABLE club.match_rotation_clocks ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.match_rotation_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.match_rotation_clocks,club.match_rotation_events FROM PUBLIC;

      -- Same balanced circular schedule shown by the pre-match planner. On-field
      -- counts include the goalkeeper. Preserve kickoff order for each interval.
      CREATE FUNCTION club.build_match_rotation_periods(_minutes integer,_format integer,_ids jsonb)
      RETURNS jsonb LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $plan$
      DECLARE ids text[]; n integer; k integer; seconds integer; cycle integer; blocks integer;
        starts integer; ends integer; field_ids text[]; previous text[]:=ARRAY[]::text[]; result jsonb:='[]';
      BEGIN
        IF _minutes IS NULL OR _minutes NOT BETWEEN 1 AND 180 OR _format IS NULL OR _format NOT IN (5,7,9,11)
          OR jsonb_typeof(_ids) IS DISTINCT FROM 'array' OR jsonb_array_length(_ids) NOT BETWEEN 1 AND 60
          THEN RAISE EXCEPTION 'rotation_parameters' USING ERRCODE='22023'; END IF;
        SELECT array_agg(id ORDER BY ord) INTO ids FROM jsonb_array_elements_text(_ids) WITH ORDINALITY a(id,ord);
        n:=cardinality(ids); k:=least(_format,n); seconds:=60*_minutes;
        IF (SELECT count(DISTINCT id) FROM unnest(ids) id)<>n THEN RAISE EXCEPTION 'duplicate_attendee' USING ERRCODE='22023'; END IF;
        cycle:=n/gcd(n,k);
        blocks:=CASE WHEN n=k THEN 1 ELSE cycle*ceil(seconds::numeric/(cycle*600))::integer END;
        FOR b IN 0..blocks-1 LOOP
          starts:=b*(seconds/blocks)+least(b,seconds%blocks);
          ends:=(b+1)*(seconds/blocks)+least(b+1,seconds%blocks);
          field_ids:=ARRAY(SELECT ids[(b*k+i)%n+1] FROM generate_series(0,k-1) i ORDER BY i);
          result:=result||jsonb_build_array(jsonb_build_object('start_seconds',starts,'end_seconds',ends,
            'on_field',field_ids,'enter',ARRAY(SELECT id FROM unnest(field_ids) WITH ORDINALITY a(id,ord)
              WHERE id<>ALL(previous) ORDER BY ord),'leave',ARRAY(SELECT id FROM unnest(previous) WITH ORDINALITY a(id,ord)
              WHERE id<>ALL(field_ids) ORDER BY ord)));
          previous:=field_ids;
        END LOOP;
        RETURN result;
      END $plan$;
      REVOKE ALL ON FUNCTION club.build_match_rotation_periods(integer,integer,jsonb) FROM PUBLIC;

      CREATE FUNCTION club.lock_started_match_roster() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $lock$
      BEGIN
        IF (OLD.squad IS DISTINCT FROM NEW.squad OR OLD.attendance_ids IS DISTINCT FROM NEW.attendance_ids
          OR OLD.rotation_order IS DISTINCT FROM NEW.rotation_order)
          AND EXISTS(SELECT 1 FROM club.match_rotation_clocks WHERE match_id=OLD.match_id)
          THEN RAISE EXCEPTION 'live_match_roster_locked' USING ERRCODE='40001'; END IF;
        RETURN NEW;
      END $lock$;
      CREATE TRIGGER lock_started_match_roster BEFORE UPDATE OF squad,attendance_ids,rotation_order ON club.match_workspaces
        FOR EACH ROW EXECUTE FUNCTION club.lock_started_match_roster();
      REVOKE ALL ON FUNCTION club.lock_started_match_roster() FROM PUBLIC;

      CREATE FUNCTION club.mobile_match_rotation_clock(_actor uuid,_phone text,_role text,_expires timestamptz,
        _match text,_action text,_version integer,_step integer) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $clock$
      DECLARE w club.match_workspaces%ROWTYPE; c club.match_rotation_clocks%ROWTYPE; scope record;
        sampled timestamptz; elapsed interval; total integer; seconds integer; plan jsonb; timing jsonb;
        players jsonb; did_change boolean:=false;
      BEGIN
        IF _role IS DISTINCT FROM 'coach' THEN RAISE EXCEPTION 'coach_required' USING ERRCODE='42501'; END IF;
        IF _action IS NULL OR _action NOT IN ('read','start','pause','resume','confirm','finish')
          OR (_action='read')<>(_version IS NULL) OR (_action='confirm')<>(_step IS NOT NULL)
          OR _step<1 OR _version<0 THEN RAISE EXCEPTION 'clock_command' USING ERRCODE='22023'; END IF;
        SELECT * INTO STRICT scope FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        IF scope.owner IS DISTINCT FROM 'lefteria_fc_academy' THEN RAISE EXCEPTION 'academy_only' USING ERRCODE='42501'; END IF;
        IF _action<>'read' THEN
          PERFORM 1 FROM club.calendar_items WHERE kind='match' AND id=_match
            AND NOT is_archived AND NOT is_cancelled AND lower(coalesce(status,'')) NOT IN ('cancelled','canceled','postponed') FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'match_unavailable' USING ERRCODE='42501'; END IF;
          SELECT * INTO STRICT scope FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        END IF;
        -- Serialize kickoff with attendance confirmation. Concurrent readers may share the workspace row.
        IF _action='read' THEN
          SELECT * INTO w FROM club.match_workspaces WHERE kind='match' AND match_id=_match FOR SHARE;
        ELSE
          SELECT * INTO w FROM club.match_workspaces WHERE kind='match' AND match_id=_match FOR UPDATE;
        END IF;
        IF w.host_id IS DISTINCT FROM scope.host OR w.organization_id IS DISTINCT FROM scope.owner
          THEN RAISE EXCEPTION 'workspace_unavailable' USING ERRCODE='42501'; END IF;
        timing:=club.read_mobile_match_timing(_actor,_phone,_role,_expires,_match);
        IF timing->>'frozen' IS DISTINCT FROM 'true' OR jsonb_typeof(timing->'attendance_ids') IS DISTINCT FROM 'array'
          THEN RAISE EXCEPTION 'attendance_required' USING ERRCODE='40001'; END IF;
        SELECT * INTO c FROM club.match_rotation_clocks WHERE match_id=_match;
        IF c.match_id IS NOT NULL AND c.host_id IS DISTINCT FROM scope.host THEN RAISE EXCEPTION 'host_changed' USING ERRCODE='42501'; END IF;
        sampled:=clock_timestamp();
        IF c.match_id IS NULL THEN
          total:=(timing->>'duration_minutes')::integer*60;
          plan:=club.build_match_rotation_periods(total/60,(timing->>'players_on_field')::integer,timing->'attendance_ids');
          c.version:=w.version; c.status:='ready'; c.confirmed_step:=0; seconds:=0;
          IF _action='start' AND _version=w.version AND w.state='selected' AND NOT scope.completed
            AND scope.day=(sampled AT TIME ZONE 'Asia/Nicosia')::date THEN
            INSERT INTO club.match_rotation_clocks(match_id,host_id,status,version,duration_seconds,running_since,periods)
              VALUES(_match,scope.host,'running',w.version+1,total,sampled,plan) RETURNING * INTO c;
            did_change:=true;
          ELSIF _action<>'read' THEN RAISE EXCEPTION 'clock_not_ready' USING ERRCODE='40001'; END IF;
        ELSE
          plan:=c.periods; total:=c.duration_seconds;
          elapsed:=least(make_interval(secs=>total),c.accumulated+CASE WHEN c.status='running'
            THEN greatest(interval '0',sampled-c.running_since) ELSE interval '0' END);
          seconds:=floor(extract(epoch FROM elapsed))::integer;
          IF _action='confirm' AND _step<=c.confirmed_step THEN
            -- Device retry after a committed acknowledgment; never advances another step.
            NULL;
          ELSIF _action<>'read' THEN
            IF _version IS DISTINCT FROM c.version OR c.status='finished' OR (scope.completed AND _action<>'finish')
              THEN RAISE EXCEPTION 'clock_changed' USING ERRCODE='40001'; END IF;
            CASE
              WHEN _action='pause' AND c.status='running' AND seconds<total THEN
                c.status:='paused'; c.accumulated:=elapsed; c.running_since:=NULL;
              WHEN _action='resume' AND c.status='paused' AND seconds<total THEN
                c.status:='running'; c.running_since:=sampled;
              WHEN _action='confirm' AND c.status='running' AND _step=c.confirmed_step+1 AND _step<jsonb_array_length(plan)
                AND seconds>=(plan->_step->>'start_seconds')::integer AND seconds<total THEN c.confirmed_step:=_step;
              WHEN _action='finish' THEN c.status:='finished'; c.accumulated:=elapsed; c.running_since:=NULL;
              ELSE RAISE EXCEPTION 'clock_action_unavailable' USING ERRCODE='40001';
            END CASE;
            UPDATE club.match_rotation_clocks SET status=c.status,confirmed_step=c.confirmed_step,
              running_since=c.running_since,accumulated=c.accumulated,version=version+1 WHERE match_id=_match RETURNING * INTO c;
            did_change:=true;
          END IF;
        END IF;
        IF did_change AND _action='finish' THEN
          -- Preserve imported and published records. A confirmed whistle belongs to the
          -- private match workspace and opens one existing matchday reporting window.
          INSERT INTO club.matchday_windows(match_id,finished_at,opened_by) VALUES(_match,sampled,_actor)
            ON CONFLICT(match_id) DO NOTHING;
          UPDATE club.calendar_items SET rotation_finished_at=(SELECT finished_at FROM club.matchday_windows WHERE match_id=_match)
            WHERE kind='match' AND id=_match AND organization_id=scope.owner AND rotation_finished_at IS NULL;
        END IF;
        IF did_change THEN
          INSERT INTO club.match_rotation_events(match_id,version,action,step,elapsed_seconds,actor,recorded_at)
            VALUES(_match,c.version,_action,c.confirmed_step,seconds,_actor,sampled);
        END IF;
        SELECT jsonb_agg(jsonb_build_object('id',r.player_id,'name',r.player_name,'number',r.shirt_number) ORDER BY a.ord)
          INTO players FROM jsonb_array_elements_text(timing->'attendance_ids') WITH ORDINALITY a(id,ord)
          JOIN club.match_workspace_roster(scope.owner,scope.host,_match) r ON r.player_id=a.id;
        IF jsonb_array_length(coalesce(players,'[]'::jsonb))<>jsonb_array_length(timing->'attendance_ids')
          THEN RAISE EXCEPTION 'current_attendees_changed' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status',c.status,'version',c.version,'elapsed_seconds',seconds,'duration_seconds',total,
          'server_time',sampled,'confirmed_step',c.confirmed_step,'periods',plan,'players',players);
      END $clock$;
      REVOKE ALL ON FUNCTION club.mobile_match_rotation_clock(uuid,text,text,timestamptz,text,text,integer,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN IF EXISTS(SELECT 1 FROM club.match_rotation_clocks) THEN
        RAISE EXCEPTION 'Recorded match clocks require forward recovery.'; END IF; END $protect$;
      DROP FUNCTION club.mobile_match_rotation_clock(uuid,text,text,timestamptz,text,text,integer,integer);
      DROP TRIGGER lock_started_match_roster ON club.match_workspaces;
      DROP FUNCTION club.lock_started_match_roster(),club.build_match_rotation_periods(integer,integer,jsonb);
      DROP TABLE club.match_rotation_events,club.match_rotation_clocks;
      """);
}
