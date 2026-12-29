using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228064000_FootVersSafetyInbox")]
public sealed class FootVersSafetyInbox : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
      -- Repeat concerns can change first_at. Keep the original queue position
      -- independent of signal timestamps and assignment changes.
      ALTER TABLE club.footvers_safety_cases ADD COLUMN opened_at timestamptz;
      UPDATE club.footvers_safety_cases SET opened_at=first_at;
      ALTER TABLE club.footvers_safety_cases ALTER COLUMN opened_at SET NOT NULL,
        ALTER COLUMN opened_at SET DEFAULT clock_timestamp();
      DO $validate$
      BEGIN
        IF EXISTS(SELECT 1 FROM club.footvers_safety_cases WHERE opened_at IS DISTINCT FROM first_at)
          THEN RAISE EXCEPTION 'footvers_case_order_mismatch'; END IF;
      END $validate$;

      CREATE INDEX footvers_safety_opened ON club.footvers_safety_cases(club_id,opened_at,id);
      CREATE INDEX footvers_safety_assignment ON club.footvers_safety_cases(club_id,claimed_by,opened_at,id);
      CREATE INDEX footvers_safety_urgent ON club.footvers_safety_cases(club_id,escalated_at DESC,id DESC)
        WHERE escalated_at IS NOT NULL;

      CREATE FUNCTION club.footvers_safety_inbox(_digest text,_club text,_view text,_after uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; anchor_at timestamptz; result jsonb;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF _view IS NULL OR _view NOT IN ('overview','urgent','mine','unassigned','all')
            OR (_view='overview' AND _after IS NOT NULL)
          THEN RAISE EXCEPTION 'view' USING ERRCODE='22023'; END IF;

        -- Recheck the club, not the current assignment. Someone may have
        -- claimed the last case from the previous page in the meantime.
        IF _after IS NOT NULL THEN
          SELECT CASE WHEN _view='urgent' THEN escalated_at ELSE opened_at END INTO anchor_at
            FROM club.footvers_safety_cases WHERE club_id=_club AND id=_after;
          IF anchor_at IS NULL THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;

        -- A single statement keeps counts, initial view and visible rows consistent.
        WITH totals AS (
          SELECT count(*) AS total,count(*) FILTER(WHERE escalated_at IS NOT NULL) AS urgent,
            count(*) FILTER(WHERE claimed_by=actor) AS mine,count(*) FILTER(WHERE claimed_by IS NULL) AS unassigned
          FROM club.footvers_safety_cases WHERE club_id=_club
        ), selected AS (
          SELECT totals.*,CASE WHEN _view<>'overview' THEN _view
            WHEN urgent>0 THEN 'urgent' ELSE 'all' END AS mode FROM totals
        )
        SELECT jsonb_build_object('view',s.mode,'urgent',s.urgent,'mine',s.mine,
          'unassigned',s.unassigned,'total',s.total,'items',q.items,'next_after',q.next_after)
        INTO result FROM selected s CROSS JOIN LATERAL (
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',c.id,'version',c.version,'signals',c.signals,'first_at',c.first_at,'last_at',c.last_at,
            'assigned',c.claimed_by IS NOT NULL,'mine',coalesce(c.claimed_by=actor,false),
            'claimed_at',c.claimed_at,'escalated_at',c.escalated_at,'post_revision',c.post_revision,
            -- Same limited correlation as the existing revision review queue.
            'post_id',CASE WHEN EXISTS(
              SELECT 1 FROM club.footvers_post_reports r JOIN club.fan_community_posts p
                ON p.id=r.post_id AND p.revision=r.post_revision
              WHERE r.club_id=c.club_id AND r.post_id=c.post_id AND r.post_revision=c.post_revision
                AND r.reason='child_safety' AND r.dismissed_at IS NULL AND NOT p.is_story
                AND p.deleted_at IS NULL AND p.audience<>'private'
                AND p.publication_state='published' AND p.published_revision=p.revision
            ) THEN c.post_id END) ORDER BY c.rn) FILTER(WHERE c.rn<=20),'[]'::jsonb) AS items,
            CASE WHEN count(*)>20 THEN (array_agg(c.id ORDER BY c.rn))[20] END AS next_after
          FROM (
            (SELECT u.*,row_number() OVER (ORDER BY u.escalated_at DESC,u.id DESC) AS rn
             FROM club.footvers_safety_cases u
             WHERE s.mode='urgent' AND u.club_id=_club AND u.escalated_at IS NOT NULL
               AND (_after IS NULL OR (u.escalated_at,u.id)<(anchor_at,_after))
             ORDER BY u.escalated_at DESC,u.id DESC LIMIT 21)
            UNION ALL
            (SELECT a.*,row_number() OVER (ORDER BY a.opened_at,a.id) AS rn
             FROM club.footvers_safety_cases a
             WHERE a.club_id=_club AND (s.mode='all' OR (s.mode='mine' AND a.claimed_by=actor)
               OR (s.mode='unassigned' AND a.claimed_by IS NULL))
               AND (_after IS NULL OR (a.opened_at,a.id)>(anchor_at,_after))
             ORDER BY a.opened_at,a.id LIMIT 21)
          ) c
        ) q;
        RETURN result;
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_safety_inbox(text,text,text,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_inbox_requires_forward_recovery'; END $protect$;
      """);
}
