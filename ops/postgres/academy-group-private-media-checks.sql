\set ON_ERROR_STOP on
-- Owner-only rollback fixture. No real children, production accounts or images.
BEGIN;
DO $academy_media$
DECLARE
  org constant text:='lefteria_fc_academy';
  v_super uuid:=gen_random_uuid();
  v_loc_actor uuid:=gen_random_uuid();
  v_city uuid:=gen_random_uuid();
  v_loc_a uuid:=gen_random_uuid();
  v_loc_b uuid:=gen_random_uuid();
  v_scope uuid:=gen_random_uuid();
  v_group_a text:='ci_photo_'||md5(gen_random_uuid()::text);
  v_group_b text:='ci_photo_'||md5(gen_random_uuid()::text);
  v_super_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_loc_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_request uuid:=gen_random_uuid();
  v_asset uuid;
  v_next uuid;
  v_other uuid;
  v_wrong_kind uuid;
  v_row jsonb;
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
    VALUES(v_super,'ci-photo-super-'||left(md5(v_super::text),12),'Synthetic photo admin','super_admin',true,false,false,
      '$2b$12$'||repeat('A',53)),
      (v_loc_actor,'ci-photo-loc-'||left(md5(v_loc_actor::text),12),'Synthetic location manager','manager',true,false,false,
      '$2b$12$'||repeat('A',53));
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_super,org),(v_loc_actor,org);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_super_token,v_super,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
      (gen_random_uuid(),v_loc_token,v_loc_actor,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO club.football_cities(id,name,slug)
    VALUES(v_city,'Synthetic media city','ci-photo-'||left(md5(v_city::text),12));
  INSERT INTO club.football_locations(id,city_id,name,slug)
    VALUES(v_loc_a,v_city,'Synthetic North','north'),(v_loc_b,v_city,'Synthetic South','south');
  INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id)
    VALUES(v_scope,org,v_city);
  INSERT INTO club.academy_groups(id,organization_id,name)
    VALUES(v_group_a,org,'Synthetic group A'),(v_group_b,org,'Synthetic group B');
  INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
    VALUES(org,v_group_a,v_city,v_loc_a,v_scope),(org,v_group_b,v_city,v_loc_b,v_scope);
  INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role)
    VALUES(v_loc_actor,v_loc_a,'location_manager');

  -- A public group and an existing external banner are NOT photo consent.
  INSERT INTO club.academy_group_profiles(organization_id,group_id,is_public,banner_url,updated_by,season)
    VALUES(org,v_group_a,true,'https://fixture.invalid/existing.png',v_super,'2026/27'),
      (org,v_group_b,false,'',v_super,'2026/27');

  v_row:=media.read_admin_academy_group_photo(v_loc_token,v_group_a);
  IF v_row->>'revision' IS DISTINCT FROM '0' OR v_row->>'asset_id' IS NOT NULL
    THEN RAISE EXCEPTION 'Missing initial empty private photo state'; END IF;

  v_asset:=media.stage_academy_group_photo(v_loc_token,v_group_a,v_request,'Synthetic photo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  IF media.stage_academy_group_photo(v_loc_token,v_group_a,v_request,'Synthetic photo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]) IS DISTINCT FROM v_asset
    THEN RAISE EXCEPTION 'Staging request was not idempotent'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.read_admin_academy_group_photo_asset(v_loc_token,v_asset,'original') r
      WHERE r.payload=png AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_admin_academy_group_photo_asset(v_super_token,v_asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_public_asset(v_asset,'original'))
    THEN RAISE EXCEPTION 'Draft photo missing or leaked'; END IF;

  BEGIN
    PERFORM media.stage_academy_group_photo(v_loc_token,v_group_b,gen_random_uuid(),'Unauthorized',
      ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
    RAISE EXCEPTION 'Sibling location stage was allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM media.read_admin_academy_group_photo(v_loc_token,v_group_b);
    RAISE EXCEPTION 'Sibling location read was allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM media.save_academy_group_photo(v_super_token,v_group_a,0,v_asset,'original');
    RAISE EXCEPTION 'Another actor attached a draft photo';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    PERFORM media.save_academy_group_photo(v_loc_token,v_group_a,0,v_asset,'large');
    RAISE EXCEPTION 'Missing variant was accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;

  v_other:=media.stage_academy_group_photo(v_super_token,v_group_b,gen_random_uuid(),'Other group',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  BEGIN
    PERFORM media.save_academy_group_photo(v_super_token,v_group_a,0,v_other,'original');
    RAISE EXCEPTION 'Cross-group reference was accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    PERFORM media.read_admin_academy_group_photo_asset(v_loc_token,v_other,'original');
    RAISE EXCEPTION 'Sibling location byte preview was allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  v_wrong_kind:=media.stage_asset(org,'news',v_group_a,v_loc_actor,gen_random_uuid(),'draft','Synthetic news',NULL,
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  BEGIN
    PERFORM media.save_academy_group_photo(v_loc_token,v_group_a,0,v_wrong_kind,'original');
    RAISE EXCEPTION 'Cross-domain reference was accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;

  IF media.save_academy_group_photo(v_loc_token,v_group_a,0,v_asset,'original')<>1
    THEN RAISE EXCEPTION 'Initial photo revision failed'; END IF;
  v_row:=media.read_admin_academy_group_photo(v_super_token,v_group_a);
  IF v_row->>'revision' IS DISTINCT FROM '1'
    OR v_row->>'asset_id' IS DISTINCT FROM v_asset::text
    OR v_row->>'variant' IS DISTINCT FROM 'original'
    OR NOT EXISTS(SELECT 1 FROM media.assets a WHERE a.id=v_asset AND a.visibility='private' AND a.lifecycle='ready')
    OR NOT EXISTS(SELECT 1 FROM media.read_admin_academy_group_photo_asset(v_super_token,v_asset,'original') r WHERE r.payload=png)
    OR EXISTS(SELECT 1 FROM media.read_public_asset(v_asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_news_asset(v_asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(v_asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_club_image_asset(v_asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_shop_product_asset(v_asset,'original'))
    THEN RAISE EXCEPTION 'Saved photograph did not remain private'; END IF;
  BEGIN
    UPDATE media.assets SET visibility='public',lifecycle='published',published_at=clock_timestamp()
      WHERE id=v_asset;
    RAISE EXCEPTION 'Academy group photo became public without a separate approved publication model';
  EXCEPTION WHEN check_violation THEN NULL; END;

  v_next:=media.stage_academy_group_photo(v_loc_token,v_group_a,gen_random_uuid(),'Replacement',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  BEGIN
    PERFORM media.save_academy_group_photo(v_loc_token,v_group_a,0,v_next,'original');
    RAISE EXCEPTION 'Stale photo revision was accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  IF media.save_academy_group_photo(v_loc_token,v_group_a,1,v_next,'original')<>2
    THEN RAISE EXCEPTION 'Replacement revision failed'; END IF;
  IF EXISTS(SELECT 1 FROM media.read_admin_academy_group_photo_asset(v_loc_token,v_asset,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_admin_academy_group_photo_asset(v_loc_token,v_next,'original'))
    THEN RAISE EXCEPTION 'Previous selected photo remains accessible'; END IF;

  DELETE FROM club.football_location_admin_grants WHERE admin_account_id=v_loc_actor AND location_id=v_loc_a;
  BEGIN
    PERFORM media.read_admin_academy_group_photo_asset(v_loc_token,v_next,'original');
    RAISE EXCEPTION 'Revoked location manager retained byte access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM media.save_academy_group_photo(v_loc_token,v_group_a,2,NULL,NULL);
    RAISE EXCEPTION 'Revoked location manager retained write access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  IF media.save_academy_group_photo(v_super_token,v_group_a,2,NULL,NULL)<>3
    THEN RAISE EXCEPTION 'Photo removal revision failed'; END IF;
  v_row:=media.read_admin_academy_group_photo(v_super_token,v_group_a);
  IF v_row->>'revision' IS DISTINCT FROM '3' OR v_row->>'asset_id' IS NOT NULL
    OR EXISTS(SELECT 1 FROM media.read_admin_academy_group_photo_asset(v_super_token,v_next,'original'))
    OR NOT EXISTS(SELECT 1 FROM club.academy_group_profiles p WHERE p.organization_id=org
      AND p.group_id=v_group_a AND p.is_public AND p.banner_url='https://fixture.invalid/existing.png'
      AND p.revision=1)
    THEN RAISE EXCEPTION 'Private removal changed the group public profile or left byte access'; END IF;
END $academy_media$;
ROLLBACK;
\echo PASS: private Academy group photo staging, exact location authority, actor isolation, versioned replacement, removal and public denial.
