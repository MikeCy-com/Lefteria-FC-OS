\set ON_ERROR_STOP on
\set ECHO none
-- Explicit migration-owner operation. Use only a newly provisioned, dedicated
-- NOINHERIT LOGIN role with no database CREATE/TEMP or other grants.
-- This script does not create accounts, change passwords, or enable build dispatch.
\if :{?zev_build_runner_role}
\else
\echo 'zev_build_runner_role is required'
\quit 1
\endif
BEGIN;
SELECT set_config('lefteria.zev_build_runner_role', :'zev_build_runner_role',true);
DO $guard$
DECLARE role_name text:=current_setting('lefteria.zev_build_runner_role'); r pg_roles%ROWTYPE;
BEGIN
  SELECT * INTO r FROM pg_roles WHERE rolname=role_name;
  IF NOT FOUND OR NOT r.rolcanlogin OR r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole
    OR r.rolreplication OR r.rolbypassrls OR role_name=current_user
    OR EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid)
    OR EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid)
    OR EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid)
    OR has_database_privilege(role_name,current_database(),'CREATE,TEMP')
  THEN RAISE EXCEPTION 'ZEV requires an independent restricted LOGIN role'; END IF;
END $guard$;
GRANT USAGE ON SCHEMA zev TO :"zev_build_runner_role";
REVOKE EXECUTE ON FUNCTION zev.build_dispatch_submit(uuid,integer,uuid,text,text) FROM :"zev_build_runner_role";
GRANT EXECUTE ON FUNCTION zev.build_dispatch_claim(text),zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb),zev.followup_build_claim(text),zev.followup_build_submit(uuid,integer,uuid,text,text) TO :"zev_build_runner_role";
DO $verify$
DECLARE role_name text:=current_setting('lefteria.zev_build_runner_role');
BEGIN
  IF EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
      AND has_schema_privilege(role_name,n.oid,'CREATE'))
    OR EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
        AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN
          has_table_privilege(role_name,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
          OR has_any_column_privilege(role_name,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
        WHEN c.relkind='S' THEN has_sequence_privilege(role_name,c.oid,'USAGE,SELECT,UPDATE')
        ELSE false END)
    OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
      WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef
        AND p.oid NOT IN ('zev.build_dispatch_claim(text)'::regprocedure,'zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb)'::regprocedure,'zev.followup_build_claim(text)'::regprocedure,'zev.followup_build_submit(uuid,integer,uuid,text,text)'::regprocedure) AND has_schema_privilege(role_name,n.oid,'USAGE')
        AND has_function_privilege(role_name,p.oid,'EXECUTE'))
    OR NOT has_schema_privilege(role_name,'zev','USAGE')
    OR NOT has_function_privilege(role_name,'zev.build_dispatch_claim(text)','EXECUTE')
    OR NOT has_function_privilege(role_name,'zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb)','EXECUTE')
    OR NOT has_function_privilege(role_name,'zev.followup_build_claim(text)','EXECUTE')
    OR NOT has_function_privilege(role_name,'zev.followup_build_submit(uuid,integer,uuid,text,text)','EXECUTE')
  THEN RAISE EXCEPTION 'Unsafe effective ZEV build runner grants'; END IF;
END $verify$;
COMMIT;
