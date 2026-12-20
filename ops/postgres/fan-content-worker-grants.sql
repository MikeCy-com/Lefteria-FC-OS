\set ON_ERROR_STOP on
\set ECHO none
-- Explicit isolated operator action; never application startup or an application-role grant.
\if :{?fan_moderation_worker_role}
\else
  \quit 1
\endif
BEGIN;
SELECT set_config('lefteria.fan_moderation_worker_role', :'fan_moderation_worker_role', true);
DO $guard$
DECLARE name text := current_setting('lefteria.fan_moderation_worker_role'); role_row pg_roles%ROWTYPE;
BEGIN
  SELECT * INTO role_row FROM pg_roles WHERE rolname=name;
  IF NOT FOUND OR current_database() IN ('postgres','template0','template1') OR name=current_user
    OR octet_length(name) NOT BETWEEN 1 AND 63 OR lower(name)='public' OR lower(name)~'^pg_'
    OR NOT role_row.rolcanlogin OR role_row.rolinherit OR role_row.rolsuper
    OR role_row.rolcreatedb OR role_row.rolcreaterole OR role_row.rolreplication OR role_row.rolbypassrls
    OR EXISTS(SELECT 1 FROM pg_auth_members WHERE member=role_row.oid OR roleid=role_row.oid)
    OR EXISTS(SELECT 1 FROM pg_database WHERE datdba=role_row.oid)
    OR EXISTS(SELECT 1 FROM pg_namespace WHERE nspname!~'^pg_' AND nspname<>'information_schema'
      AND (nspowner=role_row.oid OR has_schema_privilege(name,oid,'CREATE')))
    OR EXISTS(SELECT 1 FROM pg_class WHERE relowner=role_row.oid AND relpersistence<>'t')
    OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE p.proowner=role_row.oid
      AND n.nspname!~'^pg_' AND n.nspname<>'information_schema')
    OR has_database_privilege(name,current_database(),'CREATE') OR has_database_privilege(name,current_database(),'TEMP')
    THEN RAISE EXCEPTION 'dedicated_fan_moderation_worker_required'; END IF;
END $guard$;
GRANT USAGE ON SCHEMA club TO :"fan_moderation_worker_role";
GRANT EXECUTE ON FUNCTION club.claim_fan_content_check(), club.finish_fan_content_check(uuid,uuid,text,text[],text[],text,jsonb)
  TO :"fan_moderation_worker_role";
DO $verify$
DECLARE name text := current_setting('lefteria.fan_moderation_worker_role');
BEGIN
  IF EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace s ON s.oid=c.relnamespace
    WHERE s.nspname NOT LIKE 'pg_%' AND s.nspname<>'information_schema' AND c.relkind IN ('r','p','v','m','f')
      AND (has_table_privilege(name,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(name,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')))
    OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace s ON s.oid=p.pronamespace
      WHERE p.prosecdef AND s.nspname NOT LIKE 'pg_%' AND s.nspname<>'information_schema'
        AND has_schema_privilege(name,s.oid,'USAGE') AND has_function_privilege(name,p.oid,'EXECUTE')
        AND p.oid NOT IN ('club.claim_fan_content_check()'::regprocedure,
          'club.finish_fan_content_check(uuid,uuid,text,text[],text[],text,jsonb)'::regprocedure))
    THEN RAISE EXCEPTION 'fan_moderation_worker_privileges_unsafe'; END IF;
END $verify$;
COMMIT;
