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

-- The app may submit a reason. The admin connection can only use the
-- operator-checked functions for revision moderation and unresolved cases.
REVOKE ALL ON TABLE footvers.footvers_post_reports, footvers.footvers_safety_cases,
  footvers.footvers_safety_decisions FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON SEQUENCE footvers.footvers_post_reports_report_no_seq FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION club.footvers_report_post(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text),
  club.footvers_report_queue(text,text,integer),
  club.footvers_safety_queue(text,text,integer),
  club.footvers_safety_inbox(text,text,text,uuid),
  club.footvers_safety_action(text,text,uuid,integer,text),
  club.footvers_report_dismiss(text,text,uuid,integer,uuid) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.footvers_report_post(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION club.footvers_report_queue(text,text,integer),
  club.footvers_safety_queue(text,text,integer),
  club.footvers_safety_inbox(text,text,text,uuid),
  club.footvers_safety_action(text,text,uuid,integer,text),
  club.footvers_report_dismiss(text,text,uuid,integer,uuid) TO :"admin_auth_role";
DO $verify$
DECLARE
  app text:=current_setting('lefteria.footvers_app_role');
  admin_name text:=current_setting('lefteria.footvers_admin_role');
  candidate text;
  relation regclass;
  definer oid;
  intake oid:='club.footvers_report_post(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text)'::regprocedure::oid;
  list_reports oid:='club.footvers_report_queue(text,text,integer)'::regprocedure::oid;
  dismiss oid:='club.footvers_report_dismiss(text,text,uuid,integer,uuid)'::regprocedure::oid;
  list_cases oid:='club.footvers_safety_queue(text,text,integer)'::regprocedure::oid;
  inbox oid:='club.footvers_safety_inbox(text,text,text,uuid)'::regprocedure::oid;
  decide oid:='club.footvers_safety_action(text,text,uuid,integer,text)'::regprocedure::oid;
BEGIN
  SELECT relowner INTO STRICT definer FROM pg_class
    WHERE oid='footvers.footvers_post_reports'::regclass AND relrowsecurity AND NOT relforcerowsecurity;
  FOREACH candidate IN ARRAY ARRAY[app,admin_name] LOOP
    IF NOT has_schema_privilege(candidate,'club','USAGE')
      OR has_sequence_privilege(candidate,'footvers.footvers_post_reports_report_no_seq','SELECT,UPDATE,USAGE')
      OR has_function_privilege(candidate,'club.footvers_operator(text,text)','EXECUTE')
      THEN RAISE EXCEPTION 'footvers_report_private_boundary'; END IF;
    FOREACH relation IN ARRAY ARRAY['footvers.footvers_post_reports'::regclass,
        'footvers.footvers_safety_cases'::regclass,'footvers.footvers_safety_decisions'::regclass] LOOP
      IF NOT EXISTS(SELECT 1 FROM pg_class WHERE oid=relation AND relowner=definer
          AND relrowsecurity AND NOT relforcerowsecurity)
        OR has_any_column_privilege(candidate,relation,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(candidate,relation,'DELETE,TRUNCATE,TRIGGER')
        THEN RAISE EXCEPTION 'footvers_report_private_table'; END IF;
    END LOOP;
    IF EXISTS(SELECT 1 FROM pg_proc p WHERE p.pronamespace='club'::regnamespace
      AND (starts_with(p.proname::text,'footvers_report_') OR starts_with(p.proname::text,'footvers_safety_')) AND (
        p.oid NOT IN (intake,list_reports,dismiss,list_cases,inbox,decide) OR NOT p.prosecdef OR p.proowner<>definer
        OR replace(coalesce(array_to_string(p.proconfig,','),''),' ','')<>'search_path=pg_catalog,pg_temp'
        OR has_function_privilege(candidate,p.oid,'EXECUTE') IS DISTINCT FROM
          ((candidate=app AND p.oid=intake) OR (candidate=admin_name AND p.oid IN (list_reports,dismiss,list_cases,inbox,decide)))))
      THEN RAISE EXCEPTION 'footvers_report_unexpected_function_access'; END IF;
  END LOOP;
END $verify$;
COMMIT;
