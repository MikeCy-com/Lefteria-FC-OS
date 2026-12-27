namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanStoriesAndMessages
{
    private const string Mail = """
      -- One write path and retry namespace for plain messages, shared posts and story replies.
      CREATE FUNCTION club.fan_social_mail(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_member uuid,_before bigint,_client uuid,_body text,_kind text,_post uuid,_revision integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE peer uuid;recipient_ref uuid;source club.fan_community_posts%ROWTYPE;note text;typed boolean;
        saved club.fan_network_messages%ROWTYPE;attachment club.fan_social_message_sources%ROWTYPE;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF (_before IS NOT NULL AND _before<1) OR (_client IS NOT NULL AND _before IS NOT NULL)
          OR (_kind IS NULL AND (_member IS NULL OR _post IS NOT NULL OR _revision IS NOT NULL))
          OR (_kind IS NOT NULL AND (_kind NOT IN ('post','story') OR _post IS NULL OR _revision IS NULL OR _revision<1
            OR _client IS NULL OR (_kind='story')<>(_member IS NULL)))
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        IF _kind='story' THEN
          -- A reply cannot be redirected by supplying a different member.
          SELECT p.author_id,n.member_id INTO peer,recipient_ref FROM club.fan_community_posts p
            JOIN club.fan_network_members n ON n.identity_id=p.author_id WHERE p.id=_post AND p.is_story;
        ELSE
          SELECT identity_id,member_id INTO peer,recipient_ref FROM club.fan_network_members WHERE member_id=_member;
        END IF;
        IF peer IS NULL OR peer=_id THEN RETURN NULL; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||least(_id::text,peer::text),0));
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||greatest(_id::text,peer::text),0));
        PERFORM 1 FROM club.fan_network_policy WHERE singleton AND messaging_enabled FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        IF NOT club.fan_social_chat_allowed(_id,peer) THEN RETURN NULL; END IF;
        IF _client IS NULL THEN
          IF _body IS NOT NULL THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
          RETURN club.fan_social_mail_page(_id,peer,_before);
        END IF;
        note:=btrim(coalesce(_body,''));
        typed:=note~'[^[:space:]]';
        IF length(note)>1000 OR translate(note,chr(10)||chr(13)||chr(9),'')~'[[:cntrl:]]'
          OR (NOT typed AND _kind IS DISTINCT FROM 'post') OR _client='00000000-0000-0000-0000-000000000000'
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        -- Retain compatibility with readers predating attachment support and the nonempty body constraint.
        IF NOT typed THEN note:='Κοινοποίηση ανάρτησης'; END IF;
        SELECT * INTO saved FROM club.fan_network_messages WHERE sender=_id AND client_id=_client;
        IF saved.sequence IS NOT NULL THEN
          SELECT * INTO attachment FROM club.fan_social_message_sources WHERE message_no=saved.sequence;
          IF saved.recipient<>peer OR saved.body<>note OR attachment.kind IS DISTINCT FROM _kind
            OR attachment.post_id IS DISTINCT FROM _post OR attachment.post_revision IS DISTINCT FROM _revision
            OR (_kind IS NOT NULL AND attachment.has_note IS DISTINCT FROM typed)
            THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        END IF;
        IF _kind IS NOT NULL THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||_post::text,0));
          SELECT * INTO source FROM club.fan_community_posts WHERE id=_post FOR SHARE;
          IF source.id IS NULL OR coalesce(attachment.revoked,false) THEN RETURN NULL; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/choices/'||source.author_id::text,0));
          IF NOT club.fan_social_reference_allowed(_id,peer,_kind,_revision,source)
            OR (_kind='story' AND source.published_at+interval '24 hours'<=clock_timestamp()) THEN RETURN NULL; END IF;
        END IF;
        IF saved.sequence IS NULL THEN
          IF (SELECT count(*) FROM club.fan_network_messages WHERE sender=_id AND created_at>=clock_timestamp()-interval '1 minute')>=12
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.fan_network_messages(client_id,sender,recipient,body)
            VALUES(_client,_id,peer,note) RETURNING * INTO saved;
          IF _kind IS NOT NULL THEN
            INSERT INTO club.fan_social_message_sources(message_no,kind,post_id,post_revision,has_note)
              VALUES(saved.sequence,_kind,_post,_revision,typed);
          END IF;
        END IF;
        IF _kind IS NOT NULL THEN
          RETURN jsonb_build_object('number',saved.sequence,'member_id',recipient_ref,'client_id',saved.client_id);
        END IF;
        RETURN club.fan_social_mail_page(_id,peer,NULL);
      END $f$;

      -- Keep the old signature, OID and role grants for plain mail.
      CREATE OR REPLACE FUNCTION club.fan_network_mail(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_member uuid,_before bigint,_client uuid,_body text)
      RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT club.fan_social_mail(_sid,_generation,_id,_phone,_role,_expires,_member,_before,_client,_body,NULL,NULL,NULL);
      $f$;

      CREATE FUNCTION club.fan_social_send_reference(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_member uuid,_client uuid,_body text,_kind text,_post uuid,_revision integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF _kind IS NULL OR _client IS NULL THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        RETURN club.fan_social_mail(_sid,_generation,_id,_phone,_role,_expires,_member,NULL,_client,_body,_kind,_post,_revision);
      END $f$;
      """;
}
