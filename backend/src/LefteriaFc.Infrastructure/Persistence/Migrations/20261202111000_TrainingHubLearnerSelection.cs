using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202111000_TrainingHubLearnerSelection")]
public sealed class TrainingHubLearnerSelection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Exact selection rather than an unrestricted directory. Subsequent
      -- review operations independently recheck their own authority.
      CREATE FUNCTION hub.admin_select_training_learner(
        _digest text,_role text,_lookup_kind text,_lookup text
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $select$
      DECLARE v_identity uuid;v_phone text;v_player text;v_fan uuid;
        v_name text;v_policy integer;v_fan_enabled boolean;
        v_owner constant text:='lefteria_fc_academy';
        v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
      BEGIN
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available'
        THEN RAISE EXCEPTION 'training_review_disabled' USING ERRCODE='55000'; END IF;
        IF _role IS NULL OR _role NOT IN ('player','fan') OR _lookup IS NULL
          OR _lookup_kind IS NULL OR _lookup_kind NOT IN ('roster','phone')
          OR (_lookup_kind='roster' AND (_role<>'player' OR length(_lookup) NOT BETWEEN 1 AND 128
            OR _lookup<>btrim(_lookup) OR _lookup ~ '[[:cntrl:]]'))
          OR (_lookup_kind='phone' AND _lookup !~ '^[1-9][0-9]{7,14}$')
        THEN RAISE EXCEPTION 'training_lookup_invalid' USING ERRCODE='22023'; END IF;
        BEGIN
          IF _lookup_kind='roster' THEN
            SELECT DISTINCT i.id,i.normalized_phone INTO STRICT v_identity,v_phone
              FROM club.players p
              JOIN identity.mobile_record_links l ON l.collection='players'
                AND l.kind='player_own' AND l.role='player' AND l.record_id=p.id
              JOIN identity.mobile_identities i ON i.id=l.identity_id
                AND i.role='player' AND i.is_active AND i.normalized_phone=l.normalized_phone
              JOIN identity.canonical_contact_bindings b ON b.collection=l.collection
                AND b.kind=l.kind AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
              WHERE p.id=_lookup AND p.organization_id=v_owner AND p.team_type='Academy'
                AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred;
          ELSE
            SELECT i.id,i.normalized_phone INTO STRICT v_identity,v_phone
              FROM identity.mobile_identities i
              WHERE i.normalized_phone=_lookup AND i.role=_role AND i.is_active FOR SHARE;
          END IF;
          SELECT c.academy_player_id,c.fan_identity_id INTO STRICT v_player,v_fan
            FROM hub.resolve_training_learner_candidate(v_identity,v_phone,_role,
              clock_timestamp()+interval '1 minute',v_owner) c;
          IF _lookup_kind='roster' AND v_player IS DISTINCT FROM _lookup
            THEN RAISE EXCEPTION 'training_lookup_denied' USING ERRCODE='42501'; END IF;
          IF _role='player' THEN
            SELECT p.name INTO STRICT v_name FROM club.players p
              WHERE p.id=v_player AND p.organization_id=v_owner FOR SHARE;
          ELSE
            SELECT i.display_name INTO STRICT v_name FROM identity.mobile_identities i
              WHERE i.id=v_fan AND i.role='fan' AND i.is_active FOR SHARE;
          END IF;
        EXCEPTION WHEN no_data_found OR too_many_rows OR insufficient_privilege THEN
          RETURN jsonb_build_object('status','not_found');
        END;
        SELECT p.version,p.fan_enrollment_enabled INTO v_policy,v_fan_enabled
          FROM hub.training_age_policies p
          JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE p.enabled AND v_today BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=p.version)=13
          FOR SHARE OF p,a,g;
        RETURN jsonb_build_object('status','selected','identity_id',v_identity,'role',_role,
          'academy_player_id',v_player,'display_name',v_name,
          'current_policy_version',v_policy,'fan_policy_enabled',coalesce(v_fan_enabled,false));
      END $select$;
      REVOKE ALL ON FUNCTION hub.admin_select_training_learner(text,text,text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.admin_select_training_learner(text,text,text,text);
      """);
}
