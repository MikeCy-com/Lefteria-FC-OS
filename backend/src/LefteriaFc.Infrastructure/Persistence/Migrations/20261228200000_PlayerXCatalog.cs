using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228200000_PlayerXCatalog")]
public sealed class PlayerXCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- School-only discovery. Bodies, visuals and approval evidence remain
        -- behind the existing item-specific revision and inspection endpoints.
        CREATE FUNCTION hub.playerx_catalog(_digest text, _owner text, _query text, _state text,
            _kind text, _audience text, _offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $catalog$
        DECLARE result jsonb;
        BEGIN
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          IF _query IS NULL OR length(_query)>100 OR _query ~ '[[:cntrl:]]'
             OR _state IS NULL OR _state NOT IN ('all','ai_draft','review_required','approved','published','rejected')
             OR _kind IS NULL OR _kind NOT IN ('all','course','article','video','visual','drill')
             OR _audience IS NULL OR _audience NOT IN ('all','parent','player')
             OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 1000000 OR _offset % 20 <> 0 THEN
            RAISE EXCEPTION 'invalid_catalog_filter' USING ERRCODE='22023';
          END IF;

          WITH matches AS MATERIALIZED (
            SELECT c.id,c.organization_id,c.kind,c.title,c.status,c.version,c.provenance,
                   c.audience_parent,c.audience_player,c.age_min,c.age_max,c.updated_at AS changed_at
            FROM hub.content c
            WHERE c.organization_id=_owner
              AND (_kind='all' OR c.kind=_kind)
              AND (_audience='all' OR (_audience='player' AND c.audience_player)
                                   OR (_audience='parent' AND c.audience_parent))
              AND (_query='' OR strpos(lower(c.title),lower(_query))>0)
          ), page AS (
            SELECT * FROM matches WHERE _state='all' OR status=_state
             ORDER BY changed_at DESC,id LIMIT 20 OFFSET _offset
          )
          SELECT jsonb_build_object(
            'organization_id',_owner,'offset',_offset,
            'total',count(*),'drafts',count(*) FILTER(WHERE status='ai_draft'),
            'review',count(*) FILTER(WHERE status='review_required'),
            'approved',count(*) FILTER(WHERE status='approved'),
            'published',count(*) FILTER(WHERE status='published'),
            'rejected',count(*) FILTER(WHERE status='rejected'),
            'items',coalesce((SELECT jsonb_agg(p ORDER BY p.changed_at DESC,p.id) FROM page p),'[]'::jsonb)
          ) INTO result FROM matches;
          RETURN result;
        END $catalog$;
        REVOKE ALL ON FUNCTION hub.playerx_catalog(text,text,text,text,text,text,integer) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        "DROP FUNCTION hub.playerx_catalog(text,text,text,text,text,text,integer);");
}
