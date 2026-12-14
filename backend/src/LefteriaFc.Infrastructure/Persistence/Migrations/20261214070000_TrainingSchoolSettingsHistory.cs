using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bounded, authorized history of recorded school-setting decisions.
/// This reader never changes settings, delivery, assignment pins or evidence.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214070000_TrainingSchoolSettingsHistory")]
public sealed class TrainingSchoolSettingsHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.admin_training_school_settings_history(
        _digest text,_kind text,_scope text,_before integer
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $history$
      DECLARE v_role text;v_initial jsonb;v_result jsonb;v_invalid boolean;
      BEGIN
        SELECT account_role INTO STRICT v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role NOT IN ('super_admin','manager') THEN
          RAISE EXCEPTION 'training_school_settings_history_denied' USING ERRCODE='42501'; END IF;
        IF _kind IS NULL OR _kind NOT IN ('calendar','cadence','assessment')
          OR _scope IS NULL OR _scope NOT IN ('all','U6','U8','U10','U12','U14','U16','U18')
          OR (_before IS NOT NULL AND _before NOT BETWEEN 1 AND 2147483646)
          THEN RAISE EXCEPTION 'training_school_settings_history_invalid' USING ERRCODE='22023'; END IF;

        v_initial:=CASE _kind
          WHEN 'calendar' THEN jsonb_build_object('mode','normal','not_before',NULL)
          WHEN 'cadence' THEN jsonb_build_object('next_days',7,'practice_hours',48)
          ELSE jsonb_build_object('quiz_hours',96) END;

        -- Head, bounded page and exact predecessors share one SQL snapshot.
        -- NOT MATERIALIZED keeps every event lookup on the existing
        -- (scope,revision) index instead of copying a complete event stream.
        -- The cursor excludes newer appends; latest_revision is the live head
        -- of this read, not a promise of an immutable multi-page snapshot.
        WITH current_rule AS MATERIALIZED (
          SELECT revision,reason,changed_at,
              jsonb_build_object('mode',mode,'not_before',not_before) AS rule_values
            FROM hub.training_school_calendar WHERE _kind='calendar' AND scope=_scope
          UNION ALL
          SELECT revision,reason,changed_at,
              jsonb_build_object('next_days',next_days,'practice_hours',practice_hours)
            FROM hub.training_school_cadence WHERE _kind='cadence' AND scope=_scope
          UNION ALL
          SELECT revision,reason,changed_at,jsonb_build_object('quiz_hours',quiz_hours)
            FROM hub.training_school_assessment WHERE _kind='assessment' AND scope=_scope
        ), rule AS MATERIALIZED (
          SELECT r.*,least(r.revision,coalesce(_before-1,r.revision)) AS upper_revision
            FROM current_rule r
        ), events AS NOT MATERIALIZED (
          SELECT revision,recorded_at,reason,
              jsonb_build_object('mode',mode,'not_before',not_before) AS rule_values
            FROM hub.training_school_calendar_events WHERE _kind='calendar' AND scope=_scope
          UNION ALL
          SELECT revision,recorded_at,reason,
              jsonb_build_object('next_days',next_days,'practice_hours',practice_hours)
            FROM hub.training_school_cadence_events WHERE _kind='cadence' AND scope=_scope
          UNION ALL
          SELECT revision,recorded_at,reason,jsonb_build_object('quiz_hours',quiz_hours)
            FROM hub.training_school_assessment_events WHERE _kind='assessment' AND scope=_scope
        ), head AS MATERIALIZED (
          SELECT * FROM events ORDER BY revision DESC LIMIT 1
        ), page AS MATERIALIZED (
          SELECT e.* FROM events e CROSS JOIN rule r
            WHERE e.revision<=r.upper_revision ORDER BY e.revision DESC LIMIT 25
        ), compared AS MATERIALIZED (
          SELECT p.*,CASE WHEN p.revision=1 THEN v_initial ELSE previous.rule_values END AS before_values
            FROM page p LEFT JOIN LATERAL
              (SELECT e.rule_values FROM events e WHERE e.revision=p.revision-1 LIMIT 1) previous ON p.revision>1
        )
        SELECT jsonb_build_object('organization_id','lefteria_fc_academy',
            'can_view_reasons',v_role='super_admin','kind',_kind,'scope',_scope,
            'latest_revision',r.revision,'initial_values',v_initial,
            'next_before_revision',(SELECT CASE WHEN min(revision)>1 THEN min(revision) END FROM page),
            'entries',coalesce((SELECT jsonb_agg(jsonb_build_object(
              'revision',revision,'recorded_at',recorded_at,
              'reason',CASE WHEN v_role='super_admin' THEN reason END,
              'before',before_values,'after',rule_values) ORDER BY revision DESC) FROM compared),'[]'::jsonb)),
          CASE WHEN r.revision=0 THEN h.revision IS NOT NULL OR r.rule_values IS DISTINCT FROM v_initial
            ELSE h.revision IS DISTINCT FROM r.revision OR h.rule_values IS DISTINCT FROM r.rule_values
              OR h.recorded_at IS DISTINCT FROM r.changed_at OR h.reason IS DISTINCT FROM r.reason END
          OR (SELECT count(*) FROM page)<>least(25,r.upper_revision)
          OR EXISTS(SELECT 1 FROM compared WHERE before_values IS NULL)
          OR EXISTS(SELECT 1 FROM
            (SELECT revision,row_number() OVER(ORDER BY revision DESC) AS position FROM page) ordered
            WHERE ordered.revision<>r.upper_revision-ordered.position+1)
          INTO v_result,v_invalid FROM rule r LEFT JOIN head h ON true;
        IF NOT FOUND OR v_invalid THEN
          RAISE EXCEPTION 'training_school_settings_history_unavailable' USING ERRCODE='55000'; END IF;
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_school_settings_history_denied' USING ERRCODE='42501';
      END $history$;
      REVOKE ALL ON FUNCTION hub.admin_training_school_settings_history(text,text,text,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Removing the reader never removes or rewrites any recorded decision.
      DROP FUNCTION hub.admin_training_school_settings_history(text,text,text,integer);
      """);
}
