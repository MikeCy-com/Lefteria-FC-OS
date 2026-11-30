using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Attendance-scoped matchday intake and voting. A verified completion
/// time is recorded once, never inferred from an import or score correction.
/// Pending reports do not mutate official coach statistics.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130061000_MatchdayMemberParticipation")]
public sealed class MatchdayMemberParticipation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.matchday_windows(
        kind varchar(16) NOT NULL DEFAULT 'match' CHECK(kind='match'),
        match_id varchar(128) COLLATE "C" PRIMARY KEY,
        finished_at timestamptz NOT NULL,
        opened_by uuid NOT NULL REFERENCES identity.mobile_identities(id),
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        FOREIGN KEY(kind,match_id) REFERENCES club.match_workspaces(kind,match_id) ON DELETE RESTRICT,
        CHECK(finished_at<=recorded_at AND recorded_at<finished_at+interval '48 hours')
      );
      CREATE TABLE club.matchday_reports(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        match_id varchar(128) COLLATE "C" NOT NULL REFERENCES club.matchday_windows(match_id) ON DELETE RESTRICT,
        player_id varchar(128) COLLATE "C" NOT NULL REFERENCES club.players(id) ON DELETE RESTRICT,
        submitter_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        request_id uuid NOT NULL,
        minutes_played integer NOT NULL CHECK(minutes_played BETWEEN 0 AND 180),
        goals integer NOT NULL CHECK(goals BETWEEN 0 AND 50),
        assists integer NOT NULL CHECK(assists BETWEEN 0 AND 50),
        status text NOT NULL DEFAULT 'pending' CHECK(status IN ('pending','approved','rejected')),
        submitted_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        UNIQUE(match_id,submitter_id,request_id),
        CHECK(minutes_played>0 OR (goals=0 AND assists=0))
      );
      CREATE UNIQUE INDEX uq_matchday_pending_report
        ON club.matchday_reports(match_id,player_id) WHERE status='pending';
      CREATE TABLE club.matchday_ballots(
        match_id varchar(128) COLLATE "C" NOT NULL REFERENCES club.matchday_windows(match_id) ON DELETE RESTRICT,
        voter_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        player_id varchar(128) COLLATE "C" NOT NULL REFERENCES club.players(id) ON DELETE RESTRICT,
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(match_id,voter_id)
      );
      ALTER TABLE club.matchday_windows ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.matchday_reports ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.matchday_ballots ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.matchday_windows,club.matchday_reports,club.matchday_ballots FROM PUBLIC;

      -- A member's own active player links are independently rechecked for each
      -- read/write, including approved and delegated current guardian claims.
      CREATE FUNCTION club.matchday_member_players(_actor uuid,_phone text,_role text,
        _expires timestamptz,_owner text)
      RETURNS TABLE(player_id text) LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $members$
        WITH actor AS (
          SELECT i.id,i.normalized_phone,i.role FROM identity.mobile_identities i
          WHERE i.id=_actor AND i.normalized_phone=_phone AND i.role=_role
            AND i.is_active AND _role IN ('parent','player') AND _expires>statement_timestamp()
        ), linked AS (
          SELECT p.id::text AS pid FROM actor i
          JOIN identity.mobile_record_links l ON l.identity_id=i.id AND l.role=i.role AND l.normalized_phone=i.normalized_phone
          JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
            AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
          JOIN club.players p ON p.id=l.record_id AND p.organization_id=_owner
          WHERE l.collection='players' AND ((i.role='parent' AND l.kind='guardian') OR (i.role='player' AND l.kind='player_own'))
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          UNION
          SELECT g.player_id::text FROM actor i
          CROSS JOIN LATERAL identity.current_phone_granted_children(i.id,i.normalized_phone,i.role,_expires) g
          WHERE i.role='parent' AND g.organization_id=_owner
        )
        SELECT pid FROM linked WHERE _role='parent' OR (SELECT count(*) FROM linked)=1
      $members$;
      REVOKE ALL ON FUNCTION club.matchday_member_players(uuid,text,text,timestamptz,text) FROM PUBLIC;

      CREATE FUNCTION club.open_mobile_matchday_window(_actor uuid,_phone text,_role text,_expires timestamptz,
        _match text,_finished timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $open$
      DECLARE v_owner text;v_host text;v_day date;v_completed boolean;w club.match_workspaces%ROWTYPE;v_finish timestamptz;
      BEGIN
        PERFORM * FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        PERFORM 1 FROM club.calendar_items WHERE kind='match' AND id=_match FOR UPDATE;
        SELECT owner,host,day,completed INTO STRICT v_owner,v_host,v_day,v_completed
          FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        SELECT * INTO w FROM club.match_workspaces WHERE kind='match' AND match_id=_match
          AND organization_id=v_owner AND host_id=v_host FOR UPDATE;
        IF NOT FOUND OR NOT v_completed OR w.attendance_ids IS NULL OR jsonb_array_length(w.attendance_ids)=0
          OR NOT w.timing_frozen OR w.duration_minutes IS NULL
          THEN RAISE EXCEPTION 'matchday_attendance_or_completion_missing' USING ERRCODE='40001'; END IF;
        IF _finished IS NULL OR _finished>clock_timestamp() OR clock_timestamp()>=_finished+interval '48 hours'
          OR (_finished AT TIME ZONE 'Asia/Nicosia')::date<>v_day
          THEN RAISE EXCEPTION 'matchday_finish_invalid' USING ERRCODE='22023'; END IF;
        INSERT INTO club.matchday_windows(match_id,finished_at,opened_by)
          VALUES(_match,_finished,_actor) ON CONFLICT(match_id) DO NOTHING;
        SELECT finished_at INTO STRICT v_finish FROM club.matchday_windows WHERE match_id=_match;
        IF v_finish IS DISTINCT FROM _finished
          THEN RAISE EXCEPTION 'matchday_window_already_fixed' USING ERRCODE='40001'; END IF;
        RETURN jsonb_build_object('match_id',_match,'finished_at',v_finish,'closes_at',v_finish+interval '48 hours');
      END $open$;
      REVOKE ALL ON FUNCTION club.open_mobile_matchday_window(uuid,text,text,timestamptz,text,timestamptz) FROM PUBLIC;

      -- Exact match and frozen actual attendance, never RSVP or current team
      -- membership alone. No private reports or ballots of another account.
      CREATE FUNCTION club.require_member_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text)
      RETURNS TABLE(owner text,host text,closes_at timestamptz,attendance jsonb,duration integer,own_players jsonb)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $gate$
      BEGIN
        IF _actor IS NULL OR _role NOT IN ('parent','player') OR _match IS NULL
          OR length(_match) NOT BETWEEN 1 AND 128 OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'matchday_member_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_actor AND i.normalized_phone=_phone
          AND i.role=_role AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'matchday_member_denied' USING ERRCODE='42501'; END IF;
        SELECT w.organization_id,w.host_id,d.finished_at+interval '48 hours',w.attendance_ids,w.duration_minutes
        INTO owner,host,closes_at,attendance,duration
        FROM club.matchday_windows d JOIN club.match_workspaces w ON w.match_id=d.match_id AND w.kind='match'
        JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id AND c.organization_id=w.organization_id
        WHERE d.match_id=_match AND NOT c.is_cancelled AND NOT c.is_archived
          AND lower(c.status) IN ('completed','finished','ft','final')
          AND w.timing_frozen AND w.duration_minutes IS NOT NULL AND w.attendance_ids IS NOT NULL
          AND (SELECT count(*) FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id)=1
          AND EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id
            AND s.organization_id=w.organization_id AND s.record_id=w.host_id
            AND s.scope_kind=CASE WHEN w.organization_id='lefteria_fc' THEN 'team' ELSE 'group' END)
        FOR SHARE OF d,w,c;
        IF NOT FOUND THEN RAISE EXCEPTION 'matchday_member_denied' USING ERRCODE='42501'; END IF;
        SELECT coalesce(jsonb_agg(p.player_id ORDER BY p.player_id),'[]'::jsonb) INTO own_players
          FROM club.matchday_member_players(_actor,_phone,_role,_expires,owner) p
          WHERE attendance ? p.player_id;
        IF jsonb_array_length(own_players)=0 OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'matchday_member_denied' USING ERRCODE='42501'; END IF;
        RETURN NEXT;
      END $gate$;
      REVOKE ALL ON FUNCTION club.require_member_matchday(uuid,text,text,timestamptz,text) FROM PUBLIC;

      CREATE FUNCTION club.read_mobile_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE g record;v_open boolean;v_players jsonb;v_reports jsonb;v_vote text;v_winners jsonb;
      BEGIN
        SELECT * INTO STRICT g FROM club.require_member_matchday(_actor,_phone,_role,_expires,_match);
        v_open:=clock_timestamp()<g.closes_at;
        SELECT coalesce(jsonb_agg(jsonb_build_object('id',p.id,'name',p.name,'number',p.number)
          ORDER BY p.name,p.id),'[]'::jsonb) INTO v_players
          FROM club.players p WHERE p.organization_id=g.owner AND g.attendance ? p.id::text;
        SELECT coalesce(jsonb_agg(jsonb_build_object('id',r.id,'request_id',r.request_id,'player_id',r.player_id,'minutes_played',r.minutes_played,
          'goals',r.goals,'assists',r.assists,'status',r.status) ORDER BY r.submitted_at DESC,r.id),'[]'::jsonb)
          INTO v_reports FROM club.matchday_reports r WHERE r.match_id=_match AND r.submitter_id=_actor
            AND g.own_players ? r.player_id::text;
        SELECT b.player_id INTO v_vote FROM club.matchday_ballots b WHERE b.match_id=_match AND b.voter_id=_actor;
        -- No interim leaderboard or voter identities; report every tied winner after close.
        IF NOT v_open THEN
          WITH tally AS (
            SELECT b.player_id,count(*) AS votes FROM club.matchday_ballots b
            WHERE b.match_id=_match AND g.attendance ? b.player_id::text GROUP BY b.player_id
          )
          SELECT coalesce(jsonb_agg(jsonb_build_object('player_id',t.player_id,'votes',t.votes) ORDER BY t.player_id),'[]'::jsonb)
            INTO v_winners FROM tally t WHERE t.votes=(SELECT max(votes) FROM tally);
        ELSE v_winners:='[]'::jsonb; END IF;
        RETURN jsonb_build_object('match_id',_match,'organization_id',g.owner,'closes_at',g.closes_at,
          'open',v_open,'duration_minutes',g.duration,'own_player_ids',g.own_players,'candidates',v_players,
          'reports',v_reports,'my_vote_player_id',v_vote,'winners',v_winners);
      END $read$;
      REVOKE ALL ON FUNCTION club.read_mobile_matchday(uuid,text,text,timestamptz,text) FROM PUBLIC;

      CREATE FUNCTION club.write_mobile_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text,
        _action text,_player text,_request uuid,_minutes integer,_goals integer,_assists integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $write$
      DECLARE g record;old club.matchday_reports%ROWTYPE;
      BEGIN
        SELECT * INTO STRICT g FROM club.require_member_matchday(_actor,_phone,_role,_expires,_match);
        IF clock_timestamp()>=g.closes_at THEN RAISE EXCEPTION 'matchday_window_closed' USING ERRCODE='40001'; END IF;
        IF _player IS NULL OR NOT (g.attendance ? _player) OR NOT EXISTS(
          SELECT 1 FROM club.players p WHERE p.id=_player AND p.organization_id=g.owner)
          THEN RAISE EXCEPTION 'matchday_candidate_denied' USING ERRCODE='42501'; END IF;
        IF _action='vote' THEN
          IF _request IS NOT NULL OR _minutes IS NOT NULL OR _goals IS NOT NULL OR _assists IS NOT NULL
            THEN RAISE EXCEPTION 'matchday_vote_invalid' USING ERRCODE='22023'; END IF;
          INSERT INTO club.matchday_ballots(match_id,voter_id,player_id) VALUES(_match,_actor,_player)
            ON CONFLICT(match_id,voter_id) DO UPDATE SET player_id=EXCLUDED.player_id,updated_at=clock_timestamp();
        ELSIF _action='submit' THEN
          IF NOT (g.own_players ? _player) THEN RAISE EXCEPTION 'matchday_report_denied' USING ERRCODE='42501'; END IF;
          IF _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'::uuid
            OR _minutes IS NULL OR _minutes NOT BETWEEN 0 AND g.duration
            OR _goals IS NULL OR _goals NOT BETWEEN 0 AND 50 OR _assists IS NULL OR _assists NOT BETWEEN 0 AND 50
            OR (_minutes=0 AND (_goals>0 OR _assists>0))
            THEN RAISE EXCEPTION 'matchday_report_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO old FROM club.matchday_reports WHERE match_id=_match AND submitter_id=_actor AND request_id=_request;
          IF FOUND THEN
            IF old.player_id<>_player OR old.minutes_played<>_minutes OR old.goals<>_goals OR old.assists<>_assists
              THEN RAISE EXCEPTION 'matchday_request_conflict' USING ERRCODE='40001'; END IF;
          ELSE
            IF EXISTS(SELECT 1 FROM club.matchday_reports r WHERE r.match_id=_match AND r.player_id=_player AND r.status='approved')
              THEN RAISE EXCEPTION 'matchday_report_already_approved' USING ERRCODE='40001'; END IF;
            INSERT INTO club.matchday_reports(match_id,player_id,submitter_id,request_id,minutes_played,goals,assists)
              VALUES(_match,_player,_actor,_request,_minutes,_goals,_assists);
          END IF;
        ELSE RAISE EXCEPTION 'matchday_action_invalid' USING ERRCODE='22023'; END IF;
        IF clock_timestamp()>=g.closes_at OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'matchday_window_closed' USING ERRCODE='40001'; END IF;
        RETURN club.read_mobile_matchday(_actor,_phone,_role,_expires,_match);
      END $write$;
      REVOKE ALL ON FUNCTION club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Retain private matchday participation records using forward recovery.");
}
