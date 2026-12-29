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
SELECT set_config('lefteria.footvers_app_role', :'app_role', true);
SELECT set_config('lefteria.footvers_admin_role', :'admin_auth_role', true);
DO $guard$
DECLARE name text; role_row pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres','template0','template1')
    OR current_setting('lefteria.footvers_app_role')=current_setting('lefteria.footvers_admin_role')
    THEN RAISE EXCEPTION 'distinct_footvers_runtime_roles_required'; END IF;
  FOREACH name IN ARRAY ARRAY[current_setting('lefteria.footvers_app_role'),current_setting('lefteria.footvers_admin_role')]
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
      THEN RAISE EXCEPTION 'footvers_runtime_role_unsafe'; END IF;
  END LOOP;
END $guard$;

-- Run after the ordinary identity and fan role setup, only on the migrated
-- database. No table, underlying session registrar, or identity lookup grant.
REVOKE ALL ON TABLE identity.footvers_handoffs FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION identity.footvers_player_fan(uuid,text,text),
  identity.approve_footvers_handoff(uuid,bigint,uuid,text,timestamptz,text,text,text,text,bytea,bytea,text),
  identity.redeem_footvers_handoff(text,text,text,text,bytea,bytea,text,uuid)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION
  identity.approve_footvers_handoff(uuid,bigint,uuid,text,timestamptz,text,text,text,text,bytea,bytea,text),
  identity.redeem_footvers_handoff(text,text,text,text,bytea,bytea,text,uuid)
  TO :"app_role";
DO $verify$
DECLARE
  app text := current_setting('lefteria.footvers_app_role');
  admin_name text := current_setting('lefteria.footvers_admin_role');
  candidate text;
BEGIN
  IF NOT has_schema_privilege(app,'identity','USAGE') OR NOT has_function_privilege(
      app,'identity.assert_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE') THEN
    RAISE EXCEPTION 'footvers_missing_identity_grants';
  END IF;
  FOREACH candidate IN ARRAY ARRAY[app,admin_name] LOOP
    IF has_any_column_privilege(candidate,'identity.footvers_handoffs','SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(candidate,'identity.footvers_handoffs','DELETE,TRUNCATE,TRIGGER')
      OR has_function_privilege(candidate,'identity.footvers_player_fan(uuid,text,text)','EXECUTE')
      OR has_function_privilege(candidate,'identity.register_training_mobile_session(uuid,uuid,text,text,timestamptz)','EXECUTE')
    THEN RAISE EXCEPTION 'footvers_unexpected_authority'; END IF;
  END LOOP;
END $verify$;
COMMIT;
