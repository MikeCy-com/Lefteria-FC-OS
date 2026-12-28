\set ON_ERROR_STOP on
\if :{?app_role}
\else
  \quit 1
\endif
\if :{?admin_auth_role}
\else
  \quit 1
\endif
BEGIN;
SELECT set_config('lefteria.footvers_controls_app_role', :'app_role', true);
SELECT set_config('lefteria.footvers_controls_admin_role', :'admin_auth_role', true);
DO $guard$
DECLARE name text; role_row pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres','template0','template1')
    OR current_setting('lefteria.footvers_controls_app_role')=current_setting('lefteria.footvers_controls_admin_role')
    THEN RAISE EXCEPTION 'distinct_footvers_controls_runtime_roles_required'; END IF;
  FOREACH name IN ARRAY ARRAY[current_setting('lefteria.footvers_controls_app_role'),current_setting('lefteria.footvers_controls_admin_role')]
  LOOP
    SELECT * INTO role_row FROM pg_roles WHERE rolname=name;
    IF NOT FOUND OR octet_length(name) NOT BETWEEN 1 AND 63 OR lower(name)='public' OR lower(name)~'^pg_'
      OR name=current_user OR NOT role_row.rolcanlogin OR role_row.rolinherit OR role_row.rolsuper
      OR role_row.rolcreatedb OR role_row.rolcreaterole OR role_row.rolreplication OR role_row.rolbypassrls
      OR EXISTS(SELECT 1 FROM pg_auth_members WHERE member=role_row.oid OR roleid=role_row.oid)
      OR EXISTS(SELECT 1 FROM pg_database WHERE datdba=role_row.oid)
      OR EXISTS(SELECT 1 FROM pg_namespace WHERE nspowner=role_row.oid AND nspname!~'^pg_')
      OR EXISTS(SELECT 1 FROM pg_class WHERE relowner=role_row.oid AND relpersistence<>'t')
      OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE p.proowner=role_row.oid
        AND n.nspname!~'^pg_' AND n.nspname<>'information_schema')
      OR has_database_privilege(name,current_database(),'CREATE') OR has_database_privilege(name,current_database(),'TEMP')
      THEN RAISE EXCEPTION 'footvers_controls_runtime_role_unsafe'; END IF;
  END LOOP;
END $guard$;

-- Apply after the existing web-admin, fan community, fan social and FootVers
-- grants. Neither runtime can inspect the revision history, alter a control
-- directly, or invoke the internal operator/feature predicates independently.
REVOKE ALL ON TABLE footvers.footvers_controls,footvers.footvers_control_history
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION club.footvers_moderator_session(text,text),
  club.footvers_operator(text,text),club.footvers_enabled(text,text),
  club.footvers_public_settings(text),club.footvers_require_feature(uuid,bigint,uuid,text,text,timestamptz,text,uuid,bigint),
  club.footvers_manage_settings(text,text,jsonb)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.footvers_public_settings(text),
  club.footvers_require_feature(uuid,bigint,uuid,text,text,timestamptz,text,uuid,bigint) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.footvers_manage_settings(text,text,jsonb) TO :"admin_auth_role";

DO $verify$
DECLARE
  app text := current_setting('lefteria.footvers_controls_app_role');
  admin_name text := current_setting('lefteria.footvers_controls_admin_role');
  candidate text;
  relation text;
BEGIN
  IF has_function_privilege(app,'club.footvers_manage_settings(text,text,jsonb)','EXECUTE')
    OR has_function_privilege(admin_name,'club.footvers_public_settings(text)','EXECUTE')
    OR has_function_privilege(admin_name,'club.footvers_require_feature(uuid,bigint,uuid,text,text,timestamptz,text,uuid,bigint)','EXECUTE')
    THEN RAISE EXCEPTION 'footvers_control_grants_overlap'; END IF;
  FOREACH candidate IN ARRAY ARRAY[app,admin_name] LOOP
    IF NOT has_schema_privilege(candidate,'club','USAGE')
      OR has_function_privilege(candidate,'club.footvers_moderator_session(text,text)','EXECUTE')
      OR has_function_privilege(candidate,'club.footvers_operator(text,text)','EXECUTE')
      OR has_function_privilege(candidate,'club.footvers_enabled(text,text)','EXECUTE')
      THEN RAISE EXCEPTION 'footvers_control_helpers_must_remain_internal'; END IF;
    FOREACH relation IN ARRAY ARRAY['footvers.footvers_controls','footvers.footvers_control_history'] LOOP
      IF has_any_column_privilege(candidate,relation,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(candidate,relation,'DELETE,TRUNCATE,TRIGGER')
        THEN RAISE EXCEPTION 'footvers_control_tables_must_remain_private'; END IF;
    END LOOP;
  END LOOP;
END $verify$;
COMMIT;
