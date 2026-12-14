using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private, read-only timing evidence for the latest recorded native
/// Academy unit. This is not a learner eligibility or delivery operation.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261214100000_TrainingHubPlayerUnitTiming")]
public sealed class TrainingHubPlayerUnitTiming : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.read_admin_player_training_unit_timing(
        _digest text,_owner text,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp SET timezone='UTC' AS $timing$
      DECLARE v_result jsonb;v_role text;
      BEGIN
        IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
          OR _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _player<>btrim(_player) OR _player ~ '[[:cntrl:]]' THEN
          RAISE EXCEPTION 'training_unit_timing_invalid' USING ERRCODE='22023'; END IF;

        -- Reuse the installed Player 360 SA authority in this transaction.
        -- Its read-only projection retains session/actor/grant, release,
        -- canonical player, complete membership/geography and enrollment
        -- SHARE locks. Do not copy or widen that authority, impersonate the
        -- learner, or invoke a learner read that can queue notices.
        BEGIN
          PERFORM hub.read_admin_player_training_progress(_digest,_owner,_player);
        EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
          RAISE EXCEPTION 'training_unit_timing_denied' USING ERRCODE='42501';
        WHEN SQLSTATE '55000' THEN
          RAISE EXCEPTION 'training_unit_timing_unavailable' USING ERRCODE='55000';
        END;

        -- One post-authorization statement snapshot contains the native
        -- enrollment, latest unit/attempt, its OWN completion/assessment and
        -- both immutable pin families. The STABLE clock shares this snapshot.
        -- Never read today's settings/band or take a delivery advisory lock.
        BEGIN
          WITH moment AS MATERIALIZED (
            SELECT clock_timestamp() AS evaluated_at
          ), enrolled AS MATERIALIZED (
            SELECT l.id FROM hub.training_learners l
              JOIN hub.training_enrollments e ON e.learner_id=l.id
              WHERE l.organization_id=_owner AND l.kind='academy_player'
                AND l.academy_player_id=_player AND l.fan_identity_id IS NULL
          ), latest AS MATERIALIZED (
            SELECT a.* FROM hub.training_learner_units a JOIN enrolled e ON e.id=a.learner_id
              ORDER BY a.unit_number DESC,a.attempt DESC LIMIT 1
          ), evidence AS MATERIALIZED (
            SELECT a.*,c.completed_at,g.submitted_at FROM latest a
              LEFT JOIN hub.training_unit_lesson_completions c
                ON c.assignment_id=a.id AND c.unit_version_id=a.unit_version_id
              LEFT JOIN hub.training_unit_assessments g
                ON g.assignment_id=a.id AND g.unit_version_id=a.unit_version_id
          ), snapshot AS MATERIALIZED (
            SELECT m.evaluated_at,l.id AS enrolled_id,a.*,
              CASE WHEN a.id IS NOT NULL THEN hub.training_school_assignment_clock(
                a.id,a.completed_at,a.submitted_at,m.evaluated_at) END AS unit_clock
              FROM moment m LEFT JOIN enrolled l ON true LEFT JOIN evidence a ON true
          )
          SELECT jsonb_build_object('organization_id',_owner,'player_id',_player,
            'evaluated_at',evaluated_at,
            'status',CASE WHEN enrolled_id IS NULL THEN 'not_enrolled'
              WHEN id IS NULL THEN 'not_assigned' ELSE 'recorded' END,
            'unit',CASE WHEN id IS NULL THEN NULL ELSE jsonb_build_object(
              'unit_number',unit_number,'released_at',released_at,
              'lesson_completed',completed_at IS NOT NULL,'assessment_completed',submitted_at IS NOT NULL,
              'practice_at',unit_clock->'practice_at','quiz_at',unit_clock->'quiz_at','next_at',unit_clock->'next_at',
              'cadence',jsonb_build_object('next_hours',school_next_hours,'practice_hours',school_practice_hours,
                'band',school_cadence_band,'all_revision',school_cadence_all_revision,'band_revision',school_cadence_band_revision),
              'assessment',jsonb_build_object('quiz_hours',school_assessment_hours,
                'band',school_assessment_band,'all_revision',school_assessment_all_revision,'band_revision',school_assessment_band_revision)
            ) END) INTO STRICT v_result FROM snapshot;
        EXCEPTION WHEN invalid_parameter_value OR no_data_found OR too_many_rows THEN
          -- Bad stored timestamps are unavailable evidence, never a caller
          -- input error or a partially returned private unit.
          RAISE EXCEPTION 'training_unit_timing_unavailable' USING ERRCODE='55000';
        END;

        -- Row locks cannot prevent a session expiring during this read.
        SELECT account_role INTO STRICT v_role FROM club.authorize_admin_football(_digest,_owner);
        IF v_role IS DISTINCT FROM 'super_admin' THEN
          RAISE EXCEPTION 'training_unit_timing_denied' USING ERRCODE='42501'; END IF;
        RETURN v_result;
      EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_unit_timing_denied' USING ERRCODE='42501';
      END $timing$;
      REVOKE ALL ON FUNCTION hub.read_admin_player_training_unit_timing(text,text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Removing the reader preserves every assignment, pin and decision.
      DROP FUNCTION hub.read_admin_player_training_unit_timing(text,text,text);
      """);
}
