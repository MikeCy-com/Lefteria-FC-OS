using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204136000_TrainingHubMobileMaterialPushPreference")]
public sealed class TrainingHubMobileMaterialPushPreference : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_material_push_preference(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_hash text,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $pref$
      BEGIN
        IF _role IS DISTINCT FROM 'player' THEN
          RAISE EXCEPTION 'training_material_push_denied' USING ERRCODE='42501'; END IF;
        RETURN hub.training_material_push_preference(_sid,_generation,_identity,_phone,_role,_expires,_hash,_enabled);
      END $pref$;
      REVOKE ALL ON FUNCTION hub.mobile_training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean);
      """);
}
