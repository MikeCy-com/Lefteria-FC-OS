namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanConditionalModeration
{
    private const string Worker = """
      CREATE FUNCTION club.fan_content_snapshot(_post uuid) RETURNS bytea
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT sha256(convert_to(jsonb_build_object('body',p.body,'audience',p.audience,'video_id',p.video_id,
          'images',(SELECT jsonb_agg(jsonb_build_array(i.slot,encode(sha256(i.sanitized_jpeg),'hex')) ORDER BY i.slot)
            FROM club.fan_community_post_images i WHERE i.post_id=p.id),
          'video_sha256',(SELECT encode(sha256(r.mp4),'hex') FROM club.fan_social_video_results r WHERE r.job_id=p.video_id))::text,'UTF8'))
          FROM club.fan_community_posts p WHERE p.id=_post;
      $f$;

      CREATE FUNCTION club.claim_fan_content_check() RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE policy_row club.fan_content_policy_settings%ROWTYPE;j club.fan_content_checks%ROWTYPE;
        p club.fan_community_posts%ROWTYPE;occurred timestamptz:=clock_timestamp();
      BEGIN
        -- Serializes the small claim transaction; never held across a provider/decoder call.
        UPDATE club.fan_content_policy_settings SET worker_last_seen_at=occurred WHERE id RETURNING * INTO policy_row;
        -- Expired correlation proof cannot authorize even a safety receipt.
        DELETE FROM club.fan_content_claim_receipts WHERE correlation_until<occurred;
        UPDATE club.fan_content_checks SET state=CASE WHEN attempts>=3 THEN 'unavailable' ELSE 'retry' END,
          error_code='analysis_unavailable',lease_token=NULL,lease_expires_at=NULL,available_at=occurred
          WHERE state='processing' AND lease_expires_at<=occurred;
        SELECT * INTO j FROM club.fan_content_checks WHERE state IN ('queued','retry') AND available_at<=occurred
          ORDER BY available_at,id LIMIT 1 FOR UPDATE SKIP LOCKED;
        IF NOT FOUND THEN RETURN NULL; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||j.post_id::text,0));
        SELECT * INTO p FROM club.fan_community_posts WHERE id=j.post_id FOR UPDATE;
        occurred:=clock_timestamp();
        IF p.id IS NULL OR p.deleted_at IS NOT NULL OR p.revision<>j.post_revision OR p.audience='private'
          OR p.publication_state<>'checking' THEN
          UPDATE club.fan_content_checks SET state='discarded',checked_at=occurred WHERE id=j.id;
          RETURN NULL;
        END IF;
        -- Do not return any visual content or already-held post to the
        -- generic analysis service. A safety hold survives resubmission.
        IF EXISTS(SELECT 1 FROM club.fan_content_checks c WHERE c.post_id=p.id AND c.error_code='safety_review_required')
          OR EXISTS(SELECT 1 FROM club.fan_content_late_safety_signals s WHERE s.job_id=j.id) THEN
          UPDATE club.fan_content_checks SET state='unavailable',error_code='safety_review_required',checked_at=occurred WHERE id=j.id;
          RETURN NULL;
        END IF;
        IF p.video_id IS NOT NULL OR EXISTS(SELECT 1 FROM club.fan_community_post_images i WHERE i.post_id=p.id) THEN
          UPDATE club.fan_content_checks SET state='unavailable',error_code='analysis_unavailable',
            checked_at=occurred,reasons=ARRAY[]::text[],coverage=ARRAY[]::text[],details='{}'::jsonb WHERE id=j.id;
          RETURN NULL;
        END IF;
        IF NOT club.fan_network_active(p.author_id) OR p.video_id IS NOT NULL AND NOT EXISTS(
          SELECT 1 FROM club.fan_social_video_jobs v JOIN club.fan_social_video_results r ON r.job_id=v.id
            WHERE v.id=p.video_id AND v.post_id=p.id AND v.state='ready') THEN
          UPDATE club.fan_content_checks SET state='unavailable',error_code='analysis_unavailable',checked_at=occurred WHERE id=j.id;
          RETURN NULL;
        END IF;
        UPDATE club.fan_content_checks SET state='processing',attempts=CASE WHEN policy_version=policy_row.version THEN attempts+1 ELSE 1 END,
          policy_version=policy_row.version,lease_token=gen_random_uuid(),lease_expires_at=occurred+interval '10 minutes',
          source_sha256=club.fan_content_snapshot(p.id),error_code=NULL,reasons=ARRAY[]::text[],coverage=ARRAY[]::text[],details='{}'::jsonb
          WHERE id=j.id RETURNING * INTO j;
        INSERT INTO club.fan_content_claim_receipts(job_id,lease_digest,policy_version,source_sha256,claimed_at,correlation_until)
          VALUES(j.id,sha256(convert_to(j.lease_token::text,'UTF8')),j.policy_version,j.source_sha256,
            occurred,j.lease_expires_at+interval '1 hour');
        RETURN jsonb_build_object('job_id',j.id,'lease',j.lease_token,'post_id',p.id,'post_revision',p.revision,
          'policy_version',j.policy_version,'body',p.body,'blocked_terms',policy_row.blocked_terms,
          'review_categories',policy_row.review_categories,'attempts',j.attempts,
          'images',coalesce((SELECT jsonb_agg(jsonb_build_object('slot',slot,'jpeg',encode(sanitized_jpeg,'base64')) ORDER BY slot)
            FROM club.fan_community_post_images WHERE post_id=p.id),'[]'::jsonb),
          'video',(SELECT jsonb_build_object('id',r.job_id,'mp4',encode(r.mp4,'base64'),'duration_ms',r.duration_ms)
            FROM club.fan_social_video_results r WHERE r.job_id=p.video_id));
      END $f$;

      CREATE FUNCTION club.finish_fan_content_check(_job uuid,_lease uuid,_outcome text,_reasons text[],_coverage text[],_error text,_details jsonb DEFAULT '{}'::jsonb)
      RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE policy_row club.fan_content_policy_settings%ROWTYPE;j club.fan_content_checks%ROWTYPE;
        p club.fan_community_posts%ROWTYPE;occurred timestamptz:=clock_timestamp();required text[]:=ARRAY['text'];result text;
        receipt club.fan_content_claim_receipts%ROWTYPE;
        authenticated boolean;lease_current boolean;post_current boolean;mandatory boolean;
      BEGIN
        IF _job IS NULL OR _lease IS NULL OR _outcome IS NULL OR _outcome NOT IN ('clean','flagged','retry','unavailable') OR _reasons IS NULL OR _coverage IS NULL OR
          cardinality(_reasons)>32 OR array_ndims(_reasons)>1 OR array_position(_reasons,NULL) IS NOT NULL OR
          cardinality(_coverage)>4 OR array_ndims(_coverage)>1 OR array_position(_coverage,NULL) IS NOT NULL OR
          NOT _coverage<@ARRAY['text','images','video_frames','video_audio'] OR _details IS NULL OR jsonb_typeof(_details)<>'object' OR
          octet_length(_details::text)>4096 OR EXISTS(SELECT 1 FROM jsonb_object_keys(_details) k
            WHERE k NOT IN ('profile','video_sample_interval_ms','video_frame_count','audio','sample_timestamps_ms')) OR
          _error IS NOT NULL AND _error NOT IN ('provider_unavailable','provider_invalid_response','video_analysis_unavailable','media_invalid','analysis_unavailable')
          THEN RAISE EXCEPTION 'invalid_assessment' USING ERRCODE='22023'; END IF;
        IF _details ? 'audio' AND (jsonb_typeof(_details->'audio')<>'string' OR
            _details->>'audio' NOT IN ('transcribed','silent','not_applicable')) OR
          _details ? 'video_sample_interval_ms' AND _details->'video_sample_interval_ms'<>'1000'::jsonb OR
          _details ? 'video_frame_count' AND (jsonb_typeof(_details->'video_frame_count')<>'number' OR
            (_details->>'video_frame_count')!~'^[0-9]{1,2}$')
          THEN RAISE EXCEPTION 'invalid_coverage_details' USING ERRCODE='22023'; END IF;
        IF _details ? 'video_frame_count' AND (_details->>'video_frame_count')::integer NOT BETWEEN 1 AND 61
          THEN RAISE EXCEPTION 'invalid_frame_count' USING ERRCODE='22023'; END IF;
        IF _details ? 'sample_timestamps_ms' THEN
          IF jsonb_typeof(_details->'sample_timestamps_ms')<>'array' OR
            jsonb_array_length(_details->'sample_timestamps_ms') NOT BETWEEN 1 AND 61 OR
            EXISTS(SELECT 1 FROM jsonb_array_elements(_details->'sample_timestamps_ms') t
              WHERE jsonb_typeof(t)<>'number' OR t::text!~'^[0-9]{1,5}$')
            THEN RAISE EXCEPTION 'invalid_sample_times' USING ERRCODE='22023'; END IF;
          IF EXISTS(SELECT 1 FROM (SELECT value::text::integer ms,
              lag(value::text::integer) OVER(ORDER BY ordinality) previous
              FROM jsonb_array_elements(_details->'sample_timestamps_ms') WITH ORDINALITY) t
            WHERE ms>60000 OR ms<=previous) OR
            jsonb_array_length(_details->'sample_timestamps_ms') IS DISTINCT FROM (_details->>'video_frame_count')::integer
            THEN RAISE EXCEPTION 'invalid_sample_order' USING ERRCODE='22023'; END IF;
        END IF;
        -- A malformed category token alone is not a trusted safety signal.
        mandatory:=coalesce(_outcome='flagged' AND _error IS NULL AND 'sexual/minors'=ANY(_reasons)
          AND _coverage=ARRAY['text'] AND _details->>'profile'='fan-content-v1'
          AND coalesce(_details->>'audio','not_applicable')='not_applicable'
          AND NOT (_details ?| ARRAY['video_frame_count','video_sample_interval_ms','sample_timestamps_ms'])
          AND _reasons<@ARRAY['sexual','sexual/minors','harassment','harassment/threatening','hate','hate/threatening',
            'violence','violence/graphic','self-harm','self-harm/intent','self-harm/instructions','illicit','illicit/violent','word_filter'],false);
        IF 'sexual/minors'=ANY(_reasons) AND NOT mandatory
          THEN RAISE EXCEPTION 'invalid_mandatory_signal' USING ERRCODE='22023'; END IF;
        SELECT * INTO policy_row FROM club.fan_content_policy_settings WHERE id FOR SHARE;
        SELECT * INTO j FROM club.fan_content_checks WHERE id=_job;
        IF NOT FOUND THEN RETURN 'discarded'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||j.post_id::text,0));
        SELECT * INTO p FROM club.fan_community_posts WHERE id=j.post_id FOR UPDATE;
        SELECT * INTO j FROM club.fan_content_checks WHERE id=_job FOR UPDATE;
        -- A caller may have waited behind another transaction; lease validity is checked now.
        occurred:=clock_timestamp();
        IF j.id IS NULL THEN RETURN 'discarded'; END IF;
        lease_current:=coalesce(j.state='processing' AND j.lease_token=_lease AND j.lease_expires_at>occurred,false);
        post_current:=coalesce(p.id IS NOT NULL AND p.deleted_at IS NULL AND p.revision=j.post_revision AND p.audience<>'private'
          AND p.publication_state='checking' AND club.fan_network_active(p.author_id)
          AND j.source_sha256 IS NOT DISTINCT FROM club.fan_content_snapshot(p.id)
          AND (p.video_id IS NULL OR EXISTS(SELECT 1 FROM club.fan_social_video_jobs v JOIN club.fan_social_video_results r ON r.job_id=v.id
            WHERE v.id=p.video_id AND v.post_id=p.id AND v.state='ready')),false);
        -- A genuine issued claim may return after an edit, expiry or another
        -- claim. Consume its bounded proof once, independently of whether it
        -- still has authority to publish. A wrong/replayed token cannot signal.
        UPDATE club.fan_content_claim_receipts SET consumed_at=occurred
          WHERE job_id=_job AND lease_digest=sha256(convert_to(_lease::text,'UTF8'))
            AND consumed_at IS NULL AND claimed_at<=occurred AND correlation_until>=occurred
          RETURNING * INTO receipt;
        authenticated:=FOUND;
        IF NOT lease_current OR NOT post_current THEN
          IF authenticated AND mandatory THEN
            INSERT INTO club.fan_content_late_safety_signals(job_id,policy_version,recorded_at)
              VALUES(j.id,receipt.policy_version,occurred) ON CONFLICT(job_id) DO NOTHING;
            -- Contain only the exact same still-current snapshot. An edited,
            -- withdrawn or deleted post is never resurrected or overwritten.
            IF p.id IS NOT NULL AND p.deleted_at IS NULL AND p.revision=j.post_revision
              AND p.audience<>'private' AND p.publication_state IN ('checking','pending','published')
              AND receipt.source_sha256 IS NOT DISTINCT FROM club.fan_content_snapshot(p.id) THEN
              UPDATE club.fan_community_posts SET publication_state='checking',published_revision=NULL,
                published_at=NULL,changed_at=occurred WHERE id=p.id;
              UPDATE club.fan_content_checks SET state='unavailable',error_code='safety_review_required',
                reasons=ARRAY['sexual/minors'],coverage=ARRAY[]::text[],details='{}'::jsonb,
                lease_token=NULL,lease_expires_at=NULL,checked_at=occurred WHERE id=j.id;
              RETURN 'discarded';
            END IF;
          END IF;
          IF lease_current THEN
            UPDATE club.fan_content_checks SET state='discarded',lease_token=NULL,lease_expires_at=NULL,checked_at=occurred WHERE id=j.id;
          END IF;
          RETURN 'discarded';
        END IF;
        -- A mandatory child-safety signal is not an ordinary review item.
        -- Retain the protected signal and block subsequent submissions for
        -- this post until a separate qualified workflow exists.
        IF mandatory OR EXISTS(SELECT 1 FROM club.fan_content_checks c
            WHERE c.post_id=p.id AND c.error_code='safety_review_required')
          OR EXISTS(SELECT 1 FROM club.fan_content_late_safety_signals s WHERE s.job_id=j.id) THEN
          UPDATE club.fan_content_checks SET state='unavailable',error_code='safety_review_required',
            reasons=ARRAY['sexual/minors'],coverage=ARRAY[]::text[],details='{}'::jsonb,checked_at=occurred,
            lease_token=NULL,lease_expires_at=NULL WHERE id=j.id;
          RETURN 'unavailable';
        END IF;
        IF p.video_id IS NOT NULL OR EXISTS(SELECT 1 FROM club.fan_community_post_images i WHERE i.post_id=p.id) THEN
          UPDATE club.fan_content_checks SET state='unavailable',error_code='analysis_unavailable',
            reasons=ARRAY[]::text[],coverage=ARRAY[]::text[],details='{}'::jsonb,checked_at=occurred,
            lease_token=NULL,lease_expires_at=NULL WHERE id=j.id;
          RETURN 'unavailable';
        END IF;
        IF j.policy_version<>policy_row.version THEN
          UPDATE club.fan_content_checks SET state='queued',policy_version=policy_row.version,attempts=0,lease_token=NULL,
            lease_expires_at=NULL,available_at=occurred,reasons=ARRAY[]::text[],coverage=ARRAY[]::text[],details='{}'::jsonb,error_code=NULL WHERE id=j.id;
          RETURN 'retry';
        END IF;
        IF _outcome IN ('clean','flagged') THEN
          IF _error IS NOT NULL OR _details->>'profile' IS DISTINCT FROM 'fan-content-v1' OR
            _details ? 'audio' AND _details->>'audio' NOT IN ('transcribed','silent','not_applicable') OR
            NOT _reasons<@(policy_row.review_categories||ARRAY['word_filter']) OR
            'word_filter'=ANY(_reasons) AND cardinality(policy_row.blocked_terms)=0 OR
            _coverage IS DISTINCT FROM ARRAY['text'] OR
            _outcome='clean' AND cardinality(_reasons)<>0 OR _outcome='flagged' AND cardinality(_reasons)=0
            THEN RAISE EXCEPTION 'invalid_verdict' USING ERRCODE='22023'; END IF;
          IF EXISTS(SELECT 1 FROM club.fan_community_post_images WHERE post_id=p.id) THEN required:=required||ARRAY['images']; END IF;
          IF p.video_id IS NOT NULL THEN required:=required||ARRAY['video_frames','video_audio']; END IF;
          -- A positive flag may stop work early. Clean requires every applicable modality.
          IF _outcome='clean' AND (NOT required<@_coverage OR NOT _coverage<@required OR _details->>'audio' IS NULL OR
            p.video_id IS NULL AND _details->>'audio'<>'not_applicable' OR
            p.video_id IS NOT NULL AND (_details->>'audio' NOT IN ('transcribed','silent') OR
              _details->'video_sample_interval_ms' IS DISTINCT FROM '1000'::jsonb OR
              NOT _details ? 'sample_timestamps_ms' OR
              jsonb_typeof(_details->'video_frame_count') IS DISTINCT FROM 'number' OR
              NOT coalesce((_details->>'video_frame_count')~'^[0-9]{1,2}$',false)))
            THEN RAISE EXCEPTION 'incomplete_assessment' USING ERRCODE='22023'; END IF;
          IF _outcome='clean' AND p.video_id IS NOT NULL AND (_details->>'video_frame_count')::integer NOT BETWEEN 1 AND 61
            THEN RAISE EXCEPTION 'incomplete_video_assessment' USING ERRCODE='22023'; END IF;
          UPDATE club.fan_community_posts SET publication_state=CASE WHEN _outcome='clean' THEN 'published' ELSE 'pending' END,
            published_revision=CASE WHEN _outcome='clean' THEN revision END,
            published_at=CASE WHEN _outcome='clean' THEN occurred END,changed_at=occurred WHERE id=p.id;
          result:=_outcome;
        ELSE
          IF _error IS NULL OR cardinality(_reasons)>0 THEN RAISE EXCEPTION 'invalid_failure' USING ERRCODE='22023'; END IF;
          result:=CASE WHEN _outcome='unavailable' OR j.attempts>=3 THEN 'unavailable' ELSE 'retry' END;
        END IF;
        UPDATE club.fan_content_checks SET state=result,reasons=_reasons,coverage=_coverage,details=_details,error_code=_error,
          checked_at=occurred,lease_token=NULL,lease_expires_at=NULL,available_at=occurred+interval '1 minute' WHERE id=j.id;
        RETURN result;
      END $f$;
      """;
}
