using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-only rehearsal of confirmed First Team live state. Official results and imports are unchanged.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206153000_FirstTeamLiveMatchAuthority")]
public sealed class FirstTeamLiveMatchAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.first_team_live_match_revisions (
        revision bigint PRIMARY KEY CHECK(revision > 0),
        draft_id uuid NOT NULL REFERENCES club.football_match_publications(draft_id) ON DELETE RESTRICT,
        publication_version integer NOT NULL CHECK(publication_version BETWEEN 1 AND 1000000),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id),
        action text NOT NULL CHECK(action IN ('start','update','half_time','resume','finish')),
        phase text NOT NULL CHECK(phase IN ('live','half_time','finished')),
        home_score integer NOT NULL CHECK(home_score BETWEEN 0 AND 99),
        away_score integer NOT NULL CHECK(away_score BETWEEN 0 AND 99),
        recorded_at timestamptz NOT NULL,
        valid_until timestamptz,
        CHECK((phase='finished' AND valid_until IS NULL)
          OR (phase<>'finished' AND valid_until IS NOT NULL AND valid_until>recorded_at))
      );
      CREATE UNIQUE INDEX first_team_live_match_one_start_idx
        ON club.first_team_live_match_revisions(draft_id,publication_version) WHERE action='start';
      CREATE TABLE club.first_team_live_match_current (
        singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton),
        revision bigint NOT NULL REFERENCES club.first_team_live_match_revisions(revision) ON DELETE RESTRICT
      );
      ALTER TABLE club.first_team_live_match_revisions ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.first_team_live_match_current ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.first_team_live_match_revisions,club.first_team_live_match_current FROM PUBLIC;

      -- The organization also owns other senior teams. Require exactly one
      -- explicitly published First Team level; never select the first club team
      -- or infer "First Team" from the native fixture's owner alone.
      CREATE FUNCTION club.is_unique_published_live_first_team(_team text) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $team$
        SELECT count(*)=1 AND coalesce(bool_or(public_team.id=_team),false)
          AND EXISTS(SELECT 1 FROM club.teams native_team WHERE native_team.id=_team AND native_team.organization_id='lefteria_fc')
        FROM public_content.documents public_team
        WHERE public_team.kind='team' AND public_team.organization_id='lefteria_fc'
          AND lower(btrim(public_team.data_json->>'level')) IN
            ('first team','first_team','a team','a. team','α ομάδα','α. ομάδα','πρώτη ομάδα')
      $team$;
      REVOKE ALL ON FUNCTION club.is_unique_published_live_first_team(text) FROM PUBLIC;

      CREATE FUNCTION club.write_first_team_live_match(
        _digest text,_draft uuid,_publication integer,_expected bigint,_action text,
        _home integer,_away integer,_valid_until timestamptz,_confirm boolean
      ) RETURNS bigint
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $write$
      DECLARE
        v_actor uuid; v_role text; v_now timestamptz; v_phase text;
        d club.football_match_drafts%ROWTYPE; p club.football_match_publications%ROWTYPE;
        current_live club.first_team_live_match_revisions%ROWTYPE;
      BEGIN
        IF _draft IS NULL OR _publication IS NULL OR _publication NOT BETWEEN 1 AND 1000000
          OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 9223372036854775806
          OR _confirm IS DISTINCT FROM true OR _action IS NULL
          OR _action NOT IN ('start','update','half_time','resume','finish')
          OR (_action IN ('start','update') AND
            (_home IS NULL OR _away IS NULL OR _home NOT BETWEEN 0 AND 99 OR _away NOT BETWEEN 0 AND 99))
          OR (_action NOT IN ('start','update') AND (_home IS NOT NULL OR _away IS NOT NULL))
          OR ((_action='finish') IS DISTINCT FROM (_valid_until IS NULL))
        THEN RAISE EXCEPTION 'first_team_live_match_invalid' USING ERRCODE='22023'; END IF;

        -- Dedicated private routine: no execute grant to any application or web-admin role.
        -- Retain the current native team-manager boundary; no generic role is broadened.
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc');
        SELECT * INTO d FROM club.football_match_drafts
          WHERE id=_draft AND organization_id='lefteria_fc' AND academy_group_id IS NULL
            AND academy_location_id IS NULL AND club_team_id IS NOT NULL FOR UPDATE;
        IF NOT FOUND OR NOT club.is_unique_published_live_first_team(d.club_team_id)
          OR NOT coalesce(club.admin_football_allowed(v_actor,v_role,'lefteria_fc',d.scope_id,NULL,true),false)
        THEN RAISE EXCEPTION 'first_team_live_match_scope_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO p FROM club.football_match_publications WHERE draft_id=d.id FOR UPDATE;
        IF NOT FOUND OR p.version<>_publication OR p.status<>'Scheduled' OR NOT club.match_fixture_visible(d)
        THEN RAISE EXCEPTION 'first_team_live_match_publication_changed' USING ERRCODE='23505'; END IF;

        -- Serialize the single First Team live pointer, including the first start.
        LOCK TABLE club.first_team_live_match_current IN SHARE ROW EXCLUSIVE MODE;
        SELECT l.* INTO current_live FROM club.first_team_live_match_current c
          JOIN club.first_team_live_match_revisions l USING(revision) WHERE c.singleton;
        -- A session can reach its wall-clock expiry while waiting for the writer lock.
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc');
        v_now:=clock_timestamp();
        IF NOT club.is_unique_published_live_first_team(d.club_team_id)
        THEN RAISE EXCEPTION 'first_team_live_match_scope_denied' USING ERRCODE='42501'; END IF;
        IF coalesce(current_live.revision,0)<>_expected
        THEN RAISE EXCEPTION 'first_team_live_match_conflict' USING ERRCODE='23505'; END IF;
        IF _action<>'finish' AND
          (_valid_until<=v_now OR _valid_until>((d.match_date+1)::timestamp AT TIME ZONE 'Asia/Nicosia')
            OR (v_now AT TIME ZONE 'Asia/Nicosia')<(d.match_date+d.kickoff_local))
        THEN RAISE EXCEPTION 'first_team_live_match_invalid_confirmation' USING ERRCODE='22023'; END IF;

        IF _action='start' THEN
          IF (current_live.phase IN ('live','half_time') AND current_live.valid_until>v_now
            AND EXISTS(SELECT 1 FROM club.football_match_publications prior
              JOIN club.football_match_drafts prior_draft ON prior_draft.id=prior.draft_id
              WHERE prior.draft_id=current_live.draft_id AND prior.version=current_live.publication_version
                AND prior.status='Scheduled' AND club.match_fixture_visible(prior_draft)
                AND club.is_unique_published_live_first_team(prior_draft.club_team_id)))
            OR EXISTS(SELECT 1 FROM club.first_team_live_match_revisions l
              WHERE l.draft_id=d.id AND l.publication_version=p.version AND l.action='start')
          THEN RAISE EXCEPTION 'first_team_live_match_already_started' USING ERRCODE='23505'; END IF;
          v_phase:='live';
        ELSE
          IF current_live.draft_id IS DISTINCT FROM d.id OR current_live.publication_version IS DISTINCT FROM p.version
            OR current_live.phase NOT IN ('live','half_time')
            OR (_action<>'finish' AND current_live.valid_until<=v_now)
            OR (_action='half_time' AND current_live.phase<>'live')
            OR (_action='resume' AND current_live.phase<>'half_time')
          THEN RAISE EXCEPTION 'first_team_live_match_invalid_transition' USING ERRCODE='23505'; END IF;
          v_phase:=CASE _action WHEN 'finish' THEN 'finished' WHEN 'half_time' THEN 'half_time'
            WHEN 'resume' THEN 'live' ELSE current_live.phase END;
        END IF;

        INSERT INTO club.first_team_live_match_revisions(
          revision,draft_id,publication_version,actor_id,action,phase,home_score,away_score,recorded_at,valid_until)
          VALUES(_expected+1,d.id,p.version,v_actor,_action,v_phase,coalesce(_home,current_live.home_score),
            coalesce(_away,current_live.away_score),v_now,_valid_until);
        INSERT INTO club.first_team_live_match_current(singleton,revision) VALUES(true,_expected+1)
          ON CONFLICT(singleton) DO UPDATE SET revision=EXCLUDED.revision;
        RETURN _expected+1;
      END $write$;
      REVOKE ALL ON FUNCTION club.write_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean) FROM PUBLIC;

      -- Private projection for proof. Only this overlay can assert Live; no imports, membership data,
      -- upstream fetch, or implicit fallback. No runtime grant or public endpoint is added here.
      CREATE FUNCTION club.read_first_team_live_match() RETURNS jsonb
      LANGUAGE sql VOLATILE SET search_path=pg_catalog,pg_temp AS $read$
        SELECT coalesce((
          SELECT CASE
            WHEN l.phase='finished' OR p.status IN ('Completed','Cancelled') THEN jsonb_build_object('status','idle')
            WHEN l.valid_until<=clock_timestamp() OR p.version IS DISTINCT FROM l.publication_version
              OR p.status IS DISTINCT FROM 'Scheduled' THEN jsonb_build_object('status','unavailable')
            WHEN l.phase='half_time' THEN jsonb_build_object('status','idle')
            ELSE jsonb_build_object('status','live','fixture',jsonb_build_object(
              'id',p.fixture->>'id','home_team',p.fixture->>'home_team','away_team',p.fixture->>'away_team',
              'home_score',l.home_score,'away_score',l.away_score,'team_type','First Team')) END
          FROM club.first_team_live_match_current c JOIN club.first_team_live_match_revisions l USING(revision)
          LEFT JOIN club.football_match_drafts d ON d.id=l.draft_id AND d.organization_id='lefteria_fc'
            AND d.academy_group_id IS NULL AND d.academy_location_id IS NULL AND d.club_team_id IS NOT NULL
            AND club.match_fixture_visible(d) AND club.is_unique_published_live_first_team(d.club_team_id)
          LEFT JOIN club.football_match_publications p ON p.draft_id=d.id
          WHERE c.singleton),jsonb_build_object('status','unavailable'))
      $read$;
      REVOKE ALL ON FUNCTION club.read_first_team_live_match() FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM club.first_team_live_match_revisions) THEN
          RAISE EXCEPTION 'Preserve audited live match confirmations using forward recovery.';
        END IF;
      END $guard$;
      DROP FUNCTION club.read_first_team_live_match();
      DROP FUNCTION club.write_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean);
      DROP FUNCTION club.is_unique_published_live_first_team(text);
      DROP TABLE club.first_team_live_match_current,club.first_team_live_match_revisions;
      """);
}
