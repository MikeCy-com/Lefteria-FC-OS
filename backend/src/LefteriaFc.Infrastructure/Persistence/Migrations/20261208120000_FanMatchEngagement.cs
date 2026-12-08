using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208120000_FanMatchEngagement")]
public sealed class FanMatchEngagement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE club.fan_score_predictions (
          identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
          fixture_id text NOT NULL, home_score smallint NOT NULL CHECK(home_score BETWEEN 0 AND 20),
          away_score smallint NOT NULL CHECK(away_score BETWEEN 0 AND 20),
          PRIMARY KEY (identity_id,fixture_id)
        );
        CREATE INDEX fan_predictions_fixture ON club.fan_score_predictions(fixture_id);
        CREATE TABLE club.fan_fixture_ballots (
          identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
          fixture_id text NOT NULL, player_id text NOT NULL, PRIMARY KEY (identity_id,fixture_id)
        );
        CREATE INDEX fan_fixture_votes ON club.fan_fixture_ballots(fixture_id,player_id);
        ALTER TABLE club.fan_score_predictions ENABLE ROW LEVEL SECURITY;
        ALTER TABLE club.fan_fixture_ballots ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON club.fan_score_predictions,club.fan_fixture_ballots FROM PUBLIC;

        -- Match PublicFixtureClock: a missing, nonexistent or ambiguous Cyprus wall time has no kickoff.
        CREATE FUNCTION club.fan_prediction_kickoff(_day text,_time text) RETURNS timestamptz
        LANGUAGE plpgsql STABLE STRICT SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $clock$
        DECLARE wall timestamp; instant timestamptz;
        BEGIN
          IF _day !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$' OR NOT pg_input_is_valid(_day,'date')
              OR _time !~ '^([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9])?$' THEN RETURN NULL; END IF;
          wall:=_day::date+_time::time;
          instant:=wall AT TIME ZONE 'Asia/Nicosia';
          IF instant AT TIME ZONE 'Asia/Nicosia'<>wall
              OR (instant-interval '1 hour') AT TIME ZONE 'Asia/Nicosia'=wall
              OR (instant+interval '1 hour') AT TIME ZONE 'Asia/Nicosia'=wall THEN RETURN NULL; END IF;
          RETURN instant;
        END $clock$;
        REVOKE ALL ON FUNCTION club.fan_prediction_kickoff(text,text) FROM PUBLIC;
        -- Keep the versioned permalink projection independently replaceable by its published rollback/replay procedure.
        CREATE FUNCTION club.fan_published_fixtures() RETURNS TABLE(id text,fixture jsonb,status text,kickoff timestamptz,started boolean)
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $fixtures$
          SELECT r.id::text,r.fixture,lower(trim(r.fixture->>'status')) AS status,
            club.fan_prediction_kickoff(r.fixture->>'match_date',r.fixture->>'match_time') AS kickoff,
            EXISTS(SELECT 1 FROM club.football_match_publications p JOIN club.first_team_live_match_revisions v
              ON v.draft_id=p.draft_id WHERE p.fixture->>'id'=r.id AND v.action='start') AS started
          FROM public_content.authoritative_match_routes r
          WHERE r.organization_id='lefteria_fc' AND nullif(r.fixture->>'academy_group_id','') IS NULL
            AND nullif(r.fixture->>'group_id','') IS NULL
            AND concat_ws(' ',r.fixture->>'team_type',r.fixture->>'competition') !~* '(academy|ακαδημ)'
            AND (nullif(btrim(r.fixture->>'team_type'),'') IS NULL OR lower(btrim(r.fixture->>'team_type'))
              IN ('first team','first_team','a team','a. team','α ομάδα','α. ομάδα','πρώτη ομάδα'))
            AND (nullif(r.fixture->>'team_id','') IS NULL OR
              NOT EXISTS(SELECT 1 FROM public_content.documents d WHERE d.kind='team' AND d.organization_id='lefteria_fc'
                AND d.id=r.fixture->>'team_id' AND nullif(btrim(d.data_json->>'level'),'') IS NOT NULL
                AND lower(btrim(d.data_json->>'level')) NOT IN
                  ('first team','first_team','a team','a. team','α ομάδα','α. ομάδα','πρώτη ομάδα')));
        $fixtures$;
        REVOKE ALL ON FUNCTION club.fan_published_fixtures() FROM PUBLIC;

        CREATE FUNCTION club.fan_prediction_board(_actor uuid) RETURNS jsonb
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $board$
          WITH results AS (
            SELECT f.id, CASE WHEN f.fixture->>'home_score' ~ '^[0-9]{1,2}$'
              THEN (f.fixture->>'home_score')::integer END AS home,
              CASE WHEN f.fixture->>'away_score' ~ '^[0-9]{1,2}$'
              THEN (f.fixture->>'away_score')::integer END AS away
              FROM club.fan_published_fixtures() f WHERE f.status IN ('completed','finished','ft','final')
          ), scored AS (
            SELECT p.identity_id,CASE WHEN (p.home_score,p.away_score)=(r.home,r.away) THEN 5
              WHEN sign(p.home_score-p.away_score)=sign(r.home-r.away) THEN 2 ELSE 0 END AS points
              FROM club.fan_score_predictions p JOIN results r ON r.id=p.fixture_id
              JOIN identity.mobile_identities i ON i.id=p.identity_id AND i.is_active AND i.role='fan'
              WHERE r.home IS NOT NULL AND r.away IS NOT NULL
          ), totals AS (
            SELECT identity_id,sum(points) AS points,count(*) AS predictions,count(*) FILTER(WHERE points=5) AS exacts
              FROM scored GROUP BY identity_id
          ), ranked AS MATERIALIZED (
            SELECT t.*,row_number() OVER(ORDER BY points DESC,exacts DESC,identity_id) AS rank FROM totals t
          )
          SELECT jsonb_build_object('my_rank',(SELECT rank FROM ranked WHERE identity_id=_actor),
            'leaderboard',coalesce((SELECT jsonb_agg(jsonb_build_object('rank',r.rank,'name',CASE
              WHEN r.identity_id=_actor THEN 'Εσύ' WHEN n.discoverable AND club.fan_network_active(r.identity_id)
              AND NOT club.fan_network_hidden(_actor,r.identity_id) THEN '@'||n.submitted_handle ELSE 'Φίλαθλος' END,
              'points',r.points,'predictions',r.predictions,'exacts',r.exacts) ORDER BY r.rank)
              FROM ranked r LEFT JOIN club.fan_network_members n ON n.identity_id=r.identity_id
              WHERE r.rank<=50),'[]'::jsonb));
        $board$;
        REVOKE ALL ON FUNCTION club.fan_prediction_board(uuid) FROM PUBLIC;

        CREATE FUNCTION club.fan_match_candidates(_attendance jsonb) RETURNS jsonb
        LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $squad$
          SELECT coalesce(jsonb_agg(jsonb_build_object('id',p.id,'name',btrim(d.data_json->>'name'))
            ORDER BY d.data_json->>'name',p.id),'[]'::jsonb)
            FROM club.players p JOIN public_sections.current c ON c.id='current'
            JOIN public_sections.documents d ON d.snapshot_version=c.snapshot_version AND d.kind='player'
              AND d.organization_id=p.organization_id AND d.id=p.id
            WHERE p.organization_id='lefteria_fc' AND _attendance ? p.id::text AND btrim(d.data_json->>'name')<>'';
        $squad$;
        REVOKE ALL ON FUNCTION club.fan_match_candidates(jsonb) FROM PUBLIC;

        CREATE FUNCTION club.fan_match_engagement(_session uuid,_generation bigint,_actor uuid,_phone text,
          _role text,_expires timestamptz,_action text,_fixture text,_home integer,_away integer,_player text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $action$
        DECLARE target record; names jsonb; closing timestamptz;
          opened boolean; outcome jsonb; total integer; now_at timestamptz;
        BEGIN
          IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'fan required' USING ERRCODE='42501'; END IF;
          IF _session IS NULL OR _session='00000000-0000-0000-0000-000000000000' OR _generation IS NULL OR _generation<0
            THEN RAISE EXCEPTION 'invalid session' USING ERRCODE='42501'; END IF;
          IF _generation>0 OR EXISTS(SELECT 1 FROM identity.training_mobile_sessions WHERE device_session_id=_session) THEN
            PERFORM identity.assert_training_mobile_session(_session,_generation,_actor,_phone,_role,_expires);
          ELSE
            -- Signed ordinary mobile sessions predate optional Training Hub tracking.
            PERFORM club.lock_potm_fan(_actor,_phone,_role,_expires);
          END IF;
          IF _action='leaderboard' THEN RETURN club.fan_prediction_board(_actor); END IF;
          IF _action='upcoming' THEN
            RETURN (SELECT coalesce(jsonb_agg(item ORDER BY day,kickoff NULLS LAST,id),'[]'::jsonb) FROM (
              SELECT f.id,f.fixture->>'match_date' AS day,f.kickoff,jsonb_build_object(
                'fixture_id',f.id,'organization_id','lefteria_fc','home_team',f.fixture->>'home_team',
                'away_team',f.fixture->>'away_team','match_date',f.fixture->>'match_date',
                'match_time',f.fixture->>'match_time','venue',f.fixture->>'venue','competition',f.fixture->>'competition',
                'locked',f.status<>'scheduled' OR f.started OR f.kickoff IS NULL OR clock_timestamp()>=f.kickoff,
                'my_prediction',CASE WHEN p.identity_id IS NOT NULL THEN
                  jsonb_build_object('home_score',p.home_score,'away_score',p.away_score) END) AS item
                FROM club.fan_published_fixtures() f LEFT JOIN club.fan_score_predictions p
                  ON p.identity_id=_actor AND p.fixture_id=f.id
                WHERE (f.id=_fixture OR (_fixture IS NULL AND f.status IN ('scheduled','live')
                  AND f.fixture->>'match_date'>=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date::text))
                ORDER BY day,f.kickoff NULLS LAST,f.id LIMIT 10) upcoming);
          END IF;
          IF _action IS NULL OR _action NOT IN ('predict','ballot','vote') OR
            coalesce(length(_fixture),0) NOT BETWEEN 1 AND 128 THEN
            RAISE EXCEPTION 'invalid fixture' USING ERRCODE='22023';
          END IF;
          IF _action IN ('predict','vote') THEN
            PERFORM pg_advisory_xact_lock(hashtextextended('fan-match/'||_actor::text||'/'||_fixture,0));
          END IF;
          SELECT * INTO target FROM club.fan_published_fixtures() WHERE id=_fixture;
          IF NOT FOUND THEN RAISE EXCEPTION 'unpublished fixture' USING ERRCODE='P0002'; END IF;
          IF _action='predict' THEN
            IF _home IS NULL OR _away IS NULL OR _home NOT BETWEEN 0 AND 20 OR _away NOT BETWEEN 0 AND 20
              THEN RAISE EXCEPTION 'invalid score' USING ERRCODE='22023'; END IF;
            IF target.status IS DISTINCT FROM 'scheduled' OR target.started OR target.kickoff IS NULL OR clock_timestamp()>=target.kickoff
              THEN RAISE EXCEPTION 'prediction closed' USING ERRCODE='55000'; END IF;
            INSERT INTO club.fan_score_predictions VALUES(_actor,_fixture,_home,_away)
              ON CONFLICT(identity_id,fixture_id) DO UPDATE SET home_score=excluded.home_score,away_score=excluded.away_score;
            RETURN jsonb_build_object('ok',true);
          END IF;

          SELECT d.finished_at+interval '48 hours',
            club.fan_match_candidates(w.attendance_ids) INTO closing,names
            FROM club.matchday_windows d JOIN club.match_workspaces w ON w.match_id=d.match_id AND w.kind='match'
            JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id AND c.organization_id=w.organization_id
            WHERE d.match_id=_fixture AND w.organization_id='lefteria_fc' AND NOT c.is_cancelled AND NOT c.is_archived
              AND lower(c.status) IN ('completed','finished','ft','final') AND w.timing_frozen
              AND w.attendance_ids IS NOT NULL AND target.status IN ('completed','finished','ft','final')
              AND EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id
                AND s.organization_id=w.organization_id AND s.record_id=w.host_id AND s.scope_kind='team');
          -- The original calendar importer retains the exact archived fixture. Use its
          -- explicitly selected squad only when a native workspace has never superseded it.
          IF closing IS NULL AND target.status IN ('completed','finished','ft','final') AND
              NOT EXISTS(SELECT 1 FROM club.match_workspaces w WHERE w.kind='match' AND w.match_id=_fixture) THEN
            SELECT coalesce(CASE WHEN raw->>'completed_at' ~
                      '^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?(Z|[+-][0-9]{2}:[0-9]{2})$'
                    AND pg_input_is_valid(raw->>'completed_at','timestamp with time zone')
                    THEN (raw->>'completed_at')::timestamptz
                    WHEN raw->>'completed_at' ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?$'
                      AND pg_input_is_valid(raw->>'completed_at','timestamp')
                    THEN (raw->>'completed_at')::timestamp AT TIME ZONE 'UTC' END,target.kickoff)+interval '48 hours',
                  club.fan_match_candidates(raw->'squad_player_ids') INTO closing,names
              FROM club.calendar_items c JOIN migration.calendar_source_documents src
                ON src.collection=c.source_collection AND src.ordinal=c.source_ordinal
              CROSS JOIN LATERAL (SELECT src.source_json::jsonb AS raw) imported
              WHERE c.kind='match' AND c.id=_fixture AND c.organization_id='lefteria_fc'
                AND NOT c.is_cancelled AND NOT c.is_archived AND lower(c.status) IN ('completed','finished','ft','final')
                AND src.collection='fixtures' AND src.target_id=_fixture AND src.disposition='item'
                AND raw->>'id'=_fixture AND jsonb_typeof(raw->'squad_player_ids')='array'
                AND nullif(raw->>'academy_group_id','') IS NULL AND nullif(raw->>'group_id','') IS NULL
                AND concat_ws(' ',raw->>'team_type',raw->>'competition') !~* '(academy|ακαδημ)';
          END IF;
          names:=coalesce(names,'[]'::jsonb);
          now_at:=clock_timestamp();
          opened:=coalesce(now_at>=closing-interval '48 hours' AND now_at<closing AND jsonb_array_length(names)>0,false);
          IF _action='vote' THEN
            IF NOT opened THEN RAISE EXCEPTION 'ballot closed' USING ERRCODE='55000'; END IF;
            IF _player IS NULL OR NOT names @> jsonb_build_array(jsonb_build_object('id',_player)) THEN
              RAISE EXCEPTION 'player not in squad' USING ERRCODE='22023'; END IF;
            INSERT INTO club.fan_fixture_ballots VALUES(_actor,_fixture,_player)
              ON CONFLICT(identity_id,fixture_id) DO UPDATE SET player_id=excluded.player_id;
          END IF;
          WITH tally AS (SELECT e->>'id' AS id,e->>'name' AS name,count(b.identity_id) AS votes
            FROM jsonb_array_elements(names) e LEFT JOIN club.fan_fixture_ballots b ON b.fixture_id=_fixture AND b.player_id=e->>'id'
            GROUP BY e->>'id',e->>'name'), positions AS (
            SELECT t.*,rank() OVER(ORDER BY votes DESC) AS position FROM tally t
          )
          SELECT coalesce(sum(votes),0),CASE WHEN closing<=now_at AND count(*) FILTER(WHERE position=1 AND votes>0)=1
            THEN (jsonb_agg(jsonb_build_object('id',id,'name',name,'votes',votes)) FILTER(WHERE position=1))->0 END
            INTO total,outcome FROM positions;
          RETURN jsonb_build_object('fixture_id',_fixture,'players',names,'voting_open',opened,'closes_at',closing,
            'my_vote_player_id',(SELECT b.player_id FROM club.fan_fixture_ballots b WHERE b.fixture_id=_fixture
              AND b.identity_id=_actor AND names @> jsonb_build_array(jsonb_build_object('id',b.player_id))),
            'total_votes',total,'winner',outcome);
        END $action$;
        REVOKE ALL ON FUNCTION club.fan_match_engagement(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $guard$ BEGIN
          IF EXISTS(SELECT 1 FROM club.fan_score_predictions) OR EXISTS(SELECT 1 FROM club.fan_fixture_ballots) THEN
            RAISE EXCEPTION 'preserve fan match records before rollback';
          END IF;
        END $guard$;
        DROP FUNCTION club.fan_match_engagement(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,text);
        DROP FUNCTION club.fan_prediction_board(uuid);
        DROP FUNCTION club.fan_match_candidates(jsonb);
        DROP FUNCTION club.fan_published_fixtures();
        DROP FUNCTION club.fan_prediction_kickoff(text,text);
        DROP TABLE club.fan_fixture_ballots,club.fan_score_predictions;
        """);
}
