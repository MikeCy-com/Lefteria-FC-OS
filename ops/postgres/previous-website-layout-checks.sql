\set ON_ERROR_STOP on
-- Run only against an empty, migrated local identity fixture with the normal role grants.
BEGIN;
DO $guard$
BEGIN
  IF current_database()<>'lefteria_rewrite_identity_tests' OR inet_server_port() IS DISTINCT FROM 54329
    OR inet_server_addr() IS DISTINCT FROM '127.0.0.1'::inet OR current_user<>'lefteria_tests'
    OR EXISTS (SELECT 1 FROM public_content.website_pages)
  THEN RAISE EXCEPTION 'expected fresh isolated website page fixture'; END IF;
  IF has_column_privilege('lefteria_identity_tests_app','public_content.website_pages','previous_placements','SELECT')
    OR has_column_privilege('lefteria_admin_auth_tests','public_content.website_pages','previous_placements','UPDATE')
    OR has_column_privilege('lefteria_admin_auth_tests','public_content.website_pages','previous_layout_at','UPDATE')
  THEN RAISE EXCEPTION 'unexpected access to previous website layout'; END IF;
END $guard$;
SET LOCAL ROLE lefteria_admin_auth_tests;
DO $checks$
DECLARE
  past jsonb:='[{"id":"editorial","enabled":false},{"id":"contact-content","enabled":true}]';
  current_order jsonb:='[{"id":"contact-content","enabled":true},{"id":"editorial","enabled":true}]';
  original jsonb:=jsonb_build_object('title','Private old title','native_sections',
    jsonb_build_object('placements',past,'shop_window','unrelated'));
  next_page jsonb:=jsonb_build_object('title','Current','native_sections',jsonb_build_object('placements',current_order));
  captured public_content.website_pages%ROWTYPE;
BEGIN
  INSERT INTO public_content.website_pages(organization_id,slug,draft_json,previous_placements,previous_layout_at)
  VALUES ('lefteria_fc','canonical-contact-sections',original,past,now()),
         ('lefteria_fc_academy','canonical-contact-sections',original,NULL,NULL);
  UPDATE public_content.website_pages SET published_json=draft_json,published_at='2026-12-20 12:00Z';
  UPDATE public_content.website_pages SET draft_json=next_page WHERE organization_id='lefteria_fc';
  IF EXISTS(SELECT 1 FROM public_content.website_pages WHERE previous_layout_at IS NOT NULL)
    THEN RAISE EXCEPTION 'forged, initial or draft history'; END IF;
  UPDATE public_content.website_pages SET published_json=draft_json,published_at=now() WHERE organization_id='lefteria_fc';
  UPDATE public_content.website_pages SET published_json=published_json||'{"title":"Updated"}'::jsonb
    WHERE organization_id='lefteria_fc';
  SELECT * INTO STRICT captured FROM public_content.website_pages WHERE organization_id='lefteria_fc';
  IF captured.previous_placements IS DISTINCT FROM past
    OR captured.previous_layout_at IS DISTINCT FROM '2026-12-20 12:00Z'::timestamptz
    OR EXISTS (SELECT 1 FROM public_content.website_pages WHERE organization_id='lefteria_fc_academy' AND previous_layout_at IS NOT NULL)
    THEN RAISE EXCEPTION 'wrong layout history or tenant'; END IF;
  UPDATE public_content.website_pages
    SET draft_json=jsonb_set(draft_json,'{native_sections,placements}',previous_placements)
    WHERE organization_id='lefteria_fc' RETURNING * INTO STRICT captured;
  IF captured.published_json #> '{native_sections,placements}' IS DISTINCT FROM current_order
    OR captured.draft_json #> '{native_sections,placements}' IS DISTINCT FROM past
    OR captured.draft_json->>'title' IS DISTINCT FROM 'Current' THEN RAISE EXCEPTION 'draft scope violation'; END IF;
END $checks$;
SET LOCAL ROLE lefteria_identity_tests_app;
DO $public_check$
DECLARE payload jsonb:=public_content.read_published_website_pages('lefteria_fc','canonical-contact-sections');
BEGIN
  IF payload::text ~ 'previous_|Private old title|unrelated' OR payload #>> '{0,page,title}' IS DISTINCT FROM 'Updated'
    THEN RAISE EXCEPTION 'history leaked to public'; END IF;
END $public_check$;
ROLLBACK;
