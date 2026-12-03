using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203152000_TrainingHubMobilePassingGame")]
public sealed class TrainingHubMobilePassingGame : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- The underlying authority, exact reviewed assignment, role, time and
      -- entitlement checks stay in the existing owner-only function.
      CREATE FUNCTION hub.mobile_training_passing_game(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _operation text,_assignment uuid,_version uuid,_request uuid,_run uuid
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $game$
        SELECT hub.training_passing_run(_sid,_generation,_identity,_phone,_role,_expires,
          _operation,_assignment,_version,_request,_run)
      $game$;
      REVOKE ALL ON FUNCTION hub.mobile_training_passing_game(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_passing_game(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid);
      """);
}
