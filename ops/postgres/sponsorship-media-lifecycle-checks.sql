\set ON_ERROR_STOP on
-- Owner-only rollback fixture. Existing runtime grants remain unchanged.
BEGIN;
DO $sponsorship_media$
DECLARE
  org constant text:='lefteria_fc';
  other_org constant text:='lefteria_fc_academy';
  v_id text:='cms-'||replace(gen_random_uuid()::text,'-','');
  v_other text:='cms-'||replace(gen_random_uuid()::text,'-','');
  imported text:='ci-imported-'||replace(gen_random_uuid()::text,'-','');
  actor uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid();
  digest text:=encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex');
  base_digest text;
  snapshot_version_new integer;
  request_id uuid:=gen_random_uuid();
  asset uuid;
  replacement uuid;
  partner_asset uuid;
  imported_asset uuid;
  replay uuid;
  ref text;
  replacement_ref text;
  imported_ref text;
  wrong text;
  draft jsonb:=jsonb_build_object('name','Synthetic sponsorship','description',NULL,'image_url',NULL,'website_url',NULL,'display_order',0);
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
    VALUES(actor,'ci_sponsor_media_'||left(replace(actor::text,'-',''),16),'Synthetic sponsorship editor','marketing',true,false,false,
      '$2b$04$......................zZBj5OGxtMOVwSKwuhgTqOM4l8/c6/O');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(actor,org);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(sid,digest,actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
    VALUES('initial',repeat('c',64),'MikeCy-com/Lefteria-FC',repeat('b',40),'development',
      (SELECT count(*) FROM public_content.documents),0,clock_timestamp())
    ON CONFLICT(id) DO NOTHING;
  SELECT i.digest INTO base_digest FROM public_content.import_state i WHERE id='initial';
  SELECT coalesce(max(version),0)+1 INTO snapshot_version_new FROM public_sections.snapshots;
  INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,source_commit,
    environment,exported_at,applied_at,documents_count,sources_count,issues_count)
    VALUES(snapshot_version_new,encode(sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex'),base_digest,
      'MikeCy-com/Lefteria-FC',repeat('b',40),'development',clock_timestamp(),clock_timestamp(),1,0,0);
  INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
    VALUES(snapshot_version_new,'sponsor',org,imported,jsonb_build_object('id',imported,'organization_id',org),0);
  INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',snapshot_version_new)
    ON CONFLICT(id) DO UPDATE SET snapshot_version=excluded.snapshot_version;

  INSERT INTO public_content.sponsorship_editorial(organization_id,kind,item_id,draft_json,is_native)
    VALUES(org,'sponsor',v_id,draft,true),(org,'partner',v_id,draft,true),
      (org,'sponsor',v_other,draft,true),(other_org,'sponsor',v_id,draft,true);
  asset:=media.stage_sponsorship_asset(digest,org,'sponsor',v_id,request_id,'Synthetic logo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replay:=media.stage_sponsorship_asset(digest,org,'sponsor',v_id,request_id,'Synthetic logo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  partner_asset:=media.stage_sponsorship_asset(digest,org,'partner',v_id,gen_random_uuid(),'Synthetic cover',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  imported_asset:=media.stage_sponsorship_asset(digest,org,'sponsor',imported,gen_random_uuid(),'Imported logo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  IF replay IS DISTINCT FROM asset
    OR NOT EXISTS(SELECT 1 FROM media.read_admin_sponsorship_asset(digest,asset,'original') r
      WHERE r.payload=png AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(imported_asset,'original'))
  THEN RAISE EXCEPTION 'Staging lost bytes or exposed unapproved sponsorship image'; END IF;
  ref:='/api/media/'||asset::text||'/original';
  UPDATE public_content.sponsorship_editorial SET draft_json=jsonb_set(draft,'{image_url}',to_jsonb(ref))
    WHERE organization_id=org AND kind='sponsor' AND item_id=v_id;
  IF EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(asset,'original'))
    THEN RAISE EXCEPTION 'Private draft save exposed sponsorship image'; END IF;
  BEGIN
    UPDATE public_content.sponsorship_editorial SET draft_json=jsonb_set(draft,'{image_url}',to_jsonb(ref))
      WHERE organization_id=org AND kind='partner' AND item_id=v_id;
    RAISE EXCEPTION 'Cross-kind reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE public_content.sponsorship_editorial SET draft_json=jsonb_set(draft,'{image_url}',to_jsonb(ref))
      WHERE organization_id=org AND kind='sponsor' AND item_id=v_other;
    RAISE EXCEPTION 'Cross-item reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE public_content.sponsorship_editorial SET draft_json=jsonb_set(draft,'{image_url}',to_jsonb(ref))
      WHERE organization_id=other_org AND kind='sponsor' AND item_id=v_id;
    RAISE EXCEPTION 'Cross-organization reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  FOREACH wrong IN ARRAY ARRAY[ref||'?alias=1','/api/media/'||asset::text||'/large',
    '/api/media/'||partner_asset::text||'/original'] LOOP
    BEGIN
      UPDATE public_content.sponsorship_editorial SET draft_json=jsonb_set(draft,'{image_url}',to_jsonb(wrong))
        WHERE organization_id=org AND kind='sponsor' AND item_id=v_id;
      RAISE EXCEPTION 'Alias, missing variant or partner image accepted';
    EXCEPTION WHEN check_violation THEN NULL; END;
  END LOOP;
  UPDATE public_content.sponsorship_editorial SET published_json=draft_json,published_at=clock_timestamp(),version=version+1
    WHERE organization_id=org AND kind='sponsor' AND item_id=v_id;
  IF NOT EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(asset,'original') r WHERE r.payload=png)
    OR EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(asset,'large'))
    OR EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(partner_asset,'original'))
  THEN RAISE EXCEPTION 'Approved image projection is not exact'; END IF;
  replacement:=media.stage_sponsorship_asset(digest,org,'sponsor',v_id,gen_random_uuid(),'Replacement logo',
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replacement_ref:='/api/media/'||replacement::text||'/original';
  UPDATE public_content.sponsorship_editorial SET draft_json=jsonb_set(draft,'{image_url}',to_jsonb(replacement_ref))
    WHERE organization_id=org AND kind='sponsor' AND item_id=v_id;
  IF NOT EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(replacement,'original'))
  THEN RAISE EXCEPTION 'Unapproved draft replacement changed the live image'; END IF;
  UPDATE public_content.sponsorship_editorial SET published_json=draft_json,published_at=clock_timestamp(),version=version+1
    WHERE organization_id=org AND kind='sponsor' AND item_id=v_id;
  IF EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(asset,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(replacement,'original'))
  THEN RAISE EXCEPTION 'Approved replacement did not switch public bytes'; END IF;
  UPDATE public_sections.snapshots SET documents_count=2 WHERE version=snapshot_version_new;
  IF EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(replacement,'original'))
    THEN RAISE EXCEPTION 'Unready source returned public bytes'; END IF;
  UPDATE public_sections.snapshots SET documents_count=1 WHERE version=snapshot_version_new;
  UPDATE public_content.sponsorship_editorial SET published_json=NULL,published_at=NULL,version=version+1
    WHERE organization_id=org AND kind='sponsor' AND item_id=v_id;
  IF EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(replacement,'original'))
    THEN RAISE EXCEPTION 'Withdrawal left public bytes'; END IF;

  -- Imported records can stage before the first CMS draft, then use the
  -- same approved snapshot path. A stale imported identity cannot serve bytes.
  imported_ref:='/api/media/'||imported_asset::text||'/original';
  INSERT INTO public_content.sponsorship_editorial(organization_id,kind,item_id,draft_json)
    VALUES(org,'sponsor',imported,jsonb_set(draft,'{image_url}',to_jsonb(imported_ref)));
  UPDATE public_content.sponsorship_editorial SET published_json=draft_json,published_at=clock_timestamp(),version=version+1
    WHERE organization_id=org AND kind='sponsor' AND item_id=imported;
  IF NOT EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(imported_asset,'original'))
    THEN RAISE EXCEPTION 'Approved imported logo missing'; END IF;
  DELETE FROM public_sections.documents WHERE snapshot_version=snapshot_version_new AND kind='sponsor'
    AND organization_id=org AND id=imported;
  UPDATE public_sections.snapshots SET documents_count=0 WHERE version=snapshot_version_new;
  IF EXISTS(SELECT 1 FROM media.read_published_sponsorship_asset(imported_asset,'original'))
    THEN RAISE EXCEPTION 'Stale imported identity served public image'; END IF;
END $sponsorship_media$;
ROLLBACK;
\echo PASS: sponsor and partner owner isolation, private staging, explicit approval, replacement, readiness and withdrawal.
