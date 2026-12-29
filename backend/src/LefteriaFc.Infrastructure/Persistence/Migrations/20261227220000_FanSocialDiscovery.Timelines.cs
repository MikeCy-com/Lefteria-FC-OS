namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanSocialDiscovery
{
    private const string Timelines = """
      CREATE OR REPLACE FUNCTION club.fan_social_timeline(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _view text,_offset integer,_author uuid,_tag text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;active boolean;self_member uuid;subject uuid;topic text;chosen text[];hidden text[];
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _view IS NULL OR _view NOT IN ('for-you','following','mine','tag','topics','saved','reposts','mentions')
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
        SELECT followed,muted INTO chosen,hidden FROM club.fan_social_interests WHERE fan_id=_id;
        chosen:=coalesce(chosen,ARRAY[]::text[]);hidden:=coalesce(hidden,ARRAY[]::text[]);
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
            -- Topic mutes win over every route into a recommendation, including a repost.
            -- Explicit profile visits, bookmarks and the owner's history keep their original audience rules.
            AND (_author IS NOT NULL OR _view IN ('saved','reposts') OR cardinality(hidden)=0
              OR NOT (club.fan_social_tags(p.body) && hidden))
            AND CASE _view
              WHEN 'for-you' THEN _author IS NULL OR p.author_id=subject
              WHEN 'tag' THEN true
              WHEN 'topics' THEN cardinality(chosen)>0 AND club.fan_social_tags(p.body) && chosen
              WHEN 'saved' THEN mark.post_id IS NOT NULL
              WHEN 'reposts' THEN active AND mark.post_id IS NOT NULL AND club.fan_social_open_source(_id,p)
                AND club.fan_social_repost_visible(_id,p.author_id,subject)
                AND NOT EXISTS(SELECT 1 FROM club.fan_social_choices c WHERE c.fan_id=p.author_id AND NOT c.reposts)
              WHEN 'mentions' THEN active AND EXISTS(
                SELECT 1 FROM club.fan_social_mentions m WHERE m.post_id=p.id AND m.member_id=self_member
                  AND club.fan_social_mention_list(_id,p.id,m.comment_id) @> jsonb_build_array(jsonb_build_object('member_id',self_member)))
              WHEN 'following' THEN (cardinality(chosen)>0 AND club.fan_social_tags(p.body) && chosen)
                OR b.post_id IS NOT NULL OR (active AND EXISTS(SELECT 1 FROM club.fan_network_follows r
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
      CREATE OR REPLACE FUNCTION club.fan_social_topics(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;hidden text[];
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        SELECT muted INTO hidden FROM club.fan_social_interests WHERE fan_id=_id;
        WITH recent AS MATERIALIZED(
          SELECT p.author_id,p.published_at,p.body FROM club.fan_community_posts p
          WHERE p.deleted_at IS NULL AND p.audience='public' AND p.publication_state='published'
            AND p.published_revision=p.revision AND p.published_at BETWEEN statement_timestamp()-interval '7 days' AND statement_timestamp()
            AND (coalesce(cardinality(hidden),0)=0 OR NOT (club.fan_social_tags(p.body) && hidden))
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
