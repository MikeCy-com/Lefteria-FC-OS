namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanSocialDiscovery
{
    private const string Day = """
      -- A direct visit to the official video library still uses the original endpoint.
      CREATE FUNCTION club.fan_social_feed_videos(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_view text,_tag text,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;hidden text[];chosen text[];topic text;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _view IS NULL OR _view NOT IN ('for-you','following','topics','tag') OR (_view='tag')<>(_tag IS NOT NULL)
          OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 THEN
          RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        IF _view='tag' THEN
          topic:=club.fan_social_tag(_tag);
          IF length(_tag)>128 OR topic COLLATE "C" !~ '^[a-z0-9_α-ωάέήίόύώϊϋΐΰ]{1,64}$' THEN
            RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        END IF;
        SELECT followed,muted INTO chosen,hidden FROM club.fan_social_interests WHERE fan_id=_id;
        chosen:=coalesce(chosen,ARRAY[]::text[]);hidden:=coalesce(hidden,ARRAY[]::text[]);
        WITH picked AS (
          SELECT r.id,r.published_at FROM club.official_fan_reels r
          LEFT JOIN marketing.fan_feed_mix config ON config.organization_id=r.organization_id
          CROSS JOIN LATERAL (SELECT club.fan_social_tags(concat_ws(' ',r.published->>'title',r.published->>'caption')) AS tags) t
          WHERE r.published IS NOT NULL AND r.published_at<=statement_timestamp()
            AND (cardinality(hidden)=0 OR NOT (t.tags && hidden))
            AND ((_view='following' AND EXISTS(SELECT 1 FROM club.fan_social_target_follows f WHERE f.fan_id=_id
              AND f.kind='official' AND f.target_id=r.organization_id)) OR (
              coalesce((config.published->>'club_share')::int,1)>0 AND coalesce((config.published->>'reels')::int,1)>0
              AND CASE _view WHEN 'for-you' THEN true WHEN 'tag' THEN t.tags @> ARRAY[topic]
                ELSE cardinality(chosen)>0 AND t.tags && chosen END))
          ORDER BY r.published_at DESC,r.id DESC OFFSET _offset LIMIT 21
        ), numbered AS (SELECT id,row_number() OVER(ORDER BY published_at DESC,id DESC) AS rn FROM picked)
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(club.published_fan_reel_card(r,_id) ORDER BY n.rn)
          FILTER(WHERE n.rn<=20),'[]'::jsonb),'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END)
        INTO result FROM numbered n JOIN club.official_fan_reels r ON r.id=n.id;
        RETURN result;
      END $f$;

      -- Return references and approved portraits, never new media copies or direct video URLs.
      CREATE FUNCTION club.fan_social_day(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE cutoff timestamptz:=statement_timestamp();chosen text[];hidden text[];result jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        SELECT followed,muted INTO chosen,hidden FROM club.fan_social_interests WHERE fan_id=_id;
        chosen:=coalesce(chosen,ARRAY[]::text[]);hidden:=coalesce(hidden,ARRAY[]::text[]);
        WITH recent AS MATERIALIZED (
          SELECT p.id,p.author_id,p.published_at,club.fan_social_tags(p.body) AS tags
          FROM club.fan_community_posts p
          WHERE p.deleted_at IS NULL AND p.publication_state='published' AND p.published_revision=p.revision
            AND p.audience<>'private' AND p.published_at>cutoff-interval '24 hours' AND p.published_at<=cutoff
            AND club.fan_network_active(p.author_id) AND club.fan_social_visible(_id,p.id)
            AND (p.video_id IS NULL OR EXISTS(SELECT 1 FROM club.fan_social_video_jobs v WHERE v.id=p.video_id AND v.state='ready'))
            AND (cardinality(hidden)=0 OR NOT (club.fan_social_tags(p.body) && hidden))
          ORDER BY p.published_at DESC,p.id DESC LIMIT 300
        ), unique_fans AS (
          SELECT DISTINCT ON (author_id) * FROM recent ORDER BY author_id,published_at DESC,id DESC
        ), top_fans AS MATERIALIZED (
          SELECT r.*,CASE WHEN EXISTS(SELECT 1 FROM club.fan_network_follows f WHERE f.sender=_id
              AND f.recipient=r.author_id AND f.state='active' AND club.fan_network_active(_id)) THEN 2
            WHEN r.tags && chosen THEN 1 ELSE 0 END AS priority
          FROM unique_fans r ORDER BY priority DESC,r.published_at DESC,r.id DESC LIMIT 12
        ), official AS (
          SELECT DISTINCT ON(r.organization_id) r.id,r.organization_id,r.published_at
          FROM club.official_fan_reels r LEFT JOIN marketing.fan_feed_mix config ON config.organization_id=r.organization_id
          WHERE r.published IS NOT NULL AND r.published_at>cutoff-interval '24 hours' AND r.published_at<=cutoff
            AND coalesce((config.published->>'club_share')::int,1)>0 AND coalesce((config.published->>'reels')::int,1)>0
            AND (cardinality(hidden)=0 OR NOT
              (club.fan_social_tags(concat_ws(' ',r.published->>'title',r.published->>'caption')) && hidden))
            AND NOT EXISTS(SELECT 1 FROM marketing.fan_ad_placements a WHERE a.organization_id=r.organization_id
              AND a.published->>'source_kind'='reel' AND a.published->>'source_id'=r.id::text
              AND marketing.fan_ad_public(a,cutoff) IS NOT NULL)
          ORDER BY r.organization_id,r.published_at DESC,r.id DESC
        ), cards AS (
          SELECT p.id,p.published_at,t.priority,'post' AS kind,p.revision,NULL::text AS organization_id,
            CASE WHEN p.video_id IS NOT NULL THEN 'video'
              WHEN EXISTS(SELECT 1 FROM club.fan_community_post_images i WHERE i.post_id=p.id) THEN 'photo'
              ELSE 'text' END AS format,club.fan_social_post_view(p,_id)->'author' AS author
          FROM top_fans t JOIN club.fan_community_posts p ON p.id=t.id
          UNION ALL
          SELECT id,published_at,3,'reel',NULL,organization_id,'video',NULL FROM official
        ), picked AS (SELECT * FROM cards ORDER BY priority DESC,published_at DESC,id DESC LIMIT 12)
        SELECT jsonb_build_object('server_time',cutoff,'items',coalesce(jsonb_agg(
          jsonb_build_object('kind',kind,'id',id,'published_at',published_at,'revision',revision,
            'organization_id',organization_id,'format',format,'name',author->>'display_name','avatar_url',author->>'avatar_url')
          ORDER BY priority DESC,published_at DESC,id DESC),'[]'::jsonb)) INTO result FROM picked;
        RETURN result;
      END $f$;
      """;
}
