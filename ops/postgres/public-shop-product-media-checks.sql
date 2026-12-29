\set ON_ERROR_STOP on
-- Owner-only rollback fixture: private POS and public merchandise are independent.
BEGIN;
DO $shop_media$
DECLARE
  org constant text:='lefteria_fc';
  academy constant text:='lefteria_fc_academy';
  v_id text:='ci-shop-'||replace(gen_random_uuid()::text,'-','');
  v_other text:='ci-shop-'||replace(gen_random_uuid()::text,'-','');
  actor uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid();
  digest text:=encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex');
  base_digest text;
  snapshot_version_new integer;
  request_id uuid:=gen_random_uuid();
  asset uuid;
  replacement uuid;
  pos_asset uuid;
  ref text;
  next_ref text;
  original jsonb;
  listed jsonb;
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
    VALUES(actor,'ci_shop_media_'||left(replace(actor::text,'-',''),16),'Synthetic merchandise manager','manager',true,false,false,
      '$2b$04$......................zZBj5OGxtMOVwSKwuhgTqOM4l8/c6/O');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(actor,org),(actor,academy);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(sid,digest,actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
    VALUES('initial',repeat('c',64),'MikeCy-com/Lefteria-FC',repeat('b',40),'development',
      (SELECT count(*) FROM public_content.documents),0,clock_timestamp()) ON CONFLICT(id) DO NOTHING;
  SELECT i.digest INTO base_digest FROM public_content.import_state i WHERE id='initial';
  SELECT coalesce(max(version),0)+1 INTO snapshot_version_new FROM public_sections.snapshots;
  INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,source_commit,
    environment,exported_at,applied_at,documents_count,sources_count,issues_count)
    VALUES(snapshot_version_new,encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex'),base_digest,
      'MikeCy-com/Lefteria-FC',repeat('b',40),'development',clock_timestamp(),clock_timestamp(),3,0,0);
  original:=jsonb_build_object('id',v_id,'organization_id',org,'name','Synthetic merchandise','description',NULL,
    'price',25.50,'image_url','https://fixture.invalid/original.png','category','clothing',
    'sizes',jsonb_build_array('S','M'),'in_stock',true,'product_type','merchandise','delivery_options','[]'::jsonb);
  INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
    VALUES(snapshot_version_new,'product',org,v_id,original,0),
      (snapshot_version_new,'product',org,v_other,jsonb_set(original,'{id}',to_jsonb(v_other)),1),
      (snapshot_version_new,'product',academy,v_id,jsonb_set(original,'{organization_id}',to_jsonb(academy)),0);
  INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',snapshot_version_new)
    ON CONFLICT(id) DO UPDATE SET snapshot_version=excluded.snapshot_version;

  asset:=media.stage_shop_product_asset(digest,org,v_id,request_id,'Synthetic product photo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  IF media.stage_shop_product_asset(digest,org,v_id,request_id,'Synthetic product photo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]) IS DISTINCT FROM asset
    OR NOT EXISTS(SELECT 1 FROM media.read_admin_shop_product_asset(digest,asset,'original') r
      WHERE r.payload=png AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_shop_product_images(org))
    OR EXISTS(SELECT 1 FROM media.read_admin_pos_product_asset(digest,asset,'original'))
  THEN RAISE EXCEPTION 'Staging leaked or lost merchandise media'; END IF;
  pos_asset:=media.stage_asset(org,'pos_product',v_id,actor,gen_random_uuid(),'draft','Synthetic POS photo',NULL,
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  BEGIN
    PERFORM media.save_shop_product_image(digest,org,v_other,0,asset,'original');
    RAISE EXCEPTION 'Cross-product attachment accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    PERFORM media.save_shop_product_image(digest,academy,v_id,0,asset,'original');
    RAISE EXCEPTION 'Cross-organization attachment accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    PERFORM media.save_shop_product_image(digest,org,v_id,0,pos_asset,'original');
    RAISE EXCEPTION 'Private POS photo accepted for public shop';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    PERFORM media.save_shop_product_image(digest,org,v_id,0,asset,'large');
    RAISE EXCEPTION 'Missing variant accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;

  ref:='/api/media/'||asset::text||'/original';
  IF media.save_shop_product_image(digest,org,v_id,0,asset,'original')<>1
    THEN RAISE EXCEPTION 'Initial image revision differs'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(asset,'original') r WHERE r.payload=png)
    OR NOT EXISTS(SELECT 1 FROM media.read_published_shop_product_images(org) p WHERE p.product_id=v_id AND p.image_url=ref)
    OR EXISTS(SELECT 1 FROM media.read_published_shop_product_images(academy))
    OR EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(pos_asset,'original'))
  THEN RAISE EXCEPTION 'Image-only public save failed'; END IF;
  SELECT p INTO listed FROM jsonb_array_elements(media.read_admin_shop_product_images(digest,org)->'products') p WHERE p->>'id'=v_id;
  IF listed->>'image_url' IS DISTINCT FROM ref OR listed->>'version'<>'1' OR listed->>'has_override'<>'true'
    OR listed ? 'price' OR listed ? 'in_stock'
  THEN RAISE EXCEPTION 'Unsafe or incorrect editor projection'; END IF;
  replacement:=media.stage_shop_product_asset(digest,org,v_id,gen_random_uuid(),'Replacement product photo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  next_ref:='/api/media/'||replacement::text||'/original';
  IF EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(replacement,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(asset,'original'))
  THEN RAISE EXCEPTION 'Staging replacement changed public image'; END IF;
  BEGIN
    PERFORM media.save_shop_product_image(digest,org,v_id,0,replacement,'original');
    RAISE EXCEPTION 'Stale product image version accepted';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM<>'media_shop_version_conflict' THEN RAISE; END IF;
  END;
  IF media.save_shop_product_image(digest,org,v_id,1,replacement,'original')<>2
    THEN RAISE EXCEPTION 'Replacement image revision differs'; END IF;
  IF EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(asset,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_published_shop_product_images(org) p WHERE p.product_id=v_id AND p.image_url=next_ref)
  THEN RAISE EXCEPTION 'Replacement did not switch published image'; END IF;
  UPDATE public_sections.snapshots SET documents_count=4 WHERE version=snapshot_version_new;
  IF EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(replacement,'original'))
    THEN RAISE EXCEPTION 'Unready import served shop photo'; END IF;
  UPDATE public_sections.snapshots SET documents_count=3 WHERE version=snapshot_version_new;
  IF media.save_shop_product_image(digest,org,v_id,2,NULL,NULL)<>3
    THEN RAISE EXCEPTION 'Restore image revision differs'; END IF;
  IF EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(replacement,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_shop_product_images(org))
  THEN RAISE EXCEPTION 'Restore original image failed'; END IF;
  SELECT p INTO listed FROM jsonb_array_elements(media.read_admin_shop_product_images(digest,org)->'products') p WHERE p->>'id'=v_id;
  IF listed->>'image_url' IS DISTINCT FROM original->>'image_url' OR listed->>'has_override'<>'false'
    OR (SELECT d.data_json FROM public_sections.documents d WHERE d.snapshot_version=snapshot_version_new
      AND d.kind='product' AND d.organization_id=org AND d.id=v_id) IS DISTINCT FROM original
  THEN RAISE EXCEPTION 'Image management altered imported price, inventory or identity'; END IF;
  UPDATE identity.admin_accounts SET role='cashier' WHERE id=actor;
  BEGIN
    PERFORM media.read_admin_shop_product_images(digest,org);
    RAISE EXCEPTION 'Cashier gained public shop editor access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_accounts SET role='manager' WHERE id=actor;
  DELETE FROM public_sections.documents WHERE snapshot_version=snapshot_version_new AND kind='product'
    AND organization_id=org AND id=v_id;
  UPDATE public_sections.snapshots SET documents_count=2 WHERE version=snapshot_version_new;
  IF EXISTS(SELECT 1 FROM media.read_admin_shop_product_asset(digest,replacement,'original'))
    THEN RAISE EXCEPTION 'Stale product could still preview media'; END IF;
END $shop_media$;
ROLLBACK;
\echo PASS: public merchandise image-only save, owner isolation, private POS exclusion, replacement, restore and immutable source.
