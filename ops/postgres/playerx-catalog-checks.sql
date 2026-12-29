\set ON_ERROR_STOP on
\set ECHO none
-- Disposable integration DB only. Exercises production functions with
-- synthetic records. No delivery, payment or SMS provider is contacted.
BEGIN;
DO $checks$
DECLARE
  owner_id uuid:=gen_random_uuid(); staff_id uuid:=gen_random_uuid();
  academy text:='lefteria_fc_academy';
  owner_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  staff_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  lesson uuid:=gen_random_uuid(); quiz uuid:=gen_random_uuid();
  questions jsonb; result jsonb; now_utc timestamptz:=clock_timestamp();
BEGIN
  IF current_database()<>'lefteria_rewrite_identity_tests' THEN
    RAISE EXCEPTION 'playerx_requires_disposable_identity_fixture'; END IF;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(owner_id,'px-owner-'||owner_id,'Test school owner','super_admin',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(owner_id,academy);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),owner_token,owner_id,repeat('a',64),now_utc,now_utc+interval '1 hour');
  PERFORM identity.create_managed_admin(owner_token,staff_id,'px-staff-'||staff_id,
      'Test school manager','school_manager','$2b$12$'||repeat('a',53),ARRAY[academy]);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),staff_token,staff_id,repeat('b',64),now_utc,now_utc+interval '1 hour');

  FOR i IN 1..101 LOOP
    PERFORM hub.create_admin_draft(staff_token,academy,gen_random_uuid(),gen_random_uuid(),'course',
      'Catalog '||lesson||' '||i,'Observe the first touch.',false,true,6::smallint,12::smallint);
  END LOOP;
  result:=hub.playerx_catalog(staff_token,academy,lesson::text,'ai_draft','course','player',0);
  IF (result->>'total')::integer <> 101 OR (result->>'drafts')::integer <> 101 OR
    jsonb_array_length(result->'items') <> 20 OR (result->'items'->0) ?| ARRAY['body','media','phone'] THEN
    RAISE EXCEPTION 'playerx_catalog_page_failed'; END IF;
  result:=hub.playerx_catalog(staff_token,academy,lesson::text,'ai_draft','course','player',100);
  IF jsonb_array_length(result->'items') <> 1 THEN RAISE EXCEPTION 'playerx_catalog_older_item_missing'; END IF;
  result:=hub.playerx_catalog(owner_token,academy,lesson::text,'all','all','parent',0);
  IF (result->>'total')::integer <> 0 THEN RAISE EXCEPTION 'playerx_catalog_wrong_audience'; END IF;
  BEGIN
    PERFORM hub.playerx_catalog(staff_token,'lefteria_fc','','all','all','all',0);
    RAISE EXCEPTION 'playerx_catalog_cross_org';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.playerx_catalog(staff_token,academy,'','all','all','all',-1);
    RAISE EXCEPTION 'playerx_catalog_offset';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=staff_token;
  BEGIN
    PERFORM hub.playerx_catalog(staff_token,academy,'','all','all','all',0);
    RAISE EXCEPTION 'playerx_catalog_revoked';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $checks$;
ROLLBACK;
