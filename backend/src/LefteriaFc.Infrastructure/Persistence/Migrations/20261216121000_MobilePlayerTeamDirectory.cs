using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261216121000_MobilePlayerTeamDirectory")]
public sealed class MobilePlayerTeamDirectory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.direct_mobile_own_player(_identity uuid,_phone text)
      RETURNS TABLE(player_id text,organization_id text,team_type text,team_id text,primary_group_id text)
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $player$
        SELECT DISTINCT p.id::text,p.organization_id::text,p.team_type::text,p.team_id::text,p.primary_academy_group_id::text
        FROM identity.mobile_identities i
        JOIN identity.mobile_record_links l ON l.identity_id=i.id AND l.role='player'
          AND l.normalized_phone=i.normalized_phone AND l.collection='players' AND l.kind='player_own'
        JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
          AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
        JOIN club.players p ON p.id=l.record_id AND b.player_id=p.id
        WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role='player' AND i.is_active
          AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
      $player$;

      CREATE FUNCTION club.mobile_own_player_teams(_identity uuid,_phone text)
      RETURNS TABLE(id text,kind text,organization_id text,name text,banner_url text,training_schedule text)
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $teams$
        WITH child AS MATERIALIZED (SELECT * FROM club.direct_mobile_own_player(_identity,_phone))
        SELECT g.id::text,'academy_group',g.organization_id::text,g.name::text,
          nullif(profile.banner_url,''),nullif(profile.training_schedule,'')
        FROM child c JOIN club.academy_groups g ON g.organization_id=c.organization_id AND c.team_type='Academy'
          AND (g.id=c.primary_group_id OR EXISTS(SELECT 1 FROM club.player_academy_groups m
            WHERE m.organization_id=g.organization_id AND m.player_id=c.player_id AND m.academy_group_id=g.id))
        LEFT JOIN club.academy_group_profiles profile ON profile.organization_id=g.organization_id AND profile.group_id=g.id
        WHERE NOT EXISTS(SELECT 1 FROM club.academy_group_location_assignments a
          JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id
          JOIN club.football_cities city ON city.id=a.city_id
          WHERE a.organization_id=g.organization_id AND a.group_id=g.id AND (NOT l.is_active OR NOT city.is_active))
        UNION ALL
        SELECT t.id::text,'team',t.organization_id::text,t.name::text,nullif(profile.banner_url,''),NULL::text
        FROM child c JOIN club.teams t ON t.organization_id=c.organization_id AND t.id=c.team_id
          AND c.team_type='First Team' AND c.organization_id='lefteria_fc'
        LEFT JOIN club.first_team_profiles profile ON profile.organization_id=t.organization_id AND profile.team_id=t.id
      $teams$;

      CREATE FUNCTION club.read_mobile_player_team(_sid uuid,_generation bigint,_identity uuid,_phone text,
        _role text,_expires timestamptz,_kind text,_team text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_today date:=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date; v_result jsonb; v_player text; v_owner text; v_groups jsonb;
      BEGIN
        IF _role IS DISTINCT FROM 'player' THEN RAISE EXCEPTION 'player_team_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF (_kind IS NULL)<>(_team IS NULL) OR (_kind IS NOT NULL AND (_kind NOT IN ('academy_group','team')
          OR length(_team) NOT BETWEEN 1 AND 128 OR _team<>btrim(_team) OR _team ~ '[[:cntrl:]]'))
          THEN RAISE EXCEPTION 'player_team_invalid' USING ERRCODE='22023'; END IF;
        IF NOT EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial')
          THEN RAISE EXCEPTION 'player_team_roster_unavailable' USING ERRCODE='55000'; END IF;
        -- Exactly one current, canonical self binding is required even for an empty directory.
        SELECT player_id,organization_id INTO STRICT v_player,v_owner
          FROM club.direct_mobile_own_player(_identity,_phone);
        v_groups:=club.read_mobile_chat_groups(_identity,_phone,_role,_expires)->'groups';
        IF _kind IS NOT NULL AND NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_groups) g
          WHERE g->>'id'=_team AND g->>'kind'=_kind AND g->>'organization_id'=v_owner)
          THEN RAISE EXCEPTION 'player_team_denied' USING ERRCODE='42501'; END IF;
        IF _kind IS NULL THEN
          SELECT jsonb_build_object('identity_id',_identity,'player_id',c.player_id,'organization_id',c.organization_id,'teams',
            (SELECT coalesce(jsonb_agg(jsonb_build_object('id',t.id,'kind',t.kind,'name',t.name,'banner_url',t.banner_url)
              ORDER BY t.name COLLATE "C",t.id COLLATE "C"),'[]'::jsonb)
              FROM club.mobile_own_player_teams(_identity,_phone) t WHERE EXISTS(SELECT 1 FROM jsonb_array_elements(v_groups) g
                WHERE g->>'id'=t.id AND g->>'kind'=t.kind AND g->>'organization_id'=t.organization_id)))
            INTO STRICT v_result FROM club.direct_mobile_own_player(_identity,_phone) c;
        ELSE
          IF NOT EXISTS(SELECT 1 FROM club.calendar_import_state WHERE id='initial' AND is_complete)
            OR NOT EXISTS(SELECT 1 FROM migration.staff_relationship_import_state WHERE id='initial')
            THEN RAISE EXCEPTION 'player_team_programme_unavailable' USING ERRCODE='55000'; END IF;
          WITH selected AS MATERIALIZED (
            SELECT * FROM club.mobile_own_player_teams(_identity,_phone) t
            WHERE t.id=_team AND t.kind=_kind
          ), roster AS MATERIALIZED (
            SELECT p.id,p.name,p.number,p.position FROM selected t JOIN club.players p ON p.organization_id=t.organization_id
            WHERE p.is_active AND NOT p.is_archived AND NOT p.is_transferred AND (
              (t.kind='team' AND p.team_type='First Team' AND p.team_id=t.id)
              OR (t.kind='academy_group' AND p.team_type='Academy' AND (p.primary_academy_group_id=t.id
                OR EXISTS(SELECT 1 FROM club.player_academy_groups m WHERE m.player_id=p.id
                  AND m.organization_id=p.organization_id AND m.academy_group_id=t.id))))
          ), staff AS (
            SELECT s.id,s.name,s.job_role FROM selected t JOIN club.staff s ON s.is_active AND NOT s.is_archived
            WHERE (t.kind='team' AND EXISTS(SELECT 1 FROM club.staff_teams a WHERE a.staff_id=s.id
              AND a.organization_id=t.organization_id AND a.team_id=t.id AND (a.from_plural OR a.from_singular OR a.from_admin)))
              OR (t.kind='academy_group' AND EXISTS(SELECT 1 FROM club.staff_academy_groups a WHERE a.staff_id=s.id
                AND a.organization_id=t.organization_id AND a.academy_group_id=t.id AND (a.from_plural OR a.from_singular OR a.from_admin
                  OR (a.from_group_coach AND EXISTS(SELECT 1 FROM club.academy_group_coaches actual
                    WHERE actual.staff_id=s.id AND actual.organization_id=t.organization_id AND actual.academy_group_id=t.id)))))
          ), activities AS MATERIALIZED (
            SELECT c.id,c.kind,c.organization_id,c.member_day,c.member_end_day,c.member_projection_json AS published,c.is_cancelled
            FROM selected t JOIN club.calendar_items c ON c.organization_id=t.organization_id
            JOIN club.calendar_item_scopes a ON a.kind=c.kind AND a.event_id=c.id AND a.organization_id=c.organization_id
              AND a.record_id=t.id AND a.scope_kind=CASE WHEN t.kind='team' THEN 'team' ELSE 'group' END
            WHERE c.kind IN ('training','match') AND NOT c.is_archived AND c.member_projection_json IS NOT NULL
              AND c.member_day<v_today+30 AND c.member_end_day>=v_today
              AND NOT EXISTS(SELECT 1 FROM club.calendar_item_scopes other WHERE other.kind=c.kind AND other.event_id=c.id
                AND (other.scope_kind<>a.scope_kind OR other.record_id<>a.record_id))
              -- Respect the existing member calendar publication/eligibility contract even for a primary-only imported player.
              AND (t.kind='team' OR EXISTS(SELECT 1 FROM club.player_academy_groups m WHERE m.organization_id=t.organization_id
                    AND m.academy_group_id=t.id AND m.player_id=v_player)
                OR EXISTS(SELECT 1 FROM club.calendar_item_guests g WHERE g.organization_id=c.organization_id AND g.kind=c.kind AND g.event_id=c.id AND g.player_id=v_player)
                OR (c.source_collection='os_training' AND club.os_native_training_primary_member(c.organization_id,c.id,v_player))
                OR (c.source_collection='os_match' AND club.os_native_match_primary_member(c.organization_id,c.id,v_player)))
          )
          SELECT jsonb_build_object('identity_id',_identity,'player_id',v_player,'organization_id',t.organization_id,'today',v_today,
            'team',jsonb_build_object('id',t.id,'kind',t.kind,'name',t.name,'banner_url',t.banner_url),
            'training_schedule',t.training_schedule,
            'roster',(SELECT coalesce(jsonb_agg(to_jsonb(p) ORDER BY p.name COLLATE "C",p.id COLLATE "C"),'[]'::jsonb) FROM roster p),
            'staff',(SELECT coalesce(jsonb_agg(jsonb_build_object('name',s.name,'role',s.job_role)
              ORDER BY s.name COLLATE "C",s.id COLLATE "C"),'[]'::jsonb) FROM staff s),
            'activities',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',a.id,'kind',a.kind,'title',a.published->>'title',
              'date',a.member_day,'end_date',a.member_end_day,'start_time',a.published->>'local_time',
              'location',a.published->>'location','is_cancelled',a.is_cancelled)
              ORDER BY a.member_day,a.published->>'local_time',a.kind,a.id COLLATE "C"),'[]'::jsonb) FROM activities a))
          INTO STRICT v_result FROM selected t;
        END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'player_team_denied' USING ERRCODE='42501';
      END $read$;
      REVOKE ALL ON FUNCTION club.direct_mobile_own_player(uuid,text),
        club.mobile_own_player_teams(uuid,text),
        club.read_mobile_player_team(uuid,bigint,uuid,text,text,timestamptz,text,text) FROM PUBLIC;
      """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.read_mobile_player_team(uuid,bigint,uuid,text,text,timestamptz,text,text);
      DROP FUNCTION club.mobile_own_player_teams(uuid,text);
      DROP FUNCTION club.direct_mobile_own_player(uuid,text);
      """);
}
