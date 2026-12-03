using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203100000_TrainingHubCompleteTransitionCases")]
public sealed class TrainingHubCompleteTransitionCases : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var enrollment=TrainingHubAssignmentRecovery.AttemptOrder(TrainingHubProspectiveClassification.Enrollment(true));
        migrationBuilder.Sql(Patch(Patch(Patch(enrollment,
            "v_effective_policy:=v_enrollment.policy_version;","v_effective_policy:=v_policy;"),
            "v_effective_band:=v_enrollment.age_band;","v_effective_band:=v_band;"),
            "v_effective_position:=v_enrollment.position;","v_effective_position:=v_position;"));
        migrationBuilder.Sql(ResumeSql());
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only existing immutable assignments are written. No schema or
        // evidence is removed; already released successors remain readable.
        migrationBuilder.Sql(AsReplace(TrainingHubAssignmentRecovery.Recover));
        migrationBuilder.Sql(TrainingHubAssignmentRecovery.AttemptOrder(TrainingHubProspectiveClassification.Enrollment(true)));
    }

    private static string ResumeSql()
    {
        var sql=AsReplace(TrainingHubAssignmentRecovery.Recover);
        sql=Patch(sql,"v_candidate uuid;v_assignment uuid;v_now timestamptz;",
            "v_candidate uuid;v_assignment uuid;v_now timestamptz;v_number integer;\n"
            + "        v_assessed timestamptz;v_completed timestamptz;");
        sql=Patch(sql,
            "IF NOT FOUND OR EXISTS(SELECT 1 FROM hub.training_unit_assessments g WHERE g.assignment_id=v_previous.id)",
            "IF NOT FOUND");
        sql=Patch(sql,"        IF _role='player' THEN",ReviewedBoundary+"\n        IF _role='player' THEN");
        sql=sql.Replace("v_position||':'||v_previous.unit_number","v_position||':'||v_number",StringComparison.Ordinal)
            .Replace("v_position,v_previous.unit_number)","v_position,v_number)",StringComparison.Ordinal);
        sql=Patch(sql,"THEN RETURN jsonb_build_object('status',v_page->>'status'); END IF;\n        SELECT * INTO STRICT v_next",
            "THEN RETURN jsonb_build_object('status',CASE WHEN v_assessed IS NULL THEN v_page->>'status'\n"
            + "            ELSE 'no_approved_next_unit' END); END IF;\n        SELECT * INTO STRICT v_next");
        return Patch(sql,"        -- No new completion, grade, or failed attempt. The learner needs",
            AssignedSuccessor+"\n        ELSE\n        -- No new completion, grade, or failed attempt. The learner needs")
            .Replace("v_previous.attempt+1,v_previous.id,v_now) RETURNING id INTO v_assignment;",
                "v_previous.attempt+1,v_previous.id,v_now) RETURNING id INTO v_assignment;\n        END IF;",StringComparison.Ordinal);
    }

    private static string AsReplace(string sql)=>Patch(sql,"CREATE FUNCTION hub.recover_training_learner_unit(",
        "CREATE OR REPLACE FUNCTION hub.recover_training_learner_unit(");

    private static string Patch(string sql,string oldText,string newText)
    {
        var i=sql.IndexOf(oldText,StringComparison.Ordinal);
        if(i<0||sql.IndexOf(oldText,i+oldText.Length,StringComparison.Ordinal)>=0)
            throw new InvalidOperationException("The pinned Training Hub migration body no longer matches.");
        return sql.Replace(oldText,newText,StringComparison.Ordinal);
    }

    private const string ReviewedBoundary = """
        v_number:=v_previous.unit_number;
        SELECT g.submitted_at,c.completed_at INTO v_assessed,v_completed
          FROM hub.training_unit_assessments g LEFT JOIN hub.training_unit_lesson_completions c
            USING (assignment_id,unit_version_id)
          WHERE g.assignment_id=v_previous.id AND g.unit_version_id=v_previous_unit.id;
        IF v_assessed IS NOT NULL THEN
          -- A withdrawn source must not be used, but the earned grade may
          -- unlock the exact next unit. The ordinary Day 7 gate still applies.
          IF v_completed IS NULL OR (hub.training_unit_clock(v_previous.released_at,v_completed,v_assessed,
            clock_timestamp())->>'next_ready')::boolean IS DISTINCT FROM true
            THEN RETURN jsonb_build_object('status','locked'); END IF;
          IF v_number>=520 THEN RETURN jsonb_build_object('status','no_approved_next_unit'); END IF;
          v_number:=v_number+1;
        END IF;
""";

    private const string AssignedSuccessor = """
        IF v_assessed IS NOT NULL THEN
          INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
            VALUES(v_learner,v_candidate,v_number,v_now) RETURNING id INTO v_assignment;
""";
}
