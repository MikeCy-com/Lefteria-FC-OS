using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204125000_TrainingHubStaffReleaseGovernance")]
public sealed class TrainingHubStaffReleaseGovernance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release
        ADD COLUMN delegated_progress_revision integer NOT NULL DEFAULT 0 CHECK(delegated_progress_revision>=0);
      CREATE TABLE hub.training_staff_release_events(
        revision integer PRIMARY KEY CHECK(revision>0),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approval_reference uuid NOT NULL UNIQUE,
        previous_enabled boolean NOT NULL,
        enabled boolean NOT NULL,
        decided_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK(previous_enabled<>enabled)
      );
      ALTER TABLE hub.training_staff_release_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_staff_release_events FROM PUBLIC;
      CREATE TRIGGER training_staff_release_events_immutable BEFORE UPDATE OR DELETE
        ON hub.training_staff_release_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_staff_release(
        _digest text,_operation text,_expected integer,_enabled boolean,_approval uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $staff_release$
      DECLARE v_actor uuid;v_role text;v_release hub.training_delivery_release%ROWTYPE;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'training_staff_release_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','update')
          OR (_operation='read' AND (_expected IS NOT NULL OR _enabled IS NOT NULL OR _approval IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation='update' AND (_expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483645
              OR _enabled IS NULL OR _approval IS NULL OR _approval='00000000-0000-0000-0000-000000000000'
              OR _attested IS DISTINCT FROM true))
          THEN RAISE EXCEPTION 'training_staff_release_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='update' THEN
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        ELSE
          SELECT * INTO v_release FROM hub.training_delivery_release WHERE singleton FOR SHARE;
        END IF;
        IF NOT FOUND THEN
          IF _operation='update' THEN RAISE EXCEPTION 'training_staff_release_unavailable' USING ERRCODE='55000'; END IF;
          RETURN jsonb_build_object('status','unavailable','revision',0,'enabled',false);
        END IF;
        IF _operation='update' THEN
          IF v_release.delegated_progress_revision<>_expected
            THEN RAISE EXCEPTION 'training_staff_release_stale' USING ERRCODE='40001'; END IF;
          IF v_release.delegated_educational_progress_enabled=_enabled
            THEN RAISE EXCEPTION 'training_staff_release_unchanged' USING ERRCODE='22023'; END IF;
          -- Human attestation is not external verification of a policy.
          -- Raising requires the existing safeguarding and delivery reviews;
          -- lowering remains possible even after either review is withdrawn.
          IF _enabled THEN
            IF NOT v_release.enabled OR v_release.approved_at>clock_timestamp()
              THEN RAISE EXCEPTION 'training_staff_release_unavailable' USING ERRCODE='55000'; END IF;
            PERFORM 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
              ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
              WHERE a.id=v_release.approved_by AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF a,g;
            IF NOT FOUND OR hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
                IS DISTINCT FROM 'available'
              THEN RAISE EXCEPTION 'training_staff_release_unavailable' USING ERRCODE='55000'; END IF;
          END IF;
          INSERT INTO hub.training_staff_release_events(revision,actor_id,approval_reference,previous_enabled,enabled)
            VALUES(_expected+1,v_actor,_approval,v_release.delegated_educational_progress_enabled,_enabled);
          UPDATE hub.training_delivery_release SET delegated_progress_revision=_expected+1,
            delegated_educational_progress_enabled=_enabled WHERE singleton RETURNING * INTO v_release;
        END IF;
        RETURN jsonb_build_object('status','available','revision',v_release.delegated_progress_revision,
          'enabled',v_release.delegated_educational_progress_enabled);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_staff_release_denied' USING ERRCODE='42501';
      END $staff_release$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean) FROM PUBLIC;
      CREATE OR REPLACE FUNCTION hub.read_admin_scoped_training_progress(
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
        -- Recheck the live safeguarding authority and the exact latest
        -- audited decision on every staff read, not only on activation.
        PERFORM 1 FROM hub.training_review_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND OR NOT EXISTS(
          SELECT 1 FROM hub.training_delivery_release d JOIN hub.training_staff_release_events e
            ON e.revision=d.delegated_progress_revision WHERE d.singleton AND e.enabled)
          THEN RAISE EXCEPTION 'training_scoped_progress_disabled' USING ERRCODE='55000'; END IF;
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
      -- No direct runtime grants to the private ledger.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_staff_release_events)
          THEN RAISE EXCEPTION 'training_staff_release_history_requires_forward_recovery'; END IF;
      END $protect$;
      CREATE OR REPLACE FUNCTION hub.read_admin_scoped_training_progress(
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
      DROP FUNCTION hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean);
      DROP TABLE hub.training_staff_release_events;
      ALTER TABLE hub.training_delivery_release DROP COLUMN delegated_progress_revision;
      """);
}
