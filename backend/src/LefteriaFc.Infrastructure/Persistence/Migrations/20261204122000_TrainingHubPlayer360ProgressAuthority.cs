using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204122000_TrainingHubPlayer360ProgressAuthority")]
public sealed class TrainingHubPlayer360ProgressAuthority : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Private Player 360 education summary. Only current Academy Super Admin
      -- authority may inspect the selected Academy roster player. Delegated
      -- managers/coaches need a separate approved scope/history policy.
      CREATE FUNCTION hub.read_admin_player_training_progress(
        _digest text,_owner text,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $progress$
      DECLARE v_actor uuid;v_role text;v_primary text;v_group text;
        v_count integer:=0;v_learner uuid;v_awards jsonb;
      BEGIN
        IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
          OR _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128
          OR _player ~ '[[:cntrl:]]'
          THEN RAISE EXCEPTION 'training_progress_invalid_scope' USING ERRCODE='22023'; END IF;
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'training_progress_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release d
          JOIN identity.admin_accounts a ON a.id=d.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE d.singleton AND d.enabled AND d.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF d,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_progress_disabled' USING ERRCODE='55000'; END IF;
        SELECT p.primary_academy_group_id INTO STRICT v_primary FROM club.players p
          WHERE p.id=_player AND p.organization_id=_owner
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred FOR SHARE;
        PERFORM 1 FROM club.player_academy_groups m
          WHERE m.organization_id=_owner AND m.player_id=_player FOR SHARE;
        FOR v_group IN
          SELECT m.member_group FROM (
            SELECT v_primary AS member_group WHERE v_primary IS NOT NULL
            UNION SELECT a.academy_group_id::text FROM club.player_academy_groups a
              WHERE a.organization_id=_owner AND a.player_id=_player
          ) m ORDER BY m.member_group
        LOOP
          PERFORM 1 FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id
              AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id=_owner AND a.group_id=v_group FOR SHARE OF a,g,c,l,s;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_progress_denied' USING ERRCODE='42501'; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count=0 OR v_count>20
          THEN RAISE EXCEPTION 'training_progress_denied' USING ERRCODE='42501'; END IF;
        SELECT l.id INTO v_learner FROM hub.training_learners l
          JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.organization_id=_owner AND l.kind='academy_player'
            AND l.academy_player_id=_player AND l.fan_identity_id IS NULL FOR SHARE OF l,e;
        IF NOT FOUND THEN
          RETURN jsonb_build_object('organization_id',_owner,'player_id',_player,
            'status','not_enrolled','catalog_version',1,'items','[]'::jsonb);
        END IF;
        v_awards:=hub.training_educational_achievement_evidence(v_learner,clock_timestamp());
        -- No learner IDs, scores, attempts, answers, exact timestamps,
        -- guardian details or changes to club trophies/evaluations.
        PERFORM 1 FROM club.authorize_admin_football(_digest,_owner)
          WHERE actor_id=v_actor AND account_role='super_admin';
        IF NOT FOUND THEN RAISE EXCEPTION 'training_progress_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('organization_id',_owner,'player_id',_player,
          'status','available','catalog_version',1,'items',v_awards->'items');
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_progress_denied' USING ERRCODE='42501';
      END $progress$;
      REVOKE ALL ON FUNCTION hub.read_admin_player_training_progress(text,text,text) FROM PUBLIC;
      -- No runtime EXECUTE until a reviewed private endpoint is added.
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.read_admin_player_training_progress(text,text,text);
      """);
}
