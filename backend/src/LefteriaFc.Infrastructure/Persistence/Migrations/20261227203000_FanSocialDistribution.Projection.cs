namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanSocialDistribution
{
    private const string Projection = """
      CREATE FUNCTION club.fan_social_open_source(_viewer uuid,_p club.fan_community_posts) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT coalesce(_p.deleted_at IS NULL AND _p.publication_state='published' AND _p.published_revision=_p.revision
          AND _p.audience='public' AND club.fan_network_active(_p.author_id) AND club.fan_social_visible(_viewer,_p.id)
          AND (_p.video_id IS NULL OR EXISTS(SELECT 1 FROM club.fan_social_video_jobs v WHERE v.id=_p.video_id AND v.state='ready')),false);
      $f$;
      CREATE FUNCTION club.fan_social_repost_visible(_viewer uuid,_author uuid,_reposter uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT club.fan_network_active(_reposter) AND NOT club.fan_network_hidden(_viewer,_reposter)
          AND NOT club.fan_network_hidden(_author,_reposter)
          AND (_viewer=_reposter OR EXISTS(SELECT 1 FROM club.fan_network_follows r
            WHERE r.sender=_viewer AND r.recipient=_reposter AND r.state='active')
            OR EXISTS(SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=_reposter AND n.discoverable));
      $f$;

      -- Keep the approved moderation projection intact, including the null-viewer moderator path.
      ALTER FUNCTION club.fan_social_post_view(club.fan_community_posts,uuid) RENAME TO fan_social_post_base;
      CREATE FUNCTION club.fan_social_post_view(_post club.fan_community_posts,_viewer uuid) RETURNS jsonb
      LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE card jsonb;settings club.fan_social_choices%ROWTYPE;relation text;active boolean;is_open boolean;
        followable boolean:=false;image text;via jsonb;total bigint:=0;marked boolean:=false;
      BEGIN
        card:=club.fan_social_post_base(_post,_viewer);
        IF _viewer IS NULL THEN RETURN card; END IF;
        IF NOT club.fan_social_visible(_viewer,_post.id) THEN RETURN NULL; END IF;
        SELECT * INTO settings FROM club.fan_social_choices WHERE fan_id=_post.author_id;
        active:=club.fan_network_active(_viewer);
        is_open:=club.fan_social_open_source(_viewer,_post);
        IF active AND _viewer<>_post.author_id AND club.fan_network_active(_post.author_id)
          AND NOT club.fan_network_hidden(_viewer,_post.author_id) THEN
          SELECT state INTO relation FROM club.fan_network_follows WHERE sender=_viewer AND recipient=_post.author_id;
          SELECT n.allow_follows AND (n.discoverable OR relation IS NOT NULL OR EXISTS(SELECT 1 FROM club.fan_network_follows r
            WHERE r.sender=_post.author_id AND r.recipient=_viewer)) INTO followable
            FROM club.fan_network_members n WHERE n.identity_id=_post.author_id;
        END IF;
        IF settings.portrait IS NOT NULL AND settings.portrait=club.fan_social_portrait(_post.author_id)
          AND (_viewer=_post.author_id OR (active AND club.fan_network_active(_post.author_id)
            AND EXISTS(SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=_post.author_id AND (n.discoverable OR relation='active'))))
          THEN image:='/api/uploads/avatars/'||settings.portrait; END IF;
        IF is_open AND active AND coalesce(settings.reposts,true) THEN
          SELECT count(*),coalesce(bool_or(m.fan_id=_viewer),false) INTO total,marked FROM club.fan_social_marks m
            WHERE m.post_id=_post.id AND m.post_revision=_post.revision AND m.kind='repost'
            AND club.fan_social_repost_visible(_viewer,_post.author_id,m.fan_id);
          SELECT jsonb_build_object('member_id',n.member_id,'handle',p.handle) INTO via
            FROM club.fan_social_marks m JOIN club.fan_network_members n ON n.identity_id=m.fan_id
            JOIN club.fan_community_profiles p ON p.identity_id=m.fan_id
            JOIN club.fan_network_follows r ON r.sender=_viewer AND r.recipient=m.fan_id AND r.state='active'
            WHERE m.post_id=_post.id AND m.post_revision=_post.revision AND m.kind='repost'
            AND club.fan_social_repost_visible(_viewer,_post.author_id,m.fan_id)
            ORDER BY m.created_at DESC,m.fan_id LIMIT 1;
        END IF;
        RETURN card || jsonb_build_object(
          'tags',(club.fan_social_tags(_post.body))[1:20],
          'author',(card->'author')||jsonb_build_object('avatar_url',image),
          'signals',jsonb_build_object('mentions',club.fan_social_mention_list(_viewer,_post.id,NULL),
            'relationship',coalesce(relation,'none'),'can_follow',coalesce(followable,false),
            'can_repost',is_open AND active AND _viewer<>_post.author_id AND coalesce(settings.reposts,true),
            'can_share',is_open AND active AND coalesce(settings.sharing,true),'reposted',marked,
            'reposts_count',total,'reposted_by',via,
            'saved',EXISTS(SELECT 1 FROM club.fan_social_marks m WHERE m.fan_id=_viewer AND m.kind='save'
              AND m.post_id=_post.id AND m.post_revision=_post.revision)));
      END $f$;

      CREATE FUNCTION club.fan_social_timeline(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _view text,_offset integer,_author uuid,_tag text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;active boolean;self_member uuid;subject uuid;topic text;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _view IS NULL OR _view NOT IN ('for-you','following','mine','tag','saved','reposts','mentions')
          OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 OR (_view='tag')<>(_tag IS NOT NULL)
          OR (_author IS NOT NULL AND _view NOT IN ('for-you','reposts'))
          THEN RAISE EXCEPTION 'view' USING ERRCODE='22023'; END IF;
        IF _view='mine' THEN
          RETURN club.fan_social_posts(_sid,_generation,_id,_phone,_role,_expires,'feed',NULL,NULL,NULL,NULL,NULL,NULL,'mine',_offset,NULL);
        END IF;
        IF _view='tag' THEN
          topic:=club.fan_social_tag(_tag);
          IF length(_tag)>128 OR topic COLLATE "C" !~ '^[a-z0-9_α-ωάέήίόύώϊϋΐΰ]{1,64}$' THEN RAISE EXCEPTION 'tag' USING ERRCODE='22023'; END IF;
        END IF;
        active:=club.fan_network_active(_id);
        SELECT member_id INTO self_member FROM club.fan_network_members WHERE identity_id=_id;
        subject:=_id;
        IF _author IS NOT NULL THEN
          SELECT n.identity_id INTO subject FROM club.fan_network_members n WHERE n.member_id=_author
            AND club.fan_network_active(n.identity_id) AND NOT club.fan_network_hidden(_id,n.identity_id)
            AND (n.identity_id=_id OR n.discoverable OR EXISTS(SELECT 1 FROM club.fan_network_follows f
              WHERE (f.sender=_id AND f.recipient=n.identity_id) OR (f.recipient=_id AND f.sender=n.identity_id)));
          IF subject IS NULL OR NOT active THEN RETURN NULL; END IF;
        END IF;
        -- One row per original post even if several followed members reposted it.
        WITH boosts AS (
          SELECT m.post_id,m.post_revision,max(m.created_at) AS shared_at
          FROM club.fan_social_marks m JOIN club.fan_network_follows r
            ON r.sender=_id AND r.recipient=m.fan_id AND r.state='active'
          JOIN club.fan_community_posts q ON q.id=m.post_id AND q.revision=m.post_revision
          WHERE _view IN ('following','for-you') AND _author IS NULL AND active AND m.kind='repost'
            AND club.fan_social_open_source(_id,q) AND club.fan_social_repost_visible(_id,q.author_id,m.fan_id)
            AND NOT EXISTS(SELECT 1 FROM club.fan_social_choices c WHERE c.fan_id=q.author_id AND NOT c.reposts)
          GROUP BY m.post_id,m.post_revision
        ), picked AS (
          SELECT p.id,CASE WHEN _view IN ('saved','reposts') THEN mark.created_at
            ELSE greatest(coalesce(p.published_at,p.created_at),b.shared_at) END AS stamp
          FROM club.fan_community_posts p
          LEFT JOIN boosts b ON b.post_id=p.id AND b.post_revision=p.revision
          LEFT JOIN club.fan_social_marks mark ON mark.post_id=p.id AND mark.post_revision=p.revision AND mark.fan_id=subject
            AND mark.kind=CASE _view WHEN 'saved' THEN 'save' WHEN 'reposts' THEN 'repost' END
          WHERE p.deleted_at IS NULL AND p.publication_state='published' AND p.published_revision=p.revision AND p.audience<>'private'
            AND club.fan_social_visible(_id,p.id) AND (topic IS NULL OR club.fan_social_tags(p.body) @> ARRAY[topic])
            AND CASE _view
              WHEN 'for-you' THEN _author IS NULL OR p.author_id=subject
              WHEN 'tag' THEN true
              WHEN 'saved' THEN mark.post_id IS NOT NULL
              WHEN 'reposts' THEN active AND mark.post_id IS NOT NULL AND club.fan_social_open_source(_id,p)
                AND club.fan_social_repost_visible(_id,p.author_id,subject)
                AND NOT EXISTS(SELECT 1 FROM club.fan_social_choices c WHERE c.fan_id=p.author_id AND NOT c.reposts)
              WHEN 'mentions' THEN active AND EXISTS(
                SELECT 1 FROM club.fan_social_mentions m WHERE m.post_id=p.id AND m.member_id=self_member
                  AND club.fan_social_mention_list(_id,p.id,m.comment_id) @> jsonb_build_array(jsonb_build_object('member_id',self_member)))
              WHEN 'following' THEN b.post_id IS NOT NULL OR (active AND EXISTS(SELECT 1 FROM club.fan_network_follows r
                WHERE r.sender=_id AND r.recipient=p.author_id AND r.state='active')) OR
                EXISTS(SELECT 1 FROM club.fan_social_target_follows f JOIN club.fan_social_player_links l ON l.player_id=f.target_id
                  WHERE f.fan_id=_id AND f.kind='player' AND l.fan_id=p.author_id AND club.fan_social_owns_player(l.fan_id,l.player_id))
              ELSE false END
          ORDER BY stamp DESC,p.id DESC OFFSET _offset LIMIT 21
        ), numbered AS (SELECT id,row_number() OVER(ORDER BY stamp DESC,id DESC) AS rn FROM picked)
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(club.fan_social_post_view(p,_id) ORDER BY n.rn)
          FILTER(WHERE n.rn<=20),'[]'::jsonb),'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END)
        INTO result FROM numbered n JOIN club.fan_community_posts p ON p.id=n.id;
        RETURN result;
      END $f$;

      -- At most one contribution per author per tag. Public, currently visible posts
      -- only. No user click history or member identities leave this function.
      CREATE FUNCTION club.fan_social_topics(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        WITH recent AS MATERIALIZED(
          SELECT p.author_id,p.published_at,p.body FROM club.fan_community_posts p
          WHERE p.deleted_at IS NULL AND p.audience='public' AND p.publication_state='published'
            AND p.published_revision=p.revision AND p.published_at BETWEEN statement_timestamp()-interval '7 days' AND statement_timestamp()
            AND club.fan_social_open_source(_id,p)
          ORDER BY p.published_at DESC,p.id DESC LIMIT 300
        ), contributions AS (
          SELECT author_id,tag,max(published_at) AS latest FROM recent CROSS JOIN LATERAL
            unnest((club.fan_social_tags(body))[1:20]) AS tags(tag)
          GROUP BY author_id,tag
        ), ranked AS (
          SELECT tag,sum(exp(-extract(epoch FROM statement_timestamp()-latest)/172800.0)) AS score,max(latest) AS newest
          FROM contributions GROUP BY tag HAVING count(*)>=3 ORDER BY score DESC,newest DESC,tag LIMIT 8
        )
        SELECT jsonb_build_object('tags',coalesce(jsonb_agg(tag ORDER BY score DESC,newest DESC,tag),'[]'::jsonb)) INTO result FROM ranked;
        RETURN result;
      END $f$;
      """;
}
