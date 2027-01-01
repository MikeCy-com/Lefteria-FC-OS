using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Read-only ordinary-repair lineage dossier for independent release inspection.
/// No source bytes, credentials, execution privilege or new publication authority.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270101110000_ZevCycleLineage")]
public sealed class ZevCycleLineage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION zev.cycle_lineage_packet(_id uuid,_revision integer) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $packet$
          SELECT jsonb_build_object(
            'schema_version',1,'repository','MikeCy-com/Lefteria-FC-OS',
            'cycle_id',c.id,'revision',b.revision,'source_pull_number',c.pull_number,
            'source_head_sha',c.head_sha,'check_id',c.check_id,'path',c.location->>'path',
            'draft_pull_number',p.draft_pull_number,'draft_head_sha',p.draft_head_sha,
            'base_branch',p.base_branch,'branch',p.branch,'bundle_sha256',b.bundle_sha256,
            'attestation_sha256',b.attestation_sha256,'report_sha256',d.report_sha256,
            'signer_sha256',b.signer_sha256,'payload',b.payload_text,'signature',b.signature,
            'reconciled_at',r.finished_at)
          FROM zev.engineering_cycles c
          JOIN zev.engineering_build_evidence b ON b.cycle_id=c.id AND b.revision=c.revision
          JOIN zev.engineering_build_dispatches x ON x.cycle_id=b.cycle_id AND x.revision=b.revision
          JOIN zev.engineering_publication_evidence p ON p.cycle_id=b.cycle_id AND p.revision=b.revision
          JOIN zev.engineering_publication_dispatches d ON d.cycle_id=b.cycle_id AND d.revision=b.revision
          JOIN LATERAL (SELECT a.finished_at FROM zev.engineering_publication_reconciliations a
            WHERE a.cycle_id=b.cycle_id AND a.revision=b.revision AND a.state='verified'
            ORDER BY a.attempt DESC LIMIT 1) r ON true
          WHERE c.id=_id AND c.revision=_revision AND c.state='awaiting_build'
            AND c.bundle_sha256=b.bundle_sha256 AND x.bundle_sha256=b.bundle_sha256
            AND d.bundle_sha256=b.bundle_sha256 AND x.state='verified' AND d.state='reported'
            AND d.draft_pull_number=p.draft_pull_number AND d.draft_head_sha=p.draft_head_sha
            AND d.approved_attestation_sha256=b.attestation_sha256 AND p.attestation_sha256=b.attestation_sha256
            AND b.attestation_sha256=encode(sha256(convert_to(b.payload_text,'UTF8')),'hex')
            AND d.report_sha256=encode(sha256(convert_to(b.payload_text||chr(10)||b.signature,'UTF8')),'hex')
            AND b.payload_text::jsonb->>'state'='profile_passed'
            AND b.payload_text::jsonb->'exit_code'='0'::jsonb
            AND zev.research_delegate_allowed(c.actor_id);
        $packet$;
        REVOKE ALL ON FUNCTION zev.cycle_lineage_packet(uuid,integer) FROM PUBLIC;
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION zev.cycle_lineage_packet(uuid,integer);
        """);
}
