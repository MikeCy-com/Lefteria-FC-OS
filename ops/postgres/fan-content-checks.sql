\set ON_ERROR_STOP on
-- All data and the least-privilege probe role are rolled back. Run only through the disposable PG18 runner.
BEGIN;
CREATE ROLE ci_fan_content_app NOLOGIN NOINHERIT;
GRANT USAGE ON SCHEMA club TO ci_fan_content_app;
GRANT EXECUTE ON FUNCTION
  club.fan_social_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,bytea,text,integer,uuid),
  club.fan_social_media(uuid,bigint,uuid,text,text,timestamptz,uuid,integer,uuid,text)
  TO ci_fan_content_app;
CREATE ROLE ci_fan_content_worker NOLOGIN NOINHERIT;
GRANT USAGE ON SCHEMA club TO ci_fan_content_worker;
GRANT EXECUTE ON FUNCTION club.claim_fan_content_check(),
  club.finish_fan_content_check(uuid,uuid,text,text[],text[],text,jsonb) TO ci_fan_content_worker;
DO $checks$
DECLARE
  a uuid:=gen_random_uuid(); b uuid:=gen_random_uuid(); youth uuid:=gen_random_uuid(); parent uuid:=gen_random_uuid();
  sa uuid:=gen_random_uuid(); sb uuid:=gen_random_uuid(); sy uuid:=gen_random_uuid(); sp uuid:=gen_random_uuid();
  ma uuid:=gen_random_uuid(); mb uuid:=gen_random_uuid(); moderator uuid:=gen_random_uuid(); manager uuid:=gen_random_uuid();
  pa text:='35799075101'; pb text:='35799075102'; py text:='35799075103'; pp text:='35799075104';
  expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  token text:=repeat('1',64); manager_token text:=repeat('2',64);
  post uuid:=gen_random_uuid(); old_post uuid:=gen_random_uuid(); video_post uuid:=gen_random_uuid();
  media_post uuid:=gen_random_uuid(); safety_post uuid:=gen_random_uuid();
  job uuid:=gen_random_uuid(); ready_job uuid:=gen_random_uuid(); cancel_job uuid:=gen_random_uuid();
  comment uuid:=gen_random_uuid(); answer uuid:=gen_random_uuid(); result jsonb; page jsonb; content_job jsonb; policy_version integer; lease_row record;
  late_post uuid;late_claim jsonb;new_claim jsonb;late_job uuid;late_lease uuid;
  mode text;before_post jsonb;first_signal_at timestamptz;
  jpeg bytea:=decode('ffd8ffd9','hex'); source bytea:=decode('1a45dfa300000000','hex');
  mp4 bytea:=decode('000000186674797069736f6d00000000','hex'); status text; n integer;
BEGIN
  IF EXISTS(SELECT 1 FROM club.fan_community_posts) OR EXISTS(SELECT 1 FROM club.fan_social_video_jobs)
    THEN RAISE EXCEPTION 'fan social checks require empty disposable community data'; END IF;
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,birthday,is_active,platform,created_at) VALUES
    (a,pa,'fan','Private A',DATE '1984-05-01',true,'mobile',now()),
    (b,pb,'fan','Private B',DATE '1985-06-02',true,'mobile',now()),
    (youth,py,'fan','Private child',CURRENT_DATE-interval '12 years',true,'mobile',now()),
    (parent,pp,'parent','Private parent',DATE '1984-05-01',true,'mobile',now());
  PERFORM identity.register_training_mobile_session(sa,a,pa,'fan',expires);
  PERFORM identity.register_training_mobile_session(sb,b,pb,'fan',expires);
  PERFORM identity.register_training_mobile_session(sy,youth,py,'fan',expires);
  PERFORM identity.register_training_mobile_session(sp,parent,pp,'parent',expires);
  INSERT INTO club.fan_community_profiles(identity_id,handle,display_name,bio,city,revision) VALUES
    (a,'community-a','Member A','Club','Secret A city',1),(b,'community-b','Member B','Club','Secret B city',1);
  INSERT INTO club.fan_network_members(identity_id,member_id,state,submitted_profile_revision,submitted_handle,submitted_name,
    submitted_bio,reviewed_adult,discoverable,allow_follows,allow_messages,revision) VALUES
    (a,ma,'listed',1,'community-a','Member A','Club',true,true,true,true,1),
    (b,mb,'listed',1,'community-b','Member B','Club',true,true,true,true,1);
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled) VALUES
    (moderator,'qa-community-moderator','Fixture moderator','super_admin',true,'fixture',false,false),
    (manager,'qa-community-manager','Fixture manager','manager',true,'fixture',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(moderator,'lefteria_fc'),(manager,'lefteria_fc');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at) VALUES
    (gen_random_uuid(),token,moderator,repeat('a',64),now(),expires),
    (gen_random_uuid(),manager_token,manager,repeat('b',64),now(),expires);

  SET LOCAL ROLE ci_fan_content_app;
  IF has_function_privilege(current_user,'club.claim_fan_content_check()','EXECUTE') OR
    has_function_privilege(current_user,'club.finish_fan_content_check(uuid,uuid,text,text[],text[],text,jsonb)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_content_snapshot(uuid)','EXECUTE') OR
    has_table_privilege(current_user,'club.fan_content_checks','SELECT,INSERT,UPDATE') OR
    has_table_privilege(current_user,'club.fan_content_policy_settings','SELECT,UPDATE')
    OR has_table_privilege(current_user,'club.fan_content_claim_receipts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(current_user,'club.fan_content_late_safety_signals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'club.fan_content_claim_receipts','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'club.fan_content_late_safety_signals','SELECT,INSERT,UPDATE,REFERENCES')
    THEN RAISE EXCEPTION 'client can forge moderation or read rules'; END IF;
  RESET ROLE;
  SET LOCAL ROLE ci_fan_content_worker;
  IF has_function_privilege(current_user,'club.fan_content_policy(text,text,integer,text[],text[])','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_social_moderate(text,text,uuid,integer,uuid,boolean,text,integer)','EXECUTE') OR
    has_table_privilege(current_user,'club.fan_community_posts','SELECT,UPDATE')
    OR has_table_privilege(current_user,'club.fan_content_claim_receipts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(current_user,'club.fan_content_late_safety_signals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'club.fan_content_claim_receipts','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'club.fan_content_late_safety_signals','SELECT,INSERT,UPDATE,REFERENCES')
    THEN RAISE EXCEPTION 'worker has unrelated administrator or table authority'; END IF;
  RESET ROLE;

  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',old_post,0,E'\t\n',NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',old_post,1,NULL,'public',NULL,NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'whitespace-only publication accepted'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  -- The only human queue contains a positive assessment, never all submissions.
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',post,0,'Ωραία προπόνηση #ΛΕΥΤΕΡΙΑ',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',post,1,'Ωραία προπόνηση #ΛΕΥΤΕΡΙΑ',NULL,NULL,NULL,NULL,NULL,NULL);
  result:=club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,2,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  IF result->>'state'<>'checking' OR result->'moderation'->>'status'<>'queued' OR club.fan_social_visible(b,post)
    THEN RAISE EXCEPTION 'unassessed content escaped or became human pending'; END IF;
  BEGIN PERFORM club.fan_social_moderate(token,'post_review',post,3,NULL,true,NULL,NULL);
    RAISE EXCEPTION 'admin approved unassessed content'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  SET LOCAL ROLE ci_fan_content_worker;
  content_job:=club.claim_fan_content_check();
  IF content_job->>'post_id' IS DISTINCT FROM post::text OR jsonb_array_length(content_job->'images')<>0
    OR content_job->'video' IS DISTINCT FROM 'null'::jsonb
    THEN RAISE EXCEPTION 'worker missed exact text post or returned media'; END IF;
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,gen_random_uuid(),'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'discarded' THEN RAISE EXCEPTION 'wrong worker lease accepted'; END IF;
  BEGIN PERFORM club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY[]::text[],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
    RAISE EXCEPTION 'assessment without text coverage published'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'clean' THEN RAISE EXCEPTION 'clean assessment not committed'; END IF;
  RESET ROLE;
  result:=club.fan_social_posts(sb,1,b,pb,'fan',expires,'read',post,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->>'state'<>'published' OR result->'moderation' IS DISTINCT FROM 'null'::jsonb OR result->>'revision'<>'3'
    THEN RAISE EXCEPTION 'clean publication unavailable or private assessment leaked'; END IF;

  -- Settings require the same First Team SuperAdmin authority and optimistic version as review.
  BEGIN PERFORM club.fan_content_policy(manager_token,'read',NULL,NULL,NULL);
    RAISE EXCEPTION 'manager read moderation settings'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=club.fan_content_policy(token,'read',NULL,NULL,NULL);
  policy_version:=(result->>'version')::integer;
  result:=club.fan_content_policy(token,'write',policy_version,ARRAY['ΔΟΚΙΜΑΣΤΙΚΗ ΦΡΑΣΗ'],ARRAY['sexual/minors','sexual','harassment']);
  IF (result->>'version')::integer<>policy_version+1 OR result->'blocked_terms'->>0<>'ΔΟΚΙΜΑΣΤΙΚΗ ΦΡΑΣΗ'
    THEN RAISE EXCEPTION 'policy not persisted'; END IF;
  BEGIN PERFORM club.fan_content_policy(token,'write',policy_version,ARRAY[]::text[],ARRAY['sexual/minors']);
    RAISE EXCEPTION 'stale policy write accepted'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  BEGIN PERFORM club.fan_content_policy(token,'write',policy_version+1,ARRAY[]::text[],ARRAY['unknown']);
    RAISE EXCEPTION 'unsupported category accepted'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN PERFORM club.fan_content_policy(token,'write',policy_version+1,ARRAY[repeat('x',81)],ARRAY['sexual/minors']);
    RAISE EXCEPTION 'unbounded term accepted'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN PERFORM club.fan_content_policy(token,'write',policy_version+1,ARRAY[chr(65438)],ARRAY['sexual/minors']);
    RAISE EXCEPTION 'empty normalized term accepted'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',post,3,'Δοκιμαστική φράση',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,4,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'flagged',ARRAY['word_filter'],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1"}');
  result:=club.fan_social_posts(sa,1,a,pa,'fan',expires,'read',post,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
  IF status<>'flagged' OR result->>'state'<>'pending' OR result->'moderation'->'reason_codes'->>0<>'word_filter' OR club.fan_social_visible(b,post)
    THEN RAISE EXCEPTION 'flagged content not bound to human review with reasons'; END IF;
  PERFORM club.fan_social_moderate(token,'post_review',post,5,NULL,true,NULL,NULL);
  IF NOT club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'flagged content cannot be human approved'; END IF;

  -- Real semantic flags need no literal match. No configured key/provider failure counts as clean.
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,6,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'flagged',ARRAY['sexual'],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1"}');
  IF status<>'flagged' OR (SELECT publication_state FROM club.fan_community_posts WHERE id=post)<>'pending'
    THEN RAISE EXCEPTION 'semantic flag did not enter review'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,7,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'retry',ARRAY[]::text[],ARRAY[]::text[],'provider_unavailable','{}');
  IF status<>'retry' OR (SELECT publication_state FROM club.fan_community_posts WHERE id=post)<>'checking' OR club.fan_social_visible(b,post)
    THEN RAISE EXCEPTION 'provider outage was published or sent for human approval'; END IF;
  UPDATE club.fan_content_checks SET available_at=clock_timestamp()-interval '1 second' WHERE id=(content_job->>'job_id')::uuid;
  content_job:=club.claim_fan_content_check();
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'unavailable',ARRAY[]::text[],ARRAY[]::text[],'provider_invalid_response','{}');
  IF status<>'unavailable' THEN RAISE EXCEPTION 'malformed analysis did not fail closed'; END IF;

  -- A policy edit during analysis forces another real check before publication.
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,8,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  result:=club.fan_content_policy(token,'write',policy_version+1,ARRAY['νέος κανόνας'],ARRAY['sexual/minors','sexual']);
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'retry' OR club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'obsolete policy published'; END IF;
  content_job:=club.claim_fan_content_check();
  IF (content_job->>'policy_version')::integer<>policy_version+2 THEN RAISE EXCEPTION 'policy retry used old rules'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',post,9,'Changed during analysis',NULL,NULL,NULL,NULL,NULL,NULL);
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'discarded' OR club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'stale revision published'; END IF;

  -- Text identity is independently bound, even if a trusted fixture changes bytes without a revision.
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,10,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  UPDATE club.fan_community_posts SET body='Changed trusted fixture bytes' WHERE id=post;
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'discarded' OR club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'changed content snapshot published'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,11,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,12,NULL,'private',NULL,NULL,NULL,NULL,NULL);
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'discarded' OR (SELECT audience||'/'||publication_state FROM club.fan_community_posts WHERE id=post)<>'private/draft'
    THEN RAISE EXCEPTION 'withdrawn intent resurrected'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,13,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  UPDATE club.fan_network_members SET state='suspended' WHERE identity_id=a;
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'discarded' OR club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'ineligible author published'; END IF;
  UPDATE club.fan_network_members SET state='listed' WHERE identity_id=a;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,14,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'delete',post,15,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'discarded' OR club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'deleted post resurrected'; END IF;

  -- The restricted rollout must never claim or publish new visual media.
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',media_post,0,'Synthetic photo fixture',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'image_set',media_post,1,NULL,NULL,1,jpeg,NULL,NULL,NULL);
  result:=club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',media_post,2,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  IF result->>'state'<>'checking' OR result->'moderation'->>'status'<>'unavailable'
    OR club.claim_fan_content_check() IS NOT NULL OR club.fan_social_visible(b,media_post)
    THEN RAISE EXCEPTION 'visual media escaped the private hold'; END IF;
  UPDATE club.fan_content_checks SET state='queued',error_code=NULL,available_at=clock_timestamp()-interval '1 second'
    WHERE post_id=media_post AND post_revision=3;
  IF (SELECT count(*) FROM club.fan_content_checks WHERE state IN ('queued','retry') AND available_at<=clock_timestamp())<>1
    THEN RAISE EXCEPTION 'queued image probe requires exactly one eligible job'; END IF;
  -- A VOLATILE claim mutates the row. Execute it in its own statement:
  -- a sibling subquery in the same SQL expression can use the earlier
  -- snapshot, and boolean-expression evaluation order is not guaranteed.
  SET LOCAL ROLE ci_fan_content_worker;
  content_job:=club.claim_fan_content_check();
  RESET ROLE;
  IF content_job IS NOT NULL THEN RAISE EXCEPTION 'unexpected queued image was returned to worker'; END IF;
  IF NOT EXISTS(SELECT 1 FROM club.fan_content_checks WHERE post_id=media_post AND post_revision=3
      AND state='unavailable' AND error_code='analysis_unavailable' AND attempts=0
      AND lease_token IS NULL AND lease_expires_at IS NULL AND checked_at IS NOT NULL)
    THEN RAISE EXCEPTION 'unexpected queued image did not transition to a private unavailable hold'; END IF;
  -- Privileged, rolled-back lease fixture exercises the independent completion guard.
  UPDATE club.fan_content_checks SET state='processing',lease_token=gen_random_uuid(),
    lease_expires_at=clock_timestamp()+interval '1 minute',source_sha256=club.fan_content_snapshot(media_post)
    WHERE post_id=media_post AND post_revision=3;
  SELECT id,lease_token INTO lease_row FROM club.fan_content_checks WHERE post_id=media_post AND post_revision=3;
  status:=club.finish_fan_content_check(lease_row.id,lease_row.lease_token,'clean',ARRAY[]::text[],ARRAY['text','images'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'unavailable' OR club.fan_social_visible(b,media_post)
    THEN RAISE EXCEPTION 'forged clean visual verdict published'; END IF;
  UPDATE club.fan_content_checks SET state='flagged',reasons=ARRAY['sexual'],coverage=ARRAY['text'],error_code=NULL WHERE post_id=media_post AND post_revision=3;
  UPDATE club.fan_community_posts SET publication_state='pending' WHERE id=media_post;
  BEGIN PERFORM club.fan_social_moderate(token,'post_review',media_post,3,NULL,true,NULL,NULL);
    RAISE EXCEPTION 'ordinary moderator approved held visual media'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE club.fan_community_posts SET publication_state='checking' WHERE id=media_post;
  UPDATE club.fan_content_checks SET state='unavailable',reasons=ARRAY[]::text[],error_code='analysis_unavailable' WHERE post_id=media_post AND post_revision=3;

  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',video_post,0,'Video fixture',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.enqueue_fan_video(sa,1,a,pa,'fan',expires,video_post,1,ready_job,'video/mp4',source);
  SELECT * INTO lease_row FROM club.claim_fan_video();
  PERFORM club.finish_fan_video(ready_job,lease_row.lease,'ready',mp4,jpeg,1000,640,360);
  result:=club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',video_post,2,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  IF result->>'state'<>'checking' OR result->'moderation'->>'status'<>'unavailable'
    OR club.claim_fan_content_check() IS NOT NULL OR club.fan_social_visible(b,video_post)
    OR club.fan_social_media(sb,1,b,pb,'fan',expires,video_post,NULL,ready_job,'content') IS NOT NULL
    THEN RAISE EXCEPTION 'processed video escaped the private hold'; END IF;
  UPDATE club.fan_content_checks SET state='processing',lease_token=gen_random_uuid(),
    lease_expires_at=clock_timestamp()+interval '1 minute',source_sha256=club.fan_content_snapshot(video_post)
    WHERE post_id=video_post AND post_revision=3;
  SELECT id,lease_token INTO lease_row FROM club.fan_content_checks WHERE post_id=video_post AND post_revision=3;
  status:=club.finish_fan_content_check(lease_row.id,lease_row.lease_token,'clean',ARRAY[]::text[],ARRAY['text','video_frames','video_audio'],NULL,
    '{"profile":"fan-content-v1","audio":"silent","video_frame_count":2,"video_sample_interval_ms":1000,"sample_timestamps_ms":[0,967]}');
  IF status<>'unavailable' OR club.fan_social_visible(b,video_post)
    THEN RAISE EXCEPTION 'forged complete video verdict published'; END IF;

  -- Only a synthetic category token is used, never actual harmful content.
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',safety_post,0,'Synthetic mandatory-signal fixture',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',safety_post,1,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  content_job:=club.claim_fan_content_check();
  status:=club.finish_fan_content_check((content_job->>'job_id')::uuid,(content_job->>'lease')::uuid,'flagged',ARRAY['sexual/minors'],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1"}');
  IF status<>'unavailable' OR club.fan_social_visible(b,safety_post)
    OR (SELECT publication_state FROM club.fan_community_posts WHERE id=safety_post)<>'checking'
    OR NOT EXISTS(SELECT 1 FROM club.fan_content_checks WHERE post_id=safety_post AND error_code='safety_review_required')
    THEN RAISE EXCEPTION 'mandatory child-safety signal entered ordinary approval'; END IF;
  result:=club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',safety_post,2,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  IF result->'moderation'->>'status'<>'unavailable' OR result->'moderation'->'reason_codes'->>0<>'safety_review_required'
    OR club.claim_fan_content_check() IS NOT NULL OR club.fan_social_visible(b,safety_post)
    THEN RAISE EXCEPTION 'repeat submission cleared safety hold'; END IF;
  UPDATE club.fan_content_checks SET state='flagged',reasons=ARRAY['sexual'],coverage=ARRAY['text'],error_code=NULL WHERE post_id=safety_post AND post_revision=3;
  UPDATE club.fan_community_posts SET publication_state='pending' WHERE id=safety_post;
  BEGIN PERFORM club.fan_social_moderate(token,'post_review',safety_post,3,NULL,true,NULL,NULL);
    RAISE EXCEPTION 'ordinary approval cleared earlier mandatory safety signal'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  -- A delayed authentic signal is separate from permission to publish.
  -- Synthetic category tokens and ordinary invented text only.
  FOREACH mode IN ARRAY ARRAY['edit','withdraw','delete'] LOOP
    late_post:=gen_random_uuid();
    PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',late_post,0,'Synthetic correlation fixture',NULL,NULL,NULL,NULL,NULL,NULL);
    PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',late_post,1,NULL,'public',NULL,NULL,NULL,NULL,NULL);
    SET LOCAL ROLE ci_fan_content_worker;
    late_claim:=club.claim_fan_content_check();
    RESET ROLE;
    IF late_claim->>'post_id' IS DISTINCT FROM late_post::text THEN RAISE EXCEPTION 'late signal fixture claim mismatch'; END IF;
    late_job:=(late_claim->>'job_id')::uuid;late_lease:=(late_claim->>'lease')::uuid;
    IF NOT EXISTS(SELECT 1 FROM club.fan_content_claim_receipts r
      WHERE r.job_id=late_job AND r.lease_digest=sha256(convert_to(late_lease::text,'UTF8'))
        AND r.policy_version=(late_claim->>'policy_version')::integer AND r.consumed_at IS NULL
        AND r.source_sha256=club.fan_content_snapshot(late_post))
      THEN RAISE EXCEPTION 'issued claim lacks private proof'; END IF;
    IF mode='edit' THEN
      PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',late_post,2,'Synthetic new revision',NULL,NULL,NULL,NULL,NULL,NULL);
    ELSIF mode='withdraw' THEN
      PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',late_post,2,NULL,'private',NULL,NULL,NULL,NULL,NULL);
    ELSE
      PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'delete',late_post,2,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
    END IF;
    SELECT to_jsonb(p) INTO before_post FROM club.fan_community_posts p WHERE p.id=late_post;
    SET LOCAL ROLE ci_fan_content_worker;
    status:=club.finish_fan_content_check(late_job,gen_random_uuid(),'flagged',ARRAY['sexual/minors'],ARRAY['text'],NULL,
      '{"profile":"fan-content-v1","audio":"not_applicable"}');
    IF status<>'discarded' THEN RAISE EXCEPTION 'wrong late token accepted'; END IF;
    BEGIN
      PERFORM club.finish_fan_content_check(late_job,late_lease,'flagged',ARRAY['sexual/minors'],ARRAY[]::text[],NULL,
        '{"profile":"fan-content-v1","audio":"not_applicable"}');
      RAISE EXCEPTION 'malformed mandatory result accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    RESET ROLE;
    IF EXISTS(SELECT 1 FROM club.fan_content_late_safety_signals WHERE job_id=late_job)
      OR EXISTS(SELECT 1 FROM club.fan_content_claim_receipts WHERE job_id=late_job AND consumed_at IS NOT NULL)
      THEN RAISE EXCEPTION 'invalid result forged or consumed late evidence'; END IF;
    SET LOCAL ROLE ci_fan_content_worker;
    status:=club.finish_fan_content_check(late_job,late_lease,'flagged',ARRAY['sexual/minors'],ARRAY['text'],NULL,
      '{"profile":"fan-content-v1","audio":"not_applicable"}');
    RESET ROLE;
    IF status<>'discarded'
      OR (SELECT to_jsonb(p) FROM club.fan_community_posts p WHERE p.id=late_post) IS DISTINCT FROM before_post
      OR club.fan_social_visible(b,late_post)
      OR NOT EXISTS(SELECT 1 FROM club.fan_content_late_safety_signals signal
        WHERE signal.job_id=late_job AND signal.policy_version=(late_claim->>'policy_version')::integer)
      OR NOT EXISTS(SELECT 1 FROM club.fan_content_claim_receipts WHERE job_id=late_job AND consumed_at IS NOT NULL)
      THEN RAISE EXCEPTION 'late safety signal lost or changed newer post: %',mode; END IF;
    SELECT recorded_at INTO first_signal_at FROM club.fan_content_late_safety_signals WHERE job_id=late_job;
    SET LOCAL ROLE ci_fan_content_worker;
    status:=club.finish_fan_content_check(late_job,late_lease,'flagged',ARRAY['sexual/minors'],ARRAY['text'],NULL,
      '{"profile":"fan-content-v1","audio":"not_applicable"}');
    RESET ROLE;
    IF status<>'discarded'
      OR (SELECT count(*) FROM club.fan_content_late_safety_signals WHERE job_id=late_job)<>1
      OR (SELECT recorded_at FROM club.fan_content_late_safety_signals WHERE job_id=late_job) IS DISTINCT FROM first_signal_at
      THEN RAISE EXCEPTION 'late signal replay changed evidence'; END IF;
  END LOOP;

  -- Re-leased exact snapshots cannot escape an authenticated late signal,
  -- even when the new lease has already published the same snapshot.
  FOREACH mode IN ARRAY ARRAY['reclaimed','published'] LOOP
    late_post:=gen_random_uuid();
    PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',late_post,0,'Synthetic lease rollover fixture',NULL,NULL,NULL,NULL,NULL,NULL);
    PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',late_post,1,NULL,'public',NULL,NULL,NULL,NULL,NULL);
    late_claim:=club.claim_fan_content_check();
    IF late_claim->>'post_id' IS DISTINCT FROM late_post::text THEN RAISE EXCEPTION 'rollover fixture claim mismatch'; END IF;
    late_job:=(late_claim->>'job_id')::uuid;late_lease:=(late_claim->>'lease')::uuid;
    UPDATE club.fan_content_checks SET lease_expires_at=clock_timestamp()-interval '1 second' WHERE id=late_job;
    new_claim:=club.claim_fan_content_check();
    IF new_claim->>'job_id' IS DISTINCT FROM late_claim->>'job_id'
      OR new_claim->>'lease' IS NOT DISTINCT FROM late_claim->>'lease'
      THEN RAISE EXCEPTION 'exact job was not re-leased'; END IF;
    SET LOCAL ROLE ci_fan_content_worker;
    IF mode='published' THEN
      status:=club.finish_fan_content_check(late_job,(new_claim->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
        '{"profile":"fan-content-v1","audio":"not_applicable"}');
      IF status<>'clean' THEN RAISE EXCEPTION 'current clean control did not publish'; END IF;
    END IF;
    status:=club.finish_fan_content_check(late_job,late_lease,'flagged',ARRAY['sexual/minors'],ARRAY['text'],NULL,
      '{"profile":"fan-content-v1","audio":"not_applicable"}');
    RESET ROLE;
    IF status<>'discarded' OR club.fan_social_visible(b,late_post)
      OR NOT EXISTS(SELECT 1 FROM club.fan_content_late_safety_signals WHERE job_id=late_job)
      OR NOT EXISTS(SELECT 1 FROM club.fan_content_checks WHERE id=late_job
        AND state='unavailable' AND error_code='safety_review_required' AND lease_token IS NULL)
      OR NOT EXISTS(SELECT 1 FROM club.fan_community_posts WHERE id=late_post
        AND revision=2 AND publication_state='checking' AND published_revision IS NULL AND published_at IS NULL)
      THEN RAISE EXCEPTION 'late same-snapshot signal not contained: %',mode; END IF;
    SET LOCAL ROLE ci_fan_content_worker;
    status:=club.finish_fan_content_check(late_job,(new_claim->>'lease')::uuid,'clean',ARRAY[]::text[],ARRAY['text'],NULL,
      '{"profile":"fan-content-v1","audio":"not_applicable"}');
    RESET ROLE;
    IF status<>'discarded' OR club.fan_social_visible(b,late_post)
      THEN RAISE EXCEPTION 'superseded clean lease cleared the late hold'; END IF;
  END LOOP;

  -- A claim outside the bounded correlation window cannot create evidence.
  late_post:=gen_random_uuid();
  PERFORM club.fan_social_posts(sb,1,b,pb,'fan',expires,'write',late_post,0,'Synthetic expired correlation fixture',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.fan_social_posts(sb,1,b,pb,'fan',expires,'publication',late_post,1,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  late_claim:=club.claim_fan_content_check();
  IF late_claim->>'post_id' IS DISTINCT FROM late_post::text THEN RAISE EXCEPTION 'expired fixture claim mismatch'; END IF;
  late_job:=(late_claim->>'job_id')::uuid;late_lease:=(late_claim->>'lease')::uuid;
  UPDATE club.fan_content_checks SET lease_expires_at=clock_timestamp()-interval '1 second' WHERE id=late_job;
  UPDATE club.fan_content_claim_receipts SET claimed_at=clock_timestamp()-interval '2 hours',
    correlation_until=clock_timestamp()-interval '1 second' WHERE job_id=late_job;
  SET LOCAL ROLE ci_fan_content_worker;
  status:=club.finish_fan_content_check(late_job,late_lease,'flagged',ARRAY['sexual/minors'],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  RESET ROLE;
  IF status<>'discarded' OR EXISTS(SELECT 1 FROM club.fan_content_late_safety_signals WHERE job_id=late_job)
    THEN RAISE EXCEPTION 'expired proof forged a signal'; END IF;
  new_claim:=club.claim_fan_content_check();
  IF new_claim->>'job_id' IS DISTINCT FROM late_job::text
    OR EXISTS(SELECT 1 FROM club.fan_content_claim_receipts WHERE job_id=late_job
      AND lease_digest=sha256(convert_to(late_lease::text,'UTF8')))
    THEN RAISE EXCEPTION 'expired proof not purged'; END IF;
  PERFORM club.fan_content_policy(token,'write',policy_version+2,ARRAY['synthetic rule'],ARRAY['sexual/minors']);
  status:=club.finish_fan_content_check(late_job,(new_claim->>'lease')::uuid,'flagged',ARRAY['sexual/minors'],ARRAY['text'],NULL,
    '{"profile":"fan-content-v1","audio":"not_applicable"}');
  IF status<>'unavailable' OR club.fan_social_visible(a,late_post)
    THEN RAISE EXCEPTION 'policy change cleared mandatory signal'; END IF;
END $checks$;
ROLLBACK;
