using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209020000_TrainingHubAcademyAgePathway")]
public sealed class TrainingHubAcademyAgePathway : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION hub.mobile_training_academy_age_pathway(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_expires timestamptz
      ) RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $pathway$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_holder text;v_scoped_holder text;v_adult boolean;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,'player',_expires);
        IF NOT hub.training_academy_youth_cutoff_enabled() THEN
          RAISE EXCEPTION 'training_academy_age_pathway_unavailable' USING ERRCODE='55000'; END IF;

        -- The current canonical player is fixed by the verified phone/session.
        -- Acquire the shared correction key before any profile/placement read,
        -- and before more private dependencies such as scope verification.
        SELECT c.academy_player_id INTO STRICT v_holder
          FROM hub.resolve_training_session_candidate(_sid,_generation,_identity,_phone,'player',_expires,v_owner) c
          WHERE c.kind='academy_player';
        PERFORM hub.lock_training_academy_dob_read(v_holder);

        -- Match the adult reader's full, current Academy territory authority,
        -- not merely a linked identity or the existence of an enrollment.
        SELECT DISTINCT s.player_id INTO STRICT v_scoped_holder
          FROM hub.resolve_training_academy_scopes(_sid,_generation,_identity,_phone,'player',_expires,v_owner) s;
        IF v_scoped_holder IS DISTINCT FROM v_holder THEN
          RAISE EXCEPTION 'training_academy_age_pathway_denied' USING ERRCODE='42501'; END IF;

        -- Same finite DOB, exact approved placement and Asia/Nicosia boundary
        -- as the cutoff. This samples the trusted clock after all locks.
        v_adult:=hub.training_academy_youth_cutoff_adult(_sid,_generation,_identity,_phone,'player',_expires);
        IF v_adult IS NULL OR _expires<=clock_timestamp() THEN
          RAISE EXCEPTION 'training_academy_age_pathway_denied' USING ERRCODE='42501'; END IF;
        -- No body, lesson selection, enrollment, or publication authority.
        RETURN CASE WHEN v_adult THEN 'adult' ELSE 'youth' END;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_academy_age_pathway_denied' USING ERRCODE='42501';
      END $pathway$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_age_pathway(uuid,bigint,uuid,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION hub.mobile_training_academy_age_pathway(uuid,bigint,uuid,text,timestamptz);
      """);
}
