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
-- Directory, access controls, agent jobs and catalog each verify live school
-- authority. Payment settings retain the separate Academy Super Admin gate.
REVOKE ALL ON TABLE hub.playerx_payment_settings,
  hub.playerx_offers, hub.playerx_offer_events, hub.playerx_requests, hub.playerx_notices,
  hub.playerx_members, hub.playerx_access_events, hub.playerx_agents, hub.playerx_agent_events,
  hub.playerx_reading_topics, hub.playerx_reading_events, hub.playerx_reading_progress, hub.playerx_reading_weeks, hub.playerx_studio, hub.playerx_studio_events, hub.playerx_studio_codes FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.authorize_playerx_staff(text,text),hub.assert_playerx_editor(text,text),
  hub.playerx_subject(text,text,text),
  hub.playerx_enrolled(),
  hub.playerx_bind_login(),
  hub.playerx_units(uuid),
  hub.approved_playerx_reading(text,text),
  hub.playerx_school_monday(),
  hub.playerx_studio_worker(uuid,integer,jsonb,text,text),
  hub.playerx_studio_valid(text,jsonb),
  hub.playerx_studio_signature(jsonb),
  hub.playerx_studio_questions(jsonb),
  hub.playerx_studio_fresh(hub.playerx_studio),
  hub.playerx_week_staff(text,uuid[]),
  hub.playerx_problem(jsonb),
  hub.playerx_normalize(text),
  hub.playerx_distinct_quiz(),
  hub.playerx_distinct_lesson(),
  hub.playerx_current_offer(),
  hub.playerx_reader(text,bytea,boolean),
  hub.playerx_learner_row(uuid),
  hub.read_playerx_progress(text,text),hub.admin_playerx_payments(text,integer,boolean),
  hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean),
  hub.search_playerx_learners(text,text,text,text,text,integer,integer),
  hub.read_playerx_learner(text,text,uuid),
  hub.change_playerx_access(text,text,uuid,text,text,bigint),
  hub.read_playerx_agents(text,text),
  hub.configure_playerx_agent(text,text,text,bigint,boolean,smallint,smallint,text),
  hub.run_playerx_agent(text,text,text,bigint,uuid),
  hub.read_admin_playerx_reading(text,text),
  hub.configure_playerx_reading(text,text,text,integer,bigint,boolean),
  hub.admin_playerx_studio(text,text,jsonb),
  hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb),
  hub.playerx_catalog(text,text,text,text,text,text,integer)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_playerx_progress(text,text),hub.admin_playerx_payments(text,integer,boolean),
  hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean),
  hub.search_playerx_learners(text,text,text,text,text,integer,integer),
  hub.read_playerx_learner(text,text,uuid),
  hub.change_playerx_access(text,text,uuid,text,text,bigint),
  hub.read_playerx_agents(text,text),
  hub.configure_playerx_agent(text,text,text,bigint,boolean,smallint,smallint,text),
  hub.run_playerx_agent(text,text,text,bigint,uuid),
  hub.read_admin_playerx_reading(text,text),
  hub.configure_playerx_reading(text,text,text,integer,bigint,boolean),
  hub.admin_playerx_studio(text,text,jsonb),
  hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb),
  hub.playerx_catalog(text,text,text,text,text,text,integer)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text) TO :"app_role";
DO $check$
DECLARE admin_role text:=current_setting('lefteria.playerx_admin');
        mobile_role text:=current_setting('lefteria.playerx_mobile');
BEGIN
  IF has_function_privilege(admin_role,'hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint)','EXECUTE') OR
     has_function_privilege(admin_role,'hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean)','EXECUTE') OR
     has_function_privilege(admin_role,'hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text)','EXECUTE') OR
     NOT has_function_privilege(mobile_role,'hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint)','EXECUTE') OR
     NOT has_function_privilege(mobile_role,'hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean)','EXECUTE') OR
     NOT has_function_privilege(mobile_role,'hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text)','EXECUTE') OR
     EXISTS(SELECT 1 FROM unnest(ARRAY['hub.read_playerx_progress(text,text)',
        'hub.search_playerx_learners(text,text,text,text,text,integer,integer)',
        'hub.read_playerx_learner(text,text,uuid)',
        'hub.change_playerx_access(text,text,uuid,text,text,bigint)',
        'hub.read_playerx_agents(text,text)',
        'hub.configure_playerx_agent(text,text,text,bigint,boolean,smallint,smallint,text)',
        'hub.run_playerx_agent(text,text,text,bigint,uuid)',
        'hub.read_admin_playerx_reading(text,text)',
        'hub.configure_playerx_reading(text,text,text,integer,bigint,boolean)',
        'hub.admin_playerx_studio(text,text,jsonb)',
        'hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb)',
        'hub.playerx_catalog(text,text,text,text,text,text,integer)',
        'hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean)',
        'hub.admin_playerx_payments(text,integer,boolean)']) f(name)
      WHERE NOT has_function_privilege(admin_role,f.name,'EXECUTE')
        OR has_function_privilege(mobile_role,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.authorize_playerx_staff(text,text)',
        'hub.assert_playerx_editor(text,text)',
        'hub.playerx_subject(text,text,text)',
        'hub.playerx_enrolled()',
        'hub.playerx_bind_login()',
        'hub.playerx_units(uuid)',
        'hub.playerx_current_offer()',
        'hub.approved_playerx_reading(text,text)',
        'hub.playerx_school_monday()',
        'hub.playerx_studio_worker(uuid,integer,jsonb,text,text)',
        'hub.playerx_studio_valid(text,jsonb)',
        'hub.playerx_studio_signature(jsonb)',
        'hub.playerx_studio_questions(jsonb)',
        'hub.playerx_studio_fresh(hub.playerx_studio)',
        'hub.playerx_week_staff(text,uuid[])',
        'hub.playerx_problem(jsonb)',
        'hub.playerx_normalize(text)',
        'hub.playerx_distinct_quiz()',
        'hub.playerx_distinct_lesson()',
        'hub.playerx_reader(text,bytea,boolean)',
        'hub.playerx_learner_row(uuid)']) f(name)
      WHERE has_function_privilege(admin_role,f.name,'EXECUTE') OR has_function_privilege(mobile_role,f.name,'EXECUTE'))
    THEN RAISE EXCEPTION 'playerx_admin_runtime_boundary'; END IF;
END $check$;
COMMIT;
