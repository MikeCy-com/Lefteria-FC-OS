\set ON_ERROR_STOP on
-- Owner-only, rolled-back synthetic proof. Neither runtime has EXECUTE grants.
BEGIN;
DO $news_media$
DECLARE
  org constant text:='lefteria_fc';
  other_org constant text:='lefteria_fc_academy';
  v_draft text:='draft_'||replace(gen_random_uuid()::text,'-','');
  v_other text:='draft_'||replace(gen_random_uuid()::text,'-','');
  actor uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid();
  digest text:=encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex');
  request_id uuid:=gen_random_uuid();
  asset uuid;
  replay uuid;
  ref text;
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
  denied boolean;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
    VALUES(actor,'ci_news_media_'||left(replace(actor::text,'-',''),16),'Synthetic news editor','editor',true,false,false,
      '$2b$04$......................zZBj5OGxtMOVwSKwuhgTqOM4l8/c6/O');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(actor,org);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(sid,digest,actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO public_content.news_drafts(organization_id,id,data_json)
    VALUES(org,v_draft,'{}'),(org,v_other,'{}'),(other_org,v_draft,'{}');

  asset:=media.stage_news_draft_asset(digest,org,v_draft,request_id,'Synthetic image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replay:=media.stage_news_draft_asset(digest,org,v_draft,request_id,'Synthetic image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  IF replay IS DISTINCT FROM asset THEN RAISE EXCEPTION 'News media idempotency failed'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.read_admin_news_draft_asset(digest,asset,'original') r
      WHERE r.payload=png AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_admin_website_page_asset(digest,asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_admin_news_draft_asset(digest,asset,'large'))
  THEN RAISE EXCEPTION 'Private news image bytes or delivery isolation failed'; END IF;

  ref:='/api/media/'||asset::text||'/original';
  UPDATE public_content.news_drafts SET data_json=jsonb_build_object('image_url',ref)
    WHERE organization_id=org AND id=v_draft;
  BEGIN
    UPDATE public_content.news_drafts SET data_json=jsonb_build_object('image_url',ref)
      WHERE organization_id=org AND id=v_other;
    RAISE EXCEPTION 'Cross-draft news reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE public_content.news_drafts SET data_json=jsonb_build_object('image_url',ref)
      WHERE organization_id=other_org AND id=v_draft;
    RAISE EXCEPTION 'Cross-organization news reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE public_content.news_drafts SET data_json=jsonb_build_object('image_url',ref||'?alias=1')
      WHERE organization_id=org AND id=v_draft;
    RAISE EXCEPTION 'Noncanonical news media URL accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;

  denied:=false;
  BEGIN
    PERFORM media.stage_news_draft_asset(digest,other_org,v_draft,gen_random_uuid(),'Synthetic foreign image',
      ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  EXCEPTION WHEN insufficient_privilege OR raise_exception THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Cross-organization news upload accepted'; END IF;

  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE id=sid;
  denied:=false;
  BEGIN
    PERFORM media.read_admin_news_draft_asset(digest,asset,'original');
  EXCEPTION WHEN insufficient_privilege OR raise_exception THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Revoked session could read draft media'; END IF;
  IF EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original'))
    THEN RAISE EXCEPTION 'Unpublished news became public'; END IF;
END $news_media$;
ROLLBACK;
\echo PASS: private news draft media owner, idempotency, exact bytes, revoked session and public isolation.
