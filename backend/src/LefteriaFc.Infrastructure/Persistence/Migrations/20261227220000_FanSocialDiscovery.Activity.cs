namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanSocialDiscovery
{
    private const string Activity = """
      -- One activity per comment, even when it also mentions the recipient. Reuse this exact
      -- eligibility decision to reopen a thread. There is no stored notification payload.
      CREATE FUNCTION club.fan_social_incoming(_viewer uuid,_post uuid,_comment uuid,_filter text)
      RETURNS TABLE(post_id uuid,revision integer,comment_id uuid,kind text,actor uuid,excerpt text,stamp timestamptz)
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        WITH me AS (
          SELECT n.member_id,coalesce(i.muted,ARRAY[]::text[]) AS hidden FROM club.fan_network_members n
          LEFT JOIN club.fan_social_interests i ON i.fan_id=n.identity_id
          WHERE n.identity_id=_viewer AND club.fan_network_active(_viewer)
        ), candidates AS (
          SELECT c.id FROM club.fan_community_posts p JOIN club.fan_social_comments c ON c.post_id=p.id
            WHERE p.author_id=_viewer AND (_comment IS NULL OR c.id=_comment) AND c.state='approved'
              AND c.created_at>statement_timestamp()-interval '30 days'
          UNION
          SELECT c.id FROM club.fan_social_comments parent JOIN club.fan_social_comments c ON c.parent_id=parent.id
            WHERE parent.fan_id=_viewer AND parent.state='approved' AND c.state='approved'
              AND (_comment IS NULL OR c.id=_comment) AND c.created_at>statement_timestamp()-interval '30 days'
          UNION
          SELECT m.comment_id FROM me JOIN club.fan_social_mentions m USING(member_id)
            WHERE m.comment_id IS NOT NULL AND (_comment IS NULL OR m.comment_id=_comment)
        ), incoming AS (
          SELECT p.id AS pid,p.revision AS rev,c.id AS cid,c.fan_id,c.created_at,c.body,
            parent.fan_id=_viewer AS reply,p.author_id=_viewer AS on_mine,
            club.fan_social_mention_list(_viewer,p.id,c.id) @> jsonb_build_array(jsonb_build_object('member_id',me.member_id)) AS tagged
          FROM candidates k JOIN club.fan_social_comments c ON c.id=k.id
          JOIN club.fan_community_posts p ON p.id=c.post_id CROSS JOIN me
          LEFT JOIN club.fan_social_comments parent ON parent.id=c.parent_id AND parent.post_id=c.post_id
          WHERE c.fan_id<>_viewer AND c.state='approved' AND c.created_at>statement_timestamp()-interval '30 days'
            AND (_post IS NULL OR p.id=_post) AND p.deleted_at IS NULL AND p.publication_state='published'
            AND p.published_revision=p.revision AND p.audience<>'private' AND c.created_at>=p.published_at
            AND club.fan_network_active(p.author_id) AND club.fan_network_active(c.fan_id)
            AND club.fan_social_comment_visible(_viewer,c.id)
            AND (c.parent_id IS NULL OR (parent.state='approved' AND parent.parent_id IS NULL
              AND parent.created_at>=p.published_at AND club.fan_network_active(parent.fan_id)
              AND club.fan_social_comment_visible(_viewer,parent.id)))
            AND (cardinality(me.hidden)=0 OR NOT (club.fan_social_tags(p.body) && me.hidden
              OR club.fan_social_tags(c.body) && me.hidden OR club.fan_social_tags(coalesce(parent.body,'')) && me.hidden))
        )
        SELECT pid,rev,cid,CASE WHEN tagged AND _filter<>'conversation' THEN 'tagged' WHEN reply THEN 'reply'
          ELSE 'comment' END,fan_id,left(body,160),created_at FROM incoming
        WHERE (_filter IN ('all','mentions') AND tagged) OR (_filter IN ('all','conversation') AND (reply OR on_mine));
      $f$;

      CREATE FUNCTION club.fan_social_activity(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_filter text,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;hidden text[];member_ref uuid;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _filter IS NULL OR _filter NOT IN ('all','conversation','mentions','reposts')
          OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        IF NOT club.fan_network_active(_id) THEN RETURN jsonb_build_object('items','[]'::jsonb,'next_offset',NULL); END IF;
        SELECT member_id INTO member_ref FROM club.fan_network_members WHERE identity_id=_id;
        SELECT muted INTO hidden FROM club.fan_social_interests WHERE fan_id=_id;
        hidden:=coalesce(hidden,ARRAY[]::text[]);
        WITH events AS (
          SELECT * FROM club.fan_social_incoming(_id,NULL,NULL,_filter) WHERE _filter<>'reposts'
          UNION ALL
          SELECT p.id,p.revision,NULL,'mention',p.author_id,left(p.body,160),p.published_at
          FROM club.fan_social_mentions m JOIN club.fan_community_posts p ON p.id=m.post_id
          WHERE _filter IN ('all','mentions') AND m.member_id=member_ref AND m.comment_id IS NULL AND p.author_id<>_id
            AND p.deleted_at IS NULL AND p.publication_state='published' AND p.published_revision=p.revision AND p.audience<>'private'
            AND p.published_at>statement_timestamp()-interval '30 days' AND NOT (club.fan_social_tags(p.body) && hidden)
            AND club.fan_social_mention_list(_id,p.id,NULL) @> jsonb_build_array(jsonb_build_object('member_id',member_ref))
          UNION ALL
          -- A second repost refreshes the same item. Never expose a list of other members' identities.
          (SELECT DISTINCT ON (p.id) p.id,p.revision,NULL,'repost',m.fan_id,left(p.body,160),m.created_at
          FROM club.fan_social_marks m JOIN club.fan_community_posts p ON p.id=m.post_id AND p.revision=m.post_revision
          WHERE _filter IN ('all','reposts') AND m.kind='repost' AND m.fan_id<>_id AND p.author_id=_id
            AND m.created_at>statement_timestamp()-interval '30 days' AND NOT (club.fan_social_tags(p.body) && hidden)
            AND club.fan_social_open_source(_id,p) AND club.fan_social_repost_visible(_id,p.author_id,m.fan_id)
            AND NOT EXISTS(SELECT 1 FROM club.fan_social_choices opt WHERE opt.fan_id=_id AND NOT opt.reposts)
          ORDER BY p.id,m.created_at DESC,m.fan_id)
        ), picked AS (
          SELECT * FROM events ORDER BY stamp DESC,post_id,kind,comment_id OFFSET _offset LIMIT 21
        ), numbered AS (
          SELECT e.*,row_number() OVER(ORDER BY stamp DESC,post_id,kind,comment_id) AS rn FROM picked e
        )
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(jsonb_build_object(
          'post_id',e.post_id,'revision',e.revision,'comment_id',e.comment_id,'kind',e.kind,'created_at',e.stamp,
          'excerpt',e.excerpt,'name',coalesce(CASE WHEN n.discoverable THEN n.submitted_name END,'Φίλαθλος'))
          ORDER BY e.rn) FILTER(WHERE e.rn<=20),'[]'::jsonb),
          'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END)
        INTO result FROM numbered e LEFT JOIN club.fan_network_members n ON n.identity_id=e.actor;
        RETURN result;
      END $f$;

      CREATE FUNCTION club.fan_social_thread(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_post uuid,_revision integer,_comment uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _post IS NULL OR _comment IS NULL OR _revision IS NULL OR _revision<1 THEN
          RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        WITH focus AS (
          SELECT c.id,c.parent_id FROM club.fan_social_incoming(_id,_post,_comment,'all') e
          JOIN club.fan_social_comments c ON c.id=e.comment_id WHERE e.revision=_revision
        )
        SELECT jsonb_build_object('items',jsonb_agg(jsonb_build_object(
          'id',c.id,'post_id',_post,'parent_id',c.parent_id,'body',c.body,'author_name',
          CASE WHEN c.fan_id=_id THEN 'Εσύ' ELSE coalesce(CASE WHEN n.discoverable THEN n.submitted_name END,'Φίλαθλος') END,
          'own',c.fan_id=_id,'state',c.state,'created_at',c.created_at,'mentions',club.fan_social_mention_list(_id,_post,c.id))
          ORDER BY (c.parent_id IS NOT NULL)),'next_offset',NULL)
        INTO result FROM focus f JOIN club.fan_social_comments c ON c.id IN (f.id,f.parent_id) AND c.post_id=_post
        LEFT JOIN club.fan_network_members n ON n.identity_id=c.fan_id HAVING count(*)>0;
        RETURN result;
      END $f$;

      -- Resolve the actual thread root inside the same transaction as the existing moderated write.
      CREATE FUNCTION club.fan_social_thread_reply(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_post uuid,_revision integer,_comment uuid,_reply uuid,_body text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE root_id uuid;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _post IS NULL OR _comment IS NULL OR _reply IS NULL OR _revision IS NULL OR _revision<1 OR _comment=_reply
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        PERFORM 1 FROM club.fan_community_posts p WHERE p.id=_post AND p.deleted_at IS NULL
          AND p.revision=_revision AND p.published_revision=_revision AND p.publication_state='published' FOR SHARE;
        IF NOT FOUND THEN RETURN NULL; END IF;
        SELECT coalesce(c.parent_id,c.id) INTO root_id FROM club.fan_social_comments c
          WHERE c.id=_comment AND c.post_id=_post AND c.state='approved' FOR SHARE;
        IF root_id IS NULL OR root_id=_reply THEN RETURN NULL; END IF;
        PERFORM 1 FROM club.fan_social_comments c WHERE c.id=root_id AND c.post_id=_post
          AND c.state='approved' AND c.parent_id IS NULL FOR SHARE;
        IF NOT FOUND OR NOT EXISTS(SELECT 1 FROM club.fan_social_incoming(_id,_post,_comment,'all') e
          WHERE e.revision=_revision AND e.comment_id=_comment) THEN RETURN NULL; END IF;
        RETURN club.fan_social_engagement(_sid,_generation,_id,_phone,_role,_expires,'comment',
          _post,_reply,root_id,_body,NULL,NULL);
      END $f$;
      """;
}
