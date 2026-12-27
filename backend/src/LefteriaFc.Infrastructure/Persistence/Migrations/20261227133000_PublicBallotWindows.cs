using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227133000_PublicBallotWindows")]
public sealed class PublicBallotWindows : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Approval, snapshot and import checks are shared with the mobile ballot.
        CREATE FUNCTION public_sections.potm_open_for_month(_month text)
        RETURNS boolean LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $month$
          SELECT CASE WHEN _month=to_char(clock_timestamp() AT TIME ZONE 'Asia/Nicosia','YYYY-MM')
            THEN club.potm_open_snapshot((_month||'-01')::date) IS NOT NULL ELSE false END
        $month$;
        REVOKE ALL ON FUNCTION public_sections.potm_open_for_month(text) FROM PUBLIC;

        -- The same candidate and timing rules as club.fan_match_engagement.
        -- Never return attendance, candidates, voter data or an unpublished deadline.
        CREATE FUNCTION public_content.published_mvp_deadline(_fixture text)
        RETURNS timestamptz LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $window$
        DECLARE target record; closing timestamptz; names jsonb; opened boolean; now_at timestamptz;
        BEGIN
          SELECT * INTO target FROM club.fan_published_fixtures() WHERE id=_fixture;
          IF NOT FOUND OR target.status NOT IN ('completed','finished','ft','final') THEN RETURN NULL; END IF;
          SELECT d.finished_at+interval '48 hours',
            club.fan_match_candidates(w.attendance_ids) INTO closing,names
            FROM club.matchday_windows d JOIN club.match_workspaces w ON w.match_id=d.match_id AND w.kind='match'
            JOIN club.calendar_items c ON c.kind=w.kind AND c.id=w.match_id AND c.organization_id=w.organization_id
            WHERE d.match_id=_fixture AND w.organization_id='lefteria_fc' AND NOT c.is_cancelled AND NOT c.is_archived
              AND lower(c.status) IN ('completed','finished','ft','final') AND w.timing_frozen
              AND w.attendance_ids IS NOT NULL AND target.status IN ('completed','finished','ft','final')
              AND EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind=c.kind AND s.event_id=c.id
                AND s.organization_id=w.organization_id AND s.record_id=w.host_id AND s.scope_kind='team');
          -- The original calendar importer retains the exact archived fixture. Use its
          -- explicitly selected squad only when a native workspace has never superseded it.
          IF closing IS NULL AND target.status IN ('completed','finished','ft','final') AND
              NOT EXISTS(SELECT 1 FROM club.match_workspaces w WHERE w.kind='match' AND w.match_id=_fixture) THEN
            SELECT coalesce(CASE WHEN raw->>'completed_at' ~
                      '^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?(Z|[+-][0-9]{2}:[0-9]{2})$'
                    AND pg_input_is_valid(raw->>'completed_at','timestamp with time zone')
                    THEN (raw->>'completed_at')::timestamptz
                    WHEN raw->>'completed_at' ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?$'
                      AND pg_input_is_valid(raw->>'completed_at','timestamp')
                    THEN (raw->>'completed_at')::timestamp AT TIME ZONE 'UTC' END,target.kickoff)+interval '48 hours',
                  club.fan_match_candidates(raw->'squad_player_ids') INTO closing,names
              FROM club.calendar_items c JOIN migration.calendar_source_documents src
                ON src.collection=c.source_collection AND src.ordinal=c.source_ordinal
              CROSS JOIN LATERAL (SELECT src.source_json::jsonb AS raw) imported
              WHERE c.kind='match' AND c.id=_fixture AND c.organization_id='lefteria_fc'
                AND NOT c.is_cancelled AND NOT c.is_archived AND lower(c.status) IN ('completed','finished','ft','final')
                AND src.collection='fixtures' AND src.target_id=_fixture AND src.disposition='item'
                AND raw->>'id'=_fixture AND jsonb_typeof(raw->'squad_player_ids')='array'
                AND nullif(raw->>'academy_group_id','') IS NULL AND nullif(raw->>'group_id','') IS NULL
                AND concat_ws(' ',raw->>'team_type',raw->>'competition') !~* '(academy|ακαδημ)';
          END IF;
          names:=coalesce(names,'[]'::jsonb);
          now_at:=clock_timestamp();
          opened:=coalesce(now_at>=closing-interval '48 hours' AND now_at<closing AND jsonb_array_length(names)>0,false);
          RETURN CASE WHEN opened THEN closing ELSE NULL END;
        END $window$;
        REVOKE ALL ON FUNCTION public_content.published_mvp_deadline(text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION public_content.published_mvp_deadline(text);
        DROP FUNCTION public_sections.potm_open_for_month(text);
        """);
}
