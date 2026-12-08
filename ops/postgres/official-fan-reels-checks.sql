\set ON_ERROR_STOP on
BEGIN;
DO $test$
DECLARE
  owner text:='lefteria_fc'; a uuid:=gen_random_uuid(); b uuid:=gen_random_uuid(); editor uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid(); sidb uuid:=gen_random_uuid(); manager uuid:=gen_random_uuid();
  token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  edit_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  ph text:='35799074111'; phb text:='35799074112'; expires timestamptz:=date_trunc('second',now())+interval '1 hour';
  reel uuid:=gen_random_uuid(); c uuid:=gen_random_uuid(); reply uuid:=gen_random_uuid(); made jsonb; rows jsonb;
  url text:='https://www.youtube.com/watch?v=aBcDeFgHiJ1';
BEGIN
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at) VALUES
    (a,ph,'fan','Private Fan A',true,'mobile',now()),(b,phb,'fan','Private Fan B',true,'mobile',now());
  PERFORM identity.register_training_mobile_session(sid,a,ph,'fan',expires);
  PERFORM identity.register_training_mobile_session(sidb,b,phb,'fan',expires);
  PERFORM club.fan_reel_action(gen_random_uuid(),0,a,ph,'fan',expires,'list',NULL,NULL,NULL,NULL,NULL,0);
  BEGIN PERFORM club.fan_reel_action(sid,0,a,ph,'fan',expires,'list',NULL,NULL,NULL,NULL,NULL,0);
    RAISE EXCEPTION 'tracked session downgrade'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled) VALUES
    (manager,'qa-reels-'||left(md5(manager::text),8),'Synthetic manager','manager',true,'fixture',false,false),
    (editor,'qa-reels-'||left(md5(editor::text),8),'Synthetic editor','editor',true,'fixture',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(manager,owner),(editor,owner);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at) VALUES
    (gen_random_uuid(),token,manager,repeat('d',64),now(),expires),(gen_random_uuid(),edit_token,editor,repeat('e',64),now(),expires);
  PERFORM club.manage_fan_reels(edit_token,owner,'draft',reel,NULL,0,'Fixture','Caption','youtube',url,0);
  rows:=club.fan_reel_action(sid,1,a,ph,'fan',expires,'list',NULL,NULL,NULL,NULL,NULL,0);
  IF rows::text LIKE '%'||reel::text||'%' THEN RAISE EXCEPTION 'private draft in feed'; END IF;
  BEGIN PERFORM club.manage_fan_reels(edit_token,owner,'publish',reel,NULL,1,NULL,NULL,NULL,NULL,0);
    RAISE EXCEPTION 'editor approved Reel'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN PERFORM club.manage_fan_reels(token,'lefteria_fc_academy','list',NULL,NULL,NULL,NULL,NULL,NULL,NULL,0);
    RAISE EXCEPTION 'cross-organization read'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN PERFORM club.manage_fan_reels(token,owner,'draft',reel,NULL,1,'Bad','','youtube','https://www.youtube.com.example.invalid/watch?v=aBcDeFgHiJ1',0);
    RAISE EXCEPTION 'unexpected media host'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  PERFORM club.manage_fan_reels(token,owner,'publish',reel,NULL,1,NULL,NULL,NULL,NULL,0);
  PERFORM club.manage_fan_reels(token,owner,'draft',reel,NULL,2,'Unreleased text','','direct','https://media.lefteriafc.cy/club/demo.mp4',0);
  rows:=club.fan_reel_action(sid,1,a,ph,'fan',expires,'list',NULL,NULL,NULL,NULL,NULL,0);
  IF rows::text NOT LIKE '%'||reel::text||'%' OR rows::text LIKE '%Unreleased text%' THEN RAISE EXCEPTION 'incorrect published snapshot'; END IF;
  BEGIN PERFORM club.manage_fan_reels(token,owner,'withdraw',reel,NULL,1,NULL,NULL,NULL,NULL,0);
    RAISE EXCEPTION 'stale withdrawal'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM club.fan_reel_action(sid,1,a,ph,'fan',expires,'like',reel,NULL,NULL,NULL,true,0);
  rows:=club.fan_reel_action(sid,1,a,ph,'fan',expires,'like',reel,NULL,NULL,NULL,true,0);
  IF (rows->>'likes_count')::int<>1 THEN RAISE EXCEPTION 'duplicate like'; END IF;
  rows:=club.fan_reel_action(sid,1,a,ph,'fan',expires,'like',reel,NULL,NULL,NULL,false,0);
  IF (rows->>'likes_count')::int<>0 THEN RAISE EXCEPTION 'failed unlike'; END IF;
  made:=club.fan_reel_action(sid,1,a,ph,'fan',expires,'comment',reel,c,NULL,'Test comment',NULL,0);
  IF made->>'state'<>'pending' OR NOT (made->>'own')::boolean OR made::text LIKE '%Private Fan%' THEN RAISE EXCEPTION 'invalid new comment'; END IF;
  IF made<>club.fan_reel_action(sid,1,a,ph,'fan',expires,'comment',reel,c,NULL,'Test comment',NULL,0) THEN RAISE EXCEPTION 'non-idempotent comment'; END IF;
  BEGIN PERFORM club.fan_reel_action(sid,1,a,ph,'fan',expires,'comment',reel,c,NULL,'Changed',NULL,0);
    RAISE EXCEPTION 'overwrote existing comment'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  rows:=club.fan_reel_action(sidb,1,b,phb,'fan',expires,'comments',reel,NULL,NULL,NULL,NULL,0);
  IF jsonb_array_length(rows->'items')<>0 THEN RAISE EXCEPTION 'pending comment escaped'; END IF;
  IF club.fan_reel_action(sidb,1,b,phb,'fan',expires,'comment',reel,reply,c,'Early',NULL,0) IS NOT NULL
    THEN RAISE EXCEPTION 'reply to unapproved comment'; END IF;
  PERFORM club.manage_fan_reels(token,owner,'approve',reel,c,NULL,NULL,NULL,NULL,NULL,0);
  made:=club.fan_reel_action(sidb,1,b,phb,'fan',expires,'comment',reel,reply,c,'Test reply',NULL,0);
  IF made->>'parent_id'<>c::text THEN RAISE EXCEPTION 'reply parent missing'; END IF;
  PERFORM club.manage_fan_reels(token,owner,'approve',reel,reply,NULL,NULL,NULL,NULL,NULL,0);
  rows:=club.fan_reel_action(sidb,1,b,phb,'fan',expires,'comments',reel,NULL,NULL,NULL,NULL,0);
  IF jsonb_array_length(rows->'items')<>2 OR rows::text LIKE '%Private Fan%' THEN RAISE EXCEPTION 'unexpected public thread'; END IF;
  INSERT INTO club.fan_network_members(identity_id,submitted_profile_revision,submitted_handle,submitted_name,submitted_bio,revision) VALUES
    (a,1,'reelfana','Member A','',1),(b,1,'reelfanb','Member B','',1);
  INSERT INTO club.fan_network_exclusions(actor,target,kind,display_handle) VALUES(b,a,'block','reelfana');
  rows:=club.fan_reel_action(sidb,1,b,phb,'fan',expires,'comments',reel,NULL,NULL,NULL,NULL,0);
  IF jsonb_array_length(rows->'items')<>0 OR club.fan_reel_action(sidb,1,b,phb,'fan',expires,'comment',reel,gen_random_uuid(),c,'Blocked',NULL,0) IS NOT NULL
    THEN RAISE EXCEPTION 'blocked thread reachable'; END IF;
  DELETE FROM club.fan_network_exclusions WHERE actor=b AND target=a;
  IF club.fan_reel_action(sidb,1,b,phb,'fan',expires,'remove',reel,c,NULL,NULL,NULL,0) IS NOT NULL
    THEN RAISE EXCEPTION 'removed another member comment'; END IF;
  PERFORM club.manage_fan_reels(token,owner,'remove',reel,c,NULL,NULL,NULL,NULL,NULL,0);
  rows:=club.fan_reel_action(sidb,1,b,phb,'fan',expires,'comments',reel,NULL,NULL,NULL,NULL,0);
  IF jsonb_array_length(rows->'items')<>0 THEN RAISE EXCEPTION 'removed thread still visible'; END IF;
  PERFORM club.manage_fan_reels(token,owner,'withdraw',reel,NULL,3,NULL,NULL,NULL,NULL,0);
  IF club.fan_reel_action(sid,1,a,ph,'fan',expires,'like',reel,NULL,NULL,NULL,true,0) IS NOT NULL
    OR club.fan_reel_action(sid,1,a,ph,'fan',expires,'comments',reel,NULL,NULL,NULL,NULL,0) IS NOT NULL
    THEN RAISE EXCEPTION 'withdrawn Reel still accessible'; END IF;
  BEGIN PERFORM club.fan_reel_action(sid,1,a,ph,'coach',expires,'list',NULL,NULL,NULL,NULL,NULL,0);
    RAISE EXCEPTION 'non Fan role read'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=sid;
  BEGIN PERFORM club.fan_reel_action(sid,1,a,ph,'fan',expires,'list',NULL,NULL,NULL,NULL,NULL,0);
    RAISE EXCEPTION 'revoked membership read'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $test$;
ROLLBACK;
