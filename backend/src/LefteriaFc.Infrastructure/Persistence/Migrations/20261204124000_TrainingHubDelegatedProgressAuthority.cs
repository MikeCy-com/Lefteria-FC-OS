using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204124000_TrainingHubDelegatedProgressAuthority")]
public sealed class TrainingHubDelegatedProgressAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN delegated_educational_progress_enabled boolean NOT NULL DEFAULT false;

      -- This is a scoped activity summary, NOT the learner's global badges.
      -- No role receives previous-site records or unscoped legacy evidence.
      CREATE FUNCTION hub.read_admin_scoped_training_progress(
        _digest text,_group text,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $scoped$
      DECLARE v_actor uuid;v_role text;v_primary text;v_member text;
        v_scope uuid;v_city uuid;v_site uuid;v_other_scope uuid;v_other_city uuid;v_other_site uuid;
        v_count integer:=0;v_selected boolean:=false;v_learner uuid;v_now timestamptz;
        v_assigned integer;v_lessons integer;v_units integer;v_practice integer;
      BEGIN
        IF _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128 OR _group ~ '[[:cntrl:]]'
          OR _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128 OR _player ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'training_scoped_progress_invalid' USING ERRCODE='22023'; END IF;
        SELECT actor_id,actor_role INTO STRICT v_actor,v_role
          FROM club.require_training_draft_actor(_digest,'lefteria_fc_academy',_group);
        IF v_role NOT IN ('manager','coach')
          THEN RAISE EXCEPTION 'training_scoped_progress_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.singleton AND d.enabled AND d.delegated_educational_progress_enabled
            AND d.approved_at<=clock_timestamp() AND a.is_active AND a.role='super_admin'
            AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_scoped_progress_disabled' USING ERRCODE='55000'; END IF;
        SELECT a.scope_id,a.city_id,a.location_id INTO STRICT v_scope,v_city,v_site
          FROM club.academy_group_location_assignments a
          JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
          JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
          JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
          JOIN club.football_operational_scopes s ON s.id=a.scope_id AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
          WHERE a.organization_id='lefteria_fc_academy' AND a.group_id=_group FOR SHARE OF a,g,c,l,s;
        SELECT p.primary_academy_group_id INTO STRICT v_primary FROM club.players p
          WHERE p.id=_player AND p.organization_id='lefteria_fc_academy' AND p.team_type='Academy'
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred FOR SHARE;
        PERFORM 1 FROM club.player_academy_groups WHERE organization_id='lefteria_fc_academy' AND player_id=_player FOR SHARE;
        FOR v_member IN SELECT group_id FROM (
          SELECT v_primary AS group_id WHERE v_primary IS NOT NULL
          UNION SELECT academy_group_id FROM club.player_academy_groups
            WHERE organization_id='lefteria_fc_academy' AND player_id=_player
        ) memberships ORDER BY group_id
        LOOP
          SELECT a.scope_id,a.city_id,a.location_id INTO STRICT v_other_scope,v_other_city,v_other_site
            FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id='lefteria_fc_academy' AND a.group_id=v_member FOR SHARE OF a,g,c,l,s;
          IF ROW(v_other_scope,v_other_city,v_other_site) IS DISTINCT FROM ROW(v_scope,v_city,v_site)
            THEN RAISE EXCEPTION 'training_scoped_progress_denied' USING ERRCODE='42501'; END IF;
          v_selected:=v_selected OR v_member=_group;
          v_count:=v_count+1;
          IF v_count>20 THEN RAISE EXCEPTION 'training_scoped_progress_denied' USING ERRCODE='42501'; END IF;
        END LOOP;
        IF NOT v_selected OR (v_role='coach' AND v_count<>1)
          THEN RAISE EXCEPTION 'training_scoped_progress_denied' USING ERRCODE='42501'; END IF;
        SELECT l.id INTO v_learner FROM hub.training_learners l JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
            AND l.academy_player_id=_player AND l.fan_identity_id IS NULL FOR SHARE OF l,e;
        v_now:=clock_timestamp();
        WITH scoped AS MATERIALIZED (
          SELECT u.id,u.unit_version_id,u.unit_number,u.released_at
          FROM hub.training_learner_units u
          WHERE u.learner_id=v_learner AND u.origin_recorded_at IS NOT NULL
            AND u.origin_scope_id=v_scope AND u.origin_city_id=v_city AND u.origin_location_id=v_site
            AND (v_role='manager' OR u.origin_group_id=_group)
            AND u.released_at<=v_now
        ), lesson AS (
          SELECT s.id,s.unit_version_id,s.unit_number,c.completed_at FROM scoped s
          JOIN hub.training_unit_lesson_completions c ON c.assignment_id=s.id AND c.unit_version_id=s.unit_version_id
          WHERE c.completed_at>=s.released_at AND c.completed_at<=v_now
        )
        SELECT (SELECT count(DISTINCT unit_number)::integer FROM scoped),
          (SELECT count(DISTINCT unit_number)::integer FROM lesson),
          (SELECT count(DISTINCT l.unit_number)::integer FROM lesson l JOIN hub.training_unit_assessments a
            ON a.assignment_id=l.id AND a.unit_version_id=l.unit_version_id
            WHERE a.submitted_at>=l.completed_at AND a.submitted_at<=v_now),
          (SELECT count(DISTINCT s.unit_number)::integer FROM scoped s
            JOIN hub.training_passing_runs r ON r.learner_id=v_learner AND r.assignment_id=s.id AND r.unit_version_id=s.unit_version_id
            JOIN hub.training_passing_results x ON x.run_id=r.id
            WHERE x.rule_version=1 AND x.opportunities>=1 AND x.completed_at>=r.issued_at AND x.completed_at<=v_now)
          INTO v_assigned,v_lessons,v_units,v_practice;
        PERFORM 1 FROM club.require_training_draft_actor(_digest,'lefteria_fc_academy',_group)
          WHERE actor_id=v_actor AND actor_role=v_role;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_scoped_progress_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('organization_id','lefteria_fc_academy','player_id',_player,'group_id',_group,
          'status','available','scope',CASE WHEN v_role='coach' THEN 'group' ELSE 'location' END,
          'released_units',v_assigned,'completed_lessons',v_lessons,'assessed_units',v_units,'practice_units',v_practice);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_scoped_progress_denied' USING ERRCODE='42501';
      END $scoped$;
      REVOKE ALL ON FUNCTION hub.read_admin_scoped_training_progress(text,text,text) FROM PUBLIC;
      -- Owner-only until a separately reviewed API and release control.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.read_admin_scoped_training_progress(text,text,text);
      ALTER TABLE hub.training_delivery_release DROP COLUMN delegated_educational_progress_enabled;
      """);
}
