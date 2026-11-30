using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Versioned public fixture publication without modifying imported evidence.
/// The private draft remains the canonical scheduling identity. Public visibility
/// is rechecked on every read. No member calendar or notification side effects.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129231000_NativeMatchPublication")]
public sealed class NativeMatchPublication : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.football_match_publications (
        draft_id uuid PRIMARY KEY REFERENCES club.football_match_drafts(id) ON DELETE RESTRICT,
        version integer NOT NULL CHECK(version BETWEEN 1 AND 1000000),
        status text NOT NULL CHECK(status IN ('PrivatePending','PrivateResult','Scheduled','Completed','Cancelled')),
        home_score integer,
        away_score integer,
        fixture jsonb NOT NULL CHECK(jsonb_typeof(fixture)='object'),
        updated_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK((status IN ('PrivateResult','Completed') AND home_score IS NOT NULL AND away_score IS NOT NULL
          AND home_score BETWEEN 0 AND 99 AND away_score BETWEEN 0 AND 99)
          OR (status IN ('PrivatePending','Scheduled','Cancelled') AND home_score IS NULL AND away_score IS NULL))
      );
      CREATE TABLE club.football_match_publication_revisions (
        draft_id uuid NOT NULL REFERENCES club.football_match_publications(draft_id) ON DELETE RESTRICT,
        version integer NOT NULL CHECK(version BETWEEN 1 AND 1000000),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        snapshot jsonb NOT NULL CHECK(jsonb_typeof(snapshot)='object'),
        PRIMARY KEY(draft_id,version)
      );
      ALTER TABLE club.football_match_publications ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.football_match_publication_revisions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.football_match_publications,club.football_match_publication_revisions FROM PUBLIC;

      CREATE FUNCTION club.match_fixture_visible(_draft club.football_match_drafts)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $visible$
        SELECT CASE WHEN _draft.organization_id='lefteria_fc_academy' THEN EXISTS(
          SELECT 1 FROM club.academy_group_profiles p
          JOIN club.academy_group_location_assignments a ON a.organization_id=p.organization_id AND a.group_id=p.group_id
          JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id
          JOIN club.football_cities c ON c.id=a.city_id
          WHERE p.organization_id=_draft.organization_id AND p.group_id=_draft.academy_group_id
            AND a.scope_id=_draft.scope_id AND a.location_id=_draft.academy_location_id
            AND p.is_public AND l.is_active AND c.is_active)
        WHEN _draft.organization_id='lefteria_fc' THEN EXISTS(
          SELECT 1 FROM public_content.documents t
          WHERE t.kind='team' AND t.organization_id=_draft.organization_id AND t.id=_draft.club_team_id)
        ELSE false END
      $visible$;
      REVOKE ALL ON FUNCTION club.match_fixture_visible(club.football_match_drafts) FROM PUBLIC;

      CREATE FUNCTION club.write_admin_match_publication(
        _digest text,_owner text,_id uuid,_expected integer,_action text,
        _home integer,_away integer,_confirm boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $write$
      DECLARE v_actor uuid;v_role text;d club.football_match_drafts%ROWTYPE;
        p club.football_match_publications%ROWTYPE;v_name text;v_opponent text;v_venue text;v_season text;
        v_fixture jsonb;v_status text;v_result jsonb;v_event text;
      BEGIN
        IF _id IS NULL OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 999999
          OR _action IS NULL OR _action NOT IN ('publish','score','cancel','stage_score','clear_private','publish_result')
          OR _confirm IS DISTINCT FROM true
          OR (_action IN ('score','stage_score') AND (_home IS NULL OR _away IS NULL OR _home NOT BETWEEN 0 AND 99 OR _away NOT BETWEEN 0 AND 99))
          OR (_action NOT IN ('score','stage_score') AND (_home IS NOT NULL OR _away IS NOT NULL))
        THEN RAISE EXCEPTION 'match_publication_invalid' USING ERRCODE='22023'; END IF;
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,_owner);
        SELECT * INTO d FROM club.football_match_drafts WHERE id=_id AND organization_id=_owner FOR UPDATE;
        IF NOT FOUND OR NOT coalesce(club.admin_football_allowed(v_actor,v_role,_owner,d.scope_id,d.academy_location_id,true),false)
        THEN RAISE EXCEPTION 'match_publication_scope_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO p FROM club.football_match_publications WHERE draft_id=d.id FOR UPDATE;
        IF coalesce(p.version,0)<>_expected
          OR (_action='publish' AND p.version IS NOT NULL AND p.status<>'PrivatePending')
          OR (_action='stage_score' AND p.version IS NOT NULL AND p.status NOT IN ('PrivatePending','PrivateResult'))
          OR (_action IN ('clear_private','publish_result') AND p.status IS DISTINCT FROM 'PrivateResult')
          OR (_action='score' AND coalesce(p.status,'') NOT IN ('Scheduled','Completed'))
          OR (_action='cancel' AND p.status IS DISTINCT FROM 'Scheduled')
        THEN RAISE EXCEPTION 'match_publication_conflict' USING ERRCODE='23505'; END IF;
        IF _action IN ('score','stage_score','publish_result') AND (d.match_date+d.kickoff_local)>(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')
        THEN RAISE EXCEPTION 'match_score_before_kickoff' USING ERRCODE='22023'; END IF;
        IF _action IN ('stage_score','clear_private') THEN
          v_status:=CASE WHEN _action='stage_score' THEN 'PrivateResult' ELSE 'PrivatePending' END;
          IF p.version IS NULL THEN
            INSERT INTO club.football_match_publications(draft_id,version,status,home_score,away_score,fixture,updated_by)
              VALUES(d.id,1,v_status,_home,_away,jsonb_build_object('id','os-match-'||d.id::text),v_actor) RETURNING * INTO p;
          ELSE
            UPDATE club.football_match_publications SET version=version+1,status=v_status,
              home_score=_home,away_score=_away,updated_by=v_actor,updated_at=clock_timestamp()
              WHERE draft_id=d.id AND version=_expected RETURNING * INTO p;
          END IF;
        ELSIF _action IN ('publish','publish_result') THEN
          IF NOT club.match_fixture_visible(d)
          THEN RAISE EXCEPTION 'match_publication_group_not_public' USING ERRCODE='42501'; END IF;
          IF _owner='lefteria_fc_academy' THEN
            SELECT g.name,nullif(profile.season,'') INTO STRICT v_name,v_season
              FROM club.academy_groups g JOIN club.academy_group_profiles profile
              ON profile.organization_id=g.organization_id AND profile.group_id=g.id
              WHERE g.organization_id=_owner AND g.id=d.academy_group_id;
          ELSE
            SELECT t.name INTO STRICT v_name FROM club.teams t WHERE t.organization_id=_owner AND t.id=d.club_team_id;
          END IF;
          IF v_name !~* '(LEFTERIA|ΛΕΥΤΕΡΙ[ΑΆ])' THEN v_name:='ΛΕΥΤΕΡΙΑ 2024 '||v_name; END IF;
          SELECT name INTO v_opponent FROM club.football_opponents WHERE id=d.opponent_id AND scope_id=d.scope_id AND is_active;
          SELECT name INTO v_venue FROM club.football_playing_fields WHERE id=d.playing_field_id AND scope_id=d.scope_id AND is_active;
          IF v_opponent IS NULL OR v_venue IS NULL THEN RAISE EXCEPTION 'match_publication_catalog_denied' USING ERRCODE='42501'; END IF;
          -- Do not duplicate an imported match with the exact same host and slot.
          IF EXISTS(SELECT 1 FROM public_content.documents i WHERE i.kind='fixture' AND i.organization_id=_owner
              AND i.data_json->>'match_date'=d.match_date::text
              AND left(i.data_json->>'match_time',5)=to_char(d.kickoff_local,'HH24:MI')
              AND (CASE WHEN _owner='lefteria_fc' THEN i.data_json->>'team_id'=d.club_team_id
                   ELSE i.data_json->>'academy_group_id'=d.academy_group_id END))
            OR EXISTS(SELECT 1 FROM public_sections.documents i JOIN public_sections.current c ON c.snapshot_version=i.snapshot_version
              WHERE i.kind='fixture' AND i.organization_id=_owner AND i.data_json->>'match_date'=d.match_date::text
              AND left(i.data_json->>'match_time',5)=to_char(d.kickoff_local,'HH24:MI')
              AND (CASE WHEN _owner='lefteria_fc' THEN i.data_json->>'team_id'=d.club_team_id
                   ELSE i.data_json->>'academy_group_id'=d.academy_group_id END))
          THEN RAISE EXCEPTION 'match_publication_imported_slot_conflict' USING ERRCODE='23505'; END IF;
          v_event:='os-match-'||d.id::text;
          v_fixture:=jsonb_build_object('id',v_event,'organization_id',_owner,
            'home_team',CASE WHEN d.home_game THEN v_name ELSE v_opponent END,
            'away_team',CASE WHEN d.home_game THEN v_opponent ELSE v_name END,
            'home_team_logo',NULL,'away_team_logo',NULL,
            'match_date',d.match_date,'match_time',to_char(d.kickoff_local,'HH24:MI'),
            'venue',v_venue,'competition',nullif(d.competition,''),
            'team_id',d.club_team_id,'academy_group_id',d.academy_group_id,
            'season',v_season,'team_type',CASE WHEN _owner='lefteria_fc' THEN 'First Team' ELSE 'Academy' END);
          v_status:=CASE WHEN _action='publish_result' THEN 'Completed' ELSE 'Scheduled' END;
          IF p.version IS NULL THEN
            INSERT INTO club.football_match_publications(draft_id,version,status,fixture,updated_by)
              VALUES(d.id,1,v_status,v_fixture,v_actor) RETURNING * INTO p;
          ELSE
            UPDATE club.football_match_publications SET version=version+1,status=v_status,fixture=v_fixture,
              updated_by=v_actor,updated_at=clock_timestamp()
              WHERE draft_id=d.id AND version=_expected RETURNING * INTO p;
          END IF;
        ELSE
          v_status:=CASE WHEN _action='score' THEN 'Completed' ELSE 'Cancelled' END;
          UPDATE club.football_match_publications SET version=version+1,status=v_status,
            home_score=_home,away_score=_away,updated_by=v_actor,updated_at=clock_timestamp()
            WHERE draft_id=d.id AND version=_expected RETURNING * INTO p;
        END IF;
        v_result:=jsonb_build_object('id',d.id,'organization_id',_owner,
          'fixture_id',p.fixture->>'id','version',p.version,'status',p.status,
          'home_score',p.home_score,'away_score',p.away_score,'notifications_sent',false);
        INSERT INTO club.football_match_publication_revisions(draft_id,version,actor_id,snapshot)
          VALUES(d.id,p.version,v_actor,v_result);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,'admin.match.publication.'||_action,'succeeded',_owner,'native_match_exact_version');
        RETURN v_result;
      END $write$;
      REVOKE ALL ON FUNCTION club.write_admin_match_publication(text,text,uuid,integer,text,integer,integer,boolean) FROM PUBLIC;

      CREATE FUNCTION public_content.read_native_match_fixtures(_owner text)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        SELECT coalesce(jsonb_agg(p.fixture||jsonb_build_object(
            'status',p.status,'home_score',p.home_score,'away_score',p.away_score)
            ORDER BY d.match_date,d.kickoff_local,d.id),'[]'::jsonb)
        FROM club.football_match_publications p JOIN club.football_match_drafts d ON d.id=p.draft_id
        WHERE _owner IN ('lefteria_fc','lefteria_fc_academy') AND d.organization_id=_owner
          AND p.status IN ('Scheduled','Completed','Cancelled') AND club.match_fixture_visible(d)
      $read$;
      REVOKE ALL ON FUNCTION public_content.read_native_match_fixtures(text) FROM PUBLIC;

      -- Extend the existing scoped directory, retaining the original draft and
      -- every catalog filter; private revisions are not included.
      DO $patch$
      DECLARE definition text;
      BEGIN
        SELECT pg_get_functiondef('club.read_admin_football_directory(text,text)'::regprocedure) INTO definition;
        IF strpos(definition,$old$'status',m.status$old$)=0 THEN RAISE EXCEPTION 'match_publication_directory_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$'status',m.status$old$,
          $new$'status',m.status,'publication',(SELECT jsonb_build_object('version',p.version,
             'fixture_id',p.fixture->>'id','status',p.status,'home_score',p.home_score,'away_score',p.away_score)
             FROM club.football_match_publications p WHERE p.draft_id=m.id)$new$);
      END $patch$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve published fixture identities and result history using forward recovery.");
}
