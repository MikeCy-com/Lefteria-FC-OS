namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanStoriesAndMessages
{
    private const string Stories = """
      -- Keep the original audience and ready-video rules. The general post API may expose
      -- a story only to its own author for draft management and private history.
      ALTER FUNCTION club.fan_social_visible(uuid,uuid) RENAME TO fan_social_audience_visible;
      CREATE FUNCTION club.fan_social_visible(_viewer uuid,_post uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(SELECT 1 FROM club.fan_community_posts p WHERE p.id=_post
          AND (NOT p.is_story OR p.author_id=_viewer) AND club.fan_social_audience_visible(_viewer,_post));
      $f$;
      CREATE FUNCTION club.fan_social_story_live(_viewer uuid,_p club.fan_community_posts) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT coalesce(_p.is_story AND _p.deleted_at IS NULL AND _p.publication_state='published'
          AND _p.published_revision=_p.revision AND _p.audience<>'private'
          AND _p.published_at<=statement_timestamp() AND _p.published_at>statement_timestamp()-interval '24 hours'
          AND club.fan_network_active(_p.author_id) AND club.fan_social_audience_visible(_viewer,_p.id)
          AND (_p.author_id=_viewer OR club.fan_social_topic_allowed(_viewer,_p.body))
          AND (_p.video_id IS NULL OR EXISTS(SELECT 1 FROM club.fan_social_video_jobs v
            WHERE v.id=_p.video_id AND v.post_id=_p.id AND v.state='ready')),false);
      $f$;
      CREATE FUNCTION club.fan_social_story_portrait(_viewer uuid,_author uuid) RETURNS text
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT '/api/uploads/avatars/'||c.portrait FROM club.fan_social_choices c
          JOIN club.fan_network_members n ON n.identity_id=c.fan_id
          WHERE c.fan_id=_author AND c.portrait=club.fan_social_portrait(_author)
            AND (_viewer=_author OR (club.fan_network_active(_viewer) AND NOT club.fan_network_hidden(_viewer,_author)
              AND (n.discoverable OR EXISTS(SELECT 1 FROM club.fan_network_follows r
                WHERE r.sender=_viewer AND r.recipient=_author AND r.state='active'))));
      $f$;
      ALTER FUNCTION club.fan_social_post_view(club.fan_community_posts,uuid) RENAME TO fan_social_regular_view;
      CREATE FUNCTION club.fan_social_post_view(_post club.fan_community_posts,_viewer uuid) RETURNS jsonb
      LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE card jsonb;
      BEGIN
        IF NOT _post.is_story THEN RETURN club.fan_social_regular_view(_post,_viewer); END IF;
        IF _viewer IS NOT NULL AND _viewer<>_post.author_id AND NOT club.fan_social_story_live(_viewer,_post) THEN RETURN NULL; END IF;
        card:=club.fan_social_post_base(_post,_viewer);
        RETURN card || jsonb_build_object('is_story',true,'signals',NULL,'liked',false,'likes_count',0,'comments_count',0,
          'story_expires_at',CASE WHEN _post.publication_state='published' AND _post.published_revision=_post.revision
            THEN _post.published_at+interval '24 hours' END,
          'story_active',CASE WHEN _viewer IS NOT NULL THEN club.fan_social_story_live(_viewer,_post) ELSE false END,
          'tags',(club.fan_social_tags(_post.body))[1:20],
          'author',(card->'author')||jsonb_build_object('avatar_url',CASE WHEN _viewer IS NOT NULL
            THEN club.fan_social_story_portrait(_viewer,_post.author_id) END));
      END $f$;

      CREATE FUNCTION club.fan_social_stories(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 THEN RAISE EXCEPTION 'offset' USING ERRCODE='22023'; END IF;
        WITH eligible AS (
          SELECT p.id,p.revision,p.published_at,p.author_id,
            max(p.published_at) OVER(PARTITION BY p.author_id) AS latest,
            CASE WHEN p.author_id=_id THEN 0
              WHEN EXISTS(SELECT 1 FROM club.fan_network_follows f WHERE f.sender=_id AND f.recipient=p.author_id
                AND f.state='active' AND club.fan_network_active(_id)) THEN 1 ELSE 2 END AS priority
          FROM club.fan_community_posts p
          WHERE p.is_story AND p.deleted_at IS NULL AND p.publication_state='published'
            AND p.published_at>statement_timestamp()-interval '24 hours' AND club.fan_social_story_live(_id,p)
        ), picked AS (
          SELECT e.*,row_number() OVER(ORDER BY priority,latest DESC,author_id,published_at,id) rn FROM eligible e
          ORDER BY priority,latest DESC,author_id,published_at,id OFFSET _offset LIMIT 21
        )
        SELECT jsonb_build_object('server_time',statement_timestamp(),
          'items',coalesce(jsonb_agg(jsonb_build_object('id',s.id,'revision',s.revision,'member_id',n.member_id,
            'name',n.submitted_name,'own',s.author_id=_id,'expires_at',s.published_at+interval '24 hours',
            'avatar_url',club.fan_social_story_portrait(_id,s.author_id)) ORDER BY rn)
              FILTER(WHERE rn<=_offset+20),'[]'::jsonb),
          'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END)
        INTO result FROM picked s JOIN club.fan_network_members n ON n.identity_id=s.author_id;
        RETURN result;
      END $f$;

      CREATE FUNCTION club.fan_social_source_view(_viewer uuid,_p club.fan_community_posts) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('server_time',statement_timestamp(),
          'expires_at',CASE WHEN _p.is_story THEN _p.published_at+interval '24 hours' END,
          'post',club.fan_social_post_view(_p,_viewer),
          'can_reply',_p.is_story AND _viewer<>_p.author_id AND club.fan_social_chat_allowed(_viewer,_p.author_id)
            AND club.fan_social_topic_allowed(_p.author_id,_p.body));
      $f$;
      CREATE FUNCTION club.fan_social_story(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_post uuid,_revision integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        RETURN (SELECT club.fan_social_source_view(_id,p) FROM club.fan_community_posts p
          WHERE p.id=_post AND p.revision=_revision AND club.fan_social_story_live(_id,p));
      END $f$;
      """;
}
