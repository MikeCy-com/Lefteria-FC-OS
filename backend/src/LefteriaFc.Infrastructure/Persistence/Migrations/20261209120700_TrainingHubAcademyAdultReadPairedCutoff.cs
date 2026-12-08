using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120700_TrainingHubAcademyAdultReadPairedCutoff")]
public sealed class TrainingHubAcademyAdultReadPairedCutoff : Migration
{
    // Match the exact single point after learner authorization and the
    // exclusive counterpart's fixed editorial slot lock, before publication.
    private const string PublicationRead =
        """
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
          SELECT * INTO v_head FROM hub.training_academy_adult_publication_events ORDER BY sequence DESC LIMIT 1;
        """;

    private const string PairedRead =
        """
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
          IF hub.training_academy_youth_cutoff_enabled() IS DISTINCT FROM true
            THEN RAISE EXCEPTION 'academy_adult_pathway_unavailable' USING ERRCODE='55000'; END IF;
          -- Cutoff authority may wait. Refresh before reading any publication metadata.
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
          SELECT * INTO v_head FROM hub.training_academy_adult_publication_events ORDER BY sequence DESC LIMIT 1;
        """;

    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(ReplaceDefinition(PublicationRead, PairedRead, false));

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(ReplaceDefinition(PairedRead, PublicationRead, true));

    private static string ReplaceDefinition(string before, string after, bool down) => $$"""
      DO $academy_adult_read_pair$
      DECLARE
        v_definition text;
        v_before CONSTANT text:=$before${{before}}$before$;
        v_after CONSTANT text:=$after${{after}}$after$;
        v_start integer;
      BEGIN
        -- Same editorial lock as the reader and release writer. On Down,
        -- an enabled adult release requires reviewed forward recovery first.
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        IF {{(down ? "true" : "false")}} THEN
          LOCK TABLE hub.training_academy_adult_learner_release IN ACCESS EXCLUSIVE MODE;
          IF EXISTS (SELECT 1 FROM hub.training_academy_adult_learner_release WHERE enabled)
            THEN RAISE EXCEPTION 'academy_adult_read_pair_requires_closed_learner_release'; END IF;
        END IF;

        -- CREATE OR REPLACE preserves the exact function identity and
        -- existing caller ACL; no duplicate legacy reader remains callable.
        SELECT pg_get_functiondef(
          'hub.mobile_training_academy_adult_pathway(uuid,bigint,uuid,text,text,timestamp with time zone)'::regprocedure)
          INTO STRICT v_definition;
        v_start:=strpos(v_definition,v_before);
        IF v_start=0 OR strpos(substr(v_definition,v_start+length(v_before)),v_before)<>0
          OR {{(down ? "false" : "strpos(v_definition,v_after)<>0")}}
          THEN RAISE EXCEPTION 'academy_adult_read_pair_definition_drift'; END IF;
        EXECUTE replace(v_definition,v_before,v_after);
      END $academy_adult_read_pair$;
      """;
}
