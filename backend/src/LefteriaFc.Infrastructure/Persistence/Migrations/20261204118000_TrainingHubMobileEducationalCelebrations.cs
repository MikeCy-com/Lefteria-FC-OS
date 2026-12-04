using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204118000_TrainingHubMobileEducationalCelebrations")]
public sealed class TrainingHubMobileEducationalCelebrations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_educational_celebrations(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_operation text,_code text
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $celebration$
        SELECT hub.training_educational_celebrations(_sid,_generation,_identity,_phone,_role,_expires,_operation,_code)
      $celebration$;
      REVOKE ALL ON FUNCTION hub.mobile_training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text);
      """);
}
