using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208022000_MobileMatchFinalWhistle")]
public sealed class MobileMatchFinalWhistle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE club.calendar_items ADD COLUMN rotation_finished_at timestamptz,
              ADD CONSTRAINT ck_calendar_rotation_finished_match CHECK(rotation_finished_at IS NULL OR kind='match');

            CREATE FUNCTION club.effective_match_status(_status text,_finished timestamptz)
            RETURNS text LANGUAGE sql IMMUTABLE PARALLEL SAFE SET search_path=pg_catalog,pg_temp AS $status$
              SELECT CASE WHEN _finished IS NULL OR lower(btrim(_status)) IN
                ('cancelled','canceled','postponed','abandoned','completed','finished','ft','final')
                THEN _status ELSE 'completed' END
            $status$;
            REVOKE ALL ON FUNCTION club.effective_match_status(text,timestamptz) FROM PUBLIC;
            """);
        UpdateCompletionPredicates(migrationBuilder, true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $guard$ BEGIN
              IF EXISTS(SELECT 1 FROM club.calendar_items WHERE rotation_finished_at IS NOT NULL) THEN
                RAISE EXCEPTION 'cannot remove recorded match final whistles';
              END IF;
            END $guard$;
            """);
        UpdateCompletionPredicates(migrationBuilder, false);
        migrationBuilder.Sql("""
            DROP FUNCTION club.effective_match_status(text,timestamptz);
            ALTER TABLE club.calendar_items DROP COLUMN rotation_finished_at;
            """);
    }

    // Preserve all subsequent participation, group-scope and approval checks applied
    // by earlier migrations. Require exactly one completed-match predicate per reader.
    private static void UpdateCompletionPredicates(MigrationBuilder builder, bool apply)
    {
        builder.Sql($$"""
            DO $patch$
            DECLARE routine regprocedure; definition text; prior text; revised text; needle text; replacement text;
            BEGIN
              FOREACH routine IN ARRAY ARRAY[
                'club.require_mobile_match_host(uuid,text,text,timestamptz,text)'::regprocedure,
                'club.require_member_matchday(uuid,text,text,timestamptz,text)'::regprocedure,
                'club.verified_player_match_statistics(text,text)'::regprocedure,
                'club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer)'::regprocedure,
                'club.read_player_attendance_achievements(uuid,text,text,timestamptz)'::regprocedure,
                'club.read_player_achievement_collection(uuid,text,text,timestamptz)'::regprocedure
              ] LOOP
                prior:=CASE WHEN routine='club.require_mobile_match_host(uuid,text,text,timestamptz,text)'::regprocedure
                  THEN $old$lower(coalesce(c.status,'')) IN ('completed','finished','ft','final')$old$
                  ELSE $old$lower(c.status) IN ('completed','finished','ft','final')$old$ END;
                revised:=replace(prior,'c.status','club.effective_match_status(c.status,c.rotation_finished_at)');
                needle:=CASE WHEN {{(apply ? "true" : "false")}} THEN prior ELSE revised END;
                replacement:=CASE WHEN {{(apply ? "true" : "false")}} THEN revised ELSE prior END;
                definition:=pg_get_functiondef(routine);
                IF (length(definition)-length(replace(definition,needle,'')))<>length(needle) THEN
                  RAISE EXCEPTION 'unexpected completion predicate for %', routine;
                END IF;
                EXECUTE replace(definition,needle,replacement);
              END LOOP;
            END $patch$;
            """);
    }
}
