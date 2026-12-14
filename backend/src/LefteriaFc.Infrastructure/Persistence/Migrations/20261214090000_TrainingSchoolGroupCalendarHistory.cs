using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Read-only, bounded evidence for one canonical Academy group's
/// calendar decisions. No settings, membership or delivery behavior changes.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214090000_TrainingSchoolGroupCalendarHistory")]
public sealed class TrainingSchoolGroupCalendarHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.admin_training_school_group_calendar_history(
        _digest text,_group_id text,_before integer
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $history$
      DECLARE v_role text;v_initial jsonb:=jsonb_build_object('mode','normal','not_before',NULL);
        v_result jsonb;v_invalid boolean;
      BEGIN
        SELECT account_role INTO STRICT v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN
          RAISE EXCEPTION 'training_school_group_history_denied' USING ERRCODE='42501'; END IF;
        IF _group_id IS NULL OR length(_group_id) NOT BETWEEN 1 AND 128
          OR _group_id<>btrim(_group_id) OR _group_id ~ '[[:cntrl:]]'
          OR (_before IS NOT NULL AND _before NOT BETWEEN 1 AND 2147483646) THEN
          RAISE EXCEPTION 'training_school_group_history_invalid' USING ERRCODE='22023'; END IF;
        -- The same canonical identity remains inspectable after rename,
        -- relocation or inactive geography. No membership or learner lookup.
        PERFORM 1 FROM club.academy_groups g
          WHERE g.organization_id='lefteria_fc_academy' AND g.id=_group_id FOR SHARE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'training_school_group_history_denied' USING ERRCODE='42501'; END IF;

        -- Sparse head, latest evidence, bounded page and exact predecessors
        -- share ONE statement snapshot, including during a concurrent first
        -- save. No delivery advisory lock or settings mutation is needed.
        -- NOT MATERIALIZED preserves indexed (group_id,revision) lookups;
        -- only the bounded page is counted, never the whole event stream.
        WITH current_rule AS MATERIALIZED (
          SELECT revision,reason,changed_at,
              jsonb_build_object('mode',mode,'not_before',not_before) AS rule_values
            FROM hub.training_school_group_calendar WHERE group_id=_group_id
        ), rule AS MATERIALIZED (
          SELECT r.revision IS NOT NULL AS has_rule,coalesce(r.revision,0) AS revision,
            r.reason,r.changed_at,r.rule_values,
            least(coalesce(r.revision,0),coalesce(_before-1,r.revision,0)) AS upper_revision
          FROM (SELECT 1) singleton LEFT JOIN current_rule r ON true
        ), events AS NOT MATERIALIZED (
          SELECT revision,recorded_at,reason,
              jsonb_build_object('mode',mode,'not_before',not_before) AS rule_values
            FROM hub.training_school_group_calendar_events WHERE group_id=_group_id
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
        SELECT jsonb_build_object('organization_id','lefteria_fc_academy','can_view_reasons',true,
            'group_id',_group_id,'latest_revision',r.revision,'initial_values',v_initial,
            'next_before_revision',(SELECT CASE WHEN min(revision)>1 THEN min(revision) END FROM page),
            'entries',coalesce((SELECT jsonb_agg(jsonb_build_object(
              'revision',revision,'recorded_at',recorded_at,'reason',reason,
              'before',before_values,'after',rule_values) ORDER BY revision DESC) FROM compared),'[]'::jsonb)),
          CASE WHEN NOT r.has_rule THEN h.revision IS NOT NULL
            ELSE h.revision IS DISTINCT FROM r.revision OR h.rule_values IS DISTINCT FROM r.rule_values
              OR h.recorded_at IS DISTINCT FROM r.changed_at OR h.reason IS DISTINCT FROM r.reason END
          OR (SELECT count(*) FROM page)<>least(25,r.upper_revision)
          OR EXISTS(SELECT 1 FROM compared WHERE before_values IS NULL)
          OR EXISTS(SELECT 1 FROM
            (SELECT revision,row_number() OVER(ORDER BY revision DESC) AS position FROM page) ordered
            WHERE ordered.revision<>r.upper_revision-ordered.position+1)
          INTO v_result,v_invalid FROM rule r LEFT JOIN head h ON true;
        IF NOT FOUND OR v_invalid THEN
          RAISE EXCEPTION 'training_school_group_history_unavailable' USING ERRCODE='55000'; END IF;
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_school_group_history_denied' USING ERRCODE='42501';
      END $history$;
      REVOKE ALL ON FUNCTION hub.admin_training_school_group_calendar_history(text,text,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Reader removal preserves every existing rule, event and assignment.
      DROP FUNCTION hub.admin_training_school_group_calendar_history(text,text,integer);
      """);
}
