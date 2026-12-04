using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204116000_TrainingHubMobileGuardianShare")]
public sealed class TrainingHubMobileGuardianShare : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_guardian_share_consent(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text,_operation text,_revision integer,_request uuid
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $consent$
        SELECT hub.training_guardian_share_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,_operation,_revision,_request)
      $consent$;
      CREATE FUNCTION hub.mobile_training_guardian_educational_share(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text,_code text,_format text
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $share$
        SELECT hub.authorize_training_guardian_educational_share(_sid,_generation,_identity,_phone,_role,_expires,
          _player,_code,_format)
      $share$;
      REVOKE ALL ON FUNCTION
        hub.mobile_training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid),
        hub.mobile_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)
        FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text);
      DROP FUNCTION hub.mobile_training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid);
      """);
}
