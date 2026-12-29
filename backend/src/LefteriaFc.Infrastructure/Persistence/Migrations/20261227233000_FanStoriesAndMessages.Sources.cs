namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanStoriesAndMessages
{
    private const string Sources = """
      -- The picker is independent of the selected post. Never turn its results into a lookup
      -- of a friend's mutes or blocks against a third-party author.
      CREATE FUNCTION club.fan_social_friends(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_query text,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _query IS NULL OR length(_query)>60 OR _query~'[[:cntrl:]]' OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        IF NOT EXISTS(SELECT 1 FROM club.fan_network_policy WHERE singleton AND messaging_enabled)
          OR NOT club.fan_network_active(_id) OR NOT EXISTS(SELECT 1 FROM club.fan_network_members
            WHERE identity_id=_id AND allow_messages)
          THEN RETURN jsonb_build_object('enabled',false,'items','[]'::jsonb,'next_offset',NULL); END IF;
        WITH choices AS (
          SELECT n.member_id,n.submitted_name AS name,n.submitted_handle AS handle,
            club.fan_social_story_portrait(_id,n.identity_id) AS avatar_url,
            recent.created_at AS last_message_at,recent.sender=_id AS outgoing,
            CASE WHEN recent.sequence IS NOT NULL THEN coalesce(att.kind,'text') END AS last_kind,
            row_number() OVER(ORDER BY recent.sequence DESC NULLS LAST,n.submitted_handle,n.member_id) AS rn
          FROM club.fan_network_follows r JOIN club.fan_network_members n ON n.identity_id=r.recipient
          -- Use the pair index in each direction. No message bodies or source identifiers in the list.
          LEFT JOIN LATERAL (
            (SELECT sequence,created_at,sender FROM club.fan_network_messages
              WHERE sender=_id AND recipient=r.recipient ORDER BY sequence DESC LIMIT 1)
            UNION ALL
            (SELECT sequence,created_at,sender FROM club.fan_network_messages
              WHERE sender=r.recipient AND recipient=_id ORDER BY sequence DESC LIMIT 1)
            ORDER BY sequence DESC LIMIT 1
          ) recent ON true
          LEFT JOIN club.fan_social_message_sources att ON att.message_no=recent.sequence
          WHERE r.sender=_id AND r.state='active' AND club.fan_social_chat_allowed(_id,n.identity_id)
            AND (_query='' OR strpos(lower(n.submitted_name),lower(_query))>0 OR strpos(n.submitted_handle,lower(_query))>0)
          ORDER BY recent.sequence DESC NULLS LAST,n.submitted_handle,n.member_id OFFSET _offset LIMIT 21)
        SELECT jsonb_build_object('enabled',true,'items',coalesce(jsonb_agg(to_jsonb(c)-'rn' ORDER BY rn)
          FILTER(WHERE rn<=_offset+20),'[]'::jsonb),
          'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END)
        INTO result FROM choices c;
        RETURN result;
      END $f$;

      -- Both people must still be entitled to this exact published revision.
      CREATE FUNCTION club.fan_social_reference_allowed(_sender uuid,_recipient uuid,_kind text,_revision integer,
        _p club.fan_community_posts) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT coalesce(_p.revision=_revision AND _p.published_revision=_revision
          AND club.fan_social_chat_allowed(_sender,_recipient)
          AND club.fan_social_topic_allowed(_sender,_p.body) AND club.fan_social_topic_allowed(_recipient,_p.body)
          AND CASE _kind WHEN 'story' THEN _p.author_id=_recipient AND club.fan_social_story_live(_sender,_p)
            WHEN 'post' THEN NOT _p.is_story AND club.fan_social_open_source(_sender,_p)
              AND club.fan_social_open_source(_recipient,_p)
              AND NOT EXISTS(SELECT 1 FROM club.fan_social_choices c WHERE c.fan_id=_p.author_id AND NOT c.sharing)
            ELSE false END,false);
      $f$;

      CREATE FUNCTION club.fan_social_message_source(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_member uuid,_number bigint)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _number IS NULL OR _number<1 OR _member IS NULL THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        RETURN (SELECT club.fan_social_source_view(_id,p)
          FROM club.fan_network_messages m JOIN club.fan_social_message_sources r ON r.message_no=m.sequence
          JOIN club.fan_community_posts p ON p.id=r.post_id AND p.revision=r.post_revision
          JOIN club.fan_network_members n ON n.member_id=_member
          WHERE m.sequence=_number AND NOT r.revoked
            AND ((m.sender=_id AND m.recipient=n.identity_id) OR (m.recipient=_id AND m.sender=n.identity_id))
            AND club.fan_social_reference_allowed(m.sender,m.recipient,r.kind,r.post_revision,p));
      END $f$;

      CREATE FUNCTION club.fan_social_mail_page(_id uuid,_peer uuid,_before bigint) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        WITH picked AS MATERIALIZED(
          SELECT m.sequence AS number,m.created_at,m.body,m.sender,m.recipient FROM club.fan_network_messages m
          WHERE ((m.sender=_id AND m.recipient=_peer) OR (m.sender=_peer AND m.recipient=_id))
            AND (_before IS NULL OR m.sequence<_before)
          ORDER BY m.sequence DESC LIMIT 31
        ), rows AS (
          SELECT m.*,row_number() OVER(ORDER BY number DESC) rn,r.kind,r.has_note,p.published_at,
            CASE WHEN r.message_no IS NOT NULL AND NOT r.revoked THEN
              club.fan_social_reference_allowed(m.sender,m.recipient,r.kind,r.post_revision,p) ELSE false END AS available
          FROM picked m LEFT JOIN club.fan_social_message_sources r ON r.message_no=m.number
          LEFT JOIN club.fan_community_posts p ON p.id=r.post_id AND p.revision=r.post_revision
        )
        SELECT jsonb_build_object('server_time',statement_timestamp(),'items',coalesce(jsonb_agg(jsonb_build_object(
          'number',number,'created_at',created_at,'body',CASE WHEN has_note=false THEN '' ELSE body END,
          'outgoing',sender=_id,'attachment',CASE WHEN kind IS NOT NULL THEN jsonb_build_object(
            'kind',kind,'available',available,'expires_at',CASE WHEN available AND kind='story'
              THEN published_at+interval '24 hours' END) END)
          ORDER BY number) FILTER(WHERE rn<=30),'[]'::jsonb),
          'next_before',CASE WHEN count(*)>30 THEN min(number) FILTER(WHERE rn<=30) END) FROM rows;
      $f$;
      """;
}
