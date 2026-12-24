using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261220120000_FanConditionalModeration")]
public sealed partial class FanConditionalModeration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Schema);
        migrationBuilder.Sql(Policy);
        migrationBuilder.Sql(Publication);
        migrationBuilder.Sql(Worker);
        migrationBuilder.Sql("""
          -- A legacy submission is publication intent, not evidence of a content flag.
          UPDATE club.fan_community_posts SET publication_state='checking',published_revision=NULL,published_at=NULL
            WHERE publication_state='pending' AND audience<>'private' AND deleted_at IS NULL;
          -- Initial release: hold all newly submitted visual media private.
          INSERT INTO club.fan_content_checks(post_id,post_revision,policy_version,state,error_code)
            SELECT p.id,p.revision,1,
              CASE WHEN media.present THEN 'unavailable' ELSE 'queued' END,
              CASE WHEN media.present THEN 'analysis_unavailable' END
            FROM club.fan_community_posts p
            CROSS JOIN LATERAL (SELECT p.video_id IS NOT NULL OR EXISTS(
              SELECT 1 FROM club.fan_community_post_images i WHERE i.post_id=p.id) AS present) media
            WHERE p.publication_state='checking' AND p.deleted_at IS NULL;
          REVOKE ALL ON FUNCTION club.fan_content_policy(text,text,integer,text[],text[]),
            club.fan_content_snapshot(uuid),club.claim_fan_content_check(),
            club.finish_fan_content_check(uuid,uuid,text,text[],text[],text,jsonb) FROM PUBLIC;
          """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        RAISE EXCEPTION 'fan_conditional_moderation_requires_forward_recovery_preserve_assessments';
      END $protect$;
      """);

    private const string Schema = """
      ALTER TABLE club.fan_community_posts DROP CONSTRAINT fan_community_posts_publication_state_check;
      ALTER TABLE club.fan_community_posts ADD CONSTRAINT fan_community_posts_publication_state_check
        CHECK(publication_state IN ('draft','checking','pending','published','rejected'));
      CREATE TABLE club.fan_content_policy_settings(
        id boolean PRIMARY KEY DEFAULT true CHECK(id),version integer NOT NULL DEFAULT 1 CHECK(version>0),
        blocked_terms text[] NOT NULL DEFAULT ARRAY[]::text[] CHECK(cardinality(blocked_terms)<=100),
        review_categories text[] NOT NULL,
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),worker_last_seen_at timestamptz);
      INSERT INTO club.fan_content_policy_settings(review_categories) VALUES(ARRAY[
        'sexual','sexual/minors','harassment','harassment/threatening','hate','hate/threatening',
        'violence','violence/graphic','self-harm','self-harm/intent','self-harm/instructions','illicit','illicit/violent']);
      CREATE TABLE club.fan_content_checks(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        post_revision integer NOT NULL CHECK(post_revision>0),policy_version integer NOT NULL CHECK(policy_version>0),
        state text NOT NULL DEFAULT 'queued' CHECK(state IN ('queued','processing','retry','unavailable','clean','flagged','discarded')),
        reasons text[] NOT NULL DEFAULT ARRAY[]::text[] CHECK(cardinality(reasons)<=32),
        coverage text[] NOT NULL DEFAULT ARRAY[]::text[],details jsonb NOT NULL DEFAULT '{}'::jsonb,
        error_code text,source_sha256 bytea CHECK(source_sha256 IS NULL OR octet_length(source_sha256)=32),
        attempts integer NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 3),
        lease_token uuid,lease_expires_at timestamptz,available_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),checked_at timestamptz,
        UNIQUE(post_id,post_revision),
        CHECK(state='processing' AND lease_token IS NOT NULL AND lease_expires_at IS NOT NULL OR
          state<>'processing' AND lease_token IS NULL AND lease_expires_at IS NULL));
      CREATE INDEX fan_content_check_queue ON club.fan_content_checks(available_at,id) WHERE state IN ('queued','retry','processing');
      ALTER TABLE club.fan_content_policy_settings ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_content_checks ENABLE ROW LEVEL SECURITY;
      -- A short-lived, hashed claim receipt authenticates a delayed result
      -- without extending publication authority. No text, media or raw token.
      CREATE TABLE club.fan_content_claim_receipts(
        job_id uuid NOT NULL REFERENCES club.fan_content_checks(id) ON DELETE CASCADE,
        lease_digest bytea NOT NULL CHECK(octet_length(lease_digest)=32),
        policy_version integer NOT NULL CHECK(policy_version>0),
        source_sha256 bytea NOT NULL CHECK(octet_length(source_sha256)=32),
        claimed_at timestamptz NOT NULL,correlation_until timestamptz NOT NULL,
        consumed_at timestamptz,
        PRIMARY KEY(job_id,lease_digest),
        CHECK(isfinite(claimed_at) AND isfinite(correlation_until) AND correlation_until>claimed_at),
        CHECK(consumed_at IS NULL OR (isfinite(consumed_at) AND consumed_at>=claimed_at AND consumed_at<=correlation_until)));
      CREATE INDEX fan_content_claim_receipts_expiry ON club.fan_content_claim_receipts(correlation_until);
      -- The record itself is the mandatory category signal. Keep it separate
      -- from the ordinary moderation result and from any newer revision.
      CREATE TABLE club.fan_content_late_safety_signals(
        job_id uuid PRIMARY KEY REFERENCES club.fan_content_checks(id) ON DELETE CASCADE,
        policy_version integer NOT NULL CHECK(policy_version>0),
        recorded_at timestamptz NOT NULL CHECK(isfinite(recorded_at)));
      ALTER TABLE club.fan_content_claim_receipts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_content_late_safety_signals ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_content_policy_settings,club.fan_content_checks,
        club.fan_content_claim_receipts,club.fan_content_late_safety_signals FROM PUBLIC;
      """;

    private const string Policy = """
      CREATE FUNCTION club.fan_content_policy(_digest text,_action text,_version integer,_terms text[],_categories text[])
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE sid uuid;policy_row club.fan_content_policy_settings%ROWTYPE;
        allowed text[]:=ARRAY['sexual','sexual/minors','harassment','harassment/threatening','hate','hate/threatening',
          'violence','violence/graphic','self-harm','self-harm/intent','self-harm/instructions','illicit','illicit/violent'];
      BEGIN
        sid:=marketing.require_social_settings(_digest,'lefteria_fc');
        IF _action='write' THEN
          IF _terms IS NULL OR cardinality(_terms)>100 OR array_ndims(_terms)>1 OR
            EXISTS(SELECT 1 FROM unnest(_terms) t WHERE t IS NULL OR length(btrim(t)) NOT BETWEEN 1 AND 80 OR t~'[[:cntrl:]]' OR normalize(t,NFKC)!~'[[:alnum:]]') OR
            _categories IS NULL OR cardinality(_categories) NOT BETWEEN 1 AND 13 OR array_ndims(_categories)>1 OR
            array_position(_categories,NULL) IS NOT NULL OR NOT _categories<@allowed OR NOT 'sexual/minors'=ANY(_categories) OR
            cardinality(_categories)<>(SELECT count(DISTINCT c) FROM unnest(_categories) c)
            THEN RAISE EXCEPTION 'invalid_policy' USING ERRCODE='22023'; END IF;
          SELECT * INTO policy_row FROM club.fan_content_policy_settings WHERE id FOR UPDATE;
          IF _version IS DISTINCT FROM policy_row.version THEN RAISE EXCEPTION 'policy_changed' USING ERRCODE='40001'; END IF;
          UPDATE club.fan_content_policy_settings SET version=version+1,
            blocked_terms=ARRAY(SELECT DISTINCT btrim(t) FROM unnest(_terms) t ORDER BY btrim(t)),
            review_categories=ARRAY(SELECT c FROM unnest(_categories) c ORDER BY c),updated_at=clock_timestamp()
            WHERE id RETURNING * INTO policy_row;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,organization_id,action,outcome,reason_code)
            SELECT gen_random_uuid(),'admin',clock_timestamp(),admin_account_id,id,'lefteria_fc','admin.fan.content_policy','succeeded','updated'
              FROM identity.admin_sessions WHERE id=sid;
        ELSIF _action='read' THEN
          SELECT * INTO policy_row FROM club.fan_content_policy_settings WHERE id;
        ELSE RAISE EXCEPTION 'invalid_policy_action' USING ERRCODE='22023'; END IF;
        RETURN jsonb_build_object('version',policy_row.version,'blocked_terms',policy_row.blocked_terms,
          'review_categories',policy_row.review_categories,'updated_at',policy_row.updated_at,'worker_last_seen_at',policy_row.worker_last_seen_at,
          'queued_count',(SELECT count(*) FROM club.fan_content_checks c JOIN club.fan_community_posts p ON p.id=c.post_id
            WHERE p.deleted_at IS NULL AND p.publication_state='checking' AND p.revision=c.post_revision AND c.state IN ('queued','processing','retry')),
          'unavailable_count',(SELECT count(*) FROM club.fan_content_checks c JOIN club.fan_community_posts p ON p.id=c.post_id
            WHERE p.deleted_at IS NULL AND p.publication_state='checking' AND p.revision=c.post_revision AND c.state='unavailable'));
      END $f$;
      """;
}
