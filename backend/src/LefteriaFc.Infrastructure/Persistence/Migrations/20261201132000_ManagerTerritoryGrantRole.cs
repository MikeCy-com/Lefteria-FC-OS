using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Manager authority requires a matching manager territory grant, not historical staff/coach grants.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201132000_ManagerTerritoryGrantRole")]
public sealed class ManagerTerritoryGrantRole : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION club.admin_football_allowed(
        _actor uuid,_role text,_owner text,_scope uuid,
        _location uuid,_write boolean
      ) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $allowed$
      DECLARE v_city uuid;
      BEGIN
        IF _actor IS NULL OR _scope IS NULL OR _role IS NULL OR _owner IS NULL
          OR _write IS NULL OR _owner NOT IN
          ('lefteria_fc','lefteria_fc_academy') THEN RETURN false; END IF;
        IF _role='super_admin' THEN
          RETURN EXISTS(SELECT 1 FROM club.football_operational_scopes s
            WHERE s.id=_scope AND s.organization_id=_owner AND
              (_location IS NULL OR (_owner='lefteria_fc_academy'
                AND EXISTS(SELECT 1 FROM club.football_locations l
                  WHERE l.id=_location AND l.city_id=s.academy_city_id))));
        END IF;
        IF _role<>'manager' THEN RETURN false; END IF;
        IF _owner='lefteria_fc' THEN
          RETURN _location IS NULL AND EXISTS (
            SELECT 1 FROM club.football_team_admin_grants g
            JOIN club.football_operational_scopes s ON s.id=g.scope_id
            WHERE g.admin_account_id=_actor AND g.scope_id=_scope
              AND s.organization_id='lefteria_fc'
              AND g.role='team_manager' FOR SHARE OF g);
        END IF;
        SELECT academy_city_id INTO v_city
          FROM club.football_operational_scopes
          WHERE id=_scope AND organization_id='lefteria_fc_academy';
        IF v_city IS NULL THEN RETURN false; END IF;
        IF _location IS NOT NULL AND NOT EXISTS (
          SELECT 1 FROM club.football_locations
          WHERE id=_location AND city_id=v_city) THEN RETURN false; END IF;
        IF EXISTS (SELECT 1 FROM club.football_city_admin_grants
          WHERE admin_account_id=_actor AND city_id=v_city
            AND role='city_manager' FOR SHARE) THEN RETURN true; END IF;
        IF _location IS NOT NULL THEN
          RETURN EXISTS (SELECT 1 FROM club.football_location_admin_grants g
            WHERE g.admin_account_id=_actor AND g.location_id=_location
              AND g.role='location_manager' FOR SHARE);
        END IF;
        RETURN NOT _write AND EXISTS (
          SELECT 1 FROM club.football_location_admin_grants g
          JOIN club.football_locations l ON l.id=g.location_id
          WHERE g.admin_account_id=_actor AND l.city_id=v_city
            AND g.role='location_manager' FOR SHARE OF g);
      END $allowed$;
      """);

    // Restore only the previous function; no stored grants or data are mutated.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION club.admin_football_allowed(
        _actor uuid,_role text,_owner text,_scope uuid,
        _location uuid,_write boolean
      ) RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $allowed$
      DECLARE v_city uuid;
      BEGIN
        IF _actor IS NULL OR _scope IS NULL OR _owner NOT IN
          ('lefteria_fc','lefteria_fc_academy') THEN RETURN false; END IF;
        IF _role='super_admin' THEN
          RETURN EXISTS(SELECT 1 FROM club.football_operational_scopes s
            WHERE s.id=_scope AND s.organization_id=_owner AND
              (_location IS NULL OR (_owner='lefteria_fc_academy'
                AND EXISTS(SELECT 1 FROM club.football_locations l
                  WHERE l.id=_location AND l.city_id=s.academy_city_id))));
        END IF;
        IF _role<>'manager' THEN RETURN false; END IF;
        IF _owner='lefteria_fc' THEN
          RETURN _location IS NULL AND EXISTS (
            SELECT 1 FROM club.football_team_admin_grants g
            JOIN club.football_operational_scopes s ON s.id=g.scope_id
            WHERE g.admin_account_id=_actor AND g.scope_id=_scope
              AND s.organization_id='lefteria_fc'
              AND (NOT _write OR g.role='team_manager') FOR SHARE OF g);
        END IF;
        SELECT academy_city_id INTO v_city
          FROM club.football_operational_scopes
          WHERE id=_scope AND organization_id='lefteria_fc_academy';
        IF v_city IS NULL THEN RETURN false; END IF;
        IF _location IS NOT NULL AND NOT EXISTS (
          SELECT 1 FROM club.football_locations
          WHERE id=_location AND city_id=v_city) THEN RETURN false; END IF;
        IF EXISTS (SELECT 1 FROM club.football_city_admin_grants
          WHERE admin_account_id=_actor AND city_id=v_city
            AND role='city_manager' FOR SHARE) THEN RETURN true; END IF;
        IF _location IS NOT NULL THEN
          RETURN EXISTS (SELECT 1 FROM club.football_location_admin_grants g
            WHERE g.admin_account_id=_actor AND g.location_id=_location
              AND (NOT _write OR g.role='location_manager') FOR SHARE);
        END IF;
        RETURN NOT _write AND EXISTS (
          SELECT 1 FROM club.football_location_admin_grants g
          JOIN club.football_locations l ON l.id=g.location_id
          WHERE g.admin_account_id=_actor AND l.city_id=v_city);
      END $allowed$;
      """);
}
