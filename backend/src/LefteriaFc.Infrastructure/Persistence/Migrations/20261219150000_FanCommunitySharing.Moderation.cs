namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanCommunitySharing
{
    private const string Moderation = """
      CREATE FUNCTION club.fan_social_moderate(_digest text,_action text,_post uuid,_version integer,_comment uuid,_approve boolean,_state text,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE sid uuid;post_row club.fan_community_posts%ROWTYPE;comment_row club.fan_social_comments%ROWTYPE;result jsonb;
      BEGIN
        sid:=marketing.require_social_settings(_digest,'lefteria_fc');
        IF _action IN ('posts','comments') THEN
          IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 OR _state IS NULL THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
          IF _action='posts' THEN
            IF _state NOT IN ('pending','published','rejected') THEN RAISE EXCEPTION 'state' USING ERRCODE='22023'; END IF;
            WITH picked AS(SELECT p.*,row_number() OVER(ORDER BY p.changed_at,p.id) rn FROM club.fan_community_posts p
              WHERE p.audience<>'private' AND p.publication_state=_state AND p.deleted_at IS NULL ORDER BY p.changed_at,p.id OFFSET _offset LIMIT 21)
            SELECT jsonb_build_object('items',coalesce(jsonb_agg(club.fan_social_post_view((SELECT p FROM club.fan_community_posts p WHERE p.id=picked.id),NULL)
              ORDER BY rn) FILTER(WHERE rn<=_offset+20),'[]'::jsonb),'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END) INTO result FROM picked;
          ELSE
            IF _state NOT IN ('pending','approved') THEN RAISE EXCEPTION 'state' USING ERRCODE='22023'; END IF;
            WITH picked AS(SELECT c.*,row_number() OVER(ORDER BY c.created_at,c.id) rn FROM club.fan_social_comments c
              JOIN club.fan_community_posts p ON p.id=c.post_id WHERE c.state=_state AND p.audience<>'private'
              AND p.publication_state IN ('pending','published','rejected') AND p.deleted_at IS NULL ORDER BY c.created_at,c.id OFFSET _offset LIMIT 21)
            SELECT jsonb_build_object('items',coalesce(jsonb_agg(jsonb_build_object('id',id,'post_id',post_id,'parent_id',parent_id,'body',body,
              'author_name','Φίλαθλος','own',false,'state',state,'created_at',created_at) ORDER BY rn) FILTER(WHERE rn<=_offset+20),'[]'::jsonb),
              'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END) INTO result FROM picked;
          END IF;
          RETURN result;
        END IF;
        IF _approve IS NULL THEN RAISE EXCEPTION 'decision' USING ERRCODE='22023'; END IF;
        IF _action='post_review' THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||_post::text,0));
          SELECT * INTO post_row FROM club.fan_community_posts WHERE id=_post AND audience<>'private' AND deleted_at IS NULL FOR UPDATE;
          IF post_row.id IS NULL THEN RETURN NULL; END IF;
          IF post_row.revision IS DISTINCT FROM _version OR post_row.publication_state NOT IN ('pending','published')
            OR _approve AND post_row.publication_state<>'pending' THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF _approve THEN
            IF NOT club.fan_network_active(post_row.author_id) THEN RAISE EXCEPTION 'author_unavailable' USING ERRCODE='42501'; END IF;
            IF post_row.video_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM club.fan_social_video_jobs v WHERE v.id=post_row.video_id AND v.state='ready'
              AND EXISTS(SELECT 1 FROM club.fan_social_video_results r WHERE r.job_id=v.id)) THEN RAISE EXCEPTION 'media' USING ERRCODE='22023'; END IF;
          END IF;
          UPDATE club.fan_community_posts SET publication_state=CASE WHEN _approve THEN 'published' ELSE 'rejected' END,
            revision=revision+1,published_revision=CASE WHEN _approve THEN revision+1 END,
            published_at=CASE WHEN _approve THEN clock_timestamp() END,changed_at=clock_timestamp() WHERE id=_post RETURNING * INTO post_row;
          result:=club.fan_social_post_view(post_row,NULL);
        ELSIF _action='comment_review' THEN
          SELECT c.* INTO comment_row FROM club.fan_social_comments c JOIN club.fan_community_posts p ON p.id=c.post_id
            WHERE c.id=_comment AND p.audience<>'private' AND p.deleted_at IS NULL AND p.publication_state IN ('pending','published','rejected') FOR UPDATE OF c;
          IF comment_row.id IS NULL THEN RETURN NULL; END IF;
          IF comment_row.state='removed' THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF _approve AND (EXISTS(SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=comment_row.fan_id AND n.state='suspended')
            OR comment_row.parent_id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM club.fan_social_comments parent WHERE parent.id=comment_row.parent_id
              AND parent.parent_id IS NULL AND parent.state='approved'))
            THEN RAISE EXCEPTION 'unavailable' USING ERRCODE='42501'; END IF;
          UPDATE club.fan_social_comments SET state=CASE WHEN _approve THEN 'approved' ELSE 'removed' END WHERE id=_comment;
          result:=jsonb_build_object('updated',true);
        ELSE RAISE EXCEPTION 'action' USING ERRCODE='22023'; END IF;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,organization_id,action,outcome,reason_code)
          SELECT gen_random_uuid(),'admin',clock_timestamp(),admin_account_id,id,'lefteria_fc','admin.fan.social','succeeded',
            _action||CASE WHEN _approve THEN '_approved' ELSE '_rejected' END FROM identity.admin_sessions WHERE id=sid;
        RETURN result;
      END $f$;
      CREATE FUNCTION club.fan_social_moderator_media(_digest text,_post uuid,_slot integer,_video uuid,_kind text) RETURNS bytea
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        PERFORM marketing.require_social_settings(_digest,'lefteria_fc');
        IF _kind='image' AND _slot BETWEEN 1 AND 4 THEN
          RETURN (SELECT i.sanitized_jpeg FROM club.fan_community_post_images i JOIN club.fan_community_posts p ON p.id=i.post_id
            WHERE p.id=_post AND i.slot=_slot AND p.audience<>'private' AND p.deleted_at IS NULL
              AND p.publication_state IN ('pending','published','rejected') AND club.fan_community_adult(p.author_id));
        ELSIF _kind IN ('content','thumbnail') THEN
          RETURN (SELECT CASE WHEN _kind='content' THEN r.mp4 ELSE r.thumbnail END FROM club.fan_community_posts p
            JOIN club.fan_social_video_jobs v ON v.id=p.video_id AND v.post_id=p.id AND v.state='ready'
            JOIN club.fan_social_video_results r ON r.job_id=v.id WHERE p.id=_post AND v.id=_video AND p.audience<>'private'
              AND p.deleted_at IS NULL AND p.publication_state IN ('pending','published','rejected') AND club.fan_community_adult(p.author_id));
        END IF;
        RAISE EXCEPTION 'input' USING ERRCODE='22023';
      END $f$;
      """;

    private const string LegacyIsolation = """
      DO $patch$ DECLARE definition text;before text;after text;signature regprocedure; BEGIN
        signature:='club.fan_owner_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,integer,bytea)'::regprocedure;
        definition:=pg_get_functiondef(signature);
        before:='WHERE author_id=_id AND deleted_at IS NULL';after:=before||' AND audience=''private'' AND video_id IS NULL';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'fan_owner_posts_list_anchor_missing'; END IF;
        definition:=replace(definition,before,after);
        before:='WHERE id=_post AND author_id=_id AND deleted_at IS NULL';after:=before||' AND audience=''private'' AND video_id IS NULL';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'fan_owner_posts_read_anchor_missing'; END IF;
        definition:=replace(definition,before,after);
        before:='IF _action<>''read'' THEN PERFORM pg_advisory_xact_lock(hashtextextended(''fan-posts/''||_id::text,0)); END IF;';
        after:='IF _action<>''read'' THEN PERFORM pg_advisory_xact_lock(hashtextextended(''fan-social/post/''||_post::text,0)); PERFORM pg_advisory_xact_lock(hashtextextended(''fan-posts/''||_id::text,0)); END IF;';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'fan_owner_posts_lock_anchor_missing'; END IF;
        definition:=replace(definition,before,after);
        before:='AND action=''mobile.fan.post'' AND reason_code=''attach''';
        after:='AND action IN (''mobile.fan.post'',''mobile.fan.social'') AND reason_code IN (''attach'',''image_set'')';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'fan_owner_posts_quota_anchor_missing'; END IF;
        EXECUTE replace(definition,before,after);
        signature:='club.fan_owner_post_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer)'::regprocedure;
        definition:=pg_get_functiondef(signature);before:='WHERE p.id=_post AND p.author_id=_id AND p.deleted_at IS NULL';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'fan_owner_image_anchor_missing'; END IF;
        EXECUTE replace(definition,before,before||' AND p.audience=''private'' AND p.video_id IS NULL');
        signature:='club.fan_network_relation(uuid,bigint,uuid,text,text,timestamptz,text,uuid)'::regprocedure;
        definition:=pg_get_functiondef(signature);
        before:='AND action=''mobile.fan.relation''';
        after:='AND action IN (''mobile.fan.relation'',''mobile.fan.social'')';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'fan_relation_quota_action_anchor_missing'; END IF;
        definition:=replace(definition,before,after);
        before:='AND reason_code=''follow''';after:='AND reason_code IN (''follow'',''follow_target'')';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'fan_relation_quota_reason_anchor_missing'; END IF;
        EXECUTE replace(definition,before,after);
      END $patch$;
      """;
}
