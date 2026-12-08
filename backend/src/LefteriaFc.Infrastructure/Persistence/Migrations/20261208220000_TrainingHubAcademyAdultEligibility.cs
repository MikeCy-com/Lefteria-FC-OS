using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208220000_TrainingHubAcademyAdultEligibility")]
public sealed class TrainingHubAcademyAdultEligibility : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Owner-only age assertion for future private adult delivery. It is
      -- independent of youth enrollment, season, bands and specialization.
      CREATE FUNCTION hub.assert_training_academy_adult(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $adult$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_player text;v_override date;v_registered date;v_birth date;
        v_now timestamptz;v_today date;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _expires IS NULL OR NOT isfinite(_expires) THEN
          RAISE EXCEPTION 'training_academy_adult_denied' USING ERRCODE='42501';
        END IF;
        SELECT DISTINCT s.player_id INTO STRICT v_player
          FROM hub.resolve_training_academy_scopes(_sid,_generation,_identity,
            _phone,_role,_expires,v_owner) s;

        SELECT p.birth_date_override INTO v_override
          FROM club.academy_player_private_profiles p
          WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        IF v_override IS NULL THEN
          BEGIN
            SELECT r.applicant_birth_date INTO STRICT v_registered
              FROM academy_intake.registration_placements p
              JOIN academy_intake.registrations r ON r.id=p.registration_id
                AND r.organization_id=p.organization_id
                AND r.onboarded_player_id=p.player_id AND r.status='approved'
              WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE OF p,r;
          EXCEPTION WHEN no_data_found THEN
            v_registered:=NULL;
          END;

          -- Recheck correction precedence after locking placement. This
          -- does not serialize a first profile insert into an absent row;
          -- a future outward read requires separate concurrency proof.
          SELECT p.birth_date_override INTO v_override
            FROM club.academy_player_private_profiles p
            WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        END IF;
        v_birth:=coalesce(v_override,v_registered);
        v_now:=clock_timestamp();
        v_today:=(v_now AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR v_birth IS NULL OR NOT isfinite(v_birth)
          OR v_birth>v_today OR extract(year FROM age(v_today,v_birth))<18
        THEN RAISE EXCEPTION 'training_academy_adult_denied' USING ERRCODE='42501'; END IF;
      EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_academy_adult_denied' USING ERRCODE='42501';
      END $adult$;
      REVOKE ALL ON FUNCTION hub.assert_training_academy_adult(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.assert_training_academy_adult(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
