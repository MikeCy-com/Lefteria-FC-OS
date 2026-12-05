using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204134000_TrainingHubMobileMaterialAcknowledgment")]
public sealed class TrainingHubMobileMaterialAcknowledgment : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_passing_material_acknowledgment(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_unit uuid,_revision uuid
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $ack$
        SELECT hub.training_passing_material_acknowledgment(_sid,_generation,_identity,_phone,_role,_expires,
          _operation,_assignment,_unit,_revision)
      $ack$;
      REVOKE ALL ON FUNCTION hub.mobile_training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid);
      """);
}
