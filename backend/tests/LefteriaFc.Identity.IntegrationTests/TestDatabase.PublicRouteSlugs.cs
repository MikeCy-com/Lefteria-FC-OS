using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class TestDatabase
{
    public async Task AssertPublicRouteSlugRegistryAsync()
    {
        await using var context = CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.Database.ExecuteSqlRawAsync("""
            DO $checks$
            DECLARE
              org text := 'lefteria_fc_academy';
              kind text := 'academy-group';
            BEGIN
              PERFORM public_content.reserve_route_legacy_id(kind,'el','omada');
              IF public_content.claim_route_slug(kind,org,'el','first','Ομάδα') <> 'omada-2'
                OR public_content.claim_route_slug(kind,org,'el','second','ΟΜΑΔΑ') <> 'omada-3'
                OR public_content.claim_route_slug(kind,org,'el','first','Ομάδα') <> 'omada-2'
                THEN RAISE EXCEPTION 'Readable legacy URL or duplicate mishandled'; END IF;
              IF public_content.claim_route_slug(kind,org,'el','first','Νέα ομάδα') <> 'nea-omada'
                OR public_content.claim_route_slug(kind,org,'el','third','Ομάδα') <> 'omada-4'
                THEN RAISE EXCEPTION 'Rename or subsequent collision mismatch'; END IF;
              IF NOT EXISTS (SELECT 1 FROM public_content.route_slug_aliases WHERE route_kind=kind AND organization_id=org
                  AND entity_id='first' AND slug='omada-2' AND NOT is_current)
                THEN RAISE EXCEPTION 'Renamed route lost its permanent reservation'; END IF;
              IF public_content.claim_route_slug(kind,org,'el','first','Ομάδα') <> 'omada-2'
                OR public_content.claim_route_slug(kind,org,'el','static-name','registration') <> 'registration-2'
                OR public_content.claim_route_slug('staff','lefteria_fc','el','namesake','Ομάδα') <> 'omada'
                -- The real EL fixture now reserves its original raw 'match'
                -- bookmark. Isolate the UUID stem behavior in an unused locale.
                OR public_content.claim_route_slug('match','lefteria_fc','en','id','2a3babd8-3e4a-4928-956f-c68025141dfe') <> 'match'
                OR NOT EXISTS (SELECT 1 FROM public_content.route_legacy_names
                    WHERE route_kind='match' AND locale='el' AND slug='match')
                THEN RAISE EXCEPTION 'Static route, UUID fallback or namespace mishandled'; END IF;
              BEGIN
                PERFORM public_content.reserve_route_legacy_id(kind,'el','omada-2');
                RAISE EXCEPTION 'New bare ID shadowed a permanent route';
              EXCEPTION WHEN unique_violation THEN
                IF SQLERRM<>'route_slug_legacy_collision' THEN RAISE; END IF;
              END;
            END $checks$;
            """);
        try { await ExecuteMigrationOperationsAsync(context, "PublicRouteSlugRegistry", true); }
        catch (PostgresException error) when (error.SqlState == "P0001" &&
            error.MessageText == "public_route_history_requires_forward_recovery")
        { await transaction.RollbackAsync(); return; }
        throw new InvalidOperationException("Reserved public URLs must survive rollback.");
    }
}
