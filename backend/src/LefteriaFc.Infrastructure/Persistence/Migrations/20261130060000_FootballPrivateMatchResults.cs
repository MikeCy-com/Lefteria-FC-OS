using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Versioned private match results. No public fixture or member calendar
/// is written until the separate canonical publication workflow is implemented.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130060000_FootballPrivateMatchResults")]
public sealed class FootballPrivateMatchResults : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE club.football_match_drafts
        ADD COLUMN result_version integer NOT NULL DEFAULT 0 CHECK(result_version BETWEEN 0 AND 1000000),
        ADD COLUMN result_status text NOT NULL DEFAULT 'pending' CHECK(result_status IN ('pending','completed')),
        ADD COLUMN home_score integer,
        ADD COLUMN away_score integer,
        ADD CONSTRAINT ck_private_match_result CHECK(
          (result_status='pending' AND home_score IS NULL AND away_score IS NULL)
          OR (result_status='completed' AND result_version>0 AND home_score IS NOT NULL AND away_score IS NOT NULL
            AND home_score BETWEEN 0 AND 99 AND away_score BETWEEN 0 AND 99));

      CREATE TABLE club.football_match_result_revisions(
        match_id uuid NOT NULL REFERENCES club.football_match_drafts(id) ON DELETE RESTRICT,
        version integer NOT NULL CHECK(version BETWEEN 1 AND 1000000),
        result_status text NOT NULL CHECK(result_status IN ('pending','completed')),
        home_score integer,
        away_score integer,
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(match_id,version),
        CHECK((result_status='pending' AND home_score IS NULL AND away_score IS NULL)
          OR (result_status='completed' AND home_score IS NOT NULL AND away_score IS NOT NULL
            AND home_score BETWEEN 0 AND 99 AND away_score BETWEEN 0 AND 99))
      );
      ALTER TABLE club.football_match_result_revisions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.football_match_result_revisions FROM PUBLIC;

      CREATE FUNCTION club.write_admin_football_match_result(
        _digest text,_owner text,_match uuid,_host text,_expected integer,
        _status text,_home integer,_away integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $result$
      DECLARE v_actor uuid;v_role text;v_match club.football_match_drafts%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,_owner);
        IF _match IS NULL OR _host IS NULL OR length(_host) NOT BETWEEN 1 AND 128
          OR _host<>btrim(_host) OR _host ~ '[[:cntrl:]]'
          OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 999999
          OR _status IS NULL OR _status NOT IN ('pending','completed')
          OR (_status='pending' AND (_home IS NOT NULL OR _away IS NOT NULL))
          OR (_status='completed' AND (_home IS NULL OR _away IS NULL OR _home NOT BETWEEN 0 AND 99 OR _away NOT BETWEEN 0 AND 99))
        THEN RAISE EXCEPTION 'football_result_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO v_match FROM club.football_match_drafts
          WHERE id=_match AND organization_id=_owner
            AND coalesce(academy_group_id,club_team_id)=_host
          FOR UPDATE;
        IF NOT FOUND OR NOT coalesce(club.admin_football_allowed(
          v_actor,v_role,_owner,v_match.scope_id,v_match.academy_location_id,true),false)
        THEN RAISE EXCEPTION 'football_result_denied' USING ERRCODE='42501'; END IF;
        IF v_match.status<>'draft' OR v_match.result_version<>_expected
        THEN RAISE EXCEPTION 'football_result_version_conflict' USING ERRCODE='23505'; END IF;
        IF _status='completed' AND (v_match.match_date+v_match.kickoff_local)>
          (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')
        THEN RAISE EXCEPTION 'football_result_before_kickoff' USING ERRCODE='22023'; END IF;
        UPDATE club.football_match_drafts SET result_status=_status,home_score=_home,away_score=_away,
          result_version=result_version+1 WHERE id=_match RETURNING * INTO v_match;
        INSERT INTO club.football_match_result_revisions(match_id,version,result_status,home_score,away_score,actor_id)
          VALUES(_match,v_match.result_version,_status,_home,_away,v_actor);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,'admin.football.match.result_draft','succeeded',_owner,_status);
        RETURN jsonb_build_object('id',_match,'organization_id',_owner,'host_id',_host,
          'result_version',v_match.result_version,'result_status',_status,
          'home_score',_home,'away_score',_away,'published',false);
      END $result$;
      REVOKE ALL ON FUNCTION club.write_admin_football_match_result(text,text,uuid,text,integer,text,integer,integer) FROM PUBLIC;

      DO $patch$
      DECLARE definition text;anchor constant text:=$old$'status',m.status$old$;
      BEGIN
        SELECT pg_get_functiondef('club.read_admin_football_directory(text,text)'::regprocedure) INTO definition;
        IF strpos(definition,anchor)=0 OR
          length(definition)-length(replace(definition,anchor,''))<>length(anchor)
        THEN RAISE EXCEPTION 'football_result_directory_anchor_missing'; END IF;
        EXECUTE replace(definition,anchor,$new$'status',m.status,'result_version',m.result_version,
          'result_status',m.result_status,'home_score',m.home_score,'away_score',m.away_score$new$);
      END $patch$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve recorded football results and corrections using forward recovery.");
}
