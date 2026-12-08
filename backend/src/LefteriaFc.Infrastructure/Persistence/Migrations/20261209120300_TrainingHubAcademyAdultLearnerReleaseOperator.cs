using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120300_TrainingHubAcademyAdultLearnerReleaseOperator")]
public sealed class TrainingHubAcademyAdultLearnerReleaseOperator : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Owner-only foundation: no WebAdmin or learner runtime grant, no seeded decision.
      CREATE TABLE hub.training_academy_adult_learner_release_events (
        sequence integer PRIMARY KEY CHECK(sequence>0),
        operation text NOT NULL CHECK(operation IN ('enable','disable')),
        publication_sequence integer NOT NULL REFERENCES
          hub.training_academy_adult_publication_events(sequence) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision>0),
        digest text NOT NULL CHECK(digest ~ '^[0-9a-f]{64}$'),
        approval_reference uuid UNIQUE CHECK(approval_reference<>'00000000-0000-0000-0000-000000000000'),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        actor_session_id uuid NOT NULL,
        occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
        CHECK((operation='enable')=(approval_reference IS NOT NULL)),
        FOREIGN KEY(revision,digest) REFERENCES hub.training_academy_adult_lesson_revisions(revision,digest)
          ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_academy_adult_learner_release_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_adult_learner_release_events FROM PUBLIC;
      CREATE TRIGGER training_academy_adult_learner_release_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_adult_learner_release_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_adult_learner_release_event_no_truncate BEFORE TRUNCATE
        ON hub.training_academy_adult_learner_release_events FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_academy_adult_learner_release(
        _session_digest text,_operation text,_expected_sequence int,_publication_sequence int,
        _revision int,_revision_digest text,_approval_reference uuid,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $desk$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_zero CONSTANT uuid:='00000000-0000-0000-0000-000000000000';
        v_actor uuid;v_role text;v_session uuid;v_now timestamptz;
        v_head hub.training_academy_adult_publication_events%ROWTYPE;
        v_release hub.training_academy_adult_learner_release%ROWTYPE;
        v_sequence int;
        v_reviewer uuid;v_authority uuid;v_authorities int:=0;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_session_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_adult_learner_release_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('inspect','enable','disable')
          OR (_operation='inspect' AND (_expected_sequence IS NOT NULL OR _publication_sequence IS NOT NULL
            OR _revision IS NOT NULL OR _revision_digest IS NOT NULL
            OR _approval_reference IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation<>'inspect' AND (_expected_sequence IS NULL OR _expected_sequence<0
            OR _publication_sequence IS NULL OR _publication_sequence<1 OR _revision IS NULL OR _revision<1
            OR _revision_digest IS NULL OR _revision_digest !~ '^[0-9a-f]{64}$'))
          OR (_operation='enable' AND (_approval_reference IS NULL OR _approval_reference=v_zero
            OR _attested IS DISTINCT FROM true))
          OR (_operation='disable' AND (_approval_reference IS NOT NULL OR _attested IS NOT NULL))
          THEN RAISE EXCEPTION 'academy_adult_learner_release_invalid' USING ERRCODE='22023'; END IF;
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'academy_adult_learner_release_stale' USING ERRCODE='40001'; END IF;

        -- The publication and learner reader already share this fixed-slot
        -- lock. Reauthorize after waiting, including when the slot is empty.
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_session_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_adult_learner_release_denied' USING ERRCODE='42501'; END IF;

        SELECT * INTO v_head FROM hub.training_academy_adult_publication_events ORDER BY sequence DESC LIMIT 1;
        SELECT * INTO v_release FROM hub.training_academy_adult_learner_release WHERE singleton;
        SELECT coalesce(max(sequence),0) INTO v_sequence FROM hub.training_academy_adult_learner_release_events;
        IF _operation<>'inspect' AND (_expected_sequence<>v_sequence OR v_sequence=2147483647)
          THEN RAISE EXCEPTION 'academy_adult_learner_release_stale' USING ERRCODE='40001'; END IF;

        IF _operation='enable' THEN
          IF v_head.operation IS DISTINCT FROM 'publish'
            OR (_publication_sequence,_revision,_revision_digest) IS DISTINCT FROM
               (v_head.sequence,v_head.revision,v_head.digest)
            THEN RAISE EXCEPTION 'academy_adult_learner_release_stale' USING ERRCODE='40001'; END IF;
          IF v_release.enabled IS TRUE OR v_release.approval_reference=_approval_reference OR EXISTS(
            SELECT 1 FROM hub.training_academy_adult_learner_release_events
            WHERE approval_reference=_approval_reference)
            OR EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_approvals
              WHERE approval_reference=_approval_reference)
            THEN RAISE EXCEPTION 'academy_adult_learner_release_conflict' USING ERRCODE='23505'; END IF;

          SELECT a.reviewed_by INTO v_reviewer FROM hub.training_academy_adult_lesson_approvals a
            WHERE a.revision=v_head.revision AND a.digest=v_head.digest
              AND a.approval_reference=v_head.approval_reference AND a.attested;
          IF NOT FOUND
            THEN RAISE EXCEPTION 'academy_adult_learner_release_stale' USING ERRCODE='40001'; END IF;
          -- Match learner-read current reviewer/publisher authority; do not
          -- require their old sessions or a second actor to remain logged in.
          FOR v_authority IN
            SELECT a.id FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
              ON g.admin_account_id=a.id AND g.organization_id=v_owner
            WHERE a.id IN (v_head.actor_id,v_reviewer)
              AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
              AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
            ORDER BY a.id FOR SHARE OF a,g
          LOOP
            v_authorities:=v_authorities+1;
          END LOOP;
          IF v_authorities<>(CASE WHEN v_head.actor_id=v_reviewer THEN 1 ELSE 2 END)
            THEN RAISE EXCEPTION 'academy_adult_learner_release_denied' USING ERRCODE='42501'; END IF;
        ELSIF _operation='disable' THEN
          -- Check the previously released tuple, not the current publication.
          -- Withdrawal or reviewer revocation must not block emergency stop.
          IF v_release.enabled IS DISTINCT FROM true
            OR (_publication_sequence,_revision,_revision_digest) IS DISTINCT FROM
               (v_release.publication_sequence,v_release.revision,v_release.digest)
            THEN RAISE EXCEPTION 'academy_adult_learner_release_stale' USING ERRCODE='40001'; END IF;
        END IF;

        -- The authority lock and advisory lock persist through commit. Check
        -- expiry against trusted current time after all potentially blocking work.
        v_now:=clock_timestamp();
        SELECT s.id INTO STRICT v_session FROM identity.admin_sessions s
          WHERE s.token_digest=_session_digest AND s.admin_account_id=v_actor
            AND s.revoked_at IS NULL AND s.expires_at>v_now;
        IF _operation='enable' THEN
          IF v_now<v_head.occurred_at
            THEN RAISE EXCEPTION 'academy_adult_learner_release_stale' USING ERRCODE='40001'; END IF;
          IF v_release.singleton IS NULL THEN
            INSERT INTO hub.training_academy_adult_learner_release
              (singleton,enabled,publication_sequence,revision,digest,approved_by,approval_reference,approved_at)
            VALUES (true,true,_publication_sequence,_revision,_revision_digest,v_actor,_approval_reference,v_now)
            RETURNING * INTO v_release;
          ELSE
            UPDATE hub.training_academy_adult_learner_release
              SET enabled=true,publication_sequence=_publication_sequence,revision=_revision,digest=_revision_digest,
                approved_by=v_actor,approval_reference=_approval_reference,approved_at=v_now WHERE singleton
              RETURNING * INTO v_release;
          END IF;
        ELSIF _operation='disable' THEN
          UPDATE hub.training_academy_adult_learner_release SET enabled=false WHERE singleton RETURNING * INTO v_release;
        END IF;
        IF _operation<>'inspect' THEN
          v_sequence:=v_sequence+1;
          INSERT INTO hub.training_academy_adult_learner_release_events
            (sequence,operation,publication_sequence,revision,digest,approval_reference,actor_id,actor_session_id,occurred_at)
          VALUES(v_sequence,_operation,_publication_sequence,_revision,_revision_digest,_approval_reference,v_actor,v_session,v_now);
        END IF;

        IF NOT EXISTS(SELECT 1 FROM identity.admin_sessions s WHERE s.id=v_session
          AND s.admin_account_id=v_actor AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp())
          THEN RAISE EXCEPTION 'academy_adult_learner_release_denied' USING ERRCODE='42501'; END IF;

        RETURN jsonb_build_object('sequence',v_sequence,
          'publication',CASE WHEN v_head.sequence IS NOT NULL THEN
            jsonb_build_object('state',CASE v_head.operation WHEN 'publish' THEN 'published' ELSE 'withdrawn' END,
              'sequence',v_head.sequence,'revision',v_head.revision,'digest',v_head.digest) END,
          'release',CASE WHEN v_release.singleton IS TRUE THEN
            jsonb_build_object('enabled',v_release.enabled,'sequence',v_release.publication_sequence,
              'revision',v_release.revision,'digest',v_release.digest) END);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'academy_adult_learner_release_denied' USING ERRCODE='42501';
      END $desk$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_adult_learner_release(
        text,text,integer,integer,integer,text,uuid,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        LOCK TABLE hub.training_academy_adult_learner_release_events IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release_events)
          THEN RAISE EXCEPTION 'academy_adult_learner_release_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean);
      DROP TABLE hub.training_academy_adult_learner_release_events;
      """);
}
