\set ON_ERROR_STOP on
-- Disposable PostgreSQL18 runner only. Synthetic transport envelopes below
-- validate publication/ownership; actual JPEG decoding has separate native tests.
BEGIN;
SET LOCAL TIME ZONE 'UTC';
CREATE ROLE ci_fan_ad_reader NOLOGIN NOINHERIT;
GRANT USAGE ON SCHEMA club,marketing TO ci_fan_ad_reader;
GRANT EXECUTE ON FUNCTION club.fan_ad_feed(uuid,bigint,uuid,text,text,timestamptz),
  club.fan_ad_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer) TO ci_fan_ad_reader;
DO $checks$
DECLARE fan uuid:=gen_random_uuid();sid uuid:=gen_random_uuid();admin_id uuid:=gen_random_uuid();marketer uuid:=gen_random_uuid();
  editor uuid:=gen_random_uuid();outsider uuid:=gen_random_uuid();placement_id uuid:=gen_random_uuid();reel_id uuid:=gen_random_uuid();
  sponsor_id text:='cms-'||replace(gen_random_uuid()::text,'-','');product_id text:='ad-product-'||gen_random_uuid();
  academy_sponsor_id text:='cms-'||replace(gen_random_uuid()::text,'-','');
  phone text:='35799075121';expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  manager_token text:=repeat('1',64);marketing_token text:=repeat('2',64);editor_token text:=repeat('3',64);other_token text:=repeat('4',64);
  draft jsonb;capacity_draft jsonb;result jsonb;row_data marketing.fan_ad_placements%ROWTYPE;copy jsonb;
  old_jpeg bytea:=decode('ffd801ffd9','hex');new_jpeg bytea:=decode('ffd802ffd9','hex');
  stamp timestamptz:=clock_timestamp();snapshot integer:=99990;
BEGIN
  IF EXISTS(SELECT 1 FROM marketing.fan_ad_placements) OR EXISTS(SELECT 1 FROM public_sections.current)
    OR EXISTS(SELECT 1 FROM public_content.import_state) THEN RAISE EXCEPTION 'empty disposable advertising fixture required'; END IF;
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,birthday,is_active,platform,created_at)
    VALUES(fan,phone,'fan','Private child identity',CURRENT_DATE-interval '12 years',true,'mobile',now());
  PERFORM identity.register_training_mobile_session(sid,fan,phone,'fan',expires);
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled) VALUES
    (admin_id,'qa-ad-manager','Fixture','manager',true,'fixture',false,false),
    (marketer,'qa-ad-marketing','Fixture','marketing',true,'fixture',false,false),
    (editor,'qa-ad-editor','Fixture','editor',true,'fixture',false,false),
    (outsider,'qa-ad-academy','Fixture','manager',true,'fixture',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES
    (admin_id,'lefteria_fc'),(marketer,'lefteria_fc'),(editor,'lefteria_fc'),(outsider,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at) VALUES
    (gen_random_uuid(),manager_token,admin_id,repeat('a',64),now(),expires),
    (gen_random_uuid(),marketing_token,marketer,repeat('b',64),now(),expires),
    (gen_random_uuid(),editor_token,editor,repeat('c',64),now(),expires),
    (gen_random_uuid(),other_token,outsider,repeat('d',64),now(),expires);
  copy:=jsonb_build_object('name','Approved sponsor','description','Public offer','image_url',NULL,'website_url','https://example.invalid','display_order',1);
  INSERT INTO public_content.sponsorship_editorial(organization_id,kind,item_id,draft_json,published_json,published_at,is_native)
    VALUES('lefteria_fc','sponsor',sponsor_id,copy,copy,now(),true);
  INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
    VALUES('initial',repeat('f',64),'MikeCy-com/Lefteria-FC',repeat('c',40),'development',0,0,now());
  INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,source_commit,environment,exported_at,applied_at,documents_count,sources_count,issues_count)
    VALUES(snapshot,repeat('a',64),repeat('f',64),'MikeCy-com/Lefteria-FC',repeat('c',40),'development',now(),now(),1,0,0);
  INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
    VALUES(snapshot,'product','lefteria_fc',product_id,jsonb_build_object('id',product_id,'organization_id','lefteria_fc',
      'name','Club shirt','description','Public shop item','price',20,'in_stock',true,'image_url',NULL),1);
  INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',snapshot);
  INSERT INTO club.official_fan_reels(id,organization_id,title,caption,provider,media_url,published,published_at)
    VALUES(reel_id,'lefteria_fc','Draft reel title','Private draft caption','direct','https://lefteriafc.cy/media/fixture.mp4',
      jsonb_build_object('title','Published reel','caption','Public caption','provider','direct','media_url','https://lefteriafc.cy/media/fixture.mp4'),now());
  result:=marketing.fan_ad_admin(editor_token,'lefteria_fc','sources',NULL,NULL,NULL,NULL);
  IF jsonb_array_length(result->'items')<>3 OR result::text LIKE '%Private draft caption%' OR result::text LIKE '%Draft reel title%'
    THEN RAISE EXCEPTION 'source picker missing approved creative or exposed draft'; END IF;
  UPDATE public_sections.documents SET data_json=jsonb_set(data_json,'{in_stock}','false') WHERE id=product_id;
  IF marketing.fan_ad_source('lefteria_fc','product',product_id) IS NOT NULL THEN RAISE EXCEPTION 'out-of-stock ad still eligible'; END IF;
  UPDATE public_sections.documents SET data_json=jsonb_set(data_json,'{in_stock}','true') WHERE id=product_id;
  UPDATE club.official_fan_reels SET published=NULL,published_at=NULL WHERE id=reel_id;
  IF marketing.fan_ad_source('lefteria_fc','reel',reel_id::text) IS NOT NULL THEN RAISE EXCEPTION 'withdrawn reel ad still eligible'; END IF;
  draft:=jsonb_build_object('source_kind','sponsor','source_id',sponsor_id,'starts_at',stamp-interval '1 hour',
    'ends_at',stamp+interval '1 day','every_n',4,'priority',80);
  IF marketing.fan_ad_valid_draft(jsonb_set(draft,'{source_kind}','null')) OR
    marketing.fan_ad_valid_draft(jsonb_set(draft,'{every_n}','2')) OR
    marketing.fan_ad_valid_draft(jsonb_set(draft,'{priority}','101')) OR
    marketing.fan_ad_valid_draft(jsonb_set(draft,'{ends_at}',to_jsonb(stamp-interval '2 hours'))) OR
    marketing.fan_ad_valid_draft(jsonb_set(draft,'{ends_at}',to_jsonb(stamp+interval '367 days')))
    THEN RAISE EXCEPTION 'invalid advertising window/cadence accepted'; END IF;
  BEGIN PERFORM marketing.fan_ad_admin(editor_token,'lefteria_fc','save',placement_id,0,draft,NULL);
    RAISE EXCEPTION 'read-only editor wrote ad'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN PERFORM marketing.fan_ad_admin(other_token,'lefteria_fc','save',placement_id,0,draft,NULL);
    RAISE EXCEPTION 'wrong organization wrote ad'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=marketing.fan_ad_admin(marketing_token,'lefteria_fc','save',placement_id,0,draft,NULL);
  IF result->>'revision'<>'1' OR result->'published'<>'null'::jsonb THEN RAISE EXCEPTION 'new placement not private'; END IF;
  PERFORM marketing.fan_ad_admin(marketing_token,'lefteria_fc','image_set',placement_id,1,NULL,old_jpeg);
  IF jsonb_array_length(club.fan_ad_feed(sid,1,fan,phone,'fan',expires)->'items')<>0 OR
    club.fan_ad_image(sid,1,fan,phone,'fan',expires,placement_id,2) IS NOT NULL
    THEN RAISE EXCEPTION 'private draft image escaped'; END IF;
  BEGIN PERFORM marketing.fan_ad_admin(marketing_token,'lefteria_fc','publish',placement_id,2,NULL,NULL);
    RAISE EXCEPTION 'marketer bypassed manager approval'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM marketing.fan_ad_admin(manager_token,'lefteria_fc','publish',placement_id,2,NULL,NULL);
  SET LOCAL ROLE ci_fan_ad_reader;
  IF has_table_privilege(current_user,'marketing.fan_ad_placements','SELECT') OR
    has_function_privilege(current_user,'marketing.fan_ad_admin(text,text,text,uuid,integer,jsonb,bytea)','EXECUTE') OR
    has_function_privilege(current_user,'marketing.fan_ad_source(text,text,text)','EXECUTE')
    THEN RAISE EXCEPTION 'mobile role can bypass narrow projection'; END IF;
  result:=club.fan_ad_feed(sid,1,fan,phone,'fan',expires);
  IF jsonb_array_length(result->'items')<>1 OR result::text~'(draft|budget|notes|Private child identity)' OR
    club.fan_ad_image(sid,1,fan,phone,'fan',expires,placement_id,3) IS DISTINCT FROM old_jpeg
    THEN RAISE EXCEPTION 'active fan including child cannot receive correct published ad'; END IF;
  RESET ROLE;
  PERFORM marketing.fan_ad_admin(marketing_token,'lefteria_fc','save',placement_id,3,draft||'{"priority":50}',NULL);
  PERFORM marketing.fan_ad_admin(marketing_token,'lefteria_fc','image_set',placement_id,4,NULL,new_jpeg);
  IF club.fan_ad_image(sid,1,fan,phone,'fan',expires,placement_id,3) IS DISTINCT FROM old_jpeg OR
    marketing.fan_ad_admin_image(editor_token,'lefteria_fc',placement_id,5) IS DISTINCT FROM new_jpeg
    THEN RAISE EXCEPTION 'private replacement overwrote current published bytes'; END IF;
  BEGIN PERFORM marketing.fan_ad_admin(manager_token,'lefteria_fc','publish',placement_id,4,NULL,NULL);
    RAISE EXCEPTION 'stale publication accepted'; EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM marketing.fan_ad_admin(manager_token,'lefteria_fc','publish',placement_id,5,NULL,NULL);
  IF club.fan_ad_image(sid,1,fan,phone,'fan',expires,placement_id,3) IS NOT NULL OR
    club.fan_ad_image(sid,1,fan,phone,'fan',expires,placement_id,6) IS DISTINCT FROM new_jpeg
    THEN RAISE EXCEPTION 'image public revision not enforced'; END IF;
  PERFORM marketing.fan_ad_admin(manager_token,'lefteria_fc','withdraw',placement_id,6,NULL,NULL);
  IF jsonb_array_length(club.fan_ad_feed(sid,1,fan,phone,'fan',expires)->'items')<>0 OR
    club.fan_ad_image(sid,1,fan,phone,'fan',expires,placement_id,6) IS NOT NULL
    THEN RAISE EXCEPTION 'withdrawal retained placement or public image'; END IF;
  draft:=draft||jsonb_build_object('starts_at',stamp+interval '1 day','ends_at',stamp+interval '2 days');
  PERFORM marketing.fan_ad_admin(marketing_token,'lefteria_fc','save',placement_id,7,draft,NULL);
  PERFORM marketing.fan_ad_admin(manager_token,'lefteria_fc','publish',placement_id,8,NULL,NULL);
  IF jsonb_array_length(club.fan_ad_feed(sid,1,fan,phone,'fan',expires)->'items')<>0
    THEN RAISE EXCEPTION 'future placement appeared early'; END IF;
  SELECT * INTO row_data FROM marketing.fan_ad_placements WHERE id=placement_id;
  IF marketing.fan_ad_public(row_data,(draft->>'starts_at')::timestamptz) IS NULL OR
    marketing.fan_ad_public(row_data,(draft->>'starts_at')::timestamptz-interval '1 microsecond') IS NOT NULL OR
    marketing.fan_ad_public(row_data,(draft->>'ends_at')::timestamptz) IS NOT NULL
    THEN RAISE EXCEPTION 'start inclusive/end exclusive violated'; END IF;
  UPDATE public_content.sponsorship_editorial SET published_json=NULL,published_at=NULL WHERE item_id=sponsor_id;
  IF marketing.fan_ad_public(row_data,(draft->>'starts_at')::timestamptz) IS NOT NULL
    THEN RAISE EXCEPTION 'withdrawn creative survived placement eligibility'; END IF;
  BEGIN PERFORM marketing.fan_ad_admin(manager_token,'lefteria_fc','publish',placement_id,9,NULL,NULL);
    RAISE EXCEPTION 'unpublished source approved'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  -- The admitted capacity is100 per organization. Both pools must reach
  -- the client even when every Academy campaign has a lower priority.
  UPDATE public_content.sponsorship_editorial SET published_json=copy,published_at=now() WHERE item_id=sponsor_id;
  INSERT INTO public_content.sponsorship_editorial(organization_id,kind,item_id,draft_json,published_json,published_at,is_native)
    VALUES('lefteria_fc_academy','sponsor',academy_sponsor_id,copy,copy,now(),true);
  capacity_draft:=jsonb_build_object('source_kind','sponsor','source_id',sponsor_id,'starts_at',stamp-interval '1 hour',
    'ends_at',stamp+interval '1 day','every_n',4,'priority',100);
  UPDATE marketing.fan_ad_placements SET draft=capacity_draft,published=capacity_draft WHERE id=placement_id;
  INSERT INTO marketing.fan_ad_placements(id,organization_id,draft,published,published_revision,published_at)
    SELECT gen_random_uuid(),'lefteria_fc',capacity_draft,capacity_draft,1,now() FROM generate_series(1,99);
  result:=capacity_draft||jsonb_build_object('source_id',academy_sponsor_id,'priority',0);
  INSERT INTO marketing.fan_ad_placements(id,organization_id,draft,published,published_revision,published_at)
    SELECT gen_random_uuid(),'lefteria_fc_academy',result,result,1,now() FROM generate_series(1,100);
  result:=club.fan_ad_feed(sid,1,fan,phone,'fan',expires);
  IF jsonb_array_length(result->'items')<>200 OR
    (SELECT count(DISTINCT value->>'id') FROM jsonb_array_elements(result->'items'))<>200 OR
    (SELECT count(*) FROM jsonb_array_elements(result->'items') WHERE value->>'organization_id'='lefteria_fc')<>100 OR
    (SELECT count(*) FROM jsonb_array_elements(result->'items') WHERE value->>'organization_id'='lefteria_fc_academy')<>100
    THEN RAISE EXCEPTION 'combined projection starved an admitted organization campaign pool'; END IF;
  BEGIN PERFORM marketing.fan_ad_admin(manager_token,'lefteria_fc','save',gen_random_uuid(),0,capacity_draft,NULL);
    RAISE EXCEPTION 'FC per-organization admission exceeded100'; EXCEPTION WHEN SQLSTATE '54000' THEN NULL; END;
  BEGIN PERFORM marketing.fan_ad_admin(other_token,'lefteria_fc_academy','save',gen_random_uuid(),0,
      capacity_draft||jsonb_build_object('source_id',academy_sponsor_id,'priority',0),NULL);
    RAISE EXCEPTION 'Academy per-organization admission exceeded100'; EXCEPTION WHEN SQLSTATE '54000' THEN NULL; END;

  BEGIN PERFORM club.fan_ad_feed(sid,0,fan,phone,'fan',expires);
    RAISE EXCEPTION 'untracked session accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN PERFORM club.fan_ad_feed(sid,1,fan,phone,'parent',expires);
    RAISE EXCEPTION 'wrong mobile role accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.mobile_identities SET is_active=false WHERE id=fan;
  BEGIN PERFORM club.fan_ad_image(sid,1,fan,phone,'fan',expires,placement_id,9);
    RAISE EXCEPTION 'revoked fan received image'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=marketer;
  BEGIN PERFORM marketing.fan_ad_admin(marketing_token,'lefteria_fc','image_set',placement_id,9,NULL,new_jpeg);
    RAISE EXCEPTION 'revoked writer stored decoded image'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $checks$;
ROLLBACK;
