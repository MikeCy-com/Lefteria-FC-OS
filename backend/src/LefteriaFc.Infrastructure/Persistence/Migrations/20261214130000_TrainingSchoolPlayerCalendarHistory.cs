using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bounded, read-only evidence for one canonical Academy player's
/// personal calendar. No enrollment, delivery or decision-writing changes.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214130000_TrainingSchoolPlayerCalendarHistory")]
public sealed class TrainingSchoolPlayerCalendarHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.admin_training_school_player_calendar_history(
        _digest text,_player text,_before integer
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $history$
      DECLARE v_actor uuid;v_role text;v_initial jsonb:=jsonb_build_object('mode','normal','not_before',NULL);
        v_result jsonb;v_invalid boolean;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin' THEN
          RAISE EXCEPTION 'training_school_player_history_denied' USING ERRCODE='42501'; END IF;
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _player<>btrim(_player) OR _player ~ '[[:cntrl:]]'
          OR (_before IS NOT NULL AND _before NOT BETWEEN 1 AND 2147483646) THEN
          RAISE EXCEPTION 'training_school_player_history_invalid' USING ERRCODE='22023'; END IF;
        -- Reuse exact active-player authority and its compatible SHARE lock,
        -- never the private profile payload or a learner/progress/release gate.
        -- Super Admin may inspect an unassigned player or inactive geography.
        PERFORM 1 FROM club.authorize_academy_private_profile(_digest,_player,false) a
          WHERE a.actor_id=v_actor;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'training_school_player_history_denied' USING ERRCODE='42501'; END IF;

        -- Sparse head, latest evidence, bounded page and true predecessors
        -- share one post-authority statement snapshot. A concurrent first
        -- save or update cannot produce mixed old/new evidence. No delivery
        -- advisory lock is needed for this read. Keep every indexed event
        -- lookup scoped to both the canonical organization and player.
        WITH current_rule AS MATERIALIZED (
          SELECT revision,reason,changed_at,
              jsonb_build_object('mode',mode,'not_before',not_before) AS rule_values
            FROM hub.training_school_player_calendar
            WHERE organization_id='lefteria_fc_academy' AND player_id=_player
        ), rule AS MATERIALIZED (
          SELECT r.revision IS NOT NULL AS has_rule,coalesce(r.revision,0) AS revision,
            r.reason,r.changed_at,r.rule_values,
            least(coalesce(r.revision,0),coalesce(_before-1,r.revision,0)) AS upper_revision
          FROM (SELECT 1) singleton LEFT JOIN current_rule r ON true
        ), events AS NOT MATERIALIZED (
          SELECT revision,recorded_at,reason,
              jsonb_build_object('mode',mode,'not_before',not_before) AS rule_values
            FROM hub.training_school_player_calendar_events
            WHERE organization_id='lefteria_fc_academy' AND player_id=_player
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
            'player_id',_player,'latest_revision',r.revision,'initial_values',v_initial,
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
        IF NOT FOUND OR v_invalid IS DISTINCT FROM false THEN
          RAISE EXCEPTION 'training_school_player_history_unavailable' USING ERRCODE='55000'; END IF;
        -- Row locks protect authority changes, but elapsed session expiry
        -- still requires a current check after any wait and projection work.
        PERFORM 1 FROM club.authorize_admin_football(_digest,'lefteria_fc_academy') a
          WHERE a.actor_id=v_actor AND a.account_role='super_admin';
        IF NOT FOUND THEN
          RAISE EXCEPTION 'training_school_player_history_denied' USING ERRCODE='42501'; END IF;
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_school_player_history_denied' USING ERRCODE='42501';
      END $history$;
      REVOKE ALL ON FUNCTION hub.admin_training_school_player_calendar_history(text,text,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Removing the reader preserves every decision, audit and learning row.
      DROP FUNCTION hub.admin_training_school_player_calendar_history(text,text,integer);
      """);
}
