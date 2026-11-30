using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bounded, data-only animation in existing immutable drill versions.
/// No user-supplied SVG, HTML, external scripts or private player IDs.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130082000_VersionedDrillAnimation")]
public sealed class VersionedDrillAnimation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.valid_drill_animation(_a jsonb)
      RETURNS boolean LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $animation$
      DECLARE f jsonb;p jsonb;k jsonb;n integer;
      BEGIN
        IF _a IS NULL OR jsonb_typeof(_a)<>'object' THEN RETURN false; END IF;
        IF (SELECT count(*) FROM jsonb_object_keys(_a))<>3 OR NOT (_a ?& ARRAY['version','objects','frames'])
          OR _a->'version' IS DISTINCT FROM '1'::jsonb
          OR jsonb_typeof(_a->'objects')<>'array' OR jsonb_typeof(_a->'frames')<>'array'
          THEN RETURN false; END IF;
        n:=jsonb_array_length(_a->'objects');
        IF n NOT BETWEEN 1 AND 16 OR jsonb_array_length(_a->'frames') NOT BETWEEN 1 AND 12 THEN RETURN false; END IF;
        FOR k IN SELECT value FROM jsonb_array_elements(_a->'objects') LOOP
          IF jsonb_typeof(k)<>'string' OR k#>>'{}' NOT IN ('player','opponent','keeper','ball','cone','mannequin','goal') THEN RETURN false; END IF;
        END LOOP;
        FOR f IN SELECT value FROM jsonb_array_elements(_a->'frames') LOOP
          IF jsonb_typeof(f)<>'object' THEN RETURN false; END IF;
          IF (SELECT count(*) FROM jsonb_object_keys(f))<>2 OR NOT (f ?& ARRAY['seconds','positions'])
            OR jsonb_typeof(f->'seconds')<>'number' OR f->>'seconds' !~ '^([1-9]|10)$'
            OR jsonb_typeof(f->'positions')<>'array' THEN RETURN false; END IF;
          IF jsonb_array_length(f->'positions')<>n THEN RETURN false; END IF;
          FOR p IN SELECT value FROM jsonb_array_elements(f->'positions') LOOP
            IF jsonb_typeof(p)<>'object' THEN RETURN false; END IF;
            IF (SELECT count(*) FROM jsonb_object_keys(p))<>2 OR NOT (p ?& ARRAY['x','y'])
              OR jsonb_typeof(p->'x')<>'number' OR jsonb_typeof(p->'y')<>'number'
              OR p->>'x' !~ '^([0-9]|[1-9][0-9]|100)$' OR p->>'y' !~ '^([0-9]|[1-9][0-9]|100)$'
              THEN RETURN false; END IF;
          END LOOP;
        END LOOP;
        RETURN true;
      END $animation$;
      REVOKE ALL ON FUNCTION club.valid_drill_animation(jsonb) FROM PUBLIC;
      DO $patch$
      DECLARE definition text;anchor constant text:=$old$ELSIF field.key='steps' THEN$old$;
      BEGIN
        SELECT pg_get_functiondef('club.valid_drill_coaching_content(jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,anchor)=0 OR length(definition)-length(replace(definition,anchor,''))<>length(anchor)
          THEN RAISE EXCEPTION 'drill_animation_validator_anchor_missing'; END IF;
        EXECUTE replace(definition,anchor,$new$ELSIF field.key='animation' THEN
            IF NOT club.valid_drill_animation(field.value) THEN RETURN false; END IF;
          ELSIF field.key='steps' THEN$new$);
      END $patch$;
      -- Freeze only the approved animation when a drill is first attached.
      -- Existing saved snapshots are reused verbatim, not resolved against a
      -- later library revision; member summaries never receive staff diagrams.
      DO $patch$
      DECLARE definition text;target regprocedure;anchor constant text:=$old

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve saved drill animation versions using forward recovery.");
}
instructions',v_drill.instructions);$old$;
      BEGIN
        FOREACH target IN ARRAY ARRAY[
          'club.write_admin_training_drills(text,text,uuid,integer,jsonb)'::regprocedure,
          'club.write_admin_training_delivery(text,text,uuid,integer,integer,jsonb)'::regprocedure
        ] LOOP
          SELECT pg_get_functiondef(target) INTO definition;
          IF strpos(definition,anchor)=0 OR length(definition)-length(replace(definition,anchor,''))<>length(anchor)
            THEN RAISE EXCEPTION 'training_animation_snapshot_anchor_missing'; END IF;
          EXECUTE replace(definition,anchor,$new

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve saved drill animation versions using forward recovery.");
}
instructions',v_drill.instructions)
              ||CASE WHEN v_drill.coaching_content ? 'animation'
                THEN jsonb_build_object('animation',v_drill.coaching_content->'animation') ELSE '{}'::jsonb END;$new$);
        END LOOP;
      END $patch$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve saved drill animation versions using forward recovery.");
}
