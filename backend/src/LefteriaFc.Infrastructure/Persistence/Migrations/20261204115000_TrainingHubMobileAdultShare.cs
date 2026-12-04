using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204115000_TrainingHubMobileAdultShare")]
public sealed class TrainingHubMobileAdultShare : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_educational_share(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_code text,_format text
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $share$
        SELECT hub.authorize_training_educational_share(_sid,_generation,_identity,_phone,_role,_expires,_code,_format)
      $share$;
      REVOKE ALL ON FUNCTION hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text);
      """);
}
