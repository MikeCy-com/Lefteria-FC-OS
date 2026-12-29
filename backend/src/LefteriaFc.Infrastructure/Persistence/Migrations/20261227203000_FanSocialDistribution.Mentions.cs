namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanSocialDistribution
{
    private const string Mentions = """
      CREATE FUNCTION club.fan_social_handles(_text text) RETURNS text[] LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
      SET search_path=pg_catalog,pg_temp AS $f$
        SELECT coalesce(array_agg(handle ORDER BY handle),ARRAY[]::text[]) FROM (
          SELECT DISTINCT lower(token[1] COLLATE "C") AS handle FROM regexp_matches(_text COLLATE "C",
            '(?:^|[[:space:]([{,;:!?])@([A-Za-z0-9][A-Za-z0-9_.-]{1,28}[A-Za-z0-9])(?![A-Za-z0-9_-]|[.][A-Za-z0-9])','g') AS t(token)
          ORDER BY handle LIMIT 11) handles;
      $f$;

      -- Bind once to a member UUID. A recycled username can never acquire an existing mention.
      CREATE FUNCTION club.fan_social_bind_mentions() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE source_id uuid;reply_id uuid;writer uuid;tokens text[];previous text[]:=ARRAY[]::text[];
      BEGIN
        IF TG_TABLE_NAME='fan_community_posts' THEN
          source_id:=NEW.id;writer:=NEW.author_id;
          IF TG_OP='UPDATE' THEN
            IF NEW.revision<>OLD.revision OR NEW.deleted_at IS NOT NULL OR
              (OLD.publication_state='published' AND NEW.publication_state<>'published') THEN
              DELETE FROM club.fan_social_links WHERE post_id=source_id;
              DELETE FROM club.fan_social_marks WHERE post_id=source_id;
            END IF;
            IF NEW.deleted_at IS NOT NULL THEN
              DELETE FROM club.fan_social_mentions WHERE post_id=source_id;
              RETURN NEW;
            END IF;
            IF NEW.body=OLD.body THEN RETURN NEW; END IF;
            previous:=club.fan_social_handles(OLD.body);
          END IF;
          IF cardinality(club.fan_social_tags(NEW.body))>20 THEN RAISE EXCEPTION 'tags' USING ERRCODE='22023'; END IF;
        ELSE
          source_id:=NEW.post_id;reply_id:=NEW.id;writer:=NEW.fan_id;
          IF NEW.state='removed' THEN
            DELETE FROM club.fan_social_mentions WHERE comment_id=reply_id;
            RETURN NEW;
          END IF;
          IF TG_OP='UPDATE' AND NEW.body=OLD.body THEN RETURN NEW; END IF;
        END IF;
        tokens:=club.fan_social_handles(NEW.body);
        IF cardinality(tokens)>10 THEN RAISE EXCEPTION 'mentions' USING ERRCODE='22023'; END IF;
        DELETE FROM club.fan_social_mentions WHERE post_id=source_id AND comment_id IS NOT DISTINCT FROM reply_id AND NOT handle=ANY(tokens);
        IF cardinality(tokens)=0 OR NOT club.fan_network_active(writer) THEN RETURN NEW; END IF;
        INSERT INTO club.fan_social_mentions(post_id,comment_id,member_id,handle)
          SELECT source_id,reply_id,n.member_id,p.handle FROM club.fan_community_profiles p
          JOIN club.fan_network_members n USING(identity_id) LEFT JOIN club.fan_social_choices opt ON opt.fan_id=n.identity_id
          WHERE p.handle=ANY(tokens) AND NOT p.handle=ANY(previous) AND n.identity_id<>writer
            AND n.discoverable AND coalesce(opt.mentions,true) AND club.fan_network_active(n.identity_id)
            AND NOT club.fan_network_hidden(writer,n.identity_id)
          ON CONFLICT DO NOTHING;
        RETURN NEW;
      END $f$;
      CREATE TRIGGER fan_social_caption_refs AFTER INSERT OR UPDATE OF body,revision,deleted_at,publication_state
        ON club.fan_community_posts FOR EACH ROW EXECUTE FUNCTION club.fan_social_bind_mentions();
      CREATE TRIGGER fan_social_reply_refs AFTER INSERT OR UPDATE OF body,state
        ON club.fan_social_comments FOR EACH ROW EXECUTE FUNCTION club.fan_social_bind_mentions();

      CREATE FUNCTION club.fan_social_mention_list(_viewer uuid,_post uuid,_comment uuid) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT coalesce(jsonb_agg(jsonb_build_object('member_id',n.member_id,'handle',m.handle) ORDER BY m.handle),'[]'::jsonb)
        FROM club.fan_social_mentions m JOIN club.fan_network_members n ON n.member_id=m.member_id
        JOIN club.fan_community_profiles profile ON profile.identity_id=n.identity_id AND profile.handle=m.handle
        JOIN club.fan_community_posts p ON p.id=m.post_id
        LEFT JOIN club.fan_social_comments c ON c.id=m.comment_id
        LEFT JOIN club.fan_social_choices opt ON opt.fan_id=n.identity_id
        WHERE m.post_id=_post AND m.comment_id IS NOT DISTINCT FROM _comment AND n.discoverable AND coalesce(opt.mentions,true)
          AND club.fan_network_active(_viewer) AND club.fan_network_active(n.identity_id)
          AND NOT club.fan_network_hidden(_viewer,n.identity_id)
          AND NOT club.fan_network_hidden(coalesce(c.fan_id,p.author_id),n.identity_id)
          AND NOT club.fan_network_hidden(p.author_id,n.identity_id)
          AND club.fan_social_visible(_viewer,p.id)
          AND (m.comment_id IS NULL OR club.fan_social_comment_visible(_viewer,c.id));
      $f$;
      CREATE FUNCTION club.fan_social_suggestions(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,_query text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE directory jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _query IS NULL OR _query !~ '^[a-z0-9][a-z0-9_.-]{1,29}$' THEN RAISE EXCEPTION 'query' USING ERRCODE='22023'; END IF;
        -- Reuse directory eligibility, hidden accounts and the existing search throttle.
        directory:=club.fan_network_page(_sid,_generation,_id,_phone,_role,_expires,'discover',_query,NULL,0);
        RETURN jsonb_build_object('items',coalesce((
          SELECT jsonb_agg(jsonb_build_object('member_id',t.member_id,'handle',t.handle) ORDER BY t.handle)
          FROM (SELECT n.member_id,entry->>'handle' handle FROM jsonb_array_elements(directory->'items') row_data(entry)
            JOIN club.fan_network_members n ON n.member_id=(entry->>'member_id')::uuid
            LEFT JOIN club.fan_social_choices opt ON opt.fan_id=n.identity_id
            WHERE n.discoverable AND coalesce(opt.mentions,true) AND starts_with(entry->>'handle',_query)
            ORDER BY entry->>'handle' LIMIT 6) t),'[]'::jsonb));
      END $f$;

      -- Extend both authorized comment outputs without replacing the existing moderation and rate rules.
      DO $patch$ DECLARE definition text;list_anchor text;write_anchor text;read_anchor text;
      BEGIN
        definition:=pg_get_functiondef('club.fan_social_engagement(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer)'::regprocedure);
        list_anchor:='''own'',fan_id=_id,''state'',state,''created_at'',created_at';
        write_anchor:='''own'',true,''state'',comment_row.state,''created_at'',comment_row.created_at';
        IF strpos(definition,list_anchor)=0 OR strpos(definition,write_anchor)=0 THEN
          RAISE EXCEPTION 'Missing fan comment projection'; END IF;
        definition:=replace(definition,list_anchor,list_anchor||',''mentions'',club.fan_social_mention_list(_id,_post,id)');
        definition:=replace(definition,write_anchor,write_anchor||',''mentions'',club.fan_social_mention_list(_id,_post,comment_row.id)');
        read_anchor:='WHERE c.post_id=_post AND club.fan_social_comment_visible(_id,c.id) ORDER BY';
        IF strpos(definition,read_anchor)=0 OR strpos(definition,'IF _action=''comments'' THEN')=0 THEN
          RAISE EXCEPTION 'Missing fan comment filter'; END IF;
        definition:=replace(definition,'IF _action=''comments'' THEN','IF _action IN (''comments'',''mentions'') THEN');
        definition:=replace(definition,read_anchor,$filter$
          WHERE c.post_id=_post AND club.fan_social_comment_visible(_id,c.id) AND
            (_action='comments' OR EXISTS(
              SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=_id AND
                club.fan_social_mention_list(_id,_post,c.id) @> jsonb_build_array(jsonb_build_object('member_id',n.member_id))))
          ORDER BY$filter$);
        EXECUTE definition;
      END $patch$;
      """;
}
