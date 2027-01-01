using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Read-only, separately provisioned review of a verified follow-up retest.
/// No ordinary publication mailbox, write permission or approval is created.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101070000_ZevEngineeringFollowupReview")]
public sealed class ZevEngineeringFollowupReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION zev.followup_review_packet(_request uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $packet$
          SELECT jsonb_build_object(
            'schema_version',1,'repository','MikeCy-com/Lefteria-FC-OS',
            'request_id',f.request_id,'cycle_id',f.cycle_id,'revision',f.revision,
            'source_pull_number',c.pull_number,'source_head_sha',c.head_sha,
            'draft_pull_number',p.draft_pull_number,'draft_head_sha',p.draft_head_sha,
            'base_branch',p.base_branch,'branch',p.branch,'bundle_sha256',f.bundle_sha256,
            'prior_bundle_sha256',b.bundle_sha256,'prior_attestation_sha256',p.attestation_sha256,
            'prior_candidate_blob_sha',b.payload_text::jsonb->>'candidate_blob_sha',
            'prior_receipt_sha256',b.payload_text::jsonb->>'receipt_sha256',
            'prior_signer_sha256',b.signer_sha256,'signer_sha256',d.signer_sha256,
            'payload',d.payload,'signature',d.signature)
          FROM zev.engineering_followup_builds d
          JOIN zev.engineering_followups f ON f.request_id=d.request_id
          JOIN zev.engineering_cycles c ON c.id=f.cycle_id
          JOIN zev.engineering_publication_evidence p ON p.cycle_id=f.cycle_id AND p.revision=f.revision
          JOIN zev.engineering_build_evidence b ON b.cycle_id=f.cycle_id AND b.revision=f.revision
          WHERE d.request_id=_request AND d.state='verified' AND d.revision=f.revision
            AND d.bundle_sha256=f.bundle_sha256
            AND d.payload::jsonb->>'state'='profile_passed' AND d.payload::jsonb->'exit_code'='0'::jsonb
            AND d.updated_at>=clock_timestamp()-interval '24 hours'
            AND zev.research_delegate_allowed(c.actor_id)
            AND zev.followup_build_live(d.request_id,clock_timestamp());
        $packet$;
        REVOKE ALL ON FUNCTION zev.followup_review_packet(uuid) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION zev.followup_review_packet(uuid);
        """);
}
