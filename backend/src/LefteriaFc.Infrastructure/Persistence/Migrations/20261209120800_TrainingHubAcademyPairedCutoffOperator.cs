using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120800_TrainingHubAcademyPairedCutoffOperator")]
public sealed class TrainingHubAcademyPairedCutoffOperator : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The two referenced audit records are immutable. No content, release
      -- decision, learner permission, or runtime EXECUTE is installed here.
      CREATE TABLE hub.training_academy_paired_cutoff_events (
        singleton boolean PRIMARY KEY CHECK(singleton)
          REFERENCES hub.training_academy_youth_cutoff_decision(singleton) ON DELETE RESTRICT,
        adult_release_sequence integer NOT NULL UNIQUE
          REFERENCES hub.training_academy_adult_learner_release_events(sequence) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_academy_paired_cutoff_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE hub.training_academy_paired_cutoff_events FROM PUBLIC;
      CREATE TRIGGER training_academy_paired_cutoff_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_paired_cutoff_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_paired_cutoff_event_no_truncate BEFORE TRUNCATE
        ON hub.training_academy_paired_cutoff_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_enable_training_academy_paired_cutoff(
        _session_digest text,_publication_sequence integer,_revision integer,_revision_digest text,
        _adult_release_sequence integer,_adult_release_approval uuid,_paired_decision uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $desk$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_zero CONSTANT uuid:='00000000-0000-0000-0000-000000000000';
        v_actor uuid;v_role text;v_reviewer uuid;v_authority uuid;v_authorities integer:=0;
        v_head hub.training_academy_adult_publication_events%ROWTYPE;
        v_adult hub.training_academy_adult_learner_release%ROWTYPE;
        v_event hub.training_academy_adult_learner_release_events%ROWTYPE;
        v_now timestamptz;v_present boolean;
        v_result jsonb;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_session_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_paired_cutoff_denied' USING ERRCODE='42501'; END IF;
        IF _publication_sequence IS NULL OR _publication_sequence<1
          OR _revision IS NULL OR _revision<1 OR _revision_digest IS NULL OR _revision_digest !~ '^[0-9a-f]{64}$'
          OR _adult_release_sequence IS NULL OR _adult_release_sequence<1
          OR _adult_release_approval IS NULL OR _adult_release_approval=v_zero
          OR _paired_decision IS NULL OR _paired_decision=v_zero OR _paired_decision=_adult_release_approval
          OR _attested IS DISTINCT FROM true
          THEN RAISE EXCEPTION 'academy_paired_cutoff_invalid' USING ERRCODE='22023'; END IF;
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'academy_paired_cutoff_stale' USING ERRCODE='40001'; END IF;

        -- The fixed editorial slot is the first state lock. Adult readers use
        -- the same slot in shared mode before their cutoff lock. Withdrawal
        -- and disable use this slot exclusively without changing youth state.
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        PERFORM 1 FROM hub.training_delivery_release WHERE singleton FOR UPDATE;
        v_present:=FOUND;

        PERFORM 1 FROM club.authorize_admin_football(_session_digest,v_owner)
          WHERE actor_id=v_actor AND account_role='super_admin';
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_paired_cutoff_denied' USING ERRCODE='42501'; END IF;
        IF NOT v_present THEN RAISE EXCEPTION 'academy_paired_cutoff_stale' USING ERRCODE='40001'; END IF;

        SELECT * INTO v_head FROM hub.training_academy_adult_publication_events ORDER BY sequence DESC LIMIT 1;
        SELECT * INTO v_adult FROM hub.training_academy_adult_learner_release WHERE singleton FOR SHARE;
        SELECT * INTO v_event FROM hub.training_academy_adult_learner_release_events ORDER BY sequence DESC LIMIT 1;
        IF v_head.operation IS DISTINCT FROM 'publish'
          OR ROW(v_head.sequence,v_head.revision,v_head.digest) IS DISTINCT FROM
             ROW(_publication_sequence,_revision,_revision_digest)
          OR v_adult.enabled IS DISTINCT FROM true
          OR ROW(v_adult.publication_sequence,v_adult.revision,v_adult.digest,v_adult.approval_reference) IS DISTINCT FROM
             ROW(_publication_sequence,_revision,_revision_digest,_adult_release_approval)
          OR v_event.operation IS DISTINCT FROM 'enable' OR v_event.sequence IS DISTINCT FROM _adult_release_sequence
          OR ROW(v_event.publication_sequence,v_event.revision,v_event.digest,v_event.approval_reference,
                 v_event.actor_id,v_event.occurred_at) IS DISTINCT FROM
             ROW(_publication_sequence,_revision,_revision_digest,_adult_release_approval,
                 v_adult.approved_by,v_adult.approved_at)
          OR v_adult.approved_at<v_head.occurred_at
          OR _adult_release_approval=v_head.approval_reference OR _paired_decision=v_head.approval_reference
          THEN RAISE EXCEPTION 'academy_paired_cutoff_stale' USING ERRCODE='40001'; END IF;

        SELECT a.reviewed_by INTO STRICT v_reviewer FROM hub.training_academy_adult_lesson_approvals a
          WHERE a.revision=v_head.revision AND a.digest=v_head.digest
            AND a.approval_reference=v_head.approval_reference AND a.attested;
        FOR v_authority IN
          SELECT a.id FROM identity.admin_accounts a
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE a.id IN (v_reviewer,v_head.actor_id,v_adult.approved_by)
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
          ORDER BY a.id FOR SHARE OF a,g
        LOOP
          v_authorities:=v_authorities+1;
        END LOOP;
        IF v_authorities<>(SELECT count(DISTINCT member)
          FROM unnest(ARRAY[v_reviewer,v_head.actor_id,v_adult.approved_by]) AS required(member))
          THEN RAISE EXCEPTION 'academy_paired_cutoff_denied' USING ERRCODE='42501'; END IF;

        PERFORM 1 FROM club.authorize_admin_football(_session_digest,v_owner)
          WHERE actor_id=v_actor AND account_role='super_admin';
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_paired_cutoff_denied' USING ERRCODE='42501'; END IF;
        v_now:=clock_timestamp();
        IF v_adult.approved_at>v_now THEN RAISE EXCEPTION 'academy_paired_cutoff_stale' USING ERRCODE='40001'; END IF;

        -- Reentrant global lock, exact OFF CAS, separate preparation decision,
        -- current reviewers and final cutoff session expiry checks are owned
        -- by the private primitive. No adult state is written here.
        v_result:=hub.admin_manage_training_academy_youth_cutoff(_session_digest,'enable',false,_paired_decision);
        INSERT INTO hub.training_academy_paired_cutoff_events(singleton,adult_release_sequence)
          VALUES(true,_adult_release_sequence);
        -- A DDL or evidence lock can delay the final INSERT beyond expiry.
        -- Bind the refreshed same-session authority to the exact inner
        -- cutoff decision and server-recorded instant before committing.
        PERFORM 1 FROM club.authorize_admin_football(_session_digest,v_owner)
          WHERE actor_id=v_actor AND account_role='super_admin';
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_paired_cutoff_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM hub.training_academy_youth_cutoff_decision c
          JOIN hub.training_delivery_release r ON r.singleton=c.singleton
          JOIN identity.admin_sessions s ON s.id=c.actor_session_id AND s.admin_account_id=c.actor_id
          WHERE c.singleton AND c.decision_reference=_paired_decision AND c.actor_id=v_actor
            AND r.academy_youth_cutoff_enabled AND r.academy_youth_cutoff_approved_by=c.actor_id
            AND r.academy_youth_cutoff_approved_at=c.occurred_at
            AND s.token_digest=_session_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp();
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_paired_cutoff_denied' USING ERRCODE='42501'; END IF;
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'academy_paired_cutoff_denied' USING ERRCODE='42501';
      END $desk$;
      REVOKE ALL ON FUNCTION hub.admin_enable_training_academy_paired_cutoff(
        text,integer,integer,text,integer,uuid,uuid,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        LOCK TABLE hub.training_academy_paired_cutoff_events IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_academy_paired_cutoff_events)
          THEN RAISE EXCEPTION 'academy_paired_cutoff_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_enable_training_academy_paired_cutoff(text,integer,integer,text,integer,uuid,uuid,boolean);
      DROP TABLE hub.training_academy_paired_cutoff_events;
      """);
}
