\set ON_ERROR_STOP on
\if :{?worker_role}
\else
  \quit 1
\endif
\if :{?app_role}
\else
  \quit 1
\endif
\if :{?admin_auth_role}
\else
  \quit 1
\endif
BEGIN;
SELECT set_config('lefteria.reconstruction_worker', :'worker_role', true);
SELECT set_config('lefteria.reconstruction_app', :'app_role', true);
SELECT set_config('lefteria.reconstruction_staff', :'admin_auth_role', true);
DO $guard$
DECLARE worker text:=current_setting('lefteria.reconstruction_worker');
  app text:=current_setting('lefteria.reconstruction_app');
  staff text:=current_setting('lefteria.reconstruction_staff');
  principal pg_roles%ROWTYPE;
BEGIN
  SELECT * INTO principal FROM pg_roles WHERE rolname=worker;
  IF NOT FOUND OR current_database() IN ('postgres','template0','template1') OR worker IN (app,staff,current_user)
    OR app=staff OR NOT EXISTS(SELECT 1 FROM pg_roles WHERE rolname=app)
    OR NOT EXISTS(SELECT 1 FROM pg_roles WHERE rolname=staff)
    OR octet_length(worker) NOT BETWEEN 1 AND 63 OR lower(worker)='public' OR lower(worker)~'^pg_'
    OR NOT principal.rolcanlogin OR principal.rolinherit OR principal.rolsuper OR principal.rolcreatedb
    OR principal.rolcreaterole OR principal.rolreplication OR principal.rolbypassrls
    OR principal.rolconnlimit NOT BETWEEN 1 AND 2
    OR EXISTS(SELECT 1 FROM pg_auth_members WHERE member=principal.oid OR roleid=principal.oid)
    OR EXISTS(SELECT 1 FROM pg_database WHERE datdba=principal.oid)
    OR has_database_privilege(worker,current_database(),'CREATE,TEMP')
    OR EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname!~'^pg_' AND n.nspname<>'information_schema'
      AND (n.nspowner=principal.oid OR has_schema_privilege(worker,n.oid,'CREATE')
        OR (n.nspname NOT IN ('public','footvers_worker') AND has_schema_privilege(worker,n.oid,'USAGE'))))
    OR EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname!~'^pg_' AND n.nspname<>'information_schema'
        AND (c.relowner=principal.oid OR (c.relkind IN ('r','p','v','m','f') AND
          (has_any_column_privilege(worker,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
            OR has_table_privilege(worker,c.oid,'DELETE,TRUNCATE,TRIGGER')))))
    OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
      WHERE n.nspname!~'^pg_' AND n.nspname<>'information_schema'
        AND (p.proowner=principal.oid OR (has_schema_privilege(worker,n.oid,'USAGE')
          AND has_function_privilege(worker,p.oid,'EXECUTE')
          AND p.oid NOT IN ('footvers_worker.claim(text)'::regprocedure,
            'footvers_worker.finish(text,uuid,text,jsonb)'::regprocedure))))
    THEN RAISE EXCEPTION 'a separate restricted reconstruction login is required'; END IF;
  IF EXISTS(SELECT 1 FROM pg_proc p WHERE p.pronamespace='footvers_worker'::regnamespace
      AND (p.oid NOT IN ('footvers_worker.claim(text)'::regprocedure,
        'footvers_worker.finish(text,uuid,text,jsonb)'::regprocedure)
      OR NOT p.prosecdef OR p.proowner<>(SELECT nspowner FROM pg_namespace WHERE nspname='footvers')
      OR replace(coalesce(array_to_string(p.proconfig,','),''),' ','')<>'search_path=pg_catalog,pg_temp'))
    OR NOT (SELECT relrowsecurity FROM pg_class WHERE oid='footvers.world_reconstructions'::regclass)
    THEN RAISE EXCEPTION 'unexpected reconstruction schema'; END IF;
END $guard$;
REVOKE ALL ON SCHEMA footvers_worker FROM PUBLIC, :"app_role", :"admin_auth_role", :"worker_role";
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers_worker FROM PUBLIC, :"app_role", :"admin_auth_role", :"worker_role";
GRANT USAGE ON SCHEMA footvers_worker TO :"worker_role";
GRANT EXECUTE ON FUNCTION footvers_worker.claim(text),footvers_worker.finish(text,uuid,text,jsonb) TO :"worker_role";
DO $verify$
DECLARE worker text:=current_setting('lefteria.reconstruction_worker');
BEGIN
  IF EXISTS(SELECT 1 FROM pg_roles r WHERE NOT r.rolsuper AND r.rolcanlogin
    AND r.oid<>(SELECT nspowner FROM pg_namespace WHERE nspname='footvers_worker')
    AND (has_schema_privilege(r.oid,'footvers_worker','USAGE')<>(r.rolname=worker)
      OR has_function_privilege(r.oid,'footvers_worker.claim(text)','EXECUTE')<>(r.rolname=worker)
      OR has_function_privilege(r.oid,'footvers_worker.finish(text,uuid,text,jsonb)','EXECUTE')<>(r.rolname=worker)))
    THEN RAISE EXCEPTION 'reconstruction role overlap'; END IF;
END $verify$;
COMMIT;
