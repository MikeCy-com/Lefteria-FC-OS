using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203164000_TrainingHubMobilePassingMaterial")]
public sealed class TrainingHubMobilePassingMaterial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_passing_material(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $material$
        SELECT hub.read_training_passing_material(_sid,_generation,_identity,_phone,_role,_expires)
      $material$;
      REVOKE ALL ON FUNCTION hub.mobile_training_passing_material(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_passing_material(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
