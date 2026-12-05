using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204138000_TrainingHubMobileFanPushRegistration")]
public sealed class TrainingHubMobileFanPushRegistration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_fan_material_push_registration(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _hash text,_enabled boolean,_endpoint text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $registration$
      BEGIN
        IF _role IS DISTINCT FROM 'fan'
          THEN RAISE EXCEPTION 'training_fan_push_denied' USING ERRCODE='42501'; END IF;
        RETURN hub.training_fan_material_push_registration(_sid,_generation,_identity,_phone,_role,_expires,
          _hash,_enabled,_endpoint);
      END $registration$;
      REVOKE ALL ON FUNCTION hub.mobile_training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text);
      """);
}
