using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208021000_MatchdayProposedFinalScore")]
public sealed class MatchdayProposedFinalScore : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE club.matchday_reports
        ADD COLUMN home_score integer,
        ADD COLUMN away_score integer,
        ADD CONSTRAINT ck_matchday_score_pair CHECK(
          (home_score IS NULL AND away_score IS NULL) OR
          (home_score IS NOT NULL AND away_score IS NOT NULL AND home_score BETWEEN 0 AND 99 AND away_score BETWEEN 0 AND 99));

      CREATE TABLE club.matchday_confirmed_scores (
        match_id text COLLATE "C" PRIMARY KEY REFERENCES club.matchday_windows(match_id),
        report_id uuid NOT NULL REFERENCES club.matchday_reports(id),
        home_score integer NOT NULL CHECK(home_score BETWEEN 0 AND 99),
        away_score integer NOT NULL CHECK(away_score BETWEEN 0 AND 99)
      );
      ALTER TABLE club.matchday_confirmed_scores ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.matchday_confirmed_scores FROM PUBLIC;

      -- Staff approval fixes one private result per fixture. A second player's
      -- report may corroborate it, including a 0–0 draw. Publication remains separate.
      CREATE FUNCTION club.confirm_matchday_report_score() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $confirm$
      BEGIN
        IF NEW.status='approved' AND OLD.status='pending' AND NEW.home_score IS NOT NULL THEN
          IF EXISTS(SELECT 1 FROM club.football_match_publications p
              WHERE NEW.match_id='os-match-'||p.draft_id::text AND p.status='Completed'
                AND (p.home_score,p.away_score) IS DISTINCT FROM (NEW.home_score,NEW.away_score)) THEN
            RAISE EXCEPTION 'matchday_published_score_conflict' USING ERRCODE='40001';
          END IF;
          INSERT INTO club.matchday_confirmed_scores(match_id,report_id,home_score,away_score)
            VALUES(NEW.match_id,NEW.id,NEW.home_score,NEW.away_score) ON CONFLICT(match_id) DO NOTHING;
          IF NOT EXISTS(SELECT 1 FROM club.matchday_confirmed_scores s WHERE s.match_id=NEW.match_id
              AND s.home_score=NEW.home_score AND s.away_score=NEW.away_score) THEN
            RAISE EXCEPTION 'matchday_approved_score_conflict' USING ERRCODE='40001';
          END IF;
        END IF;
        RETURN NEW;
      END $confirm$;
      REVOKE ALL ON FUNCTION club.confirm_matchday_report_score() FROM PUBLIC;
      CREATE TRIGGER confirm_matchday_report_score BEFORE UPDATE OF status ON club.matchday_reports
        FOR EACH ROW EXECUTE FUNCTION club.confirm_matchday_report_score();

      CREATE OR REPLACE FUNCTION club.read_mobile_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE g record;v_open boolean;v_players jsonb;v_reports jsonb;v_vote text;v_winners jsonb;
      BEGIN
        SELECT * INTO STRICT g FROM club.require_member_matchday(_actor,_phone,_role,_expires,_match);
        v_open:=clock_timestamp()<g.closes_at;
        SELECT coalesce(jsonb_agg(jsonb_build_object('id',p.id,'name',p.name,'number',p.number)
          ORDER BY p.name,p.id),'[]'::jsonb) INTO v_players
          FROM club.players p WHERE p.organization_id=g.owner AND g.attendance ? p.id::text;
        SELECT coalesce(jsonb_agg(jsonb_build_object('id',r.id,'request_id',r.request_id,'player_id',r.player_id,'minutes_played',r.minutes_played,
          'goals',r.goals,'assists',r.assists,'home_score',r.home_score,'away_score',r.away_score,'status',r.status) ORDER BY r.submitted_at DESC,r.id),'[]'::jsonb)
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
          'approved_score',(SELECT jsonb_build_object('home_score',s.home_score,'away_score',s.away_score)
            FROM club.matchday_confirmed_scores s WHERE s.match_id=_match),'reports',v_reports,'my_vote_player_id',v_vote,'winners',v_winners);
      END $read$;

      CREATE OR REPLACE FUNCTION club.read_staff_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_owner text;v_host text;v_day date;v_completed boolean;w club.match_workspaces%ROWTYPE;
        v_finished timestamptz;v_reports jsonb;
      BEGIN
        SELECT owner,host,day,completed INTO STRICT v_owner,v_host,v_day,v_completed
          FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        SELECT * INTO w FROM club.match_workspaces WHERE kind='match' AND match_id=_match
          AND organization_id=v_owner AND host_id=v_host;
        IF NOT FOUND OR NOT v_completed OR w.attendance_ids IS NULL OR NOT w.timing_frozen
          THEN RAISE EXCEPTION 'matchday_review_unavailable' USING ERRCODE='42501'; END IF;
        SELECT finished_at INTO v_finished FROM club.matchday_windows WHERE match_id=_match;
        SELECT coalesce(jsonb_agg(jsonb_build_object('id',r.id,'player_id',r.player_id,'name',p.name,
          'minutes_played',r.minutes_played,'goals',r.goals,'assists',r.assists,'home_score',r.home_score,'away_score',r.away_score,'status',r.status,
          'review_reason',r.review_reason) ORDER BY r.submitted_at DESC,r.id),'[]'::jsonb)
          INTO v_reports FROM club.matchday_reports r JOIN club.players p
            ON p.id=r.player_id AND p.organization_id=v_owner
          WHERE r.match_id=_match AND w.attendance_ids ? r.player_id::text;
        RETURN jsonb_build_object('match_id',_match,'organization_id',v_owner,'host_id',v_host,
          'finished_at',v_finished,'closes_at',v_finished+interval '48 hours','approved_score',(SELECT jsonb_build_object('home_score',s.home_score,'away_score',s.away_score)
            FROM club.matchday_confirmed_scores s WHERE s.match_id=_match),'reports',v_reports);
      END $read$;

      CREATE FUNCTION club.write_mobile_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text,
        _action text,_player text,_request uuid,_minutes integer,_goals integer,_assists integer,_home integer,_away integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $write$
      DECLARE g record;old club.matchday_reports%ROWTYPE;
      BEGIN
        SELECT * INTO STRICT g FROM club.require_member_matchday(_actor,_phone,_role,_expires,_match);
        IF clock_timestamp()>=g.closes_at THEN RAISE EXCEPTION 'matchday_window_closed' USING ERRCODE='40001'; END IF;
        IF _player IS NULL OR NOT (g.attendance ? _player) OR NOT EXISTS(
          SELECT 1 FROM club.players p WHERE p.id=_player AND p.organization_id=g.owner)
          THEN RAISE EXCEPTION 'matchday_candidate_denied' USING ERRCODE='42501'; END IF;
        IF _action='vote' THEN
          IF _request IS NOT NULL OR _minutes IS NOT NULL OR _goals IS NOT NULL OR _assists IS NOT NULL OR _home IS NOT NULL OR _away IS NOT NULL
            THEN RAISE EXCEPTION 'matchday_vote_invalid' USING ERRCODE='22023'; END IF;
          INSERT INTO club.matchday_ballots(match_id,voter_id,player_id) VALUES(_match,_actor,_player)
            ON CONFLICT(match_id,voter_id) DO UPDATE SET player_id=EXCLUDED.player_id,updated_at=clock_timestamp();
        ELSIF _action='submit' THEN
          IF NOT (g.own_players ? _player) THEN RAISE EXCEPTION 'matchday_report_denied' USING ERRCODE='42501'; END IF;
          IF _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'::uuid
            OR _minutes IS NULL OR _minutes NOT BETWEEN 0 AND g.duration
            OR _goals IS NULL OR _goals NOT BETWEEN 0 AND 50 OR _assists IS NULL OR _assists NOT BETWEEN 0 AND 50
            OR ((_home IS NULL)<>(_away IS NULL)) OR _home NOT BETWEEN 0 AND 99 OR _away NOT BETWEEN 0 AND 99
            OR (_minutes=0 AND (_goals>0 OR _assists>0))
            THEN RAISE EXCEPTION 'matchday_report_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO old FROM club.matchday_reports WHERE match_id=_match AND submitter_id=_actor AND request_id=_request;
          IF FOUND THEN
            IF old.player_id<>_player OR old.minutes_played<>_minutes OR old.goals<>_goals OR old.assists<>_assists
              OR old.home_score IS DISTINCT FROM _home OR old.away_score IS DISTINCT FROM _away
              THEN RAISE EXCEPTION 'matchday_request_conflict' USING ERRCODE='40001'; END IF;
          ELSE
            IF EXISTS(SELECT 1 FROM club.matchday_reports r WHERE r.match_id=_match AND r.player_id=_player AND r.status='approved')
              THEN RAISE EXCEPTION 'matchday_report_already_approved' USING ERRCODE='40001'; END IF;
            INSERT INTO club.matchday_reports(match_id,player_id,submitter_id,request_id,minutes_played,goals,assists,home_score,away_score)
              VALUES(_match,_player,_actor,_request,_minutes,_goals,_assists,_home,_away);
          END IF;
        ELSE RAISE EXCEPTION 'matchday_action_invalid' USING ERRCODE='22023'; END IF;
        IF clock_timestamp()>=g.closes_at OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'matchday_window_closed' USING ERRCODE='40001'; END IF;
        RETURN club.read_mobile_matchday(_actor,_phone,_role,_expires,_match);
      END $write$;

      REVOKE ALL ON FUNCTION club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer,integer,integer) FROM PUBLIC;
      CREATE OR REPLACE FUNCTION club.write_mobile_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text,
        _action text,_player text,_request uuid,_minutes integer,_goals integer,_assists integer)
      RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $legacy$
        SELECT club.write_mobile_matchday(_actor,_phone,_role,_expires,_match,_action,_player,_request,_minutes,_goals,_assists,NULL,NULL);
      $legacy$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve reviewed match results using forward recovery.");
}
