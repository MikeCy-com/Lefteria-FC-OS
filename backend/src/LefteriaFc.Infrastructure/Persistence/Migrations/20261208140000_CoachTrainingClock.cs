using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208140000_CoachTrainingClock")]
public sealed class CoachTrainingClock : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.training_session_clocks (
        plan_id uuid PRIMARY KEY REFERENCES club.academy_training_plan_publications(plan_id),
        steps jsonb NOT NULL CHECK(jsonb_typeof(steps)='array' AND jsonb_array_length(steps) BETWEEN 1 AND 24),
        status text NOT NULL CHECK(status IN ('running','paused','break','finished')),
        step integer NOT NULL CHECK(step>=0 AND step<jsonb_array_length(steps)),
        elapsed integer NOT NULL CHECK(elapsed>=0),
        since timestamptz,
        version integer NOT NULL CHECK(version>0),
        CHECK((status='running')=(since IS NOT NULL))
      );
      CREATE TABLE club.training_session_watches (
        fingerprint text PRIMARY KEY CHECK(fingerprint ~ '^[0-9a-f]{24}$'),
        plan_id uuid NOT NULL REFERENCES club.academy_training_plan_publications(plan_id),
        coach uuid NOT NULL REFERENCES identity.mobile_identities(id),
        device_session uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id),
        generation bigint NOT NULL CHECK(generation>0),
        session_expires timestamptz NOT NULL,
        expires_at timestamptz NOT NULL CHECK(expires_at<=session_expires),
        revoked boolean NOT NULL DEFAULT false
      );
      CREATE UNIQUE INDEX training_watch_per_coach_plan ON club.training_session_watches(coach,plan_id) WHERE NOT revoked;
      ALTER TABLE club.training_session_clocks ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.training_session_watches ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.training_session_clocks,club.training_session_watches FROM PUBLIC;

      CREATE FUNCTION club.require_training_clock_plan(_sid uuid,_generation bigint,_actor uuid,_phone text,
        _role text,_expires timestamptz,_event text)
      RETURNS club.academy_training_plan_drafts LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $scope$
      DECLARE plan_ club.academy_training_plan_drafts%ROWTYPE; rooms_ jsonb;
      BEGIN
        IF _role IS DISTINCT FROM 'coach' THEN RAISE EXCEPTION 'coach_required' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
        rooms_:=club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups';
        SELECT p.* INTO plan_
        FROM club.academy_training_plan_publications pub
        JOIN club.academy_training_plan_drafts p ON p.id=pub.plan_id AND p.organization_id=pub.organization_id
          AND p.group_id=pub.group_id AND p.version=pub.plan_version AND p.status='draft'
        JOIN club.calendar_items c ON c.id=pub.event_id AND c.kind='training' AND c.organization_id=pub.organization_id
          AND c.source_collection='os_training' AND NOT c.is_cancelled AND NOT c.is_archived
        JOIN club.calendar_item_scopes s ON s.kind=c.kind AND s.event_id=c.id AND s.organization_id=c.organization_id
          AND s.scope_kind='group' AND s.record_id=p.group_id
        JOIN club.academy_group_location_assignments a ON a.organization_id=p.organization_id AND a.group_id=p.group_id
        JOIN club.football_operational_scopes os ON os.id=a.scope_id AND os.organization_id=a.organization_id AND os.academy_city_id=a.city_id
        JOIN club.football_cities city ON city.id=a.city_id AND city.is_active
        JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=city.id AND l.is_active
        WHERE pub.event_id=_event AND pub.organization_id='lefteria_fc_academy'
          AND c.staff_day=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AND p.training_day=c.staff_day
          AND lower(coalesce(c.status,'')) NOT IN ('cancelled','canceled','postponed')
          AND NOT EXISTS(SELECT 1 FROM club.academy_training_publication_cancellations x WHERE x.plan_id=p.id)
          AND (SELECT count(*) FROM club.calendar_item_scopes other WHERE other.kind=c.kind AND other.event_id=c.id)=1
          AND EXISTS(SELECT 1 FROM jsonb_array_elements(rooms_) room WHERE room->>'kind'='academy_group'
            AND room->>'organization_id'=p.organization_id AND room->>'id'=p.group_id)
        FOR SHARE OF p,pub,c,s,a,os,city,l;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_plan_unavailable' USING ERRCODE='42501'; END IF;
        RETURN plan_;
      END $scope$;

      CREATE FUNCTION club.mobile_training_clock(_sid uuid,_generation bigint,_actor uuid,_phone text,_role text,
        _expires timestamptz,_event text,_action text,_expected integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $clock$
      DECLARE p club.academy_training_plan_drafts%ROWTYPE; clock_ club.training_session_clocks%ROWTYPE;
        delivery jsonb; duration_ integer; elapsed_ integer; now_ timestamptz; old_version integer; due boolean;
      BEGIN
        IF _action IS NULL OR _action NOT IN ('read','start','pause','resume','next','skip','finish')
          OR (_action='read')<>(_expected IS NULL) OR _expected<1 THEN
          RAISE EXCEPTION 'invalid_training_action' USING ERRCODE='22023'; END IF;
        p:=club.require_training_clock_plan(_sid,_generation,_actor,_phone,_role,_expires,_event);
        PERFORM pg_advisory_xact_lock(hashtextextended('training-session-clock/'||p.id::text,0));
        SELECT * INTO clock_ FROM club.training_session_clocks WHERE plan_id=p.id FOR UPDATE;
        now_:=clock_timestamp();
        IF NOT FOUND THEN
          delivery:=club.training_delivery_view(p);
          IF NOT club.training_delivery_complete(delivery->'drills',p.duration_minutes) THEN
            RAISE EXCEPTION 'complete_saved_sequence_required' USING ERRCODE='22023'; END IF;
          SELECT jsonb_agg(jsonb_build_object('title',drill->>'title','kind',
            CASE WHEN drill->>'category'='recovery' THEN 'recovery' ELSE 'drill' END,
            'duration_seconds',(drill->>'duration_minutes')::integer*60) ORDER BY n)
          INTO clock_.steps FROM jsonb_array_elements(delivery->'drills') WITH ORDINALITY d(drill,n);
          -- Both builder revision columns are constrained to 1..10000; the largest preview version is 100020000.
          clock_.version:=p.version*10001+(delivery->>'sequence_version')::integer;
          clock_.step:=0; clock_.elapsed:=0; clock_.status:='ready';
          IF _action<>'read' THEN
            IF _action<>'start' OR _expected<>clock_.version THEN RAISE EXCEPTION 'refresh_clock' USING ERRCODE='40001'; END IF;
            clock_.status:='running'; clock_.since:=now_; clock_.version:=clock_.version+1;
            INSERT INTO club.training_session_clocks(plan_id,steps,status,step,elapsed,since,version)
              VALUES(p.id,clock_.steps,clock_.status,0,0,now_,clock_.version);
          END IF;
          elapsed_:=0;
        ELSE
          old_version:=clock_.version;
          duration_:=(clock_.steps->clock_.step->>'duration_seconds')::integer;
          elapsed_:=least(duration_,clock_.elapsed+CASE WHEN clock_.status='running'
            THEN greatest(0,floor(extract(epoch FROM now_-clock_.since))::integer) ELSE 0 END);
          due:=clock_.status='running' AND elapsed_>=duration_;
          IF due THEN
            clock_.status:='break'; clock_.elapsed:=duration_;clock_.since:=NULL;clock_.version:=clock_.version+1;
          END IF;
          IF _action<>'read' THEN
            IF _expected<>clock_.version THEN RAISE EXCEPTION 'refresh_clock' USING ERRCODE='40001'; END IF;
            IF _action='pause' AND clock_.status='running' THEN
              clock_.status:='paused';clock_.elapsed:=elapsed_;clock_.since:=NULL;
            ELSIF _action='resume' AND clock_.status='paused' THEN
              clock_.status:='running';clock_.since:=now_;
            ELSIF _action='next' AND clock_.status IN ('running','paused') THEN
              clock_.status:='break';clock_.elapsed:=elapsed_;clock_.since:=NULL;
            ELSIF (_action='next' AND clock_.status='break') OR (_action='skip' AND clock_.status<>'finished') THEN
              IF clock_.step+1>=jsonb_array_length(clock_.steps) THEN
                clock_.status:='finished';clock_.since:=NULL;clock_.elapsed:=elapsed_;
              ELSE
                clock_.status:='running';clock_.step:=clock_.step+1;clock_.elapsed:=0;elapsed_:=0;clock_.since:=now_;
              END IF;
            ELSIF _action='finish' AND clock_.status<>'finished' THEN
              clock_.status:='finished';clock_.since:=NULL;clock_.elapsed:=elapsed_;
            ELSE RAISE EXCEPTION 'refresh_clock' USING ERRCODE='40001'; END IF;
            clock_.version:=clock_.version+1;
          END IF;
          IF clock_.version<>old_version THEN
            UPDATE club.training_session_clocks SET status=clock_.status,step=clock_.step,elapsed=clock_.elapsed,
              since=clock_.since,version=clock_.version WHERE plan_id=p.id;
          END IF;
        END IF;
        RETURN jsonb_build_object('status',clock_.status,'version',clock_.version,'step',clock_.step,
          'elapsed_seconds',elapsed_,'steps',clock_.steps);
      END $clock$;

      CREATE FUNCTION club.mobile_pair_training_watch(_sid uuid,_generation bigint,_actor uuid,_phone text,_role text,
        _expires timestamptz,_event text,_action text,_code text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $pair$
      DECLARE plan_ uuid; row_ club.training_session_watches%ROWTYPE;
      BEGIN
        IF _role IS DISTINCT FROM 'coach' OR _action IS NULL OR _action NOT IN ('status','pair','revoke')
          OR (_action='pair' AND (_code IS NULL OR _code !~ '^[0-9a-f]{24}$')) OR (_action<>'pair' AND _code IS NOT NULL)
          THEN RAISE EXCEPTION 'training_watch_request' USING ERRCODE='22023'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
        IF _action='revoke' THEN
          UPDATE club.training_session_watches w SET revoked=true FROM club.academy_training_plan_publications pub
            WHERE w.coach=_actor AND w.plan_id=pub.plan_id AND pub.event_id=_event AND NOT w.revoked;
          RETURN jsonb_build_object('paired',false,'expires_at',NULL);
        END IF;
        IF club.mobile_training_clock(_sid,_generation,_actor,_phone,_role,_expires,_event,'read',NULL)->>'status'='finished'
          AND _action='pair' THEN RAISE EXCEPTION 'finished_session' USING ERRCODE='40001'; END IF;
        SELECT plan_id INTO STRICT plan_ FROM club.academy_training_plan_publications WHERE event_id=_event;
        SELECT * INTO row_ FROM club.training_session_watches WHERE coach=_actor AND plan_id=plan_ AND NOT revoked FOR UPDATE;
        IF _action='pair' AND (row_.fingerprint IS DISTINCT FROM _code OR row_.expires_at<=clock_timestamp()
          OR row_.device_session<>_sid OR row_.generation<>_generation) THEN
          UPDATE club.training_session_watches SET revoked=true WHERE coach=_actor AND plan_id=plan_ AND NOT revoked;
          INSERT INTO club.training_session_watches(fingerprint,plan_id,coach,device_session,generation,session_expires,expires_at)
            VALUES(_code,plan_,_actor,_sid,_generation,_expires,least(_expires,clock_timestamp()+interval '4 hours')) RETURNING * INTO row_;
        END IF;
        IF row_.fingerprint IS NULL OR row_.expires_at<=clock_timestamp() OR row_.device_session<>_sid
          OR row_.generation<>_generation OR row_.session_expires<>_expires THEN RETURN jsonb_build_object('paired',false,'expires_at',NULL); END IF;
        RETURN jsonb_build_object('paired',true,'expires_at',row_.expires_at);
      END $pair$;

      CREATE FUNCTION club.watch_training_clock(_secret bytea,_action text,_expected integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $watch$
      DECLARE watch_ club.training_session_watches%ROWTYPE; phone_ text; event_ text; state_ jsonb;
      BEGIN
        IF _secret IS NULL OR octet_length(_secret)<>32 THEN RAISE EXCEPTION 'invalid_watch' USING ERRCODE='42501'; END IF;
        SELECT * INTO watch_ FROM club.training_session_watches WHERE NOT revoked AND expires_at>clock_timestamp()
          AND fingerprint=left(encode(sha256(convert_to('training:','UTF8')||_secret),'hex'),24);
        IF NOT FOUND THEN RAISE EXCEPTION 'invalid_watch' USING ERRCODE='42501'; END IF;
        SELECT normalized_phone INTO phone_ FROM identity.mobile_identities WHERE id=watch_.coach AND role='coach' AND is_active FOR SHARE;
        SELECT event_id INTO event_ FROM club.academy_training_plan_publications WHERE plan_id=watch_.plan_id;
        state_:=club.mobile_training_clock(watch_.device_session,watch_.generation,watch_.coach,phone_,'coach',watch_.session_expires,event_,_action,_expected);
        PERFORM 1 FROM club.training_session_watches WHERE fingerprint=watch_.fingerprint AND NOT revoked AND expires_at>clock_timestamp() FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'invalid_watch' USING ERRCODE='42501'; END IF;
        RETURN state_;
      END $watch$;
      REVOKE ALL ON FUNCTION club.require_training_clock_plan(uuid,bigint,uuid,text,text,timestamptz,text),
        club.mobile_training_clock(uuid,bigint,uuid,text,text,timestamptz,text,text,integer),
        club.mobile_pair_training_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
        club.watch_training_clock(bytea,text,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.watch_training_clock(bytea,text,integer),
        club.mobile_pair_training_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
        club.mobile_training_clock(uuid,bigint,uuid,text,text,timestamptz,text,text,integer),
        club.require_training_clock_plan(uuid,bigint,uuid,text,text,timestamptz,text);
      DROP TABLE club.training_session_watches,club.training_session_clocks;
      """);
}
