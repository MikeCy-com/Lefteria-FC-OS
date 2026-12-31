\set ON_ERROR_STOP on
\set ECHO none
-- Optional, after migrations, with an existing dedicated education worker.
BEGIN;
SELECT set_config('lefteria.studio_role', :'worker_role',true)
\gset
DO $guard$
DECLARE worker text:=current_setting('lefteria.studio_role');
BEGIN
  IF worker=current_user OR current_database() IN ('postgres','template0','template1')
    OR NOT EXISTS(SELECT FROM pg_roles WHERE rolname=worker AND rolcanlogin AND NOT
      (rolsuper OR rolinherit OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls))
    OR EXISTS(SELECT FROM pg_auth_members m JOIN pg_roles r ON r.oid IN (m.member,m.roleid) WHERE r.rolname=worker)
    OR EXISTS(SELECT FROM pg_database d JOIN pg_roles r ON d.datdba=r.oid WHERE r.rolname=worker AND d.datname=current_database())
    OR NOT has_schema_privilege(worker,'hub','USAGE') OR has_schema_privilege(worker,'hub','CREATE')
    OR NOT has_function_privilege(worker,'hub.claim_ai_education_brief(uuid)','EXECUTE')
    OR has_function_privilege(worker,'hub.read_admin_editorial(text,text)','EXECUTE')
    OR has_function_privilege(worker,'hub.admin_playerx_studio(text,text,jsonb)','EXECUTE')
    OR has_function_privilege(worker,'hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean)','EXECUTE')
    OR has_column_privilege(worker,'identity.mobile_identities','id','SELECT')
    OR has_column_privilege(worker,'identity.admin_accounts','password_hash','SELECT')
    OR EXISTS(SELECT FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
       WHERE n.nspname='hub' AND c.relname IN ('playerx_studio','playerx_studio_codes','playerx_studio_events')
        AND has_table_privilege(worker,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE'))
    THEN RAISE EXCEPTION 'playerx_requires_dedicated_worker'; END IF;
END $guard$;
GRANT EXECUTE ON FUNCTION hub.playerx_studio_worker(uuid,integer,jsonb,text,text) TO :"worker_role";
COMMIT;

