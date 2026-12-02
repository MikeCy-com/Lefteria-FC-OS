using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202060000_TrainingHubReviewedAgePolicy")]
public sealed class TrainingHubReviewedAgePolicy : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- No policy is seeded. The owner must approve actual season boundaries
      -- and mapping before a learner may be classified. No runtime write grant.
      CREATE TABLE hub.training_age_policies (
        version integer PRIMARY KEY CHECK(version>0),
        season_start date NOT NULL,
        season_end date NOT NULL,
        age_reference_date date NOT NULL,
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        enabled boolean NOT NULL DEFAULT false,
        CHECK(season_end>season_start AND season_end-season_start<=366),
        CHECK(age_reference_date BETWEEN season_start AND season_end)
      );
      CREATE UNIQUE INDEX training_one_enabled_age_policy
        ON hub.training_age_policies(enabled) WHERE enabled;
      CREATE TABLE hub.training_age_policy_bands (
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        age_years integer NOT NULL CHECK(age_years BETWEEN 6 AND 18),
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        PRIMARY KEY(policy_version,age_years)
      );
      ALTER TABLE hub.training_age_policies ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_age_policy_bands ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_age_policies,hub.training_age_policy_bands FROM PUBLIC;

      CREATE FUNCTION hub.resolve_training_academy_classification(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,
        _expires timestamptz,_owner text
      ) RETURNS TABLE(player_id text,policy_version integer,age_band text,verified_position text)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $classify$
      DECLARE v_player text;v_birth date;v_override date;v_registered date;
        v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_policy integer;v_reference date;v_age integer;v_band text;v_position text;
      BEGIN
        -- All canonical groups and locations must remain eligible, even
        -- when this operation requires only age/position and not a roster list.
        SELECT DISTINCT a.player_id INTO STRICT v_player
          FROM hub.resolve_training_academy_scopes(_sid,_generation,_identity,
            _phone,_role,_expires,_owner) a;
        SELECT p.version,p.age_reference_date INTO STRICT v_policy,v_reference
          FROM hub.training_age_policies p
          JOIN identity.admin_accounts reviewer ON reviewer.id=p.reviewed_by
          JOIN identity.admin_organization_grants grant_row
            ON grant_row.admin_account_id=reviewer.id AND grant_row.organization_id=_owner
          WHERE p.enabled AND v_today BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp()
            AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending
          FOR SHARE OF p,reviewer,grant_row;
        -- A partially configured policy must not classify even a matching age.
        PERFORM 1 FROM hub.training_age_policy_bands b
          WHERE b.policy_version=v_policy FOR SHARE;
        IF (SELECT count(*) FROM hub.training_age_policy_bands b
            WHERE b.policy_version=v_policy)<>13 THEN
          RAISE EXCEPTION 'training_classification_denied' USING ERRCODE='42501';
        END IF;

        -- The existing private profile correction overrides the original
        -- approved registration. Never infer age from a group name, phone,
        -- fan birthday, public roster, or an unapproved application.
        SELECT a.birth_date_override INTO v_override
          FROM club.academy_player_private_profiles a
          WHERE a.player_id=v_player AND a.organization_id=_owner FOR SHARE;
        IF v_override IS NULL THEN
          BEGIN
            SELECT i.applicant_birth_date INTO STRICT v_registered
              FROM academy_intake.registration_placements p
              JOIN academy_intake.registrations i ON i.id=p.registration_id
                AND i.organization_id=p.organization_id
                AND i.onboarded_player_id=p.player_id AND i.status='approved'
              WHERE p.player_id=v_player AND p.organization_id=_owner
              FOR SHARE OF p,i;
          EXCEPTION WHEN no_data_found THEN v_registered:=NULL;
          END;
        END IF;
        v_birth:=coalesce(v_override,v_registered);
        IF v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_today
          OR extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 18
          OR v_birth>v_reference
        THEN RAISE EXCEPTION 'training_classification_denied' USING ERRCODE='42501'; END IF;
        v_age:=extract(year FROM age(v_reference,v_birth))::integer;
        SELECT b.age_band INTO STRICT v_band
          FROM hub.training_age_policy_bands b
          WHERE b.policy_version=v_policy AND b.age_years=v_age;
        -- Reuse the existing coach/editor-verified learning position.
        -- Lock the specialization against concurrent withdrawal.
        PERFORM 1 FROM hub.player_learning_specializations s
          WHERE s.organization_id=_owner AND s.player_id=v_player FOR SHARE;
        v_position:=hub.assert_current_quiz_player(_identity,_phone,_role,_expires,_owner);
        RETURN QUERY SELECT v_player,v_policy,v_band,v_position;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_classification_denied' USING ERRCODE='42501';
      END $classify$;
      REVOKE ALL ON FUNCTION hub.resolve_training_academy_classification(
        uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;
      -- Fan age onboarding deliberately remains unavailable until its
      -- guardian/adult policy is approved. No exact fan DOB is copied.
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_age_policies)
          THEN RAISE EXCEPTION 'training_age_policy_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.resolve_training_academy_classification(uuid,bigint,uuid,text,text,timestamptz,text);
      DROP TABLE hub.training_age_policy_bands;
      DROP TABLE hub.training_age_policies;
      """);
}
