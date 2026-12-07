using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207221000_MobileAnnouncementArchive")]
public sealed class MobileAnnouncementArchive : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION club.read_mobile_announcement_archive(
          _sid uuid,_generation bigint,_actor uuid,_phone text,_role text,_expires timestamptz,_offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $archive$
        DECLARE result jsonb;
        BEGIN
          IF _role IS NULL OR _role NOT IN ('parent','management') THEN
            RAISE EXCEPTION 'announcement_archive_denied' USING ERRCODE='42501';
          END IF;
          IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000 THEN
            RAISE EXCEPTION 'announcement_archive_invalid' USING ERRCODE='22023';
          END IF;
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
          -- This is the publication archive, independent of delivery preferences and read receipts.
          -- Apply current membership and publication state in the same statement as the projected rows.
          WITH rooms AS MATERIALIZED (
            SELECT r.value->>'organization_id' AS owner,r.value->>'id' AS id,r.value->>'name' AS name
            FROM jsonb_array_elements(club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') r(value)
          ), candidates AS MATERIALIZED (
            SELECT a.id,a.organization_id,a.group_id,r.name,a.title,
              CASE WHEN length(a.body)>240 THEN left(a.body,239)||'…' ELSE a.body END AS body,a.published_at
            FROM rooms r JOIN club.app_announcements a ON a.organization_id=r.owner AND a.group_id=r.id
            WHERE a.removed_at IS NULL
            ORDER BY a.published_at DESC,a.id DESC LIMIT 21 OFFSET _offset
          ), visible AS (
            SELECT * FROM candidates ORDER BY published_at DESC,id DESC LIMIT 20
          )
          SELECT jsonb_build_object('announcements',coalesce(jsonb_agg(jsonb_build_object(
            'id',v.id,'organization_id',v.organization_id,'group_id',v.group_id,'group_name',v.name,
            'title',v.title,'body',v.body,'published_at',v.published_at
          ) ORDER BY v.published_at DESC,v.id DESC),'[]'::jsonb),
          'next_offset',CASE WHEN (SELECT count(*) FROM candidates)>20 AND _offset<=99980 THEN _offset+20 END)
          INTO result FROM visible v;
          RETURN result;
        END $archive$;

        -- Fetch precisely the opened notice. Its identity stays valid across publication/removal of other notices.
        CREATE FUNCTION club.read_mobile_announcement_by_id(
          _sid uuid,_generation bigint,_actor uuid,_phone text,_role text,_expires timestamptz,
          _owner text,_group text,_notice text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $detail$
        DECLARE result jsonb;
        BEGIN
          IF _role IS NULL OR _role NOT IN ('parent','management') THEN
            RAISE EXCEPTION 'announcement_detail_denied' USING ERRCODE='42501';
          END IF;
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
          WITH rooms AS MATERIALIZED (
            SELECT r.value->>'organization_id' AS owner,r.value->>'id' AS group_id
            FROM jsonb_array_elements(club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') r(value)
          ), scoped AS (
            SELECT a.* FROM rooms r JOIN club.app_announcements a
              ON a.organization_id=r.owner AND a.group_id=r.group_id
            WHERE a.id=_notice AND a.organization_id=_owner AND a.group_id=_group AND a.removed_at IS NULL
          )
          SELECT jsonb_build_object('announcements',jsonb_build_array(jsonb_build_object(
            'id',a.id,'organization_id',a.organization_id,'group_id',a.group_id,'published_at',a.published_at,
            'title',a.title,'body',a.body,'status','published',
            'reactions',coalesce((SELECT jsonb_agg(jsonb_build_object('emoji',r.emoji,'count',r.n,'mine',r.mine)
              ORDER BY r.emoji COLLATE "C") FROM (SELECT e.emoji,count(*)::integer AS n,bool_or(e.actor_identity_id=_actor) AS mine
                FROM club.app_announcement_reactions e WHERE e.announcement_id=a.id GROUP BY e.emoji) r),'[]'::jsonb),
            'media',coalesce((SELECT jsonb_agg(jsonb_build_object('id',f.id,'kind',f.kind,'file_name',f.file_name,
              'content_type',f.content_type,'size',octet_length(f.content)) ORDER BY f.kind,f.created_at,f.id)
              FROM club.app_announcement_media f WHERE f.announcement_id=a.id),'[]'::jsonb)
          )),'next_offset',NULL) INTO result FROM scoped a;
          -- An absent, removed or unauthorized item has the same response.
          IF result IS NULL THEN RAISE EXCEPTION 'announcement_detail_denied' USING ERRCODE='42501'; END IF;
          RETURN result;
        END $detail$;
        REVOKE ALL ON FUNCTION club.read_mobile_announcement_by_id(uuid,bigint,uuid,text,text,timestamptz,text,text,text) FROM PUBLIC;
        REVOKE ALL ON FUNCTION club.read_mobile_announcement_archive(uuid,bigint,uuid,text,text,timestamptz,integer) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION club.read_mobile_announcement_by_id(uuid,bigint,uuid,text,text,timestamptz,text,text,text);
        DROP FUNCTION club.read_mobile_announcement_archive(uuid,bigint,uuid,text,text,timestamptz,integer);
        """);
}
