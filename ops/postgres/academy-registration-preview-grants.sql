\set ON_ERROR_STOP on
\set ECHO none
-- Explicit preview-only operator action after approved privacy/key review.
-- psql ... -v activate_registration=YES -f academy-registration-preview-grants.sql
\if :{?activate_registration}
\else
\echo 'Explicit preview registration approval is required.'
\quit 2
\endif
BEGIN;
SELECT set_config('lefteria.registration_grant_approval', :'activate_registration',true);
DO $guard$
DECLARE r pg_roles%ROWTYPE; f record;
BEGIN
  IF current_database()<>'lefteria_os_preview' OR current_user<>'lefteria_os_preview_owner'
    OR current_setting('lefteria.registration_grant_approval')<>'YES'
  THEN RAISE EXCEPTION 'Registration grants require exact preview owner/database'; END IF;
  SELECT * INTO r FROM pg_roles WHERE rolname='lefteria_os_preview_app';
  IF NOT FOUND OR NOT r.rolcanlogin OR r.rolinherit OR r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls
    OR EXISTS(SELECT 1 FROM pg_auth_members WHERE member=r.oid)
    OR EXISTS(SELECT 1 FROM pg_namespace WHERE nspowner=r.oid)
  THEN RAISE EXCEPTION 'Unsafe registration runtime role'; END IF;
  FOR f IN SELECT p.* FROM pg_proc p WHERE p.oid IN (
    'academy_intake.submit_public_registration_with_upload(uuid,jsonb,bytea,text,text,text,text,text)'::regprocedure,
    'academy_intake.store_public_registration_document(uuid,text,uuid,text,date,text,bigint,text,text,bytea,bytea,bytea)'::regprocedure)
  LOOP
    IF NOT f.prosecdef OR f.provolatile<>'v' OR NOT ('search_path=pg_catalog,pg_temp'=ANY(coalesce(f.proconfig,ARRAY[]::text[])))
      OR EXISTS(SELECT 1 FROM aclexplode(coalesce(f.proacl,acldefault('f',f.proowner))) WHERE grantee=0 AND privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'Unexpected registration function security'; END IF;
  END LOOP;
END $guard$;
GRANT USAGE ON SCHEMA academy_intake TO lefteria_os_preview_app;
GRANT EXECUTE ON FUNCTION academy_intake.submit_public_registration_with_upload(uuid,jsonb,bytea,text,text,text,text,text),
  academy_intake.store_public_registration_document(uuid,text,uuid,text,date,text,bigint,text,text,bytea,bytea,bytea)
  TO lefteria_os_preview_app;
DO $verify$
DECLARE r record;
BEGIN
  FOR r IN SELECT c.oid,c.relrowsecurity FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    WHERE n.nspname='academy_intake' AND c.relkind IN ('r','p','v','m')
  LOOP
    IF NOT r.relrowsecurity OR has_table_privilege('lefteria_os_preview_app',r.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      THEN RAISE EXCEPTION 'Unsafe direct private registration privilege'; END IF;
  END LOOP;
  IF EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
    WHERE n.nspname='academy_intake' AND has_function_privilege('lefteria_os_preview_app',p.oid,'EXECUTE')
      AND p.oid NOT IN ('academy_intake.submit_public_registration_with_upload(uuid,jsonb,bytea,text,text,text,text,text)'::regprocedure,
        'academy_intake.store_public_registration_document(uuid,text,uuid,text,date,text,bigint,text,text,bytea,bytea,bytea)'::regprocedure))
    THEN RAISE EXCEPTION 'Unexpected additional private routine privilege'; END IF;
END $verify$;
COMMIT;
