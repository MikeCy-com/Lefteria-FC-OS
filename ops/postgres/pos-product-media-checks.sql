\set ON_ERROR_STOP on
-- Disposable migration owner fixture; all records and bytes rolled back.
-- No new runtime grants or public catalog writes.
BEGIN;
DO $pos_product_media$
DECLARE
  org constant text:='lefteria_fc';
  academy constant text:='lefteria_fc_academy';
  v_id text:='ci-media-'||replace(gen_random_uuid()::text,'-','');
  v_other text:='ci-media-'||replace(gen_random_uuid()::text,'-','');
  actor uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid();
  digest text:=encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex');
  request_id uuid:=gen_random_uuid();
  asset uuid;
  replay uuid;
  replacement uuid;
  ref text;
  replacement_ref text;
  wrong text;
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
    VALUES(actor,'ci_pos_media_'||left(replace(actor::text,'-',''),16),'Synthetic product manager','manager',true,false,false,
      '$2b$04$......................zZBj5OGxtMOVwSKwuhgTqOM4l8/c6/O');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(actor,org);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(sid,digest,actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO pos.categories(organization_id,id,name) VALUES(org,v_id,'Synthetic category'),(academy,v_id,'Synthetic category');
  INSERT INTO pos.products(organization_id,id,category_id,name)
    VALUES(org,v_id,v_id,'Synthetic product'),(org,v_other,v_id,'Other product'),(academy,v_id,v_id,'Academy product');
  INSERT INTO pos.product_variants(organization_id,product_id,id,name,cost_cents,price_cents)
    VALUES(org,v_id,'small','Small',40,150);

  asset:=media.stage_pos_product_asset(digest,org,v_id,request_id,'Synthetic product image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replay:=media.stage_pos_product_asset(digest,org,v_id,request_id,'Synthetic product image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  IF replay IS DISTINCT FROM asset
    OR NOT EXISTS(SELECT 1 FROM media.read_admin_pos_product_asset(digest,asset,'original') r
      WHERE r.payload=png AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_admin_pos_product_asset(digest,asset,'large'))
    OR EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_news_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_club_image_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM pos.products WHERE organization_id=org AND id=v_id AND image_url IS NOT NULL)
  THEN RAISE EXCEPTION 'POS image staging lost bytes, privacy, idempotency or product isolation'; END IF;

  ref:='/api/media/'||asset::text||'/original';
  BEGIN
    UPDATE pos.products SET image_url=ref WHERE organization_id=org AND id=v_other;
    RAISE EXCEPTION 'Cross-product image reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE pos.products SET image_url=ref WHERE organization_id=academy AND id=v_id;
    RAISE EXCEPTION 'Cross-organization image reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  FOREACH wrong IN ARRAY ARRAY[ref||'?alias=1','https://lefteriafc.cy'||ref,
    '/api/media/'||asset::text||'/large'] LOOP
    BEGIN
      UPDATE pos.products SET image_url=wrong WHERE organization_id=org AND id=v_id;
      RAISE EXCEPTION 'Alias or missing variant accepted';
    EXCEPTION WHEN check_violation THEN NULL; END;
  END LOOP;
  -- The existing audited writer must attach the canonical image without
  -- changing the validated price/cost or introducing a new product write path.
  PERFORM pos.write_admin_product(digest,org,v_id,v_id,'Synthetic product',ref,true,0,
    jsonb_build_array(jsonb_build_object('id','small','name','Small','cost_cents',40,'price_cents',150)));
  IF NOT EXISTS(SELECT 1 FROM pos.products WHERE organization_id=org AND id=v_id AND image_url=ref AND version=1)
    OR NOT EXISTS(SELECT 1 FROM pos.product_variants WHERE organization_id=org AND product_id=v_id
      AND id='small' AND cost_cents=40 AND price_cents=150)
    OR NOT EXISTS(SELECT 1 FROM media.assets WHERE id=asset AND visibility='draft' AND lifecycle='ready')
  THEN RAISE EXCEPTION 'Product image attachment changed price or public visibility'; END IF;

  replacement:=media.stage_pos_product_asset(digest,org,v_id,gen_random_uuid(),'Replacement product image',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replacement_ref:='/api/media/'||replacement::text||'/original';
  IF NOT EXISTS(SELECT 1 FROM pos.products WHERE organization_id=org AND id=v_id AND image_url=ref AND version=1)
    THEN RAISE EXCEPTION 'Staging replacement changed saved product'; END IF;
  PERFORM pos.write_admin_product(digest,org,v_id,v_id,'Synthetic product',replacement_ref,true,1,
    jsonb_build_array(jsonb_build_object('id','small','name','Small','cost_cents',40,'price_cents',150)));
  PERFORM pos.write_admin_product(digest,org,v_id,v_id,'Synthetic product',NULL,true,2,
    jsonb_build_array(jsonb_build_object('id','small','name','Small','cost_cents',40,'price_cents',150)));
  IF EXISTS(SELECT 1 FROM media.assets WHERE id IN(asset,replacement) AND (visibility<>'draft' OR lifecycle<>'ready'))
    THEN RAISE EXCEPTION 'Private product edit promoted image to public'; END IF;
  UPDATE identity.admin_accounts SET role='cashier' WHERE id=actor;
  BEGIN
    PERFORM media.read_admin_pos_product_asset(digest,asset,'original');
    RAISE EXCEPTION 'Cashier gained private catalog manager image read';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM media.stage_pos_product_asset(digest,org,v_id,gen_random_uuid(),'Unauthorized upload',
      ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
    RAISE EXCEPTION 'Cashier gained private product image write';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_accounts SET role='manager' WHERE id=actor;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE id=sid;
  BEGIN
    PERFORM media.read_admin_pos_product_asset(digest,replacement,'original');
    RAISE EXCEPTION 'Revoked session could read private product image';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $pos_product_media$;
ROLLBACK;
\echo PASS: private POS product image owner, variant, role, replay, replacement and public isolation.
