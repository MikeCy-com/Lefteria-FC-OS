using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201234000_TrainingHubAcademyScopeAuthority")]
public sealed class TrainingHubAcademyScopeAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Internal authority only. Neither selected group nor territory is
      -- accepted from the browser. The canonical player row is locked by
      -- the session/candidate helper; roster assignment writers lock that
      -- same row before changing primary or additional memberships.
      CREATE FUNCTION hub.resolve_training_academy_scopes(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_owner text
      ) RETURNS TABLE(player_id text,group_id text,city_id uuid,location_id uuid,scope_id uuid)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $scopes$
      DECLARE v_player text;v_group text;v_primary text;v_count integer:=0;
        v_city uuid;v_location uuid;v_scope uuid;
      BEGIN
        IF _role IS DISTINCT FROM 'player' THEN
          RAISE EXCEPTION 'training_academy_scope_denied' USING ERRCODE='42501';
        END IF;
        SELECT c.academy_player_id INTO STRICT v_player
          FROM hub.resolve_training_session_candidate(_sid,_generation,_identity,
            _phone,_role,_expires,_owner) c
          WHERE c.kind='academy_player';
        SELECT p.primary_academy_group_id INTO v_primary
          FROM club.players p
          WHERE p.id=v_player AND p.organization_id=_owner FOR SHARE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'training_academy_scope_denied' USING ERRCODE='42501';
        END IF;
        -- Lock existing additional memberships and require every canonical
        -- membership to have a valid, active geography. Public visibility
        -- of a group is unrelated to private player membership.
        PERFORM 1 FROM club.player_academy_groups m
          WHERE m.organization_id=_owner AND m.player_id=v_player FOR SHARE;
        FOR v_group IN
          SELECT m.member_group FROM (
            SELECT v_primary AS member_group WHERE v_primary IS NOT NULL
            UNION
            SELECT a.academy_group_id::text FROM club.player_academy_groups a
              WHERE a.organization_id=_owner AND a.player_id=v_player
          ) m ORDER BY m.member_group
        LOOP
          SELECT a.city_id,a.location_id,a.scope_id INTO v_city,v_location,v_scope
            FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id
              AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id=_owner AND a.group_id=v_group
            FOR SHARE OF a,g,c,l,s;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'training_academy_scope_denied' USING ERRCODE='42501';
          END IF;
          v_count:=v_count+1;
          RETURN QUERY SELECT v_player,v_group,v_city,v_location,v_scope;
        END LOOP;
        IF v_count=0 THEN
          RAISE EXCEPTION 'training_academy_scope_denied' USING ERRCODE='42501';
        END IF;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_academy_scope_denied' USING ERRCODE='42501';
      END $scopes$;
      REVOKE ALL ON FUNCTION hub.resolve_training_academy_scopes(
        uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.resolve_training_academy_scopes(uuid,bigint,uuid,text,text,timestamptz,text);
      """);
}
