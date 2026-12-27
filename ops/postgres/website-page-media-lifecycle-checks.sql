\set ON_ERROR_STOP on
-- Disposable migration-owner fixture, rolled back. Synthetic image bytes only.
BEGIN;
DO $website_media$
DECLARE
  org constant text:='lefteria_fc';
  other_org constant text:='lefteria_fc_academy';
  v_slug text:='ci-media-'||left(replace(gen_random_uuid()::text,'-',''),16);
  other_slug text:=v_slug||'-other';
  actor uuid:=gen_random_uuid();
  asset uuid;
  replacement uuid;
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
  empty_page jsonb:='{"blocks":[{"type":"paragraph","text":"Synthetic fixture"}]}'::jsonb;
  page jsonb;
  replacement_page jsonb;
  wrong jsonb;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled)
    VALUES(actor,'ci_cms_'||left(replace(actor::text,'-',''),16),'Synthetic CMS manager','manager',true,false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(actor,org),(actor,other_org);
  INSERT INTO public_content.website_pages(organization_id,slug,draft_json)
    VALUES(org,v_slug,empty_page),(org,other_slug,empty_page),(other_org,v_slug,empty_page);

  asset:=media.stage_asset(org,'website_page',v_slug,actor,gen_random_uuid(),'draft','Synthetic image',NULL,
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  page:=jsonb_build_object('blocks',jsonb_build_array(jsonb_build_object(
    'type','image','text','Synthetic image','url','/api/media/'||asset::text||'/original')));
  IF EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original'))
  THEN RAISE EXCEPTION 'Unattached staged image is public'; END IF;

  UPDATE public_content.website_pages SET draft_json=page WHERE organization_id=org AND slug=v_slug;
  IF EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original'))
  THEN RAISE EXCEPTION 'Saved draft image is public'; END IF;

  BEGIN
    UPDATE public_content.website_pages SET draft_json=page WHERE organization_id=org AND slug=other_slug;
    RAISE EXCEPTION 'Cross-page reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE public_content.website_pages SET draft_json=page WHERE organization_id=other_org AND slug=v_slug;
    RAISE EXCEPTION 'Cross-organization reference accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    UPDATE public_content.website_pages SET published_json=page,published_at=now()
      WHERE organization_id=org AND slug=other_slug;
    RAISE EXCEPTION 'Cross-page publication accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  FOREACH wrong IN ARRAY ARRAY[
    jsonb_set(page,'{blocks,0,url}',to_jsonb('/api/media/'||asset::text||'/large')),
    jsonb_set(page,'{blocks,0,url}',to_jsonb('/api/media/'||gen_random_uuid()::text||'/original')),
    jsonb_set(page,'{blocks,0,url}',to_jsonb('/api/media/'||asset::text||'/original?alias=1')),
    jsonb_set(page,'{blocks,0,type}','"button"'::jsonb)
  ] LOOP
    BEGIN
      UPDATE public_content.website_pages SET draft_json=wrong WHERE organization_id=org AND slug=v_slug;
      RAISE EXCEPTION 'Invalid variant, asset, alias or block type accepted';
    EXCEPTION WHEN check_violation THEN NULL; END;
  END LOOP;

  UPDATE public_content.website_pages SET published_json=page,published_at=now()
    WHERE organization_id=org AND slug=v_slug;
  IF NOT EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original') r
      WHERE r.payload=png AND r.content_type='image/png' AND r.sha256=encode(sha256(png),'hex'))
    OR EXISTS(SELECT 1 FROM media.read_public_asset(asset,'large'))
  THEN RAISE EXCEPTION 'Published exact image or variant boundary failed'; END IF;

  replacement:=media.stage_asset(org,'website_page',v_slug,actor,gen_random_uuid(),'draft','Synthetic replacement',NULL,
    ARRAY['original'],ARRAY['image/png'],ARRAY[2],ARRAY[1],ARRAY[png]);
  replacement_page:=jsonb_set(page,'{blocks,0,url}',to_jsonb('/api/media/'||replacement::text||'/original'));
  UPDATE public_content.website_pages SET draft_json=replacement_page WHERE organization_id=org AND slug=v_slug;
  IF NOT EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original'))
    OR EXISTS(SELECT 1 FROM media.read_public_asset(replacement,'original'))
  THEN RAISE EXCEPTION 'Draft replacement changed the live image'; END IF;
  UPDATE public_content.website_pages SET published_json=replacement_page,published_at=now()
    WHERE organization_id=org AND slug=v_slug;
  IF EXISTS(SELECT 1 FROM media.read_public_asset(asset,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.read_public_asset(replacement,'original'))
  THEN RAISE EXCEPTION 'Replacement publication did not switch public access'; END IF;
  UPDATE public_content.website_pages SET published_json=NULL,published_at=NULL
    WHERE organization_id=org AND slug=v_slug;
  IF EXISTS(SELECT 1 FROM media.read_public_asset(replacement,'original'))
    OR NOT EXISTS(SELECT 1 FROM media.assets WHERE id=replacement AND visibility='draft' AND lifecycle='ready')
  THEN RAISE EXCEPTION 'Withdrawal did not restore private visibility'; END IF;
END $website_media$;
ROLLBACK;
\echo PASS: CMS owner/page/variant reference validation, private save, exact public bytes, replacement and withdrawal.
