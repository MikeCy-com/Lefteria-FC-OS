\set ON_ERROR_STOP on
-- All data and the least-privilege probe role are rolled back. Run only through the disposable PG18 runner.
BEGIN;
CREATE ROLE ci_fan_social_reader NOLOGIN NOINHERIT;
GRANT USAGE ON SCHEMA club TO ci_fan_social_reader;
GRANT EXECUTE ON FUNCTION
  club.fan_social_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,bytea,text,integer,uuid),
  club.fan_social_media(uuid,bigint,uuid,text,text,timestamptz,uuid,integer,uuid,text)
  TO ci_fan_social_reader;
DO $checks$
DECLARE
  a uuid:=gen_random_uuid(); b uuid:=gen_random_uuid(); youth uuid:=gen_random_uuid(); parent uuid:=gen_random_uuid();
  sa uuid:=gen_random_uuid(); sb uuid:=gen_random_uuid(); sy uuid:=gen_random_uuid(); sp uuid:=gen_random_uuid();
  ma uuid:=gen_random_uuid(); mb uuid:=gen_random_uuid(); moderator uuid:=gen_random_uuid(); manager uuid:=gen_random_uuid();
  pa text:='35799075101'; pb text:='35799075102'; py text:='35799075103'; pp text:='35799075104';
  expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  token text:=repeat('1',64); manager_token text:=repeat('2',64);
  post uuid:=gen_random_uuid(); old_post uuid:=gen_random_uuid(); video_post uuid:=gen_random_uuid();
  job uuid:=gen_random_uuid(); ready_job uuid:=gen_random_uuid(); cancel_job uuid:=gen_random_uuid();
  comment uuid:=gen_random_uuid(); answer uuid:=gen_random_uuid(); result jsonb; page jsonb; content_job jsonb; lease_row record;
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

  PERFORM club.fan_owner_posts(sa,1,a,pa,'fan',expires,'create',old_post,0,'Old private diary',NULL,NULL,NULL,NULL);
  IF (SELECT audience||'/'||publication_state FROM club.fan_community_posts WHERE id=old_post)<>'private/draft'
    THEN RAISE EXCEPTION 'old private history publicized'; END IF;
  result:=club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',post,0,'First #CLUB',NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->>'state'<>'draft' OR result->>'audience'<>'private' OR result->>'own'<>'true'
    THEN RAISE EXCEPTION 'new post was not an owner draft'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'image_set',post,1,NULL,NULL,1,jpeg,NULL,NULL,NULL);
  INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
    SELECT gen_random_uuid(),'mobile',clock_timestamp(),a,sa,'mobile.fan.social','succeeded','image_set' FROM generate_series(1,7);
  BEGIN PERFORM club.fan_owner_posts(sa,1,a,pa,'fan',expires,'attach',old_post,1,NULL,NULL,NULL,1,jpeg);
    RAISE EXCEPTION 'legacy image endpoint bypassed combined daily quota'; EXCEPTION WHEN SQLSTATE 'P0429' THEN NULL; END;
  IF club.fan_social_posts(sb,1,b,pb,'fan',expires,'read',post,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL) IS NOT NULL
    OR club.fan_social_media(sb,1,b,pb,'fan',expires,post,1,NULL,'image') IS NOT NULL
    THEN RAISE EXCEPTION 'private post or photo escaped'; END IF;
  result:=club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,2,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  IF result->>'state'<>'checking' OR result->'moderation'->>'status'<>'unavailable'
    OR club.claim_fan_content_check() IS NOT NULL THEN RAISE EXCEPTION 'new image did not remain held'; END IF;
  IF club.fan_social_posts(sb,1,b,pb,'fan',expires,'read',post,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'held post escaped'; END IF;
  BEGIN PERFORM club.fan_social_moderate(manager_token,'post_review',post,3,NULL,true,NULL,NULL);
    RAISE EXCEPTION 'manager approved fan post'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN PERFORM club.fan_social_moderate(token,'post_review',post,3,NULL,true,NULL,NULL);
    RAISE EXCEPTION 'ordinary moderator approved held media'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  -- Privileged, rolled-back historical-media fixture. Retain the existing
  -- audience/media visibility tests without claiming new media clearance.
  UPDATE club.fan_community_posts SET publication_state='published',revision=revision+1,
    published_revision=revision+1,published_at=clock_timestamp() WHERE id=post;
  result:=club.fan_social_post_view((SELECT p FROM club.fan_community_posts p WHERE p.id=post),NULL);
  IF result->>'state'<>'published' OR result->'own' IS DISTINCT FROM 'false'::jsonb OR result->>'revision'<>'4'
    THEN RAISE EXCEPTION 'moderation result or owner boolean invalid'; END IF;
  BEGIN PERFORM club.fan_social_moderate(token,'post_review',post,3,NULL,false,NULL,NULL);
    RAISE EXCEPTION 'stale moderation accepted'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  IF club.fan_owner_posts(sa,1,a,pa,'fan',expires,'read',post,NULL,NULL,NULL,NULL,NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'legacy private DTO mislabeled shared content'; END IF;

  SET LOCAL ROLE ci_fan_social_reader;
  IF has_table_privilege(current_user,'club.fan_social_video_sources','SELECT')
    OR has_function_privilege(current_user,'club.claim_fan_video()','EXECUTE')
    OR has_function_privilege(current_user,'club.fan_social_visible(uuid,uuid)','EXECUTE')
    THEN RAISE EXCEPTION 'mobile role bypasses authority or reads quarantine'; END IF;
  result:=club.fan_social_posts(sb,1,b,pb,'fan',expires,'read',post,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->>'own'<>'false' OR result::text ~ '(Private A|Secret A city|normalized_phone|birthday|author_id)'
    OR club.fan_social_media(sb,1,b,pb,'fan',expires,post,1,NULL,'image') IS DISTINCT FROM jpeg
    THEN RAISE EXCEPTION 'published read unavailable or overexposed'; END IF;
  RESET ROLE;

  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',post,4,'Unreviewed replacement',NULL,NULL,NULL,NULL,NULL,NULL);
  IF club.fan_social_media(sb,1,b,pb,'fan',expires,post,1,NULL,'image') IS NOT NULL
    THEN RAISE EXCEPTION 'edit failed to revoke old publication'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,5,NULL,'followers',NULL,NULL,NULL,NULL,NULL);
  IF club.claim_fan_content_check() IS NOT NULL OR club.fan_social_visible(b,post)
    OR (SELECT state FROM club.fan_content_checks WHERE post_id=post AND post_revision=6)<>'unavailable'
    THEN RAISE EXCEPTION 'new media revision escaped hold'; END IF;
  -- Existing published media visibility is exercised by a disposable
  -- historical fixture, not by bypassing a production publication API.
  UPDATE club.fan_community_posts SET publication_state='published',revision=revision+1,
    published_revision=revision+1,published_at=clock_timestamp() WHERE id=post;
  IF club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'non-follower received followers post'; END IF;
  PERFORM club.fan_network_relation(sb,1,b,pb,'fan',expires,'follow',ma);
  IF club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'pending follow received followers post'; END IF;
  PERFORM club.fan_network_relation(sa,1,a,pa,'fan',expires,'accept',mb);
  IF NOT club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'accepted follower denied'; END IF;
  UPDATE club.fan_community_profiles SET revision=2 WHERE identity_id=b;
  IF club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'unreviewed viewer retained protected audience'; END IF;
  UPDATE club.fan_community_profiles SET revision=1 WHERE identity_id=b;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',post,7,NULL,'friends',NULL,NULL,NULL,NULL,NULL);
  IF club.claim_fan_content_check() IS NOT NULL OR club.fan_social_visible(b,post)
    OR (SELECT state FROM club.fan_content_checks WHERE post_id=post AND post_revision=8)<>'unavailable'
    THEN RAISE EXCEPTION 'new media revision escaped hold'; END IF;
  -- Existing published media visibility is exercised by a disposable
  -- historical fixture, not by bypassing a production publication API.
  UPDATE club.fan_community_posts SET publication_state='published',revision=revision+1,
    published_revision=revision+1,published_at=clock_timestamp() WHERE id=post;
  IF club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'one-way follow counted as friend'; END IF;
  PERFORM club.fan_network_relation(sa,1,a,pa,'fan',expires,'follow',mb);
  PERFORM club.fan_network_relation(sb,1,b,pb,'fan',expires,'accept',ma);
  IF NOT club.fan_social_visible(b,post) THEN RAISE EXCEPTION 'mutual accepted friend denied'; END IF;
  INSERT INTO club.fan_network_exclusions(actor,target,kind,display_handle) VALUES(b,a,'block','community-a');
  IF club.fan_social_visible(b,post) OR club.fan_social_media(sb,1,b,pb,'fan',expires,post,1,NULL,'image') IS NOT NULL
    THEN RAISE EXCEPTION 'block failed to revoke shared bytes'; END IF;
  DELETE FROM club.fan_network_exclusions WHERE actor=b AND target=a;
  result:=club.fan_social_engagement(sb,1,b,pb,'fan',expires,'like',post,NULL,NULL,NULL,true,NULL);
  result:=club.fan_social_engagement(sb,1,b,pb,'fan',expires,'like',post,NULL,NULL,NULL,true,NULL);
  IF result->>'likes_count'<>'1' THEN RAISE EXCEPTION 'like replay duplicated'; END IF;
  PERFORM club.fan_social_engagement(sb,1,b,pb,'fan',expires,'comment',post,comment,NULL,'First comment',NULL,NULL);
  page:=club.fan_social_engagement(sa,1,a,pa,'fan',expires,'comments',post,NULL,NULL,NULL,NULL,0);
  IF jsonb_array_length(page->'items')<>0 THEN RAISE EXCEPTION 'pending comment escaped author'; END IF;
  PERFORM club.fan_social_moderate(token,'comment_review',NULL,NULL,comment,true,NULL,NULL);
  PERFORM club.fan_social_engagement(sa,1,a,pa,'fan',expires,'comment',post,answer,comment,'A reply',NULL,NULL);
  PERFORM club.fan_social_moderate(token,'comment_review',NULL,NULL,answer,true,NULL,NULL);
  IF club.fan_social_engagement(sb,1,b,pb,'fan',expires,'comment',post,gen_random_uuid(),answer,'Grandchild',NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'nested reply bypassed root-only thread bound'; END IF;
  UPDATE club.fan_network_members SET state='suspended' WHERE identity_id=b;
  IF club.fan_social_comment_visible(a,comment) OR club.fan_social_comment_visible(a,answer)
    THEN RAISE EXCEPTION 'suspended root author left a visible orphan reply'; END IF;
  UPDATE club.fan_network_members SET state='listed' WHERE identity_id=b;
  page:=club.fan_social_engagement(sb,1,b,pb,'fan',expires,'comments',post,NULL,NULL,NULL,NULL,0);
  IF jsonb_array_length(page->'items')<>2 THEN RAISE EXCEPTION 'approved comment/reply missing'; END IF;
  PERFORM club.fan_social_engagement(sb,1,b,pb,'fan',expires,'remove',post,comment,NULL,NULL,NULL,NULL);
  page:=club.fan_social_engagement(sa,1,a,pa,'fan',expires,'comments',post,NULL,NULL,NULL,NULL,0);
  IF jsonb_array_length(page->'items')<>0 THEN RAISE EXCEPTION 'removed parent left orphaned visible reply'; END IF;
  comment:=gen_random_uuid();
  PERFORM club.fan_social_engagement(sb,1,b,pb,'fan',expires,'comment',post,comment,NULL,'Withdraw my own words',NULL,NULL);
  UPDATE club.fan_community_posts SET publication_state='draft',published_revision=NULL WHERE id=post;
  IF club.fan_social_engagement(sa,1,a,pa,'fan',expires,'remove',post,comment,NULL,NULL,NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'post owner removed foreign comment'; END IF;
  IF club.fan_social_engagement(sb,1,b,pb,'fan',expires,'remove',post,comment,NULL,NULL,NULL,NULL) IS DISTINCT FROM 'true'::jsonb
    THEN RAISE EXCEPTION 'comment owner cannot withdraw after visibility loss'; END IF;
  UPDATE club.fan_community_posts SET publication_state='published',published_revision=revision WHERE id=post;

  -- Pagination has more than one page; it must not repeat or silently drop page two.
  INSERT INTO club.fan_community_posts(id,author_id,body,revision,audience,publication_state,published_revision,published_at,created_at)
    SELECT gen_random_uuid(),a,'Page fixture '||g,1,'public','published',1,clock_timestamp()+g*interval '1 second',clock_timestamp()-interval '2 hours' FROM generate_series(1,21) g;
  page:=club.fan_social_posts(sb,1,b,pb,'fan',expires,'feed',NULL,NULL,NULL,NULL,NULL,NULL,'following',0,ma);
  IF jsonb_array_length(page->'items')<>20 OR page->>'next_offset'<>'20' THEN RAISE EXCEPTION 'first feed page invalid'; END IF;
  page:=club.fan_social_posts(sb,1,b,pb,'fan',expires,'feed',NULL,NULL,NULL,NULL,NULL,NULL,'following',20,ma);
  IF jsonb_array_length(page->'items')<>2 OR page->>'next_offset' IS NOT NULL THEN RAISE EXCEPTION 'second feed page invalid'; END IF;
  BEGIN PERFORM club.fan_social_posts(sp,1,parent,pp,'parent',expires,'feed',NULL,NULL,NULL,NULL,NULL,NULL,'for-you',0,NULL);
    RAISE EXCEPTION 'parent role entered fan social API'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN PERFORM club.fan_social_posts(sa,0,a,pa,'fan',expires,'feed',NULL,NULL,NULL,NULL,NULL,NULL,'for-you',0,NULL);
    RAISE EXCEPTION 'tracked session downgraded'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM club.fan_social_posts(sy,1,youth,py,'fan',expires,'write',gen_random_uuid(),0,'Private youth text',NULL,NULL,NULL,NULL,NULL,NULL);
  IF club.fan_social_targets(sy,1,youth,py,'fan',expires,'follow','fan',ma::text,NULL,NULL,NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'minor followed adult member'; END IF;
  PERFORM club.fan_social_targets(sb,1,b,pb,'fan',expires,'follow','official','lefteria_fc',NULL,NULL,NULL,NULL);
  SELECT count(*) INTO n FROM audit.security_events WHERE actor_identity_id=b AND reason_code='follow_target';
  PERFORM club.fan_social_targets(sb,1,b,pb,'fan',expires,'follow','official','lefteria_fc',NULL,NULL,NULL,NULL);
  IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=b AND reason_code='follow_target')<>n
    THEN RAISE EXCEPTION 'duplicate target follow consumed quota again'; END IF;
  page:=club.fan_social_targets(sb,1,b,pb,'fan',expires,'list','official',NULL,'','following',0,NULL);
  IF jsonb_array_length(page->'items')<>1 OR page#>>'{items,0,id}'<>'lefteria_fc' THEN RAISE EXCEPTION 'official follow not persisted'; END IF;
  IF club.fan_social_targets(sb,1,b,pb,'fan',expires,'follow','official','invented',NULL,NULL,NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'invented official page accepted'; END IF;
  PERFORM club.fan_network_relation(sb,1,b,pb,'fan',expires,'unfollow',ma);
  INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
    SELECT gen_random_uuid(),'mobile',clock_timestamp(),b,sb,'mobile.fan.social','succeeded','follow_target' FROM generate_series(1,40);
  BEGIN PERFORM club.fan_network_relation(sb,1,b,pb,'fan',expires,'follow',ma);
    RAISE EXCEPTION 'legacy fan follow bypassed target-follow quota'; EXCEPTION WHEN SQLSTATE 'P0429' THEN NULL; END;

  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',video_post,0,'Video draft',NULL,NULL,NULL,NULL,NULL,NULL);
  result:=club.enqueue_fan_video(sa,1,a,pa,'fan',expires,video_post,1,job,'video/webm',source);
  IF result#>>'{video,state}'<>'quarantined' OR result->>'revision'<>'2' THEN RAISE EXCEPTION 'video source bypassed quarantine'; END IF;
  result:=club.enqueue_fan_video(sa,1,a,pa,'fan',expires,video_post,1,job,'video/webm',source);
  IF (SELECT count(*) FROM club.fan_social_video_sources WHERE job_id=job)<>1 THEN RAISE EXCEPTION 'retry duplicated source'; END IF;
  BEGIN PERFORM club.enqueue_fan_video(sa,1,a,pa,'fan',expires,video_post,1,job,'video/webm',source||decode('01','hex'));
    RAISE EXCEPTION 'upload ID reused for changed bytes'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  IF club.fan_owner_posts(sa,1,a,pa,'fan',expires,'delete',video_post,2,NULL,NULL,NULL,NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'legacy mutation bypassed video lifecycle'; END IF;
  IF club.fan_social_media(sa,1,a,pa,'fan',expires,video_post,NULL,job,'content') IS NOT NULL
    THEN RAISE EXCEPTION 'quarantine delivered as video'; END IF;
  SELECT * INTO lease_row FROM club.claim_fan_video();
  IF lease_row.job_id IS DISTINCT FROM job OR lease_row.source_bytes IS DISTINCT FROM source OR lease_row.source_content_type<>'video/webm'
    THEN RAISE EXCEPTION 'worker claim lost exact bytes/type'; END IF;
  IF EXISTS(SELECT 1 FROM club.claim_fan_video()) THEN RAISE EXCEPTION 'active lease claimed twice'; END IF;
  BEGIN PERFORM club.finish_fan_video(job,gen_random_uuid(),'rejected',NULL,NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'foreign lease completed job'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  status:=club.finish_fan_video(job,lease_row.lease,'retry',NULL,NULL,NULL,NULL,NULL);
  IF status<>'quarantined' THEN RAISE EXCEPTION 'transient failure lost retry'; END IF;
  SELECT * INTO lease_row FROM club.claim_fan_video();
  UPDATE club.fan_social_video_jobs SET lease_expires_at=clock_timestamp()-interval '1 second' WHERE id=job;
  SELECT * INTO lease_row FROM club.claim_fan_video();
  status:=club.finish_fan_video(job,lease_row.lease,'retry',NULL,NULL,NULL,NULL,NULL);
  IF status<>'rejected' OR EXISTS(SELECT 1 FROM club.fan_social_video_sources WHERE job_id=job)
    THEN RAISE EXCEPTION 'retry ceiling or terminal raw cleanup failed'; END IF;

  PERFORM club.enqueue_fan_video(sa,1,a,pa,'fan',expires,video_post,2,ready_job,'video/mp4',source);
  SELECT * INTO lease_row FROM club.claim_fan_video();
  -- Trusted-worker envelope fixture only. Actual decode/container/audio tests live under ops/fan-video/tests.
  status:=club.finish_fan_video(ready_job,lease_row.lease,'ready',mp4,jpeg,1000,640,360);
  IF status<>'ready' OR EXISTS(SELECT 1 FROM club.fan_social_video_sources WHERE job_id=ready_job)
    THEN RAISE EXCEPTION 'processed output missing or source retained'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'publication',video_post,3,NULL,'public',NULL,NULL,NULL,NULL,NULL);
  IF club.claim_fan_content_check() IS NOT NULL OR club.fan_social_visible(b,video_post)
    OR (SELECT state FROM club.fan_content_checks WHERE post_id=video_post AND post_revision=4)<>'unavailable'
    THEN RAISE EXCEPTION 'new media revision escaped hold'; END IF;
  -- Existing published media visibility is exercised by a disposable
  -- historical fixture, not by bypassing a production publication API.
  UPDATE club.fan_community_posts SET publication_state='published',revision=revision+1,
    published_revision=revision+1,published_at=clock_timestamp() WHERE id=video_post;
  IF club.fan_social_media(sb,1,b,pb,'fan',expires,video_post,NULL,ready_job,'content') IS DISTINCT FROM mp4
    OR club.fan_social_media(sb,1,b,pb,'fan',expires,video_post,NULL,ready_job,'thumbnail') IS DISTINCT FROM jpeg
    THEN RAISE EXCEPTION 'approved processed media unavailable'; END IF;
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'video_remove',video_post,5,ready_job::text,NULL,NULL,NULL,NULL,NULL,NULL);
  IF EXISTS(SELECT 1 FROM club.fan_social_video_results WHERE job_id=ready_job)
    OR club.fan_social_media(sb,1,b,pb,'fan',expires,video_post,NULL,ready_job,'content') IS NOT NULL
    THEN RAISE EXCEPTION 'removal retained deliverable video'; END IF;
  PERFORM club.enqueue_fan_video(sa,1,a,pa,'fan',expires,video_post,6,cancel_job,'video/quicktime',source);
  SELECT * INTO lease_row FROM club.claim_fan_video();
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'delete',video_post,7,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN PERFORM club.finish_fan_video(cancel_job,lease_row.lease,'ready',mp4,jpeg,1000,640,360);
    RAISE EXCEPTION 'canceled lease resurrected video'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF EXISTS(SELECT 1 FROM club.fan_social_video_sources WHERE job_id=cancel_job)
    OR EXISTS(SELECT 1 FROM club.fan_social_video_results WHERE job_id=cancel_job)
    THEN RAISE EXCEPTION 'cancel retained media'; END IF;
  -- The admission check is not sufficient: other admitted jobs may fill an author's output quota before finish.
  video_post:=gen_random_uuid(); job:=gen_random_uuid();
  PERFORM club.fan_social_posts(sa,1,a,pa,'fan',expires,'write',video_post,0,'Quota fixture',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.enqueue_fan_video(sa,1,a,pa,'fan',expires,video_post,1,job,'video/mp4',source);
  SELECT * INTO lease_row FROM club.claim_fan_video();
  WITH ready AS(INSERT INTO club.fan_social_video_jobs(id,post_id,author_id,post_revision,source_content_type,source_size,source_sha256,state,attempts,finished_at)
    SELECT gen_random_uuid(),video_post,a,2,'video/mp4',octet_length(source),sha256(source),'ready',1,clock_timestamp() FROM generate_series(1,100)
    RETURNING id)
  INSERT INTO club.fan_social_video_results SELECT id,mp4,jpeg,1000,640,360 FROM ready;
  status:=club.finish_fan_video(job,lease_row.lease,'ready',mp4,jpeg,1000,640,360);
  IF status<>'rejected' OR EXISTS(SELECT 1 FROM club.fan_social_video_results WHERE job_id=job)
    OR EXISTS(SELECT 1 FROM club.fan_social_video_sources WHERE job_id=job)
    THEN RAISE EXCEPTION 'finish bypassed atomic quota or terminal cleanup'; END IF;
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=sb;
  BEGIN PERFORM club.fan_social_media(sb,1,b,pb,'fan',expires,post,1,NULL,'image');
    RAISE EXCEPTION 'revoked reader served bytes'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $checks$;
\ir fan-social-target-checks.sql
ROLLBACK;
