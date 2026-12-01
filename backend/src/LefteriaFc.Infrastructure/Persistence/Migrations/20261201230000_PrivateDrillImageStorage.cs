using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201230000_PrivateDrillImageStorage")]
public sealed class PrivateDrillImageStorage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.academy_drill_images (
        id uuid PRIMARY KEY,
        drill_id uuid NOT NULL,
        drill_version integer NOT NULL,
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        jpeg bytea NOT NULL CHECK(octet_length(jpeg) BETWEEN 4 AND 1048576),
        FOREIGN KEY(drill_id,drill_version)
          REFERENCES club.academy_coaching_drill_versions(drill_id,version) ON DELETE RESTRICT
      );
      CREATE INDEX academy_drill_images_version ON club.academy_drill_images(drill_id,drill_version);
      ALTER TABLE club.academy_drill_images ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.academy_drill_images FROM PUBLIC;
      -- No runtime grants or access functions in this foundation migration.
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_drill_images)
          THEN RAISE EXCEPTION 'drill_image_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP TABLE club.academy_drill_images;
      """);
}
