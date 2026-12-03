using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203090000_TrainingHubAssignmentRecovery")]
public sealed class TrainingHubAssignmentRecovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(CreateHistory);
        migrationBuilder.Sql(AttemptOrder(TrainingHubFanLegacyCutover.DeliverySql(true)));
        migrationBuilder.Sql(AttemptOrder(TrainingHubProspectiveClassification.Enrollment(true)));
        migrationBuilder.Sql(AttemptOrder(AsReplace(TrainingHubProspectiveClassification.Transition)));
        migrationBuilder.Sql(Recover);
        migrationBuilder.Sql(DeliveryWithRecovery());
    }

    internal static string DeliveryWithRecovery()=>ReplaceExact(TrainingHubProspectiveClassification.Delivery(true),
        "RETURN hub.release_training_reclassified_unit(", "RETURN hub.recover_training_learner_unit(");

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_learner_units WHERE replaces_assignment_id IS NOT NULL)
            THEN RAISE EXCEPTION 'training_replacement_history_requires_forward_recovery'; END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(TrainingHubProspectiveClassification.Delivery(true));
        migrationBuilder.Sql("DROP FUNCTION hub.recover_training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text)");
        migrationBuilder.Sql(AsReplace(TrainingHubProspectiveClassification.Transition));
        migrationBuilder.Sql(TrainingHubProspectiveClassification.Enrollment(true));
        migrationBuilder.Sql(TrainingHubFanLegacyCutover.DeliverySql(true));
        migrationBuilder.Sql("""
          ALTER TABLE hub.training_learner_units DROP CONSTRAINT training_replacement_predecessor,
            DROP CONSTRAINT training_replacement_target, DROP CONSTRAINT training_unit_attempt,
            DROP CONSTRAINT training_replacement_shape, DROP CONSTRAINT training_replacement_successor,
            DROP COLUMN previous_attempt, DROP COLUMN attempt, DROP COLUMN replaces_assignment_id,
            DROP COLUMN replacement_recorded_at,
            ADD CONSTRAINT training_learner_units_learner_id_unit_number_key UNIQUE(learner_id,unit_number);
          """);
    }

    // Reuse the versioned migration bodies without changing the historical SQL
    // they emit. If a body drifts, fail rather than silently ignoring a patch.
    internal static string AttemptOrder(string sql) =>
        sql.Contains("ORDER BY a.unit_number DESC LIMIT 1", StringComparison.Ordinal)
            ? ReplaceExact(sql, "ORDER BY a.unit_number DESC LIMIT 1", "ORDER BY a.unit_number DESC,a.attempt DESC LIMIT 1")
            : ReplaceExact(sql, "ORDER BY unit_number DESC LIMIT 1", "ORDER BY unit_number DESC,attempt DESC LIMIT 1");

    private static string AsReplace(string sql) => ReplaceExact(sql,
        "CREATE FUNCTION hub.release_training_reclassified_unit(",
        "CREATE OR REPLACE FUNCTION hub.release_training_reclassified_unit(");

    private static string ReplaceExact(string sql,string oldText,string newText)
    {
        var index=sql.IndexOf(oldText,StringComparison.Ordinal);
        if(index<0||sql.IndexOf(oldText,index+oldText.Length,StringComparison.Ordinal)>=0)
            throw new InvalidOperationException("The pinned Training Hub migration body no longer matches.");
        return sql.Replace(oldText,newText,StringComparison.Ordinal);
    }

    private const string CreateHistory = """
      -- Keep the original assignment and its evidence. A replacement forms an
      -- append-only chain in the same week, with the original release clock.
      ALTER TABLE hub.training_learner_units
        DROP CONSTRAINT training_learner_units_learner_id_unit_number_key,
        ADD COLUMN attempt integer NOT NULL DEFAULT 0,
        ADD COLUMN previous_attempt integer GENERATED ALWAYS AS (attempt-1) STORED,
        ADD COLUMN replaces_assignment_id uuid,
        ADD COLUMN replacement_recorded_at timestamptz,
        ADD CONSTRAINT training_unit_attempt UNIQUE(learner_id,unit_number,attempt),
        ADD CONSTRAINT training_replacement_target UNIQUE(id,learner_id,unit_number,released_at,attempt),
        ADD CONSTRAINT training_replacement_successor UNIQUE(replaces_assignment_id),
        ADD CONSTRAINT training_replacement_shape CHECK (
          (attempt=0 AND replaces_assignment_id IS NULL AND replacement_recorded_at IS NULL)
          OR (attempt>0 AND replaces_assignment_id IS NOT NULL AND replacement_recorded_at IS NOT NULL
            AND isfinite(replacement_recorded_at) AND replacement_recorded_at>=released_at)),
        ADD CONSTRAINT training_replacement_predecessor
          FOREIGN KEY(replaces_assignment_id,learner_id,unit_number,released_at,previous_attempt)
          REFERENCES hub.training_learner_units(id,learner_id,unit_number,released_at,attempt);
""";

    internal const string Recover = """
      CREATE FUNCTION hub.recover_training_learner_unit(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_locale text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $recover$
      DECLARE v_page jsonb;v_enrollment jsonb;v_learner uuid;
        v_previous hub.training_learner_units%ROWTYPE;v_previous_unit hub.training_unit_versions%ROWTYPE;
        v_next hub.training_unit_versions%ROWTYPE;v_policy integer;v_band text;v_position text;
        v_candidate uuid;v_assignment uuid;v_now timestamptz;
      BEGIN
        -- Normal read obtains the per-learner lock, rechecks the verified
        -- subject and consults the current material/legacy decision.
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF coalesce(v_page->>'status','') NOT IN ('classification_review_required','unit_review_required') THEN
          RETURN hub.release_training_reclassified_unit(_sid,_generation,_identity,_phone,_role,_expires,_locale);
        END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        SELECT * INTO v_previous FROM hub.training_learner_units WHERE learner_id=v_learner
          ORDER BY unit_number DESC,attempt DESC LIMIT 1;
        IF NOT FOUND OR EXISTS(SELECT 1 FROM hub.training_unit_assessments g WHERE g.assignment_id=v_previous.id)
          THEN RETURN hub.release_training_reclassified_unit(_sid,_generation,_identity,_phone,_role,_expires,_locale); END IF;
        SELECT * INTO STRICT v_previous_unit FROM hub.training_unit_versions WHERE id=v_previous.unit_version_id;
        IF _locale<>v_previous_unit.locale THEN RETURN jsonb_build_object('status',v_page->>'status'); END IF;
        IF _role='player' THEN
          SELECT c.policy_version,c.age_band,c.verified_position INTO STRICT v_policy,v_band,v_position
            FROM hub.resolve_training_academy_classification(_sid,_generation,_identity,_phone,_role,_expires,'lefteria_fc_academy') c;
        ELSIF _role='fan' THEN
          SELECT c.policy_version,c.age_band INTO STRICT v_policy,v_band
            FROM hub.resolve_training_fan_classification(_sid,_generation,_identity,_phone,_role,_expires,'lefteria_fc_academy') c;
          v_position:='all';
        ELSE RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;

        -- The classification hold may return before the legacy source lock.
        -- Match the standard lock order before checking a replacement.
        PERFORM pg_advisory_xact_lock(hashtextextended(CASE WHEN _role='player'
          THEN 'training-academy-legacy-source:' ELSE 'training-fan-legacy-source:' END||_identity::text,0));
        PERFORM pg_advisory_xact_lock(hashtextextended('training-unit:'||v_policy||':'||v_band||':'||_locale||':'||
          v_position||':'||v_previous.unit_number,0));
        v_candidate:=hub.current_training_unit_version(v_policy,v_band,_locale,v_position,v_previous.unit_number);
        IF v_candidate IS NULL OR v_candidate=v_previous.unit_version_id
          THEN RETURN jsonb_build_object('status',v_page->>'status'); END IF;
        SELECT * INTO STRICT v_next FROM hub.training_unit_versions WHERE id=v_candidate;
        PERFORM 1 FROM hub.content WHERE id=v_next.lesson_content_id FOR SHARE;
        IF hub.current_training_unit_version(v_policy,v_band,_locale,v_position,v_previous.unit_number)
          IS DISTINCT FROM v_candidate THEN RETURN jsonb_build_object('status',v_page->>'status'); END IF;
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501'; END IF;
        -- No new completion, grade, or failed attempt. The learner needs
        -- to finish the replacement lesson before its assessment is ready.
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,
          attempt,replaces_assignment_id,replacement_recorded_at)
        VALUES(v_learner,v_candidate,v_previous.unit_number,v_previous.released_at,
          v_previous.attempt+1,v_previous.id,v_now) RETURNING id INTO v_assignment;
        v_page:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL);
        IF v_page->>'status' IS DISTINCT FROM 'released'
          OR (v_page->>'assignment_id')::uuid IS DISTINCT FROM v_assignment
          THEN RAISE EXCEPTION 'training_replacement_changed' USING ERRCODE='40001'; END IF;
        RETURN v_page;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_assignment_denied' USING ERRCODE='42501';
      END $recover$;
      REVOKE ALL ON FUNCTION hub.recover_training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;
""";
}
