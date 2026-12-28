\set ON_ERROR_STOP on
\set ECHO none
-- For an existing installation, run after migrations using the already
-- provisioned web admin and mobile roles. No new login or schema grants.
BEGIN;
SELECT set_config('lefteria.playerx_admin', :'admin_auth_role', true),
       set_config('lefteria.playerx_mobile', :'app_role', true)
\gset
DO $guard$
DECLARE admin_role text:=current_setting('lefteria.playerx_admin');
        mobile_role text:=current_setting('lefteria.playerx_mobile');
BEGIN
  IF admin_role=mobile_role OR admin_role=current_user OR mobile_role=current_user
    OR current_database() IN ('postgres','template0','template1')
    OR (SELECT count(*) FROM pg_roles WHERE rolname IN (admin_role,mobile_role)
        AND rolcanlogin AND NOT (rolinherit OR rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls))<>2
    OR EXISTS (SELECT 1 FROM pg_auth_members m JOIN pg_roles r ON r.oid IN (m.member,m.roleid)
        WHERE r.rolname IN (admin_role,mobile_role))
    OR NOT has_function_privilege(admin_role,'hub.read_admin_editorial(text,text)','EXECUTE')
    OR NOT has_function_privilege(admin_role,'hub.admin_training_school_settings_history(text,text,text,integer)','EXECUTE')
    OR NOT has_column_privilege(mobile_role,'identity.mobile_identities','id','SELECT')
    OR has_column_privilege(mobile_role,'identity.admin_accounts','password_hash','SELECT')
    OR has_column_privilege(admin_role,'identity.mobile_identities','id','SELECT')
    OR has_function_privilege(mobile_role,'hub.read_admin_editorial(text,text)','EXECUTE')
    THEN RAISE EXCEPTION 'playerx_requires_existing_separate_roles'; END IF;
END $guard$;
-- PlayerX progress is aggregate only. The separate payment function requires
-- a current Academy Super Admin even on the web administrator connection.
REVOKE ALL ON TABLE hub.playerx_payment_settings FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.authorize_playerx_staff(text,text),hub.assert_playerx_editor(text,text),
  hub.read_playerx_progress(text,text),hub.admin_playerx_payments(text,integer,boolean)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_playerx_progress(text,text),hub.admin_playerx_payments(text,integer,boolean)
  TO :"admin_auth_role";
DO $check$
DECLARE admin_role text:=current_setting('lefteria.playerx_admin');
        mobile_role text:=current_setting('lefteria.playerx_mobile');
BEGIN
  IF EXISTS(SELECT 1 FROM unnest(ARRAY['hub.read_playerx_progress(text,text)',
        'hub.admin_playerx_payments(text,integer,boolean)']) f(name)
      WHERE NOT has_function_privilege(admin_role,f.name,'EXECUTE')
        OR has_function_privilege(mobile_role,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.authorize_playerx_staff(text,text)',
        'hub.assert_playerx_editor(text,text)']) f(name)
      WHERE has_function_privilege(admin_role,f.name,'EXECUTE') OR has_function_privilege(mobile_role,f.name,'EXECUTE'))
    THEN RAISE EXCEPTION 'playerx_admin_runtime_boundary'; END IF;
END $check$;
COMMIT;
