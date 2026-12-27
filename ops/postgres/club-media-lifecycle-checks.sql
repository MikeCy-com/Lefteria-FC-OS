\set ON_ERROR_STOP on
-- Disposable synthetic owner-only fixture. All changes roll back.
BEGIN;
DO $club_media$
DECLARE
  org constant text:='lefteria_fc';
  academy constant text:='lefteria_fc_academy';
  v_id text:='ci-club-'||replace(gen_random_uuid()::text,'-','');
  actor uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid();
  digest text:=encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex');
  request_id uuid:=gen_random_uuid();
  logo uuid;
  stadium uuid;
  replacement uuid;
  replay uuid;
  logo_ref text;
  stadium_ref text;
  replacement_ref text;
  profile jsonb;
  academy_profile jsonb;
  edited jsonb;
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  IF EXISTS(SELECT 1 FROM public_content.documents WHERE kind='club' AND organization_id IN(org,academy))
    THEN RAISE EXCEPTION 'Club media fixture requires empty synthetic club projection'; END IF;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
    VALUES(actor,'ci_club_media_'||left(replace(actor::text,'-',''),16),'Synthetic club manager','manager',true,false,false,
      '$2b$04$......................zZBj5OGxtMOVwSKwuhgTqOM4l8/c6/O');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(actor,org);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(sid,digest,actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  profile:=jsonb_build_object('id',v_id,'organization_id',org,'name','Synthetic club','logo_url',NULL,'stadium_image_url',NULL);
  academy_profile:=jsonb_set(profile,'{organization_id}',to_jsonb(academy));
  INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
    VALUES('club',org,v_id,profile,0),('club',academy,v_id,academy_profile,0);
  INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
    VALUES('initial',repeat('c',64),'MikeCy-com/Lefteria-FC',repeat('b',40),'development',
      (SELECT count(*) FROM public_content.documents),0,clock_timestamp())
    ON CONFLICT(id) DO UPDATE SET documents_count=excluded.documents_count;
  logo:=media.stage_club_image_asset(digest,org,'logo',request_id,'Synthetic crest',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replay:=media.stage_club_image_asset(digest,org,'logo',request_id,'Synthetic crest',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  stadium:=media.stage_club_image_asset(digest,org,'stadium',gen_random_uuid(),'Synthetic stadium',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  IF replay IS DISTINCT FROM logo
    OR NOT EXISTS(SELECT 1 FROM media.read_admin_club_image_asset(digest,logo,'original') r
      WHERE r.payload=png AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_published_club_image_asset(logo,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_club_image_asset(stadium,'original'))
  THEN RAISE EXCEPTION 'Club staging lost bytes, idempotency or privacy'; END IF;

  logo_ref:='/api/media/'||logo::text||'/original';
  stadium_ref:='/api/media/'||stadium::text||'/original';
  BEGIN
    INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
      VALUES('club',org,v_id,jsonb_set(profile,'{stadium_image_url}',to_jsonb(logo_ref)),1);
    RAISE EXCEPTION 'Crest accepted as stadium image';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
      VALUES('club',academy,v_id,jsonb_set(academy_profile,'{logo_url}',to_jsonb(logo_ref)),1);
    RAISE EXCEPTION 'Cross-organization crest accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
      VALUES('club',org,v_id,jsonb_set(profile,'{logo_url}',to_jsonb(logo_ref||'?alias=1')),1);
    RAISE EXCEPTION 'Noncanonical image URL accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;

  edited:=jsonb_set(jsonb_set(profile,'{logo_url}',to_jsonb(logo_ref)),'{stadium_image_url}',to_jsonb(stadium_ref));
  INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
    VALUES('club',org,v_id,edited,1);
  IF NOT EXISTS(SELECT 1 FROM media.read_published_club_image_asset(logo,'original') r WHERE r.payload=png)
    OR NOT EXISTS(SELECT 1 FROM media.read_published_club_image_asset(stadium,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_club_image_asset(logo,'large'))
  THEN RAISE EXCEPTION 'Explicit club save did not publish the exact selected images'; END IF;
  replacement:=media.stage_club_image_asset(digest,org,'logo',gen_random_uuid(),'Replacement crest',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replacement_ref:='/api/media/'||replacement::text||'/original';
  IF EXISTS(SELECT 1 FROM media.read_published_club_image_asset(replacement,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_published_club_image_asset(logo,'original'))
  THEN RAISE EXCEPTION 'Staged crest replacement changed the live profile'; END IF;
  UPDATE public_content.edits SET data_json=jsonb_set(edited,'{logo_url}',to_jsonb(replacement_ref)),version=2
    WHERE kind='club' AND organization_id=org AND id=v_id;
  IF EXISTS(SELECT 1 FROM media.read_published_club_image_asset(logo,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_published_club_image_asset(replacement,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_published_club_image_asset(stadium,'original'))
  THEN RAISE EXCEPTION 'Replacing crest unexpectedly changed stadium or old public access'; END IF;
  UPDATE public_content.import_state SET documents_count=documents_count+1 WHERE id='initial';
  IF EXISTS(SELECT 1 FROM media.read_published_club_image_asset(replacement,'original'))
    THEN RAISE EXCEPTION 'Unready club source exposed public image'; END IF;
  UPDATE public_content.import_state SET documents_count=documents_count-1 WHERE id='initial';
  DELETE FROM public_content.edits WHERE kind='club' AND organization_id=org AND id=v_id;
  IF EXISTS(SELECT 1 FROM media.read_published_club_image_asset(replacement,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_club_image_asset(stadium,'original'))
  THEN RAISE EXCEPTION 'Profile edit removal left public image bytes'; END IF;
  UPDATE identity.admin_accounts SET role='marketing' WHERE id=actor;
  BEGIN
    PERFORM media.stage_club_image_asset(digest,org,'logo',gen_random_uuid(),'Unauthorized crest',
      ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
    RAISE EXCEPTION 'Marketing could modify club identity';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $club_media$;
ROLLBACK;
\echo PASS: club crest and stadium slot isolation, explicit profile save, replacement, readiness and withdrawal.
