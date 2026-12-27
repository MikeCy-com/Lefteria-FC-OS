\set ON_ERROR_STOP on
-- Disposable migration owner fixture; all records and bytes rolled back.
BEGIN;
DO $article_media$
DECLARE
  org constant text:='lefteria_fc';
  other_org constant text:='lefteria_fc_academy';
  v_id text:='ci-article-'||replace(gen_random_uuid()::text,'-','');
  v_other text:='ci-article-'||replace(gen_random_uuid()::text,'-','');
  v_draft text:='draft_'||replace(gen_random_uuid()::text,'-','');
  actor uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid();
  digest text:=encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex');
  request_id uuid:=gen_random_uuid();
  asset uuid;
  replacement uuid;
  private_asset uuid;
  replay uuid;
  ref text;
  replacement_ref text;
  wrong text;
  first_json jsonb;
  second_json jsonb;
  other_json jsonb;
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
    VALUES(actor,'ci_article_media_'||left(replace(actor::text,'-',''),16),'Synthetic article editor','marketing',true,false,false,
      '$2b$04$......................zZBj5OGxtMOVwSKwuhgTqOM4l8/c6/O');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(actor,org);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(sid,digest,actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  first_json:=jsonb_build_object('organization_id',org,'id',v_id,'title','Synthetic first article','image_url',NULL);
  second_json:=jsonb_build_object('organization_id',org,'id',v_other,'title','Synthetic second article','image_url',NULL);
  other_json:=jsonb_build_object('organization_id',other_org,'id',v_id,'title','Synthetic academy article','image_url',NULL);
  INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
    VALUES('news',org,v_id,first_json,1),('news',org,v_other,second_json,2),('news',other_org,v_id,other_json,3);
  PERFORM public_content.ensure_news_permalink(org,v_id,first_json->>'title');
  PERFORM public_content.ensure_news_permalink(org,v_other,second_json->>'title');
  PERFORM public_content.ensure_news_permalink(other_org,v_id,other_json->>'title');
  INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
    VALUES('initial',repeat('c',64),'MikeCy-com/Lefteria-FC',repeat('b',40),'development',
      (SELECT count(*) FROM public_content.documents),0,clock_timestamp())
    ON CONFLICT(id) DO UPDATE SET documents_count=excluded.documents_count;
  INSERT INTO public_content.news_drafts(organization_id,id,data_json) VALUES(org,v_draft,'{}');

  asset:=media.stage_news_article_asset(digest,org,v_id,request_id,'Synthetic image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replay:=media.stage_news_article_asset(digest,org,v_id,request_id,'Synthetic image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  private_asset:=media.stage_news_draft_asset(digest,org,v_draft,gen_random_uuid(),'Synthetic draft image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  IF replay IS DISTINCT FROM asset
    OR NOT EXISTS(SELECT 1 FROM media.read_admin_news_article_asset(digest,asset,'original') r
      WHERE r.payload=png AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_published_news_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_admin_news_draft_asset(digest,asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_admin_news_article_asset(digest,private_asset,'original'))
  THEN RAISE EXCEPTION 'Staged article image lost privacy, bytes or owner isolation'; END IF;

  ref:='/api/media/'||asset::text||'/original';
  BEGIN
    INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
      VALUES('news',org,v_other,jsonb_set(second_json,'{image_url}',to_jsonb(ref)),1);
    RAISE EXCEPTION 'Cross-article image accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
      VALUES('news',other_org,v_id,jsonb_set(other_json,'{image_url}',to_jsonb(ref)),1);
    RAISE EXCEPTION 'Cross-organization image accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  FOREACH wrong IN ARRAY ARRAY[ref||'?alias=1','/api/media/'||asset::text||'/large',
    '/api/media/'||private_asset::text||'/original'] LOOP
    BEGIN
      INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
        VALUES('news',org,v_id,jsonb_set(first_json,'{image_url}',to_jsonb(wrong)),1);
      RAISE EXCEPTION 'Invalid variant, alias or draft image accepted';
    EXCEPTION WHEN check_violation THEN NULL; END;
  END LOOP;

  INSERT INTO public_content.edits(kind,organization_id,id,data_json,version)
    VALUES('news',org,v_id,jsonb_set(first_json,'{image_url}',to_jsonb(ref)),1);
  IF NOT EXISTS(SELECT 1 FROM media.read_published_news_asset(asset,'original') r
      WHERE r.payload=png AND r.content_type='image/png')
    OR EXISTS(SELECT 1 FROM media.read_published_news_asset(asset,'large'))
    OR EXISTS(SELECT 1 FROM media.read_published_news_asset(private_asset,'original'))
  THEN RAISE EXCEPTION 'Explicit article save did not activate only the reviewed bytes'; END IF;

  replacement:=media.stage_news_article_asset(digest,org,v_id,gen_random_uuid(),'Replacement image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replacement_ref:='/api/media/'||replacement::text||'/original';
  IF NOT EXISTS(SELECT 1 FROM media.read_published_news_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_news_asset(replacement,'original'))
  THEN RAISE EXCEPTION 'Staging replacement changed the live image'; END IF;
  UPDATE public_content.edits SET data_json=jsonb_set(first_json,'{image_url}',to_jsonb(replacement_ref)),version=2
    WHERE kind='news' AND organization_id=org AND id=v_id;
  IF EXISTS(SELECT 1 FROM media.read_published_news_asset(asset,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_published_news_asset(replacement,'original'))
  THEN RAISE EXCEPTION 'Saved article replacement did not switch public bytes'; END IF;
  UPDATE public_content.import_state SET documents_count=documents_count+1 WHERE id='initial';
  IF EXISTS(SELECT 1 FROM media.read_published_news_asset(replacement,'original'))
    THEN RAISE EXCEPTION 'Uninitialized public content served managed images'; END IF;
  UPDATE public_content.import_state SET documents_count=documents_count-1 WHERE id='initial';
  DELETE FROM public_content.edits WHERE kind='news' AND organization_id=org AND id=v_id;
  IF EXISTS(SELECT 1 FROM media.read_published_news_asset(replacement,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.assets WHERE id=replacement AND visibility='draft' AND lifecycle='ready')
  THEN RAISE EXCEPTION 'Article edit removal left public image bytes'; END IF;
END $article_media$;
ROLLBACK;
\echo PASS: published article media staging, exact owner, explicit edit, replacement, readiness and withdrawal.
