using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private WebAdmin wrappers. Rollback removes access without discarding live confirmations.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206163000_FirstTeamLiveWebAdminFacade")]
public sealed class FirstTeamLiveWebAdminFacade : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.read_admin_first_team_live_match(_digest text,_draft uuid) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE
        v_actor uuid; v_role text; v_now timestamptz;
        d club.football_match_drafts%ROWTYPE; p club.football_match_publications%ROWTYPE;
        l club.first_team_live_match_revisions%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc');
        SELECT * INTO d FROM club.football_match_drafts
          WHERE id=_draft AND organization_id='lefteria_fc' AND academy_group_id IS NULL
            AND academy_location_id IS NULL AND club_team_id IS NOT NULL FOR SHARE;
        IF NOT FOUND OR NOT coalesce(club.admin_football_allowed(v_actor,v_role,'lefteria_fc',d.scope_id,NULL,true),false)
        THEN RAISE EXCEPTION 'first_team_live_match_scope_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO p FROM club.football_match_publications WHERE draft_id=d.id FOR SHARE;
        IF NOT FOUND OR p.status<>'Scheduled' OR NOT club.match_fixture_visible(d)
          OR NOT club.is_unique_published_live_first_team(d.club_team_id)
        THEN RAISE EXCEPTION 'first_team_live_match_scope_denied' USING ERRCODE='42501'; END IF;
        -- Expiry can cross while waiting for the fixture/publication lock.
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc');
        IF NOT coalesce(club.admin_football_allowed(v_actor,v_role,'lefteria_fc',d.scope_id,NULL,true),false)
        THEN RAISE EXCEPTION 'first_team_live_match_scope_denied' USING ERRCODE='42501'; END IF;
        SELECT r.* INTO l FROM club.first_team_live_match_current c
          JOIN club.first_team_live_match_revisions r USING(revision) WHERE c.singleton;
        v_now:=clock_timestamp();
        IF l.draft_id IS DISTINCT FROM d.id OR l.publication_version IS DISTINCT FROM p.version THEN
          IF l.phase IN ('live','half_time') AND l.valid_until>v_now
            AND EXISTS(SELECT 1 FROM club.football_match_publications prior
              JOIN club.football_match_drafts prior_draft ON prior_draft.id=prior.draft_id
              WHERE prior.draft_id=l.draft_id AND prior.version=l.publication_version
                AND prior.status='Scheduled' AND club.match_fixture_visible(prior_draft)
                AND club.is_unique_published_live_first_team(prior_draft.club_team_id))
          THEN RAISE EXCEPTION 'first_team_live_match_conflict' USING ERRCODE='23505'; END IF;
          IF EXISTS(SELECT 1 FROM club.first_team_live_match_revisions recorded
            WHERE recorded.draft_id=d.id AND recorded.publication_version=p.version AND recorded.action='start')
          THEN RETURN jsonb_build_object('status','closed','revision',coalesce(l.revision,0)::text,'publication_version',p.version);
          END IF;
          RETURN jsonb_build_object('status','unknown','revision',coalesce(l.revision,0)::text,'publication_version',p.version);
        END IF;
        IF l.phase='finished' OR l.valid_until<=v_now THEN
          RETURN jsonb_build_object('status',CASE WHEN l.phase='finished' THEN 'finished' ELSE 'expired' END,
            'revision',l.revision::text,'publication_version',p.version);
        END IF;
        RETURN jsonb_build_object('status',l.phase,'revision',l.revision::text,'publication_version',p.version,
          'home_score',l.home_score,'away_score',l.away_score,'valid_until',l.valid_until);
      END $read$;
      REVOKE ALL ON FUNCTION club.read_admin_first_team_live_match(text,uuid) FROM PUBLIC;

      CREATE FUNCTION club.write_admin_first_team_live_match(
        _digest text,_draft uuid,_publication integer,_expected bigint,_action text,
        _home integer,_away integer,_valid_until timestamptz,_confirm boolean
      ) RETURNS text LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $write$
        SELECT club.write_first_team_live_match(
          _digest,_draft,_publication,_expected,_action,_home,_away,_valid_until,_confirm)::text
      $write$;
      REVOKE ALL ON FUNCTION club.write_admin_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.write_admin_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean);
      DROP FUNCTION club.read_admin_first_team_live_match(text,uuid);
      """);
}
