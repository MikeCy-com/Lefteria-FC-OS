using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208003000_MatchRotationHistory")]
public sealed class MatchRotationHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          ALTER TABLE club.match_workspaces ADD COLUMN rotation_order jsonb
            CHECK (rotation_order IS NULL OR jsonb_typeof(rotation_order)='array' AND jsonb_array_length(rotation_order) BETWEEN 1 AND 60);

          -- Old attendance lists used checkbox order. Reproduce the original opening lineup.
          CREATE FUNCTION club.match_legacy_rotation_order(_squad jsonb,_attendance jsonb) RETURNS jsonb
          LANGUAGE sql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $legacy$
            SELECT jsonb_agg(s.player->>'player_id' ORDER BY (s.player->>'assignment'='starter') DESC,s.ordinal)
            FROM jsonb_array_elements(_squad) WITH ORDINALITY s(player,ordinal)
            WHERE _attendance ? (s.player->>'player_id')
          $legacy$;

          CREATE FUNCTION club.match_ranked_roster(_owner text,_host text,_match text) RETURNS jsonb
          LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $rank$
            WITH eligible AS MATERIALIZED (
              SELECT * FROM club.match_workspace_roster(_owner,_host,_match) LIMIT 501
            ), fixtures AS MATERIALIZED (
              SELECT w.*,c.staff_day,left(c.staff_projection_json->>'local_time',5) AS kickoff
              FROM club.match_workspaces w JOIN club.calendar_items c ON (c.kind,c.id,c.organization_id)=(w.kind,w.match_id,w.organization_id)
              JOIN club.calendar_items target ON target.kind='match' AND target.id=_match AND target.organization_id=_owner
              WHERE _owner='lefteria_fc_academy' AND w.organization_id=_owner AND w.host_id=_host AND w.match_id<>_match
                AND w.state IN ('selected','submitted','approved','rejected') AND NOT c.is_archived AND NOT c.is_cancelled
                AND c.staff_day>=target.staff_day-365 AND (c.staff_day<target.staff_day OR
                  (c.staff_day=target.staff_day AND (w.attendance_ids IS NOT NULL OR w.state IN ('submitted','approved','rejected'))
                    AND (c.staff_projection_json->>'local_time') ~ '^([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9])?$'
                    AND (target.staff_projection_json->>'local_time') ~ '^([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9])?$'
                    AND left(c.staff_projection_json->>'local_time',5)<left(target.staff_projection_json->>'local_time',5)))
            ), appearances AS (
              SELECT f.match_id,f.staff_day,f.kickoff,s.player->>'player_id' AS player_id,
                CASE WHEN f.attendance_ids IS NULL THEN s.player->>'assignment'
                  WHEN att.slot<=f.players_on_field THEN 'starter' ELSE 'reserve' END AS assignment,
                CASE WHEN f.state='approved' THEN (stat.value->>'minutes_played')::integer END AS actual_minutes
              FROM fixtures f CROSS JOIN LATERAL jsonb_array_elements(f.squad) s(player)
              LEFT JOIN LATERAL jsonb_array_elements_text(coalesce(f.rotation_order,
                club.match_legacy_rotation_order(f.squad,f.attendance_ids))) WITH ORDINALITY att(player_id,slot)
                ON att.player_id=s.player->>'player_id'
              LEFT JOIN LATERAL jsonb_array_elements(f.statistics) stat(value) ON f.state='approved' AND stat.value->>'player_id'=s.player->>'player_id'
              WHERE f.attendance_ids IS NULL OR att.player_id IS NOT NULL
            ), recent AS (
              SELECT *,row_number() OVER (PARTITION BY player_id ORDER BY staff_day DESC,kickoff DESC NULLS LAST,match_id COLLATE "C" DESC) AS turn
              FROM appearances
            ), history AS (
              SELECT player_id,max(assignment) FILTER(WHERE turn=1) AS last_assignment,
                count(*) FILTER(WHERE assignment='starter') AS starts,count(*) FILTER(WHERE assignment='reserve') AS reserves,
                coalesce(min(turn) FILTER(WHERE assignment='starter')-1,count(*)) AS bench_streak,
                avg(actual_minutes) AS minutes_per_appearance
              FROM recent GROUP BY player_id
            ), ranked AS (
              SELECT e.*,h.last_assignment,coalesce(h.starts,0) AS starts,coalesce(h.reserves,0) AS reserves,
                CASE WHEN _owner='lefteria_fc_academy' THEN row_number() OVER(ORDER BY coalesce(h.bench_streak,0) DESC,
                  coalesce(h.starts,0),h.minutes_per_appearance ASC NULLS LAST,coalesce(h.reserves,0) DESC,e.player_id COLLATE "C") END AS rotation_rank
              FROM eligible e LEFT JOIN history h ON h.player_id=e.player_id
            )
            SELECT coalesce(jsonb_agg(jsonb_build_object('player_id',r.player_id,'name',r.player_name,'number',r.shirt_number,
              'position',CASE WHEN _owner='lefteria_fc' THEN r.playing_position END,'last_assignment',r.last_assignment,
              'starts',r.starts,'reserves',r.reserves,'rotation_rank',r.rotation_rank)
              ORDER BY r.player_name COLLATE "C",r.player_id COLLATE "C"),'[]'::jsonb) FROM ranked r
          $rank$;

          CREATE FUNCTION club.match_attendance_rotation_order(_roster jsonb,_squad jsonb,_present jsonb) RETURNS jsonb
          LANGUAGE sql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $opening$
            SELECT jsonb_agg(s.player->>'player_id' ORDER BY (s.player->>'assignment'='starter') DESC,
              (r.player->>'rotation_rank')::integer,(s.player->>'player_id') COLLATE "C")
            FROM jsonb_array_elements(_squad) s(player) JOIN jsonb_array_elements(_roster) r(player)
              ON r.player->>'player_id'=s.player->>'player_id'
            WHERE _present ? (s.player->>'player_id')
          $opening$;
          REVOKE ALL ON FUNCTION club.match_ranked_roster(text,text,text),club.match_legacy_rotation_order(jsonb,jsonb),
            club.match_attendance_rotation_order(jsonb,jsonb,jsonb) FROM PUBLIC;
          """);
        UpdateFunctions(migrationBuilder, true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          DO $guard$ BEGIN
            IF EXISTS(SELECT 1 FROM club.match_workspaces WHERE rotation_order IS NOT NULL) THEN
              RAISE EXCEPTION 'Recorded starting orders exist; retain them with a forward recovery.';
            END IF;
          END $guard$;
          """);
        UpdateFunctions(migrationBuilder, false);
        migrationBuilder.Sql("""
          DROP FUNCTION club.match_attendance_rotation_order(jsonb,jsonb,jsonb),club.match_ranked_roster(text,text,text),
            club.match_legacy_rotation_order(jsonb,jsonb);
          ALTER TABLE club.match_workspaces DROP COLUMN rotation_order;
          """);
    }

    private static void UpdateFunctions(MigrationBuilder builder, bool up)
    {
        Replace("club.read_mobile_match_workspace(uuid,text,text,timestamptz,text)",
            """
            WITH eligible AS MATERIALIZED (
                SELECT * FROM club.match_workspace_roster(v_owner,v_host,_match) LIMIT 501
              ), history AS (
                SELECT c.staff_day,w.match_id,s.value->>'player_id' AS player_id,s.value->>'assignment' AS assignment
                FROM club.match_workspaces w JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id
                CROSS JOIN LATERAL jsonb_array_elements(w.squad) s(value)
                WHERE v_owner='lefteria_fc_academy' AND w.organization_id=v_owner AND w.host_id=v_host
                  AND w.state IN ('selected','submitted','approved','rejected')
                  AND c.staff_day<v_day AND c.staff_day>=v_day-365 AND NOT c.is_cancelled AND NOT c.is_archived
              )
              SELECT coalesce(jsonb_agg(jsonb_build_object('player_id',r.player_id,'name',r.player_name,
                'number',r.shirt_number,'position',CASE WHEN v_owner='lefteria_fc' THEN r.playing_position ELSE NULL END,
                'last_assignment',(SELECT h.assignment FROM history h WHERE h.player_id=r.player_id
                  ORDER BY h.staff_day DESC,h.match_id DESC LIMIT 1),
                'starts',(SELECT count(*) FROM history h WHERE h.player_id=r.player_id AND h.assignment='starter'),
                'reserves',(SELECT count(*) FROM history h WHERE h.player_id=r.player_id AND h.assignment='reserve'))
                ORDER BY r.player_name COLLATE "C",r.player_id COLLATE "C"),'[]'::jsonb)
              INTO v_roster FROM eligible r;
            """, "v_roster:=club.match_ranked_roster(v_owner,v_host,_match);");
        Replace("club.write_mobile_match_workspace(uuid,text,text,timestamptz,text,text,integer,jsonb,jsonb,text,text)",
            """
            WITH previous AS (
                    SELECT w.squad FROM club.match_workspaces w JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id
                    WHERE w.organization_id=v_owner AND w.host_id=v_host AND w.state<>'draft'
                      AND c.staff_day<v_day AND NOT c.is_cancelled AND NOT c.is_archived
                    ORDER BY c.staff_day DESC,c.id DESC LIMIT 1
                  )
                  SELECT 1 FROM previous p CROSS JOIN LATERAL jsonb_array_elements(p.squad) old_row(value)
                  JOIN LATERAL jsonb_array_elements(_squad) current_row(value) ON current_row.value->>'player_id'=old_row.value->>'player_id'
                  WHERE old_row.value->>'assignment'='reserve' AND current_row.value->>'assignment'='reserve'
                    AND EXISTS(SELECT 1 FROM jsonb_array_elements(p.squad) last_row(value)
                      JOIN LATERAL jsonb_array_elements(_squad) next_row(value) ON next_row.value->>'player_id'=last_row.value->>'player_id'
                      WHERE last_row.value->>'assignment'='starter' AND next_row.value->>'assignment'='starter'))
            """, """
            WITH ranks AS MATERIALIZED (SELECT r->>'player_id' AS id,r->>'last_assignment' AS last FROM jsonb_array_elements(club.match_ranked_roster(v_owner,v_host,_match)) r)
            SELECT 1 FROM jsonb_array_elements(_squad) benched JOIN ranks history ON history.id=benched->>'player_id'
            WHERE benched->>'assignment'='reserve' AND history.last='reserve'
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(_squad) starting JOIN ranks prior ON prior.id=starting->>'player_id'
                WHERE starting->>'assignment'='starter' AND prior.last='starter'))
            """);
        Replace("club.read_mobile_match_timing(uuid,text,text,timestamptz,text)", "ELSE v_plan.attendance_ids END",
            "ELSE coalesce(v_plan.rotation_order,club.match_legacy_rotation_order(v_plan.squad,v_plan.attendance_ids)) END");
        Replace("club.confirm_mobile_match_attendance(uuid,text,text,timestamptz,text,integer,jsonb)",
            "SET attendance_ids=_attendance,version=version+1", """
            SET rotation_order=CASE WHEN v_plan.attendance_ids @> _attendance AND _attendance @> v_plan.attendance_ids
              THEN coalesce(v_plan.rotation_order,club.match_legacy_rotation_order(v_plan.squad,v_plan.attendance_ids))
              ELSE club.match_attendance_rotation_order(club.match_ranked_roster(v_owner,v_host,_match),v_plan.squad,_attendance) END,
              attendance_ids=_attendance,version=version+1
            """);

        void Replace(string function, string oldText, string newText)
        {
            var expected = up ? oldText : newText;
            var replacement = up ? newText : oldText;
            builder.Sql($"""
                DO $patch$ DECLARE source text:=pg_get_functiondef('{function}'::regprocedure);
                BEGIN
                  IF (length(source)-length(replace(source,$from${expected}$from$,'')))/length($from${expected}$from$)<>1 THEN
                    RAISE EXCEPTION 'Unexpected function definition: {function}';
                  END IF;
                  EXECUTE replace(source,$from${expected}$from$,$to${replacement}$to$);
                END $patch$;
                """);
        }
    }
}
