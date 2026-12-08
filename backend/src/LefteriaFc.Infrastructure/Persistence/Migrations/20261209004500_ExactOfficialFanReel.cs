using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209004500_ExactOfficialFanReel")]
public sealed class ExactOfficialFanReel : Migration
{
    // The published snapshot, visible comment count and current Fan's like must
    // be projected identically when opening a single Reel and browsing the list.
    private const string ExistingProjection = """
        r.published||jsonb_build_object('id',r.id,'organization_id',r.organization_id,
                  'published_at',r.published_at,'liked',EXISTS(SELECT 1 FROM club.official_reel_likes l WHERE l.reel_id=r.id AND l.fan_id=_fan),
                  'likes_count',(SELECT count(*) FROM club.official_reel_likes l WHERE l.reel_id=r.id),
                  'comments_count',(SELECT count(*) FROM club.visible_reel_comments(r.id,_fan)))
        """;

    private const string Card = "club.published_fan_reel_card(r,_fan)";
    private const string List = "IF _action='list' THEN";
    private const string DetailAndList = """
        IF _action='detail' THEN
            SELECT club.published_fan_reel_card(r,_fan) INTO entries
            FROM club.official_fan_reels r WHERE r.id=_reel AND r.published IS NOT NULL;
            RETURN entries;
          END IF;
          IF _action='list' THEN
        """;

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($$"""
          CREATE FUNCTION club.published_fan_reel_card(r club.official_fan_reels,_fan uuid)
          RETURNS jsonb LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $card$
            SELECT {{ExistingProjection}}
          $card$;
          REVOKE ALL ON FUNCTION club.published_fan_reel_card(club.official_fan_reels,uuid) FROM PUBLIC;
          """);
        ReplaceOnce(migrationBuilder, ExistingProjection, Card);
        ReplaceOnce(migrationBuilder, List, DetailAndList);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ReplaceOnce(migrationBuilder, DetailAndList, List);
        ReplaceOnce(migrationBuilder, Card, ExistingProjection);
        migrationBuilder.Sql("DROP FUNCTION club.published_fan_reel_card(club.official_fan_reels,uuid);");
    }

    // Preserve the function OID, current grants, and the shared role and session
    // checks on every path. Stop if that reviewed function has since changed.
    private static void ReplaceOnce(MigrationBuilder migrationBuilder, string before, string after) =>
        migrationBuilder.Sql($$"""
          DO $patch$
          DECLARE definition text:=pg_get_functiondef(
            'club.fan_reel_action(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer)'::regprocedure);
          BEGIN
            IF length(definition)-length(replace(definition,$old${{before}}$old$,''))<>length($old${{before}}$old$)
            THEN RAISE EXCEPTION 'official_fan_reel_anchor_missing_or_ambiguous'; END IF;
            EXECUTE replace(definition,$old${{before}}$old$,$new${{after}}$new$);
          END $patch$;
          """);
}
