\set ON_ERROR_STOP on
\set ECHO none
-- Explicit migration-owner operation. Use only a newly provisioned, dedicated
-- NOINHERIT LOGIN role with no database CREATE/TEMP or other grants.
-- This script does not create accounts, change passwords, or enable execution.
\if :{?zev_preview_release_execution_role}
\else
\echo 'zev_preview_release_execution_role is required'
\quit 1
\endif
BEGIN;
SELECT set_config('lefteria.zev_preview_release_execution_role', :'zev_preview_release_execution_role',true);
DO $guard$
DECLARE role_name text:=current_setting('lefteria.zev_preview_release_execution_role'); r pg_roles%ROWTYPE;
BEGIN
  SELECT * INTO r FROM pg_roles WHERE rolname=role_name;
  IF current_database()<>'lefteria_os_preview' OR role_name<>'lefteria_os_preview_zev_release_execution' OR NOT FOUND OR NOT r.rolcanlogin OR r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole
    OR r.rolreplication OR r.rolbypassrls OR role_name=current_user
    OR EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid)
    OR EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid)
    OR EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid)
    OR has_database_privilege(role_name,current_database(),'CREATE,TEMP')
  THEN RAISE EXCEPTION 'ZEV requires an independent restricted LOGIN role'; END IF;
END $guard$;
GRANT USAGE ON SCHEMA zev TO :"zev_preview_release_execution_role";
GRANT EXECUTE ON FUNCTION zev.host_read_reviewed_preview_release_request(uuid),zev.host_claim_preview_release_execution(uuid,text,bigint,text),zev.host_check_preview_release_execution(uuid,uuid),zev.host_finish_preview_release_execution(uuid,uuid,text) TO :"zev_preview_release_execution_role";
DO $verify$
DECLARE role_name text:=current_setting('lefteria.zev_preview_release_execution_role');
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
        AND p.oid NOT IN ('zev.host_read_reviewed_preview_release_request(uuid)'::regprocedure,'zev.host_claim_preview_release_execution(uuid,text,bigint,text)'::regprocedure,'zev.host_check_preview_release_execution(uuid,uuid)'::regprocedure,'zev.host_finish_preview_release_execution(uuid,uuid,text)'::regprocedure) AND has_schema_privilege(role_name,n.oid,'USAGE')
        AND has_function_privilege(role_name,p.oid,'EXECUTE'))
    OR NOT has_schema_privilege(role_name,'zev','USAGE')
    OR NOT has_function_privilege(role_name,'zev.host_read_reviewed_preview_release_request(uuid)','EXECUTE')
    OR NOT has_function_privilege(role_name,'zev.host_claim_preview_release_execution(uuid,text,bigint,text)','EXECUTE')
    OR NOT has_function_privilege(role_name,'zev.host_check_preview_release_execution(uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(role_name,'zev.host_finish_preview_release_execution(uuid,uuid,text)','EXECUTE')
  THEN RAISE EXCEPTION 'Unsafe effective ZEV preview release executor grants'; END IF;
END $verify$;
COMMIT;
