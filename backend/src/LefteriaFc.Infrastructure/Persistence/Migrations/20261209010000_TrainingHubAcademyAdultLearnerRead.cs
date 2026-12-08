using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209010000_TrainingHubAcademyAdultLearnerRead")]
public sealed class TrainingHubAcademyAdultLearnerRead : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Separately recorded release approval for the exact Academy/el
      -- edition. This is a separate decision, not a second-admin requirement.
      -- No row, capability, content or approval is seeded.
      CREATE TABLE hub.training_academy_adult_learner_release (
        singleton boolean PRIMARY KEY CHECK(singleton),
        enabled boolean NOT NULL DEFAULT false,
        publication_sequence integer NOT NULL REFERENCES
          hub.training_academy_adult_publication_events(sequence) ON DELETE RESTRICT,
        revision integer NOT NULL CHECK(revision>0),
        digest text NOT NULL CHECK(digest ~ '^[0-9a-f]{64}$'),
        approved_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        approval_reference uuid NOT NULL CHECK(approval_reference<>'00000000-0000-0000-0000-000000000000'),
        approved_at timestamptz NOT NULL CHECK(isfinite(approved_at)),
        FOREIGN KEY(revision,digest) REFERENCES hub.training_academy_adult_lesson_revisions(revision,digest)
          ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_academy_adult_learner_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_adult_learner_release FROM PUBLIC;

      CREATE FUNCTION hub.mobile_training_academy_adult_pathway(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $pathway$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_head hub.training_academy_adult_publication_events%ROWTYPE;
        v_release hub.training_academy_adult_learner_release%ROWTYPE;
        v_reviewer uuid; v_required uuid[]; v_eligible uuid; v_count integer:=0;
        v_title text; v_body text; v_accessible_text text;
      BEGIN
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'academy_adult_pathway_stale' USING ERRCODE='40001'; END IF;
        -- #882, amended by #884: exact Player role, tracked live session and
        -- current active Academy membership, then per-player DOB key, profile/
        -- placement row locks and Cyprus-local age. No enrollment reuse.
        PERFORM hub.assert_training_academy_adult(_sid,_generation,_identity,_phone,_role,_expires);

        -- The slot lock is shared with readers and exclusive in #887/#888.
        -- Either this read sees withdrawal, or it precedes that withdrawal.
        PERFORM pg_advisory_xact_lock_shared(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        SELECT * INTO v_head FROM hub.training_academy_adult_publication_events ORDER BY sequence DESC LIMIT 1;
        IF v_head.operation IS DISTINCT FROM 'publish'
          THEN RAISE EXCEPTION 'academy_adult_pathway_unavailable' USING ERRCODE='55000'; END IF;

        SELECT * INTO v_release
          FROM hub.training_academy_adult_learner_release r
          WHERE r.singleton AND r.enabled
            AND r.publication_sequence=v_head.sequence AND r.revision=v_head.revision AND r.digest=v_head.digest
            AND r.approved_at>=v_head.occurred_at AND r.approved_at<=clock_timestamp()
            AND r.approval_reference<>v_head.approval_reference
          FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_adult_pathway_unavailable' USING ERRCODE='55000'; END IF;

        SELECT a.reviewed_by INTO v_reviewer FROM hub.training_academy_adult_lesson_approvals a
          WHERE a.revision=v_head.revision AND a.digest=v_head.digest
            AND a.approval_reference=v_head.approval_reference AND a.attested;
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_adult_pathway_unavailable' USING ERRCODE='55000'; END IF;

        -- The exact current reviewer, publisher, and read-release approver
        -- must each remain Academy Super Admins. Historical sessions aren't
        -- revived or exposed; their immutable evidence was captured upstream.
        v_required:=ARRAY[v_reviewer,v_head.actor_id,v_release.approved_by];
        FOR v_eligible IN
          SELECT a.id FROM identity.admin_accounts a
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE a.id=ANY(v_required) AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
          ORDER BY a.id FOR SHARE OF a,g
        LOOP
          v_count:=v_count+1;
        END LOOP;
        IF v_count<>(SELECT count(DISTINCT u.member) FROM unnest(v_required) u(member))
          THEN RAISE EXCEPTION 'academy_adult_pathway_unavailable' USING ERRCODE='55000'; END IF;

        SELECT r.title,r.body,r.accessible_text INTO v_title,v_body,v_accessible_text
          FROM hub.training_academy_adult_lesson_revisions r
          WHERE r.revision=v_head.revision AND r.digest=v_head.digest;
        IF NOT FOUND THEN RAISE EXCEPTION 'academy_adult_pathway_unavailable' USING ERRCODE='55000'; END IF;

        -- The exact approval/authority/publication/age locks persist until
        -- transaction completion. Recheck exact session expiry after waits.
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        IF _expires<=clock_timestamp()
          THEN RAISE EXCEPTION 'academy_adult_pathway_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('locale','el','revision',v_head.revision,'digest',v_head.digest,
          'title',v_title,'body',v_body,'accessible_text',v_accessible_text);
      EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'academy_adult_pathway_denied' USING ERRCODE='42501';
      END $pathway$;
      REVOKE ALL ON FUNCTION hub.mobile_training_academy_adult_pathway(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        LOCK TABLE hub.training_academy_adult_learner_release IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release)
          THEN RAISE EXCEPTION 'academy_adult_learner_release_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.mobile_training_academy_adult_pathway(uuid,bigint,uuid,text,text,timestamptz);
      DROP TABLE hub.training_academy_adult_learner_release;
      """);
}
