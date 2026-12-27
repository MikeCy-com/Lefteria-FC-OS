\set ON_ERROR_STOP on
-- Only the isolated integration fixture. All synthetic actors and rates roll back.
BEGIN;
DO $checks$
DECLARE
  staff uuid:=gen_random_uuid(); other_club uuid:=gen_random_uuid(); manager uuid:=gen_random_uuid();
  request_id uuid:=gen_random_uuid(); session_digest text:=repeat('1',64); unwanted text;
  mobile constant text:='lefteria_identity_tests_app';
  web constant text:='lefteria_admin_auth_tests';
  admin_fn constant regprocedure:='academy_pricing.admin_card(text,boolean,uuid,text,text,integer[],integer,integer,integer,boolean)'::regprocedure;
  fees integer[]:=ARRAY[69,110,160,210,270];
  initial text:='initial-60-100-150-200-250-20-140-10';
  saved jsonb;
BEGIN
  IF current_database()<>'lefteria_rewrite_identity_tests' OR inet_server_port() IS DISTINCT FROM 54329
    OR inet_server_addr() IS DISTINCT FROM '127.0.0.1'::inet OR current_user<>'lefteria_tests'
    OR EXISTS(SELECT 1 FROM academy_pricing.cards)
  THEN RAISE EXCEPTION 'expected fresh isolated Academy pricing fixture'; END IF;
  IF NOT has_function_privilege(web,admin_fn,'EXECUTE')
    OR has_function_privilege(mobile,admin_fn,'EXECUTE')
    OR NOT has_function_privilege(mobile,'academy_pricing.current_card()','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON c.relnamespace=n.oid
      WHERE n.nspname='academy_pricing' AND c.relkind='r' AND
      (NOT c.relrowsecurity OR has_table_privilege(web,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
        OR has_table_privilege(mobile,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE')))
  THEN RAISE EXCEPTION 'pricing privilege boundary failed'; END IF;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
  VALUES (staff,'ci-price-owner','CI only','super_admin',true,'fixture_only'),
    (other_club,'ci-price-other','CI only','super_admin',true,'fixture_only'),
    (manager,'ci-price-manager','CI only','manager',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
  VALUES(staff,'lefteria_fc_academy'),(other_club,'lefteria_fc'),(manager,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  VALUES(gen_random_uuid(),session_digest,staff,repeat('e',64),now(),now()+interval '1 hour'),
    (gen_random_uuid(),repeat('2',64),other_club,repeat('e',64),now(),now()+interval '1 hour'),
    (gen_random_uuid(),repeat('3',64),manager,repeat('e',64),now(),now()+interval '1 hour'),
    (gen_random_uuid(),repeat('4',64),staff,repeat('e',64),now()-interval '2 hours',now()-interval '1 hour');

  FOREACH unwanted IN ARRAY ARRAY[repeat('2',64),repeat('3',64),repeat('4',64),repeat('5',64)] LOOP
    BEGIN
      PERFORM academy_pricing.admin_card(unwanted,false,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
      RAISE EXCEPTION 'unauthorized pricing read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM academy_pricing.admin_card(unwanted,true,request_id,initial,initial,fees,20,140,10,false);
      RAISE EXCEPTION 'unauthorized pricing write';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM academy_pricing.admin_card(session_digest,true,request_id,initial,'changed',fees,20,140,10,false);
    RAISE EXCEPTION 'stale initial config accepted';
  EXCEPTION WHEN SQLSTATE 'P4090' THEN NULL; END;
  saved:=academy_pricing.admin_card(session_digest,true,request_id,initial,initial,fees,20,140,10,false);
  IF saved->>'revision'<>'1' OR saved IS DISTINCT FROM academy_pricing.current_card()
    OR saved IS DISTINCT FROM academy_pricing.admin_card(session_digest,true,request_id,initial,initial,fees,20,140,10,false)
    OR (SELECT count(*) FROM academy_pricing.cards)<>1
    OR (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=staff
         AND action='admin.academy.registration_pricing')<>1
  THEN RAISE EXCEPTION 'pricing replay, projection or audit mismatch'; END IF;
  BEGIN
    PERFORM academy_pricing.admin_card(session_digest,true,request_id,initial,initial,fees,21,140,10,false);
    RAISE EXCEPTION 'request replay changed the fees';
  EXCEPTION WHEN SQLSTATE 'P4090' THEN NULL; END;
  BEGIN
    PERFORM academy_pricing.admin_card(session_digest,true,gen_random_uuid(),initial,initial,fees,21,140,10,false);
    RAISE EXCEPTION 'stale first save accepted';
  EXCEPTION WHEN SQLSTATE 'P4090' THEN NULL; END;
  BEGIN
    PERFORM academy_pricing.admin_card(session_digest,true,gen_random_uuid(),'db-1',initial,fees,0,140,10,false);
    RAISE EXCEPTION 'unconfirmed waiver accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM academy_pricing.admin_card(session_digest,true,gen_random_uuid(),'db-1',initial,fees,-1,140,10,true);
    RAISE EXCEPTION 'negative charge accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  PERFORM academy_pricing.admin_card(session_digest,true,gen_random_uuid(),'db-1',initial,fees,0,140,10,true);
  IF academy_pricing.current_card()#>>'{rates,registration}'<>'0' OR
     (SELECT registration FROM academy_pricing.cards WHERE revision=1)<>20
  THEN RAISE EXCEPTION 'waiver or historical snapshot mismatch'; END IF;
END $checks$;
ROLLBACK;
