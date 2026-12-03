using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203151000_TrainingHubPassingVerifierRead")]
public sealed class TrainingHubPassingVerifierRead : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- The dedicated verifier must not be able to issue a new game run.
      CREATE FUNCTION hub.read_training_passing_verifier_authority(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_version uuid,_run uuid
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        SELECT hub.training_passing_run(_sid,_generation,_identity,_phone,_role,_expires,
          'read',_assignment,_version,NULL,_run)
      $read$;
      REVOKE ALL ON FUNCTION hub.read_training_passing_verifier_authority(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.read_training_passing_verifier_authority(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid);
      """);
}
