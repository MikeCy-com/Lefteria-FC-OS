using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204123000_TrainingHubProgressTerritoryOrigin")]
public sealed class TrainingHubProgressTerritoryOrigin : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Snapshot the release-time origin, never infer an older assignment's
      -- territory from the current roster. Fan and ambiguous origins stay null.
      ALTER TABLE hub.training_learner_units
        ADD COLUMN origin_scope_id uuid,
        ADD COLUMN origin_city_id uuid,
        ADD COLUMN origin_location_id uuid,
        ADD COLUMN origin_group_id varchar(128) COLLATE "C",
        ADD COLUMN origin_recorded_at timestamptz,
        ADD CONSTRAINT ck_training_unit_origin_complete CHECK(
          (origin_scope_id IS NULL AND origin_city_id IS NULL AND origin_location_id IS NULL
            AND origin_group_id IS NULL AND origin_recorded_at IS NULL)
          OR (origin_scope_id IS NOT NULL AND origin_city_id IS NOT NULL AND origin_location_id IS NOT NULL
            AND origin_recorded_at IS NOT NULL AND isfinite(origin_recorded_at))),
        ADD CONSTRAINT fk_training_unit_origin_scope FOREIGN KEY(origin_city_id,origin_scope_id)
          REFERENCES club.football_operational_scopes(academy_city_id,id) ON DELETE RESTRICT,
        ADD CONSTRAINT fk_training_unit_origin_location FOREIGN KEY(origin_city_id,origin_location_id)
          REFERENCES club.football_locations(city_id,id) ON DELETE RESTRICT,
        ADD CONSTRAINT fk_training_unit_origin_group FOREIGN KEY(origin_group_id)
          REFERENCES club.academy_groups(id) ON DELETE RESTRICT;
      CREATE INDEX ix_training_unit_origin ON hub.training_learner_units(learner_id,origin_scope_id,origin_location_id,origin_group_id)
        WHERE origin_recorded_at IS NOT NULL;

      CREATE FUNCTION hub.capture_training_unit_origin()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $capture$
      DECLARE v_player text;v_primary text;v_group text;v_scope uuid;v_city uuid;v_site uuid;
        v_first_scope uuid;v_first_city uuid;v_first_site uuid;v_first_group text;v_count integer:=0;
      BEGIN
        IF TG_TABLE_SCHEMA<>'hub' OR TG_TABLE_NAME<>'training_learner_units' OR TG_OP<>'INSERT'
          OR NEW.origin_scope_id IS NOT NULL OR NEW.origin_city_id IS NOT NULL OR NEW.origin_location_id IS NOT NULL
          OR NEW.origin_group_id IS NOT NULL OR NEW.origin_recorded_at IS NOT NULL
          THEN RAISE EXCEPTION 'training_origin_is_server_set' USING ERRCODE='42501'; END IF;
        SELECT academy_player_id INTO v_player FROM hub.training_learners
          WHERE id=NEW.learner_id AND kind='academy_player' AND organization_id='lefteria_fc_academy'
            AND fan_identity_id IS NULL FOR SHARE;
        IF NOT FOUND THEN RETURN NEW; END IF;
        SELECT primary_academy_group_id INTO v_primary FROM club.players
          WHERE id=v_player AND organization_id='lefteria_fc_academy' AND team_type='Academy'
            AND is_active AND NOT is_archived AND NOT is_transferred FOR SHARE;
        IF NOT FOUND THEN RETURN NEW; END IF;
        PERFORM 1 FROM club.player_academy_groups
          WHERE organization_id='lefteria_fc_academy' AND player_id=v_player FOR SHARE;
        FOR v_group IN SELECT group_id FROM (
          SELECT v_primary AS group_id WHERE v_primary IS NOT NULL
          UNION SELECT academy_group_id FROM club.player_academy_groups
            WHERE organization_id='lefteria_fc_academy' AND player_id=v_player
        ) memberships ORDER BY group_id
        LOOP
          SELECT a.scope_id,a.city_id,a.location_id INTO v_scope,v_city,v_site
          FROM club.academy_group_location_assignments a
          JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
          JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
          JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
          JOIN club.football_operational_scopes s ON s.id=a.scope_id AND s.organization_id=a.organization_id
            AND s.academy_city_id=a.city_id
          WHERE a.organization_id='lefteria_fc_academy' AND a.group_id=v_group FOR SHARE OF a,g,c,l,s;
          IF NOT FOUND THEN RETURN NEW; END IF;
          v_count:=v_count+1;
          IF v_count=1 THEN
            v_first_scope:=v_scope;v_first_city:=v_city;v_first_site:=v_site;v_first_group:=v_group;
          ELSIF ROW(v_scope,v_city,v_site) IS DISTINCT FROM ROW(v_first_scope,v_first_city,v_first_site) THEN
            RETURN NEW;
          END IF;
          IF v_count>20 THEN RETURN NEW; END IF;
        END LOOP;
        IF v_count>0 THEN
          NEW.origin_scope_id:=v_first_scope;NEW.origin_city_id:=v_first_city;NEW.origin_location_id:=v_first_site;
          NEW.origin_group_id:=CASE WHEN v_count=1 THEN v_first_group ELSE NULL END;
          NEW.origin_recorded_at:=clock_timestamp();
        END IF;
        RETURN NEW;
      END $capture$;
      REVOKE ALL ON FUNCTION hub.capture_training_unit_origin() FROM PUBLIC;
      CREATE TRIGGER training_unit_origin_capture BEFORE INSERT ON hub.training_learner_units
        FOR EACH ROW EXECUTE FUNCTION hub.capture_training_unit_origin();
      -- Existing immutable update/delete guard protects both old and new fields.
      -- No backfill, runtime grants or delegated reads in this migration.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_learner_units WHERE origin_recorded_at IS NOT NULL)
          THEN RAISE EXCEPTION 'training_unit_origin_requires_forward_recovery'; END IF;
      END $protect$;
      DROP TRIGGER training_unit_origin_capture ON hub.training_learner_units;
      DROP FUNCTION hub.capture_training_unit_origin();
      DROP INDEX hub.ix_training_unit_origin;
      ALTER TABLE hub.training_learner_units DROP CONSTRAINT ck_training_unit_origin_complete,
        DROP CONSTRAINT fk_training_unit_origin_scope,DROP CONSTRAINT fk_training_unit_origin_location,
        DROP CONSTRAINT fk_training_unit_origin_group,
        DROP COLUMN origin_scope_id,DROP COLUMN origin_city_id,DROP COLUMN origin_location_id,
        DROP COLUMN origin_group_id,DROP COLUMN origin_recorded_at;
      """);
}
