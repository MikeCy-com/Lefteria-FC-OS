using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204119000_TrainingHubGuardianEarnedBadges")]
public sealed class TrainingHubGuardianEarnedBadges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- The same authority protects both discovery and export. The guardian
      -- receives only earned codes, never scores, progress or learner IDs.
      CREATE FUNCTION hub.training_guardian_earned_badges(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $earned$
      DECLARE v_consent jsonb;v_learner uuid;v_awards jsonb;v_primary text;v_group text;v_count integer:=0;v_codes jsonb;
      BEGIN
        -- The consent operation checks the tracked Parent session, exact
        -- original OTP claim, current verified proof and latest opt-in.
        -- Its transaction lock serializes withdrawal with authorization.
        v_consent:=hub.training_guardian_share_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,'read',NULL,NULL);
        IF v_consent->>'status' IS DISTINCT FROM 'granted'
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.guardian_educational_sharing_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_share_disabled' USING ERRCODE='55000'; END IF;

        -- The current Academy player and every group must remain active
        -- in the canonical territory. Do not impersonate a Player session.
        SELECT p.primary_academy_group_id INTO STRICT v_primary FROM club.players p
          WHERE p.id=_player AND p.organization_id='lefteria_fc_academy'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred FOR SHARE;
        PERFORM 1 FROM club.player_academy_groups m
          WHERE m.organization_id='lefteria_fc_academy' AND m.player_id=_player FOR SHARE;
        FOR v_group IN
          SELECT m.member_group FROM (
            SELECT v_primary AS member_group WHERE v_primary IS NOT NULL
            UNION SELECT a.academy_group_id::text FROM club.player_academy_groups a
              WHERE a.organization_id='lefteria_fc_academy' AND a.player_id=_player
          ) m ORDER BY m.member_group
        LOOP
          PERFORM 1 FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id
              AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id='lefteria_fc_academy' AND a.group_id=v_group FOR SHARE OF a,g,c,l,s;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count=0 THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        SELECT l.id INTO STRICT v_learner FROM hub.training_learners l
          JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
            AND l.academy_player_id=_player AND l.fan_identity_id IS NULL FOR SHARE OF l,e;
        v_awards:=hub.training_educational_achievement_evidence(v_learner,clock_timestamp());
        v_consent:=hub.training_guardian_share_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,'read',NULL,NULL);
        IF v_consent->>'status' IS DISTINCT FROM 'granted' OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        SELECT coalesce(jsonb_agg(i.item->>'code' ORDER BY i.sequence),'[]'::jsonb)
          INTO v_codes FROM jsonb_array_elements(v_awards->'items') WITH ORDINALITY AS i(item,sequence)
          WHERE i.item->'earned'='true'::jsonb;
        RETURN jsonb_build_object('status','available','catalog_version',1,'earned',v_codes);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501';
      END $earned$;
      REVOKE ALL ON FUNCTION hub.training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION hub.authorize_training_guardian_educational_share(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text,_code text,_format text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $share$
      DECLARE v_earned jsonb;
      BEGIN
        v_earned:=hub.training_guardian_earned_badges(_sid,_generation,_identity,_phone,_role,_expires,_player);
        IF _code IS NULL OR _code NOT IN ('first_lesson','first_assessment','learning_consistency',
            'football_scholar','first_football_iq','football_iq_explorer','football_iq_scholar')
          OR _format IS NULL OR _format NOT IN ('story','square')
          THEN RAISE EXCEPTION 'training_guardian_share_invalid' USING ERRCODE='22023'; END IF;
        IF NOT (v_earned->'earned' ? _code) OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','authorized','catalog_version',1,'code',_code,'format',_format);
      END $share$;

      CREATE FUNCTION hub.mobile_training_guardian_earned_badges(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_player text
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $mobile$
        SELECT hub.training_guardian_earned_badges(_sid,_generation,_identity,_phone,_role,_expires,_player)
      $mobile$;
      REVOKE ALL ON FUNCTION hub.mobile_training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text);
      CREATE OR REPLACE FUNCTION hub.authorize_training_guardian_educational_share(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_player text,_code text,_format text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $share$
      DECLARE v_consent jsonb;v_learner uuid;v_awards jsonb;v_primary text;v_group text;v_count integer:=0;
      BEGIN
        -- The consent operation checks the tracked Parent session, exact
        -- original OTP claim, current verified proof and latest opt-in.
        -- Its transaction lock serializes withdrawal with authorization.
        v_consent:=hub.training_guardian_share_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,'read',NULL,NULL);
        IF v_consent->>'status' IS DISTINCT FROM 'granted'
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        IF _code IS NULL OR _code NOT IN ('first_lesson','first_assessment','learning_consistency',
            'football_scholar','first_football_iq','football_iq_explorer','football_iq_scholar')
          OR _format IS NULL OR _format NOT IN ('story','square')
          THEN RAISE EXCEPTION 'training_guardian_share_invalid' USING ERRCODE='22023'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.guardian_educational_sharing_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_share_disabled' USING ERRCODE='55000'; END IF;

        -- The current Academy player and every group must remain active
        -- in the canonical territory. Do not impersonate a Player session.
        SELECT p.primary_academy_group_id INTO STRICT v_primary FROM club.players p
          WHERE p.id=_player AND p.organization_id='lefteria_fc_academy'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred FOR SHARE;
        PERFORM 1 FROM club.player_academy_groups m
          WHERE m.organization_id='lefteria_fc_academy' AND m.player_id=_player FOR SHARE;
        FOR v_group IN
          SELECT m.member_group FROM (
            SELECT v_primary AS member_group WHERE v_primary IS NOT NULL
            UNION SELECT a.academy_group_id::text FROM club.player_academy_groups a
              WHERE a.organization_id='lefteria_fc_academy' AND a.player_id=_player
          ) m ORDER BY m.member_group
        LOOP
          PERFORM 1 FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id
              AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id='lefteria_fc_academy' AND a.group_id=v_group FOR SHARE OF a,g,c,l,s;
          IF NOT FOUND THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count=0 THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        SELECT l.id INTO STRICT v_learner FROM hub.training_learners l
          JOIN hub.training_enrollments e ON e.learner_id=l.id
          WHERE l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
            AND l.academy_player_id=_player AND l.fan_identity_id IS NULL FOR SHARE OF l,e;
        v_awards:=hub.training_educational_achievement_evidence(v_learner,clock_timestamp());
        IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_awards->'items') i
          WHERE i->>'code'=_code AND i->'earned'='true'::jsonb)
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        v_consent:=hub.training_guardian_share_consent(_sid,_generation,_identity,_phone,_role,_expires,
          _player,'read',NULL,NULL);
        IF v_consent->>'status' IS DISTINCT FROM 'granted' OR _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','authorized','catalog_version',1,'code',_code,'format',_format);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_guardian_share_denied' USING ERRCODE='42501';
      END $share$;
      DROP FUNCTION hub.training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text);
      """);
}
