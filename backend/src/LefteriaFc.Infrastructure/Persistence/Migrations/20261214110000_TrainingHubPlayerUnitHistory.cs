using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private, bounded history of recorded native Academy assignments.
/// Reading historical evidence never performs a learner operation.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214110000_TrainingHubPlayerUnitHistory")]
public sealed class TrainingHubPlayerUnitHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.read_admin_player_training_unit_history(
        _digest text,_owner text,_player text,_before_unit integer,_before_attempt integer
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $history$
      DECLARE v_result jsonb;v_valid boolean;v_role text;
      BEGIN
        IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
          OR _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _player<>btrim(_player) OR _player ~ '[[:cntrl:]]'
          OR ((_before_unit IS NULL)<>(_before_attempt IS NULL))
          OR (_before_unit IS NOT NULL AND (_before_unit NOT BETWEEN 1 AND 520 OR _before_attempt<0)) THEN
          RAISE EXCEPTION 'training_unit_history_invalid' USING ERRCODE='22023'; END IF;

        -- Reuse the installed private Player 360 authority in this transaction,
        -- including its canonical subject/geography, release and session locks.
        -- Do not use a learner reader that can release work or queue notices.
        BEGIN
          PERFORM hub.read_admin_player_training_progress(_digest,_owner,_player);
        EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
          RAISE EXCEPTION 'training_unit_history_denied' USING ERRCODE='42501';
        WHEN SQLSTATE '55000' THEN
          RAISE EXCEPTION 'training_unit_history_unavailable' USING ERRCODE='55000';
        END;

        BEGIN
          -- Global state, the exclusive bounded page, own evidence and every
          -- STABLE pinned clock share ONE post-authorization statement snapshot.
          -- An older cursor may be exhausted while native assignments exist.
          WITH moment AS MATERIALIZED (
            SELECT clock_timestamp() AS evaluated_at
          ), enrolled AS MATERIALIZED (
            SELECT l.id FROM hub.training_learners l
              JOIN hub.training_enrollments e ON e.learner_id=l.id
              WHERE l.organization_id=_owner AND l.kind='academy_player'
                AND l.academy_player_id=_player AND l.fan_identity_id IS NULL
          ), bounded AS MATERIALIZED (
            SELECT a.* FROM hub.training_learner_units a JOIN enrolled e ON e.id=a.learner_id
              WHERE _before_unit IS NULL OR (a.unit_number,a.attempt)<(_before_unit,_before_attempt)
              ORDER BY a.unit_number DESC,a.attempt DESC LIMIT 26
          ), page AS MATERIALIZED (
            SELECT a.*,row_number() OVER(ORDER BY a.unit_number DESC,a.attempt DESC) AS ordinal
              FROM bounded a
          ), evidence AS MATERIALIZED (
            SELECT a.*,c.completed_at,g.submitted_at,g.score,g.total FROM page a
              LEFT JOIN hub.training_unit_lesson_completions c
                ON c.assignment_id=a.id AND c.unit_version_id=a.unit_version_id
              LEFT JOIN hub.training_unit_assessments g
                ON g.assignment_id=a.id AND g.unit_version_id=a.unit_version_id
          ), validated AS MATERIALIZED (
            SELECT a.*,hub.training_school_assignment_clock(
              a.id,a.completed_at,a.submitted_at,m.evaluated_at) AS unit_clock
              FROM evidence a CROSS JOIN moment m
          )
          SELECT jsonb_build_object('organization_id',_owner,'player_id',_player,
            'evaluated_at',m.evaluated_at,
            'status',CASE WHEN NOT EXISTS(SELECT 1 FROM enrolled) THEN 'not_enrolled'
              WHEN NOT EXISTS(SELECT 1 FROM hub.training_learner_units a JOIN enrolled e ON e.id=a.learner_id)
                THEN 'not_assigned' ELSE 'recorded' END,
            'next_before',CASE WHEN EXISTS(SELECT 1 FROM page WHERE ordinal=26) THEN
              (SELECT jsonb_build_object('unit_number',unit_number,'attempt',attempt) FROM page WHERE ordinal=25)
              ELSE NULL END,
            'entries',coalesce((SELECT jsonb_agg(jsonb_build_object(
              'unit_number',unit_number,'attempt',attempt,'released_at',released_at,
              'lesson_completed',completed_at IS NOT NULL,
              'assessment',CASE WHEN submitted_at IS NULL THEN NULL
                ELSE jsonb_build_object('score',score,'total',total) END)
              ORDER BY unit_number DESC,attempt DESC) FROM validated WHERE ordinal<=25),'[]'::jsonb)),
            (SELECT coalesce(bool_and(
              -- The final result CONSUMES every selected clock, including the
              -- lookahead. An unused STABLE expression could be optimized away.
              -- Never filter a corrupt record out of an otherwise valid page.
              unit_clock IS NOT NULL AND jsonb_typeof(unit_clock)='object'
              AND unit_clock ?& ARRAY['practice_at','quiz_at','next_at','quiz_ready','next_ready']
              AND jsonb_typeof(unit_clock->'practice_at')='string'
              AND jsonb_typeof(unit_clock->'quiz_at')='string'
              AND jsonb_typeof(unit_clock->'next_at')='string'
              AND (submitted_at IS NULL OR (completed_at IS NOT NULL
                AND score BETWEEN 0 AND 20 AND total BETWEEN 3 AND 20 AND score<=total))
            ),true) FROM validated)
            INTO STRICT v_result,v_valid FROM moment m;
          IF v_valid IS DISTINCT FROM true THEN
            RAISE EXCEPTION 'training_unit_history_unavailable' USING ERRCODE='55000'; END IF;
        EXCEPTION WHEN data_exception OR no_data_found OR too_many_rows THEN
          -- Stored timestamp/pin corruption is unavailable evidence, never
          -- invalid caller selection or a partially returned private history.
          RAISE EXCEPTION 'training_unit_history_unavailable' USING ERRCODE='55000';
        END;

        -- SHARE locks do not prevent elapsed session expiry during this read.
        SELECT account_role INTO STRICT v_role FROM club.authorize_admin_football(_digest,_owner);
        IF v_role IS DISTINCT FROM 'super_admin' THEN
          RAISE EXCEPTION 'training_unit_history_denied' USING ERRCODE='42501'; END IF;
        RETURN v_result;
      EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_unit_history_denied' USING ERRCODE='42501';
      END $history$;
      REVOKE ALL ON FUNCTION hub.read_admin_player_training_unit_history(text,text,text,integer,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Only the reader is removed; every recorded assignment and result stays.
      DROP FUNCTION hub.read_admin_player_training_unit_history(text,text,text,integer,integer);
      """);
}
