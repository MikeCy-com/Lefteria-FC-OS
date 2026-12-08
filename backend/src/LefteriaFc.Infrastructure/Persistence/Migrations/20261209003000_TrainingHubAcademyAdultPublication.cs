using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209003000_TrainingHubAcademyAdultPublication")]
public sealed class TrainingHubAcademyAdultPublication : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The private publication pointer is the head of this fixed-slot ledger.
      -- It does not expose a lesson or create any learner entitlement.
      ALTER TABLE hub.training_academy_adult_lesson_approvals
        ADD CONSTRAINT training_academy_adult_lesson_approval_exact UNIQUE(revision,digest,approval_reference);
      CREATE TABLE hub.training_academy_adult_publication_events (
        sequence integer PRIMARY KEY CHECK(sequence>0),
        operation text NOT NULL CHECK(operation IN ('publish','withdraw')),
        revision integer NOT NULL,
        digest text NOT NULL,
        approval_reference uuid NOT NULL,
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        actor_session_id uuid NOT NULL,
        occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
        FOREIGN KEY(revision,digest,approval_reference) REFERENCES
          hub.training_academy_adult_lesson_approvals(revision,digest,approval_reference) ON DELETE RESTRICT
      );
      CREATE UNIQUE INDEX training_academy_adult_publication_once
        ON hub.training_academy_adult_publication_events(revision,operation);
      ALTER TABLE hub.training_academy_adult_publication_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_adult_publication_events FROM PUBLIC;
      CREATE TRIGGER training_academy_adult_publication_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_adult_publication_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_adult_publication_event_no_truncate BEFORE TRUNCATE
        ON hub.training_academy_adult_publication_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_academy_adult_publication(
        _digest text,_operation text,_expected_sequence int,_revision int,_revision_digest text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $desk$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_actor uuid;v_role text;v_session uuid;v_now timestamptz;
        v_head hub.training_academy_adult_publication_events%ROWTYPE;
        v_approval uuid;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_adult_publication_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('inspect','publish','withdraw')
          OR (_operation='inspect' AND (_expected_sequence IS NOT NULL OR _revision IS NOT NULL OR _revision_digest IS NOT NULL))
          OR (_operation IN ('publish','withdraw') AND
            (_expected_sequence IS NULL OR _expected_sequence<0 OR _revision IS NULL OR _revision<1
             OR _revision_digest IS NULL OR _revision_digest !~ '^[0-9a-f]{64}$'))
          THEN RAISE EXCEPTION 'academy_adult_publication_invalid' USING ERRCODE='22023'; END IF;
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'academy_adult_publication_stale' USING ERRCODE='40001'; END IF;

        -- The editorial desk and publication share even the empty-slot lock.
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_adult_publication_denied' USING ERRCODE='42501'; END IF;

        SELECT * INTO v_head FROM hub.training_academy_adult_publication_events ORDER BY sequence DESC LIMIT 1;
        IF _operation<>'inspect' THEN
          IF _expected_sequence<>coalesce(v_head.sequence,0) OR _expected_sequence=2147483647
            THEN RAISE EXCEPTION 'academy_adult_publication_stale' USING ERRCODE='40001'; END IF;
          IF _operation='publish' THEN
            IF v_head.operation='publish' OR EXISTS (
              SELECT 1 FROM hub.training_academy_adult_publication_events e
              WHERE e.revision=_revision AND e.operation='publish')
              THEN RAISE EXCEPTION 'academy_adult_publication_conflict' USING ERRCODE='23505'; END IF;
            IF NOT EXISTS (
              SELECT 1 FROM (SELECT r.revision,r.digest FROM hub.training_academy_adult_lesson_revisions r
                ORDER BY r.revision DESC LIMIT 1) latest
              WHERE latest.revision=_revision AND latest.digest=_revision_digest)
              THEN RAISE EXCEPTION 'academy_adult_publication_stale' USING ERRCODE='40001'; END IF;
            SELECT r.approval_reference INTO v_approval FROM hub.training_academy_adult_lesson_approvals r
              WHERE r.revision=_revision AND r.digest=_revision_digest AND r.attested;
            IF NOT FOUND
              THEN RAISE EXCEPTION 'academy_adult_publication_stale' USING ERRCODE='40001'; END IF;
            -- The historical session need not still be open. The approving
            -- person must still hold the exact Academy authority now.
            PERFORM 1 FROM hub.training_academy_adult_lesson_approvals r
              JOIN identity.admin_accounts a ON a.id=r.reviewed_by
              JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
              WHERE r.revision=_revision AND r.digest=_revision_digest AND r.approval_reference=v_approval
                AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
                AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
              FOR SHARE OF a,g;
            IF NOT FOUND THEN RAISE EXCEPTION 'academy_adult_publication_denied' USING ERRCODE='42501'; END IF;
          ELSE
            -- A currently authorized operator can always withdraw the exact
            -- live pointer, even if the historical reviewer lost authority.
            IF v_head.operation IS DISTINCT FROM 'publish'
              OR v_head.revision IS DISTINCT FROM _revision OR v_head.digest IS DISTINCT FROM _revision_digest
              THEN RAISE EXCEPTION 'academy_adult_publication_stale' USING ERRCODE='40001'; END IF;
            v_approval:=v_head.approval_reference;
          END IF;
        END IF;

        -- Recheck wall-clock expiry after all potentially blocking locks.
        v_now:=clock_timestamp();
        SELECT s.id INTO STRICT v_session FROM identity.admin_sessions s
          WHERE s.token_digest=_digest AND s.admin_account_id=v_actor AND s.revoked_at IS NULL AND s.expires_at>v_now;
        IF _operation<>'inspect' THEN
          INSERT INTO hub.training_academy_adult_publication_events
            (sequence,operation,revision,digest,approval_reference,actor_id,actor_session_id,occurred_at)
          VALUES(_expected_sequence+1,_operation,_revision,_revision_digest,v_approval,v_actor,v_session,v_now)
          RETURNING * INTO v_head;
        END IF;
        RETURN jsonb_build_object('status',CASE v_head.operation WHEN 'publish' THEN 'published'
          WHEN 'withdraw' THEN 'withdrawn' ELSE 'unpublished' END,'sequence',coalesce(v_head.sequence,0),
          'revision',v_head.revision,'digest',v_head.digest);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'academy_adult_publication_denied' USING ERRCODE='42501';
      END $desk$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        LOCK TABLE hub.training_academy_adult_publication_events IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_academy_adult_publication_events)
          THEN RAISE EXCEPTION 'academy_adult_publication_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text);
      DROP TABLE hub.training_academy_adult_publication_events;
      ALTER TABLE hub.training_academy_adult_lesson_approvals
        DROP CONSTRAINT training_academy_adult_lesson_approval_exact;
      """);
}
