namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanCommunitySharing
{
    private const string Posts = """
      CREATE FUNCTION club.fan_social_posts(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _action text,_post uuid,_version integer,_body text,_audience text,_slot integer,_image bytea,_view text,_offset integer,_author uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE post_row club.fan_community_posts%ROWTYPE;result jsonb;new_tags text[];occurred timestamptz:=clock_timestamp();
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action='feed' THEN
          IF _view IS NULL OR _view NOT IN ('for-you','following','mine') OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          WITH picked AS (SELECT p.*,row_number() OVER(ORDER BY coalesce(p.published_at,p.created_at) DESC,p.id DESC) rn
            FROM club.fan_community_posts p LEFT JOIN club.fan_network_members n ON n.identity_id=p.author_id
            WHERE p.deleted_at IS NULL AND (_author IS NULL OR n.member_id=_author) AND
              CASE WHEN _view='mine' THEN p.author_id=_id ELSE
                p.publication_state='published' AND p.published_revision=p.revision AND p.audience<>'private'
                AND club.fan_social_visible(_id,p.id) AND (_view='for-you' OR
                  club.fan_network_active(_id) AND EXISTS(SELECT 1 FROM club.fan_network_follows r WHERE r.sender=_id AND r.recipient=p.author_id AND r.state='active') OR
                  EXISTS(SELECT 1 FROM club.fan_social_target_follows f JOIN club.fan_social_player_links l ON l.player_id=f.target_id
                    WHERE f.fan_id=_id AND f.kind='player' AND l.fan_id=p.author_id AND club.fan_social_owns_player(l.fan_id,l.player_id))) END
            ORDER BY coalesce(p.published_at,p.created_at) DESC,p.id DESC OFFSET _offset LIMIT 21)
          SELECT jsonb_build_object('items',coalesce(jsonb_agg(club.fan_social_post_view((SELECT p FROM club.fan_community_posts p WHERE p.id=picked.id),_id)
              ORDER BY rn) FILTER(WHERE rn<=_offset+20),'[]'::jsonb),
              'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END) INTO result FROM picked;
          RETURN result;
        END IF;
        IF _post IS NULL OR _post='00000000-0000-0000-0000-000000000000' THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _action='read' THEN
          RETURN (SELECT club.fan_social_post_view(p,_id) FROM club.fan_community_posts p
            WHERE p.id=_post AND club.fan_social_visible(_id,p.id));
        END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||_post::text,0));
        SELECT * INTO post_row FROM club.fan_community_posts WHERE id=_post AND author_id=_id AND deleted_at IS NULL FOR UPDATE;
        IF _action='write' AND post_row.id IS NULL AND _version=0 THEN
          IF EXISTS(SELECT 1 FROM club.fan_community_posts WHERE id=_post) THEN RETURN NULL; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-posts/'||_id::text,0));
          IF (SELECT count(*) FROM club.fan_community_posts WHERE author_id=_id AND created_at>=occurred-interval '1 hour')>=10
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          IF _body IS NULL OR length(btrim(_body))>2000 OR translate(_body,chr(10)||chr(13)||chr(9),'')~'[[:cntrl:]]'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          INSERT INTO club.fan_community_posts(id,author_id,body,revision) VALUES(_post,_id,btrim(_body),1) RETURNING * INTO post_row;
        ELSE
          IF post_row.id IS NULL THEN RETURN NULL; END IF;
          -- A lost create receipt may be retried with the identical client UUID.
          IF _action='write' AND _version=0 AND post_row.revision=1 AND post_row.body=btrim(_body) AND post_row.audience='private'
            THEN RETURN club.fan_social_post_view(post_row,_id); END IF;
          IF _version IS DISTINCT FROM post_row.revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF _action NOT IN ('delete','video_remove') AND EXISTS(SELECT 1 FROM club.fan_social_video_jobs v
            WHERE v.id=post_row.video_id AND v.state IN ('quarantined','processing')) THEN RAISE EXCEPTION 'processing' USING ERRCODE='40001'; END IF;
          IF _action='write' THEN
            IF _body IS NULL OR length(btrim(_body))>2000 OR translate(_body,chr(10)||chr(13)||chr(9),'')~'[[:cntrl:]]'
              THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            UPDATE club.fan_community_posts SET body=btrim(_body),revision=revision+1,changed_at=occurred,
              publication_state='draft',published_revision=NULL,published_at=NULL WHERE id=_post RETURNING * INTO post_row;
          ELSIF _action='publication' THEN
            IF _audience IS NULL OR _audience NOT IN ('private','public','followers','friends') THEN RAISE EXCEPTION 'audience' USING ERRCODE='22023'; END IF;
            IF _audience<>'private' THEN
              IF NOT club.fan_network_active(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
              IF post_row.body='' AND post_row.video_id IS NULL AND NOT EXISTS(SELECT 1 FROM club.fan_community_post_images WHERE post_id=_post)
                OR post_row.video_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM club.fan_social_video_jobs WHERE id=post_row.video_id AND state='ready')
                THEN RAISE EXCEPTION 'media_not_ready' USING ERRCODE='22023'; END IF;
            END IF;
            UPDATE club.fan_community_posts SET audience=_audience,publication_state=CASE WHEN _audience='private' THEN 'draft' ELSE 'pending' END,
              published_revision=NULL,published_at=NULL,revision=revision+1,changed_at=occurred WHERE id=_post RETURNING * INTO post_row;
          ELSIF _action IN ('image_set','image_remove') THEN
            IF _slot IS NULL OR _slot NOT BETWEEN 1 AND 4 THEN RAISE EXCEPTION 'slot' USING ERRCODE='22023'; END IF;
            IF _action='image_set' THEN
              IF NOT club.fan_community_adult(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
              IF _image IS NULL OR octet_length(_image) NOT BETWEEN 4 AND 1048576 OR substring(_image FROM 1 FOR 2)<>decode('ffd8','hex')
                OR substring(_image FROM octet_length(_image)-1 FOR 2)<>decode('ffd9','hex') THEN RAISE EXCEPTION 'image' USING ERRCODE='22023'; END IF;
              PERFORM pg_advisory_xact_lock(hashtextextended('fan-posts/'||_id::text,0));
              IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id AND action IN ('mobile.fan.post','mobile.fan.social')
                AND reason_code IN ('attach','image_set') AND occurred_at>=occurred-interval '24 hours')>=8
                OR (SELECT count(*) FROM club.fan_community_post_images i JOIN club.fan_community_posts image_post ON image_post.id=i.post_id WHERE image_post.author_id=_id)>=500
                  AND NOT EXISTS(SELECT 1 FROM club.fan_community_post_images WHERE post_id=_post AND slot=_slot)
                THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
              INSERT INTO club.fan_community_post_images(post_id,slot,sanitized_jpeg) VALUES(_post,_slot,_image)
                ON CONFLICT(post_id,slot) DO UPDATE SET sanitized_jpeg=excluded.sanitized_jpeg;
            ELSE DELETE FROM club.fan_community_post_images WHERE post_id=_post AND slot=_slot; END IF;
            UPDATE club.fan_community_posts SET revision=revision+1,changed_at=occurred,publication_state='draft',published_revision=NULL,published_at=NULL
              WHERE id=_post RETURNING * INTO post_row;
          ELSIF _action IN ('delete','video_remove') THEN
            IF _action='video_remove' AND (post_row.video_id IS NULL OR post_row.video_id::text IS DISTINCT FROM _body) THEN RETURN NULL; END IF;
            UPDATE club.fan_social_video_jobs SET state='discarded',lease_token=NULL,lease_expires_at=NULL,finished_at=occurred
              WHERE post_id=_post AND state<>'discarded';
            DELETE FROM club.fan_social_video_sources WHERE job_id IN(SELECT id FROM club.fan_social_video_jobs WHERE post_id=_post);
            DELETE FROM club.fan_social_video_results WHERE job_id IN(SELECT id FROM club.fan_social_video_jobs WHERE post_id=_post);
            IF _action='delete' THEN DELETE FROM club.fan_community_post_images WHERE post_id=_post; END IF;
            UPDATE club.fan_community_posts SET revision=revision+1,changed_at=occurred,publication_state='draft',published_revision=NULL,published_at=NULL,video_id=NULL,
              deleted_at=CASE WHEN _action='delete' THEN occurred END,body=CASE WHEN _action='delete' THEN '' ELSE body END,
              tags=CASE WHEN _action='delete' THEN ARRAY[]::text[] ELSE tags END WHERE id=_post RETURNING * INTO post_row;
          ELSE RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        END IF;
        IF _action='write' THEN
          SELECT coalesce(array_agg(tag ORDER BY tag),ARRAY[]::text[]) INTO new_tags FROM
            (SELECT DISTINCT lower(matches[1]) AS tag FROM regexp_matches(post_row.body,'#([[:alnum:]_]{1,64})','g') AS capture(matches) LIMIT 21) s;
          IF cardinality(new_tags)>20 THEN RAISE EXCEPTION 'tags' USING ERRCODE='22023'; END IF;
          UPDATE club.fan_community_posts SET tags=new_tags WHERE id=_post RETURNING * INTO post_row;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',occurred,_id,_sid,'mobile.fan.social','succeeded',_action);
        IF _action='delete' THEN RETURN jsonb_build_object('deleted',true); END IF;
        RETURN club.fan_social_post_view(post_row,_id);
      END $f$;

      CREATE FUNCTION club.fan_social_media(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _post uuid,_slot integer,_video uuid,_kind text) RETURNS bytea
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _kind='image' AND _slot BETWEEN 1 AND 4 THEN
          RETURN (SELECT i.sanitized_jpeg FROM club.fan_community_post_images i JOIN club.fan_community_posts p ON p.id=i.post_id
            WHERE p.id=_post AND i.slot=_slot AND club.fan_social_visible(_id,p.id) AND club.fan_community_adult(p.author_id));
        ELSIF _kind IN ('content','thumbnail') THEN
          RETURN (SELECT CASE WHEN _kind='content' THEN r.mp4 ELSE r.thumbnail END FROM club.fan_community_posts p
            JOIN club.fan_social_video_jobs v ON v.id=p.video_id AND v.post_id=p.id AND v.state='ready'
            JOIN club.fan_social_video_results r ON r.job_id=v.id
            WHERE p.id=_post AND v.id=_video AND club.fan_social_visible(_id,p.id) AND club.fan_community_adult(p.author_id));
        END IF;
        RAISE EXCEPTION 'invalid' USING ERRCODE='22023';
      END $f$;

      CREATE FUNCTION club.fan_social_engagement(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _action text,_post uuid,_comment uuid,_parent uuid,_body text,_liked boolean,_offset integer) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE comment_row club.fan_social_comments%ROWTYPE;result jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        -- Withdrawing one's own words must remain possible after a block or post withdrawal.
        -- This branch returns no hidden post/comment data and cannot remove another author's text.
        IF _action='remove' THEN
          SELECT * INTO comment_row FROM club.fan_social_comments WHERE id=_comment AND post_id=_post AND fan_id=_id FOR UPDATE;
          IF comment_row.id IS NULL THEN RETURN NULL; END IF;
          UPDATE club.fan_social_comments SET state='removed' WHERE id=_comment;
          RETURN 'true'::jsonb;
        END IF;
        PERFORM 1 FROM club.fan_community_posts WHERE id=_post AND deleted_at IS NULL FOR SHARE;
        IF NOT club.fan_social_visible(_id,_post) THEN RETURN NULL; END IF;
        IF _action='comments' THEN
          IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 THEN RAISE EXCEPTION 'offset' USING ERRCODE='22023'; END IF;
          WITH picked AS(SELECT c.*,row_number() OVER(ORDER BY c.created_at,c.id) rn FROM club.fan_social_comments c
            WHERE c.post_id=_post AND club.fan_social_comment_visible(_id,c.id) ORDER BY c.created_at,c.id OFFSET _offset LIMIT 21)
          SELECT jsonb_build_object('items',coalesce(jsonb_agg(jsonb_build_object('id',id,'parent_id',parent_id,'body',body,
            'author_name',CASE WHEN fan_id=_id THEN 'Εσύ' ELSE coalesce((SELECT submitted_name FROM club.fan_network_members n WHERE n.identity_id=fan_id
              AND n.discoverable AND club.fan_network_active(fan_id)),'Φίλαθλος') END,
            'own',fan_id=_id,'state',state,'created_at',created_at) ORDER BY rn) FILTER(WHERE rn<=_offset+20),'[]'::jsonb),
            'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END) INTO result FROM picked;
          RETURN result;
        END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/engagement/'||_id::text,0));
        IF _action='like' THEN
          IF _liked IS NULL THEN RAISE EXCEPTION 'liked' USING ERRCODE='22023'; END IF;
          IF _liked THEN INSERT INTO club.fan_social_likes VALUES(_post,_id) ON CONFLICT DO NOTHING;
          ELSE DELETE FROM club.fan_social_likes WHERE post_id=_post AND fan_id=_id; END IF;
          RETURN jsonb_build_object('liked',_liked,'likes_count',(SELECT count(*) FROM club.fan_social_likes WHERE post_id=_post));
        END IF;
        SELECT * INTO comment_row FROM club.fan_social_comments WHERE id=_comment AND post_id=_post FOR UPDATE;
        IF _action IS DISTINCT FROM 'comment' OR _comment IS NULL OR _body IS NULL OR length(btrim(_body)) NOT BETWEEN 1 AND 1000
          OR translate(_body,chr(10)||chr(13)||chr(9),'')~'[[:cntrl:]]' THEN RAISE EXCEPTION 'comment' USING ERRCODE='22023'; END IF;
        IF EXISTS(SELECT 1 FROM club.fan_network_members WHERE identity_id=_id AND state='suspended') THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        IF _parent IS NOT NULL AND NOT EXISTS(SELECT 1 FROM club.fan_social_comments WHERE id=_parent AND post_id=_post AND parent_id IS NULL AND state='approved'
          AND club.fan_social_comment_visible(_id,id)) THEN RETURN NULL; END IF;
        IF comment_row.id IS NOT NULL THEN
          IF comment_row.fan_id<>_id OR comment_row.parent_id IS DISTINCT FROM _parent OR comment_row.body<>btrim(_body) OR comment_row.state='removed'
            THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        ELSE
          IF (SELECT count(*) FROM club.fan_social_comments WHERE fan_id=_id AND created_at>=clock_timestamp()-interval '1 hour')>=30
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.fan_social_comments(id,post_id,fan_id,parent_id,body) VALUES(_comment,_post,_id,_parent,btrim(_body)) RETURNING * INTO comment_row;
        END IF;
        RETURN jsonb_build_object('id',comment_row.id,'parent_id',comment_row.parent_id,'body',comment_row.body,'author_name','Εσύ','own',true,'state',comment_row.state,'created_at',comment_row.created_at);
      END $f$;
      """;
}
