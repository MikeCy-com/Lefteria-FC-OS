namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanConditionalModeration
{
    private const string Publication = """
      DO $patch$ DECLARE definition text;before text;after text;signature regprocedure; BEGIN
        signature:='club.fan_social_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,bytea,text,integer,uuid)'::regprocedure;
        definition:=pg_get_functiondef(signature);
        before:='PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);';
        after:=before||$insert$
          -- All publication/worker paths acquire policy before the post lock.
          IF _action='publication' THEN PERFORM 1 FROM club.fan_content_policy_settings WHERE id FOR SHARE; END IF;
        $insert$;
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_publication_session_anchor_missing'; END IF;
        definition:=replace(definition,before,after);
        before:='IF _audience<>''private'' THEN';
        after:=before||$insert$
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-posts/'||_id::text,0));
          IF (SELECT count(*) FROM club.fan_content_checks c JOIN club.fan_community_posts p ON p.id=c.post_id
            WHERE p.author_id=_id AND c.created_at>=occurred-interval '1 hour')>=30
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        $insert$;
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_publication_admission_anchor_missing'; END IF;
        definition:=replace(definition,before,after);
        before:='IF post_row.body='''' AND post_row.video_id IS NULL';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_publication_empty_anchor_missing'; END IF;
        definition:=replace(definition,before,'IF post_row.body !~ ''[^[:space:]]'' AND post_row.video_id IS NULL');
        before:='CASE WHEN _audience=''private'' THEN ''draft'' ELSE ''pending'' END';
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_publication_state_anchor_missing'; END IF;
        definition:=replace(definition,before,'CASE WHEN _audience=''private'' THEN ''draft'' ELSE ''checking'' END');
        before:='published_revision=NULL,published_at=NULL,revision=revision+1,changed_at=occurred WHERE id=_post RETURNING * INTO post_row;';
        after:=before||$insert$
          IF _audience<>'private' THEN
            INSERT INTO club.fan_content_checks(post_id,post_revision,policy_version,state,error_code)
              SELECT _post,post_row.revision,version,
                CASE WHEN hold.safety OR hold.media THEN 'unavailable' ELSE 'queued' END,
                CASE WHEN hold.safety THEN 'safety_review_required' WHEN hold.media THEN 'analysis_unavailable' END
              FROM club.fan_content_policy_settings
              CROSS JOIN LATERAL (SELECT post_row.video_id IS NOT NULL OR EXISTS(
                SELECT 1 FROM club.fan_community_post_images i WHERE i.post_id=_post) AS media,
                EXISTS(SELECT 1 FROM club.fan_content_checks c WHERE c.post_id=_post
                  AND c.error_code='safety_review_required') AS safety) hold
              WHERE id;
          END IF;
        $insert$;
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_publication_queue_anchor_missing'; END IF;
        EXECUTE replace(definition,before,after);

        signature:='club.fan_social_post_view(club.fan_community_posts,uuid)'::regprocedure;
        definition:=pg_get_functiondef(signature);
        before:='''likes_count'',(SELECT count(*) FROM club.fan_social_likes l WHERE l.post_id=_post.id),';
        after:=$insert$
          'moderation',CASE WHEN _viewer IS NULL OR _viewer=_post.author_id THEN
            (SELECT jsonb_build_object('status',CASE WHEN c.state='discarded' THEN 'unavailable' ELSE c.state END,
              'reason_codes',CASE WHEN c.error_code IS NOT NULL THEN ARRAY[c.error_code] WHEN c.state='discarded' THEN ARRAY['analysis_unavailable'] ELSE c.reasons END,
              'checked_at',c.checked_at) FROM club.fan_content_checks c WHERE c.post_id=_post.id AND c.post_revision=_post.revision
                AND (c.state<>'discarded' OR _post.publication_state='checking')) END,
        $insert$||before;
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_post_view_anchor_missing'; END IF;
        EXECUTE replace(definition,before,after);

        signature:='club.fan_social_moderate(text,text,uuid,integer,uuid,boolean,text,integer)'::regprocedure;
        definition:=pg_get_functiondef(signature);
        before:='IF _action=''post_review'' THEN';
        after:=before||$insert$
          PERFORM 1 FROM club.fan_content_policy_settings WHERE id FOR SHARE;
        $insert$;
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_review_lock_anchor_missing'; END IF;
        definition:=replace(definition,before,after);
        before:='IF _approve THEN';
        after:=before||$insert$
          IF post_row.video_id IS NOT NULL OR EXISTS(
              SELECT 1 FROM club.fan_community_post_images i WHERE i.post_id=_post)
            OR EXISTS(SELECT 1 FROM club.fan_content_checks c WHERE c.post_id=_post AND c.error_code='safety_review_required')
            OR EXISTS(SELECT 1 FROM club.fan_content_late_safety_signals s JOIN club.fan_content_checks c ON c.id=s.job_id
              WHERE c.post_id=_post AND c.post_revision=_version)
            OR NOT EXISTS(SELECT 1 FROM club.fan_content_checks c
              WHERE c.post_id=_post AND c.post_revision=_version AND c.state='flagged'
                AND cardinality(c.reasons)>0 AND c.coverage=ARRAY['text'] AND NOT 'sexual/minors'=ANY(c.reasons))
            THEN RAISE EXCEPTION 'flagged_revision_required' USING ERRCODE='40001'; END IF;
        $insert$;
        IF strpos(definition,before)=0 THEN RAISE EXCEPTION 'conditional_review_flag_anchor_missing'; END IF;
        EXECUTE replace(definition,before,after);
      END $patch$;
      """;
}
