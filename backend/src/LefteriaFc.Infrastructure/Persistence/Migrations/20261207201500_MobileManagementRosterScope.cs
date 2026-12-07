using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207201500_MobileManagementRosterScope")]
public sealed class MobileManagementRosterScope : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.mobile_management_roster_scope(_actor uuid,_phone text,_expires timestamptz)
      RETURNS TABLE(player_id text,organization_id text)
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $allowed$
        WITH territory AS MATERIALIZED (
          SELECT * FROM club.mobile_management_territory(_actor,_phone,_expires)
        )
        SELECT p.id::text,p.organization_id::text FROM club.players p
        WHERE p.is_active AND NOT p.is_archived AND NOT p.is_transferred AND EXISTS (
          SELECT 1 FROM territory t WHERE t.organization_id=p.organization_id AND
            (t.scope_mode='super_admin' OR (p.team_type='Academy' AND (t.group_id=p.primary_academy_group_id OR EXISTS (
              SELECT 1 FROM club.player_academy_groups m WHERE m.organization_id=p.organization_id
                AND m.player_id=p.id AND m.academy_group_id=t.group_id)))))
      $allowed$;
      REVOKE ALL ON FUNCTION club.mobile_management_roster_scope(uuid,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.mobile_management_roster_scope(uuid,text,timestamptz);
      """);
}
