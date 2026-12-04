using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204100000_TrainingHubEducationalAchievements")]
public sealed class TrainingHubEducationalAchievements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Training Hub only. Never read or modify club sporting awards.
      -- Derive lifetime milestones from immutable existing evidence, not
      -- client-submitted claims, score thresholds or a second trophy ledger.
      CREATE FUNCTION hub.read_training_educational_achievements(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $awards$
      DECLARE v_enrollment jsonb;v_learner uuid;v_now timestamptz;
        v_lessons integer;v_units integer;v_practice integer;v_items jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _role IS NULL OR _role NOT IN ('player','fan')
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_achievement_disabled' USING ERRCODE='55000'; END IF;
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        v_now:=clock_timestamp();
        IF v_learner IS NULL OR _expires<=v_now
          THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        -- A recovered assignment can have several attempts for the same
        -- unit number. Count it once; past verified work stays recognized.
        SELECT count(DISTINCT u.unit_number)::integer INTO v_lessons
          FROM hub.training_learner_units u JOIN hub.training_unit_lesson_completions c
            ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
          WHERE u.learner_id=v_learner AND c.completed_at>=u.released_at AND c.completed_at<=v_now;
        SELECT count(DISTINCT u.unit_number)::integer INTO v_units
          FROM hub.training_learner_units u JOIN hub.training_unit_assessments a
            ON a.assignment_id=u.id AND a.unit_version_id=u.unit_version_id
          JOIN hub.training_unit_lesson_completions c
            ON c.assignment_id=u.id AND c.unit_version_id=u.unit_version_id
          WHERE u.learner_id=v_learner AND c.completed_at>=u.released_at
            AND a.submitted_at>=c.completed_at AND a.submitted_at<=v_now;
        -- Practice counts distinct learning units containing a completed
        -- verified exercise with at least one decision opportunity.
        -- More attempts in the same unit never accelerate badge progress.
        SELECT count(DISTINCT u.unit_number)::integer INTO v_practice
          FROM hub.training_learner_units u
          JOIN hub.training_passing_runs run ON run.learner_id=u.learner_id
            AND run.assignment_id=u.id AND run.unit_version_id=u.unit_version_id
          JOIN hub.training_passing_results res ON res.run_id=run.id
          WHERE u.learner_id=v_learner AND res.rule_version=1 AND res.opportunities>=1
            AND res.completed_at>=run.issued_at AND res.completed_at<=v_now;
        SELECT jsonb_agg(jsonb_build_object('code',c.code,'target',c.target,
            'progress',least(c.target,c.progress),'earned',c.progress>=c.target) ORDER BY c.sequence)
          INTO v_items FROM (VALUES
            (1,'first_lesson',1,v_lessons),
            (2,'first_assessment',1,v_units),
            (3,'learning_consistency',4,v_units),
            (4,'football_scholar',10,v_units),
            (5,'first_football_iq',1,v_practice),
            (6,'football_iq_explorer',5,v_practice),
            (7,'football_iq_scholar',10,v_practice)
          ) c(sequence,code,target,progress);
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'training_achievement_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('status','available','catalog_version',1,'items',v_items);
      END $awards$;
      REVOKE ALL ON FUNCTION hub.read_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DROP FUNCTION hub.read_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz);
      """);
}
