\set ON_ERROR_STOP on
\set ECHO none

-- Connect as the runtime role to a disposable test database. All probe writes
-- are rolled back; this does not delete application rows or tables.
BEGIN;
DO $checks$
DECLARE
  denied boolean;
  private_table text;
  private_table_id oid;
  media_schema oid;
  media_assets oid;
  media_objects oid;
  media_usage oid;
  probe_id uuid := gen_random_uuid();
  training_probe_challenge uuid := gen_random_uuid();
  training_probe_sid uuid := gen_random_uuid();
  training_probe_exp timestamptz := date_trunc('second',clock_timestamp())+interval '1 hour';
  probe_phone text := '999' || lpad(trunc(random() * 10000000000)::bigint::text, 10, '0');
BEGIN
  SELECT n.oid INTO media_schema FROM pg_namespace n WHERE n.nspname='media';
  IF media_schema IS NOT NULL THEN
    SELECT c.oid INTO media_assets FROM pg_class c
      WHERE c.relnamespace=media_schema AND c.relname='assets';
    SELECT c.oid INTO media_objects FROM pg_class c
      WHERE c.relnamespace=media_schema AND c.relname='asset_objects';
    SELECT c.oid INTO media_usage FROM pg_class c
      WHERE c.relnamespace=media_schema AND c.relname='organization_usage';
  END IF;
  IF media_schema IS NULL OR media_assets IS NULL OR media_objects IS NULL OR media_usage IS NULL
    OR NOT (SELECT relrowsecurity FROM pg_class WHERE oid=media_assets)
    OR NOT (SELECT relrowsecurity FROM pg_class WHERE oid=media_objects)
    OR NOT (SELECT relrowsecurity FROM pg_class WHERE oid=media_usage)
    OR NOT has_schema_privilege(current_user,media_schema,'USAGE')
    OR has_schema_privilege(current_user,media_schema,'CREATE')
    OR has_table_privilege(current_user,media_assets,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(current_user,media_objects,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,media_assets,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,media_objects,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,media_usage,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,media_usage,'SELECT,INSERT,UPDATE,REFERENCES')
    OR EXISTS(SELECT 1 FROM pg_proc p WHERE p.pronamespace=media_schema
      AND has_function_privilege(current_user,p.oid,'EXECUTE') <>
          (p.oid IN ('media.read_public_asset(uuid,text)'::regprocedure,'media.read_published_news_asset(uuid,text)'::regprocedure,'media.read_published_sponsorship_asset(uuid,text)'::regprocedure,'media.read_published_club_image_asset(uuid,text)'::regprocedure,'media.read_published_shop_product_asset(uuid,text)'::regprocedure,'media.read_published_shop_product_images(text)'::regprocedure)))
  THEN RAISE EXCEPTION 'media_registry_mobile_runtime_boundary'; END IF;

  FOREACH private_table IN ARRAY ARRAY['identity.admin_sms_enrollments',
    'identity.admin_sms_preferences',
    'identity.admin_sms_challenges',
    'identity.admin_sms_session_evidence',
    'identity.admin_sms_operator_events',
    'identity.admin_sms_operator_reviews'] LOOP
    IF has_table_privilege(current_user,private_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,private_table,'SELECT,INSERT,UPDATE,REFERENCES')
    THEN RAISE EXCEPTION 'Mobile role can access administrator SMS storage'; END IF;
  END LOOP;
  IF has_function_privilege(current_user,'identity.require_admin_sms_operator()','EXECUTE')
    OR has_function_privilege(current_user,'identity.operator_admin_sms_status(uuid)','EXECUTE')
    OR has_function_privilege(current_user,'identity.operator_change_admin_sms_enrollment(uuid,text,uuid,boolean,text,text,uuid,uuid,uuid,boolean)','EXECUTE')
  THEN RAISE EXCEPTION 'Mobile role can execute SMS operator functions'; END IF;

  -- The dashboard uses the web-admin connection. The mobile connection
  -- must have neither schema access nor even a dormant grant on its readers.
  IF has_schema_privilege(current_user,'pos_cashier','USAGE,CREATE')
    OR EXISTS (
      SELECT 1 FROM pg_proc p WHERE p.pronamespace='pos_cashier'::regnamespace
        AND p.proname IN ('read_admin_pos_sites','read_admin_pos_site_sales')
        AND has_function_privilege(current_user,p.oid,'EXECUTE')
    )
  THEN RAISE EXCEPTION 'Mobile role can access the admin POS inbox'; END IF;

  IF NOT has_function_privilege(current_user,'club.read_mobile_chat_messages(uuid,text,text,timestamptz,text,text,integer,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.send_mobile_chat_message(uuid,text,text,timestamptz,text,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.mutate_mobile_chat_message(uuid,text,text,timestamptz,text,text,uuid,bigint,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.set_mobile_chat_reaction(uuid,text,text,timestamptz,text,text,uuid,text,boolean,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.ack_mobile_chat_read(uuid,text,text,timestamptz,text,text,uuid,bigint,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.read_mobile_chat_readers(uuid,text,text,timestamptz,text,text,uuid,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.read_mobile_player_team(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.mobile_announcement_audience_allowed(text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.mobile_chat_channel_allowed(text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.direct_mobile_own_player(uuid,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.mobile_own_player_teams(uuid,text)','EXECUTE')
    THEN RAISE EXCEPTION 'Player communications execution boundary is unsafe'; END IF;
  IF has_column_privilege(current_user,'club.players','primary_academy_group_id','SELECT')
    OR NOT has_function_privilege(current_user,'club.mobile_management_roster_scope(uuid,text,timestamptz)','EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted management roster permission'; END IF;
  PERFORM count(*) FROM club.mobile_management_roster_scope(gen_random_uuid(),'35799000000',clock_timestamp()+interval '1 minute');
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = current_user
             AND (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls)) THEN
    RAISE EXCEPTION 'Permission checks must use an unprivileged runtime role';
  END IF;
  IF has_database_privilege(current_user, current_database(), 'CREATE')
      OR has_database_privilege(current_user, current_database(), 'TEMP')
      OR has_schema_privilege(current_user, 'public', 'CREATE')
      OR has_schema_privilege(current_user, 'identity', 'CREATE') THEN
    RAISE EXCEPTION 'Runtime role unexpectedly has DDL privileges';
  END IF;
  -- Training Hub P1a is intentionally inaccessible until live-session
  -- authorization and reviewed enrollment policy are implemented.
  FOREACH private_table IN ARRAY ARRAY['hub.training_learners','hub.training_enrollments','hub.training_age_policies','hub.training_age_policy_bands','hub.training_fan_age_reviews','hub.training_fan_review_events','hub.training_legacy_reviews','hub.training_legacy_links','hub.training_review_release','hub.training_age_policy_events','hub.training_lesson_band_events','hub.training_unit_versions','hub.training_learner_units','hub.training_unit_lesson_completions','hub.training_unit_assessments','hub.training_delivery_release','hub.training_lesson_ready_notices','hub.training_quiz_notice_queue','hub.training_quiz_reminder_preferences','hub.training_quiz_reminders','hub.training_fan_auto_release','hub.training_passing_scenario_versions','hub.training_passing_scenario_decisions','hub.training_passing_unit_mappings','hub.training_passing_runs','hub.training_passing_results'] LOOP
    IF NOT row_security_active(private_table)
       OR has_table_privilege(current_user,private_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
       OR has_any_column_privilege(current_user,private_table,'SELECT,INSERT,UPDATE,REFERENCES')
    THEN RAISE EXCEPTION 'training_hub_private_storage_exposed: %',private_table;
    END IF;
  END LOOP;
  IF NOT row_security_active('hub.training_academy_lesson_starts')
    OR has_table_privilege(current_user,'hub.training_academy_lesson_starts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_academy_lesson_starts','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_column_privilege(current_user,'hub.training_delivery_release','academy_lesson_start_enabled','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.start_training_academy_lesson(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_academy_lesson_start(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted Academy lesson start permissions'; END IF;
  IF has_column_privilege(current_user,'hub.training_delivery_release','academy_exact_reminders_enabled','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,REFERENCES')
    OR EXISTS (SELECT 1 FROM (VALUES
      ('hub.mobile_training_academy_lesson_reminders_exact(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,boolean)'),
      ('hub.mobile_training_academy_reminder_preference(uuid,bigint,uuid,text,text,timestamptz,text)')) AS f(signature)
      WHERE NOT has_function_privilege(current_user,f.signature,'EXECUTE')
        OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
          pg_catalog.aclexplode(coalesce(p.proacl,pg_catalog.acldefault('f',p.proowner))) acl
          WHERE p.oid=f.signature::regprocedure AND acl.grantee=0 AND acl.privilege_type='EXECUTE'))
    THEN RAISE EXCEPTION 'Invalid restricted Academy exact reminder permissions'; END IF;
  IF NOT has_function_privilege(current_user,'hub.mobile_training_academy_lesson_state(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_catalog.pg_proc p
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl,pg_catalog.acldefault('f',p.proowner))) a
      WHERE p.oid='hub.mobile_training_academy_lesson_state(uuid,bigint,uuid,text,text,timestamptz)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted Academy lesson state permissions'; END IF;
  IF NOT has_function_privilege(current_user,'hub.mobile_training_academy_lesson_continue_read(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_catalog.pg_proc p
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl,pg_catalog.acldefault('f',p.proowner))) a
      WHERE p.oid='hub.mobile_training_academy_lesson_continue_read(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted Academy lesson continuation permissions'; END IF;
  IF NOT has_function_privilege(current_user,'hub.mobile_training_academy_lesson_continue_read_v2(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_unit_versions','SELECT')
    OR has_any_column_privilege(current_user,'hub.training_unit_versions','SELECT')
    OR EXISTS (SELECT 1 FROM pg_catalog.pg_proc p
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl,pg_catalog.acldefault('f',p.proowner))) a
      WHERE p.oid='hub.mobile_training_academy_lesson_continue_read_v2(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted Academy continuation locale permissions'; END IF;
  IF NOT has_function_privilege(current_user,'hub.mobile_training_academy_lesson_continue_state(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_catalog.pg_proc p
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl,pg_catalog.acldefault('f',p.proowner))) a
      WHERE p.oid='hub.mobile_training_academy_lesson_continue_state(uuid,bigint,uuid,text,text,timestamptz)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted Academy lesson continuation state permissions'; END IF;
  IF NOT row_security_active('hub.training_academy_lesson_finish_receipts')
    OR has_table_privilege(current_user,'hub.training_academy_lesson_finish_receipts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_academy_lesson_finish_receipts','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_column_privilege(current_user,'hub.training_delivery_release','academy_lesson_continuation_finish_enabled','SELECT,INSERT,UPDATE,REFERENCES')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_academy_lesson_continue_finish(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR EXISTS (SELECT 1 FROM (VALUES
      ('hub.read_training_academy_lesson_continuation_private(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)'),
      ('hub.finish_training_academy_lesson_continuation(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)'),
      ('hub.training_academy_dob_key(text)'),('hub.lock_training_academy_dob_read(text)'),
      ('hub.lock_training_academy_dob_insert()')) AS private_function(signature)
      WHERE has_function_privilege(current_user,private_function.signature,'EXECUTE'))
    OR EXISTS (SELECT 1 FROM pg_catalog.pg_proc p
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl,pg_catalog.acldefault('f',p.proowner))) a
      WHERE p.oid='hub.mobile_training_academy_lesson_continue_finish(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted Academy lesson finish permissions'; END IF;
  IF NOT has_function_privilege(current_user,'hub.mobile_training_academy_adult_pathway(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.assert_training_academy_adult(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_catalog.pg_proc p
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl,pg_catalog.acldefault('f',p.proowner))) a
      WHERE p.oid='hub.mobile_training_academy_adult_pathway(uuid,bigint,uuid,text,text,timestamptz)'::regprocedure
        AND a.privilege_type='EXECUTE'
        AND a.grantee NOT IN (p.proowner,(SELECT oid FROM pg_catalog.pg_roles WHERE rolname=current_user)))
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['hub.training_academy_adult_learner_release',
      'hub.training_academy_adult_publication_events','hub.training_academy_adult_lesson_approvals',
      'hub.training_academy_adult_lesson_revisions']) t(name)
      WHERE NOT row_security_active(t.name::regclass)
        OR has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'Invalid restricted Academy adult pathway permissions'; END IF;
  IF NOT row_security_active('club.family_coach_reports')
    OR has_table_privilege(current_user,'club.family_coach_reports','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'club.family_coach_reports','SELECT,INSERT,UPDATE,REFERENCES')
    OR NOT row_security_active('club.development_goal_family_shares')
    OR has_table_privilege(current_user,'club.development_goal_family_shares','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'club.development_goal_family_shares','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'club.read_admin_goal_family_shares(text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.set_admin_goal_family_share(text,text,text,uuid,uuid,integer,integer,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.read_mobile_athletic_goals(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
      WHERE p.oid='club.read_mobile_athletic_goals(uuid,bigint,uuid,text,text,timestamptz,text)'::regprocedure
        AND acl.grantee=0 AND acl.privilege_type='EXECUTE')
    OR NOT has_function_privilege(current_user,'club.read_mobile_family_child_progress(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.publish_mobile_family_coach_report(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,text)','EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted family coach report permissions'; END IF;
  IF has_table_privilege(current_user,'club.family_team_conversation_links','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_function_privilege(current_user,'club.family_team_parent_choices(uuid,text,text,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.mobile_family_team_parent_message(uuid,bigint,uuid,text,text,timestamptz,text,text,text,text,text)','EXECUTE')
    THEN RAISE EXCEPTION 'Invalid family team messaging permissions'; END IF;
  IF has_function_privilege(current_user,'club.direct_mobile_family_child(uuid,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.mobile_family_child_teams(uuid,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.read_mobile_family_team(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted team directory permissions'; END IF;
  IF has_function_privilege(current_user,
       'hub.resolve_training_learner_candidate(uuid,text,text,timestamptz,text)','EXECUTE')
    THEN RAISE EXCEPTION 'training_hub_candidate_authority_exposed';
  END IF;
  IF EXISTS(SELECT 1 FROM unnest(ARRAY['identity.playerx_handoffs','identity.playerx_sessions','hub.playerx_payment_settings',
        'hub.playerx_offers', 'hub.playerx_offer_events', 'hub.playerx_requests', 'hub.playerx_notices',
        'hub.playerx_members',
        'hub.playerx_access_events',
        'hub.playerx_agents',
        'hub.playerx_reading_topics',
        'hub.playerx_reading_events',
        'hub.playerx_reading_progress',
        'hub.playerx_studio',
        'hub.playerx_studio_events',
        'hub.playerx_studio_codes',
        'hub.playerx_reading_weeks',
        'hub.playerx_agent_events']) AS r(name)
    WHERE NOT row_security_active(r.name)
      OR has_table_privilege(current_user,r.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,r.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    OR has_function_privilege(current_user,'identity.playerx_own_player(uuid,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_playerx_payments(text,integer,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.approve_playerx_handoff(uuid,bigint,uuid,text,timestamptz,text,text,bytea,bytea,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.redeem_playerx_handoff(text,text,bytea,bytea,text,bytea)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.register_playerx_fan(uuid,uuid,text,timestamptz,text,bytea)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.resolve_playerx_session(text,bytea)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.revoke_playerx_session(text,bytea)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.search_playerx_learners(text,text,text,text,text,integer,integer)',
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
      WHERE has_function_privilege(current_user,f.name,'EXECUTE'))
    OR NOT has_function_privilege(current_user,'hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.playerx_school_code(text,bytea)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.playerx_checkout_enabled()','EXECUTE')
    THEN RAISE EXCEPTION 'Invalid restricted PlayerX permissions'; END IF;
  IF NOT row_security_active('identity.training_mobile_sessions')
    OR has_table_privilege(current_user,'identity.training_mobile_sessions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'identity.training_mobile_sessions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'identity.register_training_mobile_session(uuid,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.register_training_otp_session(uuid,bytea,uuid,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.assert_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.rotate_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz,uuid,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'identity.revoke_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.resolve_training_session_candidate(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.resolve_training_academy_scopes(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.resolve_training_academy_classification(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.inspect_training_academy_legacy(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.start_training_academy_enrollment(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.resolve_training_fan_classification(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.start_training_fan_enrollment(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_legacy_snapshot(uuid,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_review_training_legacy(text,uuid,text,text,text,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.reconcile_training_legacy(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_select_training_learner(text,text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.current_training_lesson_bands(integer,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.valid_training_passing_definition(jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_passing_policy_available(integer,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_review_training_passing_scenario(text,text,uuid,integer,integer,text,text,text,text,text,jsonb,text,uuid,uuid,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.current_training_passing_scenario(uuid,integer,text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_map_training_passing_unit(text,uuid,uuid,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.record_training_passing_result(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid,uuid,text,text,integer,integer,integer,integer,integer,integer,integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_training_passing_verifier_authority(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_training_passing_history(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_training_passing_material(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_material_push_eligible(uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_fan_material_push_eligible(uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_material_push_target(text,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.enqueue_training_material_push(text,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.recheck_training_material_push(uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.scan_training_material_push(integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.claim_training_material_push(integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.finish_training_material_push(uuid,uuid,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.recheck_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.may_dispatch_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_material_push_quiet_open(text,integer,integer,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_material_push_timezone_valid(text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_material_push_policy_open(uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_material_push_scan_state','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_material_push_scan_state','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_material_push_queue','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_material_push_queue','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_fan_material_push_devices','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_fan_material_push_devices','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_material_push_preferences','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_material_push_preferences','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_material_acknowledgments','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_material_acknowledgments','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.read_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.authorize_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_educational_achievement_evidence(uuid,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.capture_training_unit_origin()','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_admin_scoped_training_progress(text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_admin_player_training_progress(text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_staff_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_staff_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_educational_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_educational_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_educational_celebration_receipts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_educational_celebration_receipts','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.authorize_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_schedule_revocations','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_schedule_revocations','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.run_training_cohort_schedule()','EXECUTE')
    OR has_function_privilege(current_user,'hub.expire_training_cohort_demand()','EXECUTE')
    OR has_function_privilege(current_user,'hub.queue_training_cohort_brief_internal(uuid,text,text,text,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_schedule_approvals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_schedule_approvals','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_cohort_schedule_runs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_schedule_runs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_cohort_release_current()','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.record_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_queue_training_cohort_brief(text,text,text,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_demand_signals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_demand_signals','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_cohort_demand_briefs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_demand_briefs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_passing_focus_v1(integer,integer)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_passing_history(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_passing_material(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_passing_game(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_quiz_fingerprint(uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.current_training_unit_version(integer,text,text,text,integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_review_training_unit(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_fan_legacy_start(uuid,uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_fan_legacy_cutovers','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_fan_legacy_cutovers','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_academy_legacy_start(uuid,uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_academy_legacy_cutovers','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_academy_legacy_cutovers','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_fan_auto_release_gate()','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_auto_fan_authority(uuid,integer,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_academy_auto_release_gate()','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_auto_academy_authority(text,integer,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_academy_auto_legacy_clear(uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.process_due_training_academy_auto_release(integer)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.process_due_training_fan_auto_release(integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_quiz_notice_gate()','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_queue_quiz_notice()','EXECUTE')
    OR has_function_privilege(current_user,'hub.prepare_training_quiz_notices(text,integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.prepare_training_academy_youth_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.process_due_training_academy_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.process_due_training_fan_quiz_notices(integer)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_proc p
      CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_project_lesson_ready(jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_record_lesson_ready()','EXECUTE')
    OR has_function_privilege(current_user,'hub.recover_training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.release_training_reclassified_unit(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_unit_assessment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.advance_training_unit(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.read_training_workspace(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_delivery_with_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.read_training_enrollment(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.start_training_enrollment(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
  THEN RAISE EXCEPTION 'training_session_private_authority_exposed'; END IF;
  IF NOT row_security_active('identity.mobile_identities') THEN
    RAISE EXCEPTION 'Mobile identity RLS is not active for the runtime role';
  END IF;
  -- Runtime may ask for a boolean migration compatibility proof but must
  -- never inspect, forge or enumerate the EF history or private schema.
  IF NOT has_function_privilege(current_user,
       'identity.runtime_schema_ready(text,integer)','EXECUTE')
     OR has_table_privilege(current_user,
       'public."__EFMigrationsHistory"','SELECT')
     OR identity.runtime_schema_ready('20991231235959_NotInstalled',9999)
  THEN
    RAISE EXCEPTION 'Runtime readiness proof exceeds least-privilege boundary';
  END IF;
  IF has_column_privilege(current_user,'identity.admin_accounts','password_hash','SELECT') THEN
    RAISE EXCEPTION 'Mobile API runtime can read imported credentials';
  END IF;
  IF has_table_privilege(current_user,'identity.admin_sessions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
      OR has_table_privilege(current_user,'identity.admin_auth_rate_buckets','SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
      OR has_table_privilege(current_user,'public_content.documents','INSERT,UPDATE,DELETE,TRUNCATE')
      OR has_table_privilege(current_user,'public_content.import_state','INSERT,UPDATE,DELETE,TRUNCATE') THEN
    RAISE EXCEPTION 'Mobile/content runtime has credential-session or public-content write privileges';
  END IF;
  IF NOT has_function_privilege(current_user,'public_content.read_native_match_fixtures(text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.read_public_first_team_live_match()','EXECUTE')
    OR has_function_privilege(current_user,'club.write_admin_match_publication(text,text,uuid,integer,text,integer,integer,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'club.read_admin_first_team_live_match(text,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'club.write_admin_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'club.write_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'club.read_first_team_live_match()','EXECUTE')
    OR has_function_privilege(current_user,'club.is_unique_published_live_first_team(text)','EXECUTE')
    OR has_any_column_privilege(current_user,'club.first_team_live_match_current','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'club.first_team_live_match_revisions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'club.match_fixture_visible(club.football_match_drafts)','EXECUTE')
    OR has_any_column_privilege(current_user,'club.football_match_publications','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'club.football_match_publication_revisions','SELECT,INSERT,UPDATE,REFERENCES')
  THEN RAISE EXCEPTION 'native_match_runtime_boundary_failed'; END IF;
  IF NOT has_function_privilege(current_user,'club.os_native_match_primary_member(text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.native_match_management_allowed(uuid,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.sync_native_match_calendar(uuid)','EXECUTE')
    OR has_function_privilege(current_user,'club.backfill_native_match_calendar()','EXECUTE')
    OR has_function_privilege(current_user,'club.sync_native_match_calendar_on_publication()','EXECUTE')
  THEN RAISE EXCEPTION 'native_match_calendar_runtime_boundary_failed'; END IF;
  PERFORM public_content.read_native_match_fixtures('lefteria_fc');
  PERFORM kind,organization_id,id,data_json FROM public_content.documents LIMIT 0;
  PERFORM kind,organization_id,id,data_json FROM public_content.edits LIMIT 0;
  IF has_any_column_privilege(current_user,'public_content.website_pages','SELECT,INSERT,UPDATE,REFERENCES')
     OR has_table_privilege(current_user,'public_content.website_pages','DELETE,TRUNCATE,TRIGGER')
     OR NOT has_function_privilege(current_user,'public_content.read_published_website_pages(text,text)','EXECUTE')
  THEN RAISE EXCEPTION 'Website drafts must remain private; only approved page projection is public'; END IF;
  IF has_any_column_privilege(current_user,'public_content.news_drafts',
        'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(current_user,'public_content.news_drafts',
        'DELETE,TRUNCATE,TRIGGER') THEN
    RAISE EXCEPTION 'Public/mobile runtime must never read or write unpublished news drafts';
  END IF;
  IF has_column_privilege(current_user,'public_content.edits','version','SELECT')
      OR has_any_column_privilege(current_user,'public_content.edits','INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(current_user,'public_content.edits','DELETE,TRUNCATE,TRIGGER')
      OR has_function_privilege(current_user,'identity.lock_admin_club_authority(text,text)','EXECUTE') THEN
    RAISE EXCEPTION 'Public runtime exceeds safe club payload read boundary';
  END IF;
  -- Canonical Academy names and public manager profiles are projected
  -- through a fixed definer; no direct private-table or roster name access.
  IF NOT has_function_privilege(current_user,
       'club.read_public_academy_group_directory()','EXECUTE')
     OR has_column_privilege(current_user,'club.academy_groups','name','SELECT')
     OR has_any_column_privilege(current_user,'club.academy_group_profiles',
       'SELECT,INSERT,UPDATE,REFERENCES')
     OR has_table_privilege(current_user,'club.academy_group_profiles',
       'DELETE,TRUNCATE,TRIGGER') THEN
    RAISE EXCEPTION 'Public Academy directory runtime privileges exceed allowlist';
  END IF;
  IF club.read_public_academy_group_directory() IS NOT NULL AND
     jsonb_typeof(club.read_public_academy_group_directory()) <> 'array' THEN
    RAISE EXCEPTION 'Academy directory did not return a bounded public array';
  END IF;
  IF has_function_privilege(current_user,
        'club.read_admin_academy_group_publicity(text,text)','EXECUTE')
      OR has_function_privilege(current_user,
        'club.set_admin_academy_group_publicity(text,text,bigint,boolean)','EXECUTE') THEN
    RAISE EXCEPTION 'Public/mobile runtime can access manager Academy publication controls';
  END IF;
  -- The only authorized trial settings permission is the fixed,
  -- source-backed, closed-only function; never the private settings table.
  IF NOT has_function_privilege(current_user,
       'club.read_first_team_trial_display()','EXECUTE')
     OR has_table_privilege(current_user,'club.first_team_trial_settings',
       'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') THEN
    RAISE EXCEPTION 'Runtime first-team trials reader exceeds public display boundary';
  END IF;
  IF EXISTS (SELECT 1 FROM club.read_first_team_trial_display() WHERE is_open) THEN
    RAISE EXCEPTION 'Unverified trial registration unexpectedly opened';
  END IF;
  PERFORM legacy_subject,identity_id FROM identity.imported_mobile_subjects LIMIT 1;
  PERFORM id,time_zone,is_complete FROM club.calendar_import_state LIMIT 1;
  PERFORM id,organization_id FROM club.teams LIMIT 1;
  PERFORM id,organization_id FROM club.academy_groups LIMIT 1;
  IF has_column_privilege(current_user,'club.calendar_import_state','manifest_bytes','SELECT')
      OR has_table_privilege(current_user,'club.calendar_items','INSERT,UPDATE,DELETE,TRUNCATE')
      OR has_table_privilege(current_user,'club.calendar_item_scopes','INSERT,UPDATE,DELETE,TRUNCATE')
      OR has_table_privilege(current_user,'club.calendar_item_guests','INSERT,UPDATE,DELETE,TRUNCATE')
      OR has_table_privilege(current_user,'club.calendar_responses','DELETE,TRUNCATE')
      OR NOT row_security_active('club.calendar_responses') THEN
    RAISE EXCEPTION 'Runtime calendar import/canonical/response privileges exceed their boundary';
  END IF;
  IF has_table_privilege(current_user,'identity.imported_mobile_subjects','INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') THEN
    RAISE EXCEPTION 'Runtime can mutate imported mobile subject projection';
  END IF;
  IF NOT has_column_privilege(current_user,'club.players','name','SELECT')
      OR NOT has_column_privilege(current_user,'club.players','is_active','SELECT')
      OR NOT has_column_privilege(current_user,'club.players','has_explicit_picker_fields','SELECT')
      OR NOT has_column_privilege(current_user,'club.players','team_id','SELECT')
      OR has_table_privilege(current_user,'club.players','INSERT')
      OR has_table_privilege(current_user,'club.players','UPDATE')
      OR has_table_privilege(current_user,'club.players','DELETE')
      OR has_table_privilege(current_user,'club.players','TRUNCATE')
      OR has_schema_privilege(current_user,'migration','USAGE') THEN
    RAISE EXCEPTION 'Runtime roster/import privileges exceed the canonical auth boundary';
  END IF;
  denied := false;
  BEGIN
    PERFORM 1 FROM migration.roster_source_documents LIMIT 1;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can read owner-only source archives'; END IF;
  FOREACH private_table IN ARRAY ARRAY['migration.staff_relationship_import_state','migration.staff_source_documents','migration.contact_provenance',
    'migration.account_import_state','migration.account_source_documents','migration.account_import_issues','migration.legacy_account_mappings','migration.imported_admin_grants',
    'migration.calendar_source_documents','migration.calendar_import_issues',
    'migration.public_content_import_evidence','migration.public_content_source_documents']
  LOOP
    -- Resolve through the catalog: the runtime deliberately lacks migration
    -- schema USAGE, so resolving its qualified name as regclass is denied.
    SELECT c.oid INTO STRICT private_table_id
      FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
      WHERE n.nspname = split_part(private_table, '.', 1)
        AND c.relname = split_part(private_table, '.', 2);
    IF has_table_privilege(current_user, private_table_id, 'SELECT') OR has_table_privilege(current_user, private_table_id, 'INSERT')
        OR has_table_privilege(current_user, private_table_id, 'UPDATE') OR has_table_privilege(current_user, private_table_id, 'DELETE')
        OR has_table_privilege(current_user, private_table_id, 'TRUNCATE') THEN
      RAISE EXCEPTION 'Runtime has access to an owner-only staff relationship table';
    END IF;
    denied := false;
    BEGIN
      EXECUTE format('SELECT 1 FROM %s LIMIT 1', private_table);
    EXCEPTION WHEN insufficient_privilege THEN denied := true;
    END;
    IF NOT denied THEN RAISE EXCEPTION 'Runtime can read an owner-only staff relationship table'; END IF;
  END LOOP;
  FOREACH private_table IN ARRAY ARRAY['club.teams','club.academy_groups','club.staff','club.academy_staff_private_profiles','club.staff_teams','club.staff_academy_groups','club.academy_group_coaches',
    'identity.canonical_contact_bindings','identity.fan_registration_evidence']
  LOOP
    denied := false;
    BEGIN
      EXECUTE format('SELECT * FROM %s LIMIT 1', private_table);
    EXCEPTION WHEN insufficient_privilege THEN denied := true;
    END;
    IF NOT denied THEN RAISE EXCEPTION 'Runtime exceeded the allowlisted canonical projection'; END IF;
  END LOOP;
  FOREACH private_table IN ARRAY ARRAY['identity.mobile_record_links','identity.admin_staff_links','identity.canonical_contact_bindings',
    'identity.fan_registration_evidence','club.staff','club.academy_staff_private_profiles','club.staff_teams','club.staff_academy_groups','club.academy_group_coaches','club.player_academy_groups']
  LOOP
    denied := false;
    BEGIN
      EXECUTE format('DELETE FROM %s WHERE false', private_table);
    EXCEPTION WHEN insufficient_privilege THEN denied := true;
    END;
    IF NOT denied THEN RAISE EXCEPTION 'Runtime can mutate canonical relationships or evidence'; END IF;
  END LOOP;
  INSERT INTO identity.mobile_identities
    (id, normalized_phone, role, display_name, is_active, platform, created_at)
    VALUES (probe_id, probe_phone, 'fan', 'Permission probe', true, 'Test', now());
  UPDATE identity.mobile_identities SET last_login = now(), platform = 'Web/PWA' WHERE id = probe_id;
  -- Actual runtime role: consumed OTP wrapper succeeds once, and the
  -- same proof cannot register a second device session.
  BEGIN
    PERFORM identity.register_training_otp_session(gen_random_uuid(),decode(repeat('ab',32),'hex'),
      gen_random_uuid(),probe_id,probe_phone,'fan',date_trunc('second',clock_timestamp())+interval '1 hour');
    RAISE EXCEPTION 'training_unknown_otp_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO identity.otp_challenges(id,normalized_phone,code_digest,created_at,expires_at,verification_calls,is_consumed)
  VALUES(training_probe_challenge,probe_phone,decode(repeat('ab',32),'hex'),
    transaction_timestamp(),transaction_timestamp()+interval '5 minutes',0,false);
  BEGIN
    PERFORM identity.register_training_otp_session(training_probe_challenge,decode(repeat('ab',32),'hex'),
      training_probe_sid,probe_id,probe_phone,'fan',training_probe_exp);
    RAISE EXCEPTION 'training_unconsumed_otp_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.otp_challenges SET is_consumed=true,verification_calls=1 WHERE id=training_probe_challenge;
  BEGIN
    PERFORM identity.register_training_otp_session(training_probe_challenge,decode(repeat('cd',32),'hex'),
      training_probe_sid,probe_id,probe_phone,'fan',training_probe_exp);
    RAISE EXCEPTION 'training_wrong_otp_digest_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF identity.register_training_otp_session(training_probe_challenge,decode(repeat('ab',32),'hex'),
    training_probe_sid,probe_id,probe_phone,'fan',training_probe_exp)<>1
    THEN RAISE EXCEPTION 'training_otp_generation_wrong'; END IF;
  PERFORM identity.assert_training_mobile_session(training_probe_sid,1,probe_id,probe_phone,'fan',training_probe_exp);
  BEGIN
    PERFORM hub.read_training_enrollment(training_probe_sid,1,probe_id,probe_phone,'fan',training_probe_exp);
    RAISE EXCEPTION 'training_runtime_unpaid_status_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.start_training_enrollment(training_probe_sid,1,probe_id,probe_phone,'fan',training_probe_exp);
    RAISE EXCEPTION 'training_runtime_unpaid_start_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.register_training_otp_session(training_probe_challenge,decode(repeat('ab',32),'hex'),
      gen_random_uuid(),probe_id,probe_phone,'fan',training_probe_exp);
    RAISE EXCEPTION 'training_consumed_otp_replayed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM identity.revoke_training_mobile_session(training_probe_sid,1,probe_id,probe_phone,'fan',training_probe_exp);
  PERFORM identity.revoke_training_mobile_session(training_probe_sid,1,probe_id,probe_phone,'fan',training_probe_exp);
  BEGIN
    PERFORM identity.assert_training_mobile_session(training_probe_sid,1,probe_id,probe_phone,'fan',training_probe_exp);
    RAISE EXCEPTION 'training_runtime_logout_not_revoked';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  INSERT INTO identity.mobile_avatars (identity_id, file_name, jpeg_bytes, width, height, updated_at)
    VALUES (probe_id, replace(gen_random_uuid()::text,'-','') || '_' || repeat('a',64) || '.jpg', decode('ffd8ffd9','hex'), 1, 1, now());
  UPDATE identity.mobile_avatars SET width = 1, height = 1 WHERE identity_id = probe_id;
  UPDATE identity.admin_accounts SET active_organization_id = active_organization_id WHERE false;
  INSERT INTO audit.security_events (id, occurred_at, action, outcome)
    VALUES (gen_random_uuid(), now(), 'permissions.probe', 'success');

  denied := false;
  BEGIN
    INSERT INTO identity.mobile_identities
      (id, normalized_phone, role, display_name, is_active, platform, created_at)
      VALUES (gen_random_uuid(), probe_phone, 'coach', 'Denied probe', true, 'Test', now());
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime inserted a formal club identity'; END IF;

  denied := false;
  BEGIN
    UPDATE identity.mobile_identities SET role = 'player' WHERE id = probe_id;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime mutated an identity role'; END IF;

  denied := false;
  BEGIN
    UPDATE identity.mobile_avatars SET identity_id = probe_id WHERE false;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can move avatar ownership'; END IF;
  denied := false;
  BEGIN
    UPDATE identity.mobile_avatars SET previous_avatar_url = 'untrusted' WHERE false;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can rewrite avatar rollback provenance'; END IF;
  IF has_table_privilege(current_user, 'identity.mobile_avatars', 'DELETE')
      OR has_table_privilege(current_user, 'identity.mobile_avatars', 'TRUNCATE') THEN
    RAISE EXCEPTION 'Runtime can delete/truncate stored avatars';
  END IF;

  denied := false;
  BEGIN
    UPDATE identity.admin_accounts SET role = 'super_admin' WHERE false;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can mutate admin roles'; END IF;

  denied := false;
  BEGIN
    UPDATE identity.admin_organization_grants SET organization_id = 'lefteria_fc' WHERE false;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can mutate organization grants'; END IF;

  denied := false;
  BEGIN
    PERFORM 1 FROM audit.security_events LIMIT 1;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can read audit rows'; END IF;
  denied := false;
  BEGIN
    UPDATE audit.security_events SET outcome = 'denied' WHERE false;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can update audit rows'; END IF;
  denied := false;
  BEGIN
    DELETE FROM audit.security_events WHERE false;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Runtime can delete audit rows'; END IF;
  IF has_table_privilege(current_user, 'audit.security_events', 'TRUNCATE') THEN
    RAISE EXCEPTION 'Runtime can truncate audit rows';
  END IF;
  IF NOT has_function_privilege(current_user,
       'club.approve_mobile_coach_feedback_draft(uuid,text,text,timestamptz,uuid,bigint,text)',
       'EXECUTE') THEN
    RAISE EXCEPTION 'Current coach signoff function is unavailable';
  END IF;
  IF NOT has_function_privilege(current_user,
       'club.read_mobile_coach_player_goals(uuid,text,text,timestamptz,text,text)',
       'EXECUTE')
    OR has_table_privilege(current_user,'club.player_development_goals',
       'SELECT,INSERT,UPDATE,DELETE')
    OR has_table_privilege(current_user,'club.player_development_goal_events',
       'SELECT,INSERT,UPDATE,DELETE')
    OR has_schema_privilege(current_user,'academy_private','USAGE')
  THEN
    RAISE EXCEPTION 'Mobile coach goals read-only boundary unsafe';
  END IF;
  IF NOT has_function_privilege(current_user,
       'club.read_mobile_coach_feedback_targets(uuid,text,text,timestamptz)',
       'EXECUTE') THEN
    RAISE EXCEPTION 'Coach feedback scoped target directory unavailable';
  END IF;
  IF NOT has_function_privilege(current_user,
       'club.send_mobile_coach_feedback(uuid,text,text,timestamptz,uuid,bigint)',
       'EXECUTE')
    OR NOT has_function_privilege(current_user,
       'club.read_mobile_player_coach_feedback(uuid,text,text,timestamptz,integer)',
       'EXECUTE')
    OR has_function_privilege(current_user,
       'club.current_feedback_coach_assignment(uuid,text,timestamptz,text,text,text)',
       'EXECUTE') THEN
    RAISE EXCEPTION 'Coach feedback send/inbox function boundary is unsafe';
  END IF;
  -- Coach feedback is a private unsent draft, exposed only through an
  -- assignment-checked routine; never through a raw table privilege.
  IF NOT row_security_active('club.coach_feedback_drafts')
    OR has_table_privilege(current_user,'club.coach_feedback_drafts',
         'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR NOT has_function_privilege(current_user,
         'club.create_mobile_coach_feedback_draft(uuid,text,text,timestamptz,uuid,text,text,text,text,text)',
         'EXECUTE') THEN
    RAISE EXCEPTION 'Coach feedback draft isolation boundary is unsafe';
  END IF;
  IF NOT has_function_privilege(current_user,
      'club.read_mobile_chat_groups(uuid,text,text,timestamptz)','EXECUTE') THEN
    RAISE EXCEPTION 'Scoped chat directory function unavailable';
  END IF;
  IF has_table_privilege(current_user,'club.app_chat_messages',
      'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,'club.app_chat_messages',
        'SELECT,INSERT,UPDATE,REFERENCES')
      OR NOT has_function_privilege(current_user,
        'club.read_mobile_chat_messages(uuid,text,text,timestamptz,text,text,integer)','EXECUTE')
      OR NOT has_function_privilege(current_user,
        'club.send_mobile_chat_message(uuid,text,text,timestamptz,text,text,text)','EXECUTE') THEN
    RAISE EXCEPTION 'Messaging runtime can access raw rows or cannot call checked functions';
  END IF;
  denied := false;
  BEGIN
    PERFORM club.send_mobile_chat_message(
      gen_random_uuid(),'invalid','fan',now()+interval '1 day',
      'lefteria_fc','invented_group','Unauthorized test text');
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN
    RAISE EXCEPTION 'Guessed chat room accepted an invalid mobile identity';
  END IF;
  IF has_table_privilege(current_user,'club.app_chat_message_revisions',
       'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,'club.app_chat_message_revisions',
        'SELECT,INSERT,UPDATE,REFERENCES')
      OR NOT has_function_privilege(current_user,
        'club.mutate_mobile_chat_message(uuid,text,text,timestamptz,text,text,uuid,bigint,text,text)','EXECUTE') THEN
    RAISE EXCEPTION 'Chat revision audit or mutation function privilege violated';
  END IF;
  denied := false;
  BEGIN
    PERFORM club.mutate_mobile_chat_message(
      gen_random_uuid(),'invalid','fan',now()+interval '1 day',
      'lefteria_fc','invented_group',gen_random_uuid(),1,'delete',null);
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN
    RAISE EXCEPTION 'Guessed edit/delete was accepted without source identity';
  END IF;
  IF has_table_privilege(current_user,'club.app_chat_reactions',
       'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,'club.app_chat_reactions',
        'SELECT,INSERT,UPDATE,REFERENCES')
      OR NOT has_function_privilege(current_user,
        'club.set_mobile_chat_reaction(uuid,text,text,timestamptz,text,text,uuid,text,boolean)','EXECUTE')
    THEN
    RAISE EXCEPTION 'Chat reactions exceed least-privilege storage boundary';
  END IF;
  denied := false;
  BEGIN
    PERFORM club.set_mobile_chat_reaction(
      gen_random_uuid(),'invalid','fan',now()+interval '1 day',
      'lefteria_fc','invented_room',gen_random_uuid(),'⚽',true);
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Invalid fan reacted to a guessed room'; END IF;
  IF has_table_privilege(current_user,'club.app_chat_read_receipts',
       'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,'club.app_chat_read_receipts',
        'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_function_privilege(current_user,
        'club.is_current_mobile_chat_reader(uuid,text,text)','EXECUTE')
      OR NOT has_function_privilege(current_user,
        'club.ack_mobile_chat_read(uuid,text,text,timestamptz,text,text,uuid,bigint)','EXECUTE')
      OR NOT has_function_privilege(current_user,
        'club.read_mobile_chat_readers(uuid,text,text,timestamptz,text,text,uuid)','EXECUTE')
    THEN
    RAISE EXCEPTION 'Read receipt storage, private helper, or scoped endpoints lack proper permissions';
  END IF;
  denied := false;
  BEGIN
    PERFORM club.read_mobile_chat_readers(
      gen_random_uuid(),'invalid','management',now()+interval '1 day',
      'lefteria_fc','invented_room',gen_random_uuid());
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Guessed room leaked private readers'; END IF;
  FOR private_table IN SELECT unnest(ARRAY[
    'club.app_private_conversations','club.app_private_messages',
    'club.app_private_message_revisions','club.app_private_conversation_views']) LOOP
    IF has_table_privilege(current_user,private_table,
         'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,private_table,
         'SELECT,INSERT,UPDATE,REFERENCES') THEN
      RAISE EXCEPTION 'Runtime can inspect private chat rows: %',private_table;
    END IF;
  END LOOP;
  IF has_function_privilege(current_user,
      'club.mobile_private_pair_allowed(uuid,text,text,timestamptz,uuid,text,text)','EXECUTE')
    OR has_function_privilege(current_user,
      'club.private_conversation_json(club.app_private_conversations,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'club.read_mobile_private_contacts(uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'club.read_mobile_private_conversations(uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'club.request_mobile_private_conversation(uuid,text,text,timestamptz,text,text,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'club.respond_mobile_private_conversation(uuid,text,text,timestamptz,uuid,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'club.read_mobile_private_messages(uuid,text,text,timestamptz,uuid,integer)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'club.write_mobile_private_message(uuid,text,text,timestamptz,uuid,text,uuid,bigint,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'club.hide_mobile_private_conversation(uuid,text,text,timestamptz,uuid)','EXECUTE') THEN
    RAISE EXCEPTION 'Private messaging function boundary violated';
  END IF;
  denied := false;
  BEGIN
    PERFORM club.request_mobile_private_conversation(
      gen_random_uuid(),'invalid','fan',now()+interval '1 day',
      'lefteria_fc','invented_group',gen_random_uuid());
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN
    RAISE EXCEPTION 'A fan could create an unauthorized private invitation';
  END IF;
  denied := false;
  BEGIN
    PERFORM club.write_mobile_private_message(
      gen_random_uuid(),'invalid','player',now()+interval '1 day',
      gen_random_uuid(),'send',NULL,NULL,'unguarded');
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN
    RAISE EXCEPTION 'A player could bypass private conversation approval';
  END IF;
  IF has_table_privilege(current_user,'club.app_announcements',
       'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(current_user,'club.app_announcements',
        'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_function_privilege(current_user,
        'club.publish_admin_app_announcement(text,text,text,bigint)','EXECUTE')
      OR has_function_privilege(current_user,
        'club.read_admin_app_announcements(text,text)','EXECUTE')
      OR has_function_privilege(current_user,
        'club.remove_admin_app_announcement(text,text,text,bigint)','EXECUTE')
      OR has_function_privilege(current_user,
        'club.app_announcement_admin_actor(text,text)','EXECUTE')
      OR NOT has_function_privilege(current_user,
        'club.read_mobile_app_announcements(uuid,text,text,timestamptz,text,text,integer)','EXECUTE')
      OR NOT has_function_privilege(current_user,
        'club.read_mobile_announcement_archive(uuid,bigint,uuid,text,text,timestamptz,integer)','EXECUTE')
      OR NOT has_function_privilege(current_user,
        'club.read_mobile_announcement_by_id(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE') THEN
    RAISE EXCEPTION 'App notice mobile runtime can publish/read raw rows';
  END IF;
  denied := false;
  BEGIN
    PERFORM club.read_mobile_app_announcements(
      gen_random_uuid(),'invalid','fan',now()+interval '1 day',
      'lefteria_fc','invented_team',0);
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Fan/forged group read an app notice'; END IF;
  -- A fan cannot use a member chat directory, even with guessed group IDs.
  denied := false;
  BEGIN
    PERFORM club.read_mobile_chat_groups(gen_random_uuid(),'invalid','fan',now()+interval '1 day');
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Fan accepted by member chat group directory'; END IF;
  -- Direct reads and writes of private invitations are prohibited.
  FOR private_table IN SELECT unnest(ARRAY['identity.family_invitations','identity.family_invitation_events',
    'identity.family_delegated_player_grants']) LOOP
    IF has_table_privilege(current_user,private_table,'SELECT')
      OR has_table_privilege(current_user,private_table,'INSERT')
      OR has_table_privilege(current_user,private_table,'UPDATE')
      OR has_table_privilege(current_user,private_table,'DELETE')
      OR has_table_privilege(current_user,private_table,'TRUNCATE') THEN
      RAISE EXCEPTION 'Runtime may directly access protected family data: %',private_table;
    END IF;
  END LOOP;
  IF has_any_column_privilege(current_user,
      'identity.family_delegated_player_grants','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'identity.family_delegated_player_grants',
      'TRIGGER') THEN
    RAISE EXCEPTION 'Runtime can access delegated family grant columns or triggers';
  END IF;
  denied := false;
  BEGIN
    PERFORM 1 FROM identity.family_delegated_player_grants LIMIT 1;
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN
    RAISE EXCEPTION 'Runtime can read protected delegated family grants';
  END IF;
  IF NOT has_function_privilege(current_user,
    'identity.issue_family_invitation(uuid,text,text,timestamptz,uuid,text,text,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.cancel_family_invitation(uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.read_parent_family_outgoing(uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.read_recipient_family_invitations(uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.decline_recipient_family_invitation(uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.accept_recipient_family_invitation(uuid,text,text,timestamptz,uuid,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.read_current_family_delegation(uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.current_family_calendar_scope(uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.read_parent_active_family_delegations(uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
    'identity.revoke_family_delegated_player_grant(uuid,text,text,timestamptz,uuid,text)','EXECUTE') THEN
    RAISE EXCEPTION 'Scoped family functions not available to runtime';
  END IF;
  IF NOT has_function_privilege(current_user,
    'hub.mobile_training_academy_age_pathway(uuid,bigint,uuid,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,
      'hub.training_academy_youth_cutoff_adult(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,
      'hub.training_academy_youth_cutoff_enabled()','EXECUTE')
    OR has_function_privilege(current_user,'hub.lock_training_academy_dob_read(text)','EXECUTE')
    OR has_any_column_privilege(current_user,'club.academy_player_private_profiles','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'club.academy_staff_private_profiles','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.training_delivery_release','SELECT,INSERT,UPDATE,REFERENCES')
  THEN RAISE EXCEPTION 'Academy age pathway exceeded its age-routing-only permissions'; END IF;
  IF has_function_privilege(current_user,'hub.start_mobile_lesson_schedule_private(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_mobile_lesson_deliveries_private(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.start_mobile_lesson_schedule(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.read_mobile_lesson_deliveries(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.start_mobile_academy_lesson_schedule(uuid,bigint,uuid,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.read_mobile_academy_lesson_deliveries(uuid,bigint,uuid,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.process_due_mobile_lesson_schedules(integer)','EXECUTE')
    OR has_table_privilege(current_user,'hub.learning_schedules','SELECT,INSERT,UPDATE,DELETE')
    OR has_table_privilege(current_user,'hub.learning_delivery_inbox','SELECT,INSERT,UPDATE,DELETE')
  THEN RAISE EXCEPTION 'Academy legacy lesson schedule boundary exceeded private runtime scope'; END IF;

  IF has_function_privilege(current_user,
    'hub.read_mobile_published_education(uuid,text,text,timestamptz,text,integer)','EXECUTE')
    OR has_any_column_privilege(current_user,'hub.content','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.revisions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.media_assets','SELECT,INSERT,UPDATE,REFERENCES')
    OR NOT has_function_privilege(current_user,
      'hub.read_mobile_next_education(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.complete_mobile_next_education(uuid,text,text,timestamptz,text,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,
      'hub.current_mobile_education_lesson(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,
      'hub.complete_mobile_next_education_private(uuid,text,text,timestamptz,text,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.read_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.complete_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz,uuid,uuid)','EXECUTE')
    OR has_any_column_privilege(current_user,'hub.education_completions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.education_completions','DELETE')
    OR has_function_privilege(current_user,
      'hub.publish_admin_hub_content(text,text,uuid,bigint)','EXECUTE') THEN
    RAISE EXCEPTION 'Mobile HUB published reader boundary violated';
  END IF;
  denied := false;
  BEGIN
    PERFORM hub.read_mobile_published_education(gen_random_uuid(),'invalid','fan',
      clock_timestamp()+interval '1 hour','lefteria_fc',0);
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Fan bypassed published education role gate'; END IF;
  denied := false;
  BEGIN
    PERFORM hub.read_mobile_next_education(gen_random_uuid(),'invalid','fan',
      clock_timestamp()+interval '1 hour','lefteria_fc');
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Fan bypassed private learning gate'; END IF;
  denied := false;
  BEGIN
    PERFORM hub.complete_mobile_next_education(gen_random_uuid(),'invalid','fan',
      clock_timestamp()+interval '1 hour','lefteria_fc',gen_random_uuid(),gen_random_uuid());
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Fan bypassed private learning completion gate'; END IF;

  IF NOT has_function_privilege(current_user,
      'hub.reserve_mobile_fan_payabl(uuid,text,text,timestamptz,text,text,bigint,uuid,text,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.ready_mobile_fan_payabl(uuid,text,text,timestamptz,text,uuid,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.read_mobile_fan_plans(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.read_mobile_fan_subscription(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.read_mobile_fan_next_lesson(uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
      'hub.complete_mobile_fan_next_lesson(uuid,text,text,timestamptz,text,text,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,
      'hub.assert_mobile_fan(uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,
      'hub.sync_mobile_fan_payabl(uuid,text)','EXECUTE')
    OR has_function_privilege(current_user,
      'hub.current_mobile_fan_lesson(uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_any_column_privilege(current_user,'hub.fan_subscriptions',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.fan_checkout_links',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.fan_plan_prices',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.fan_learning_completions',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.fan_subscriptions','DELETE')
    OR has_table_privilege(current_user,'hub.fan_checkout_links','DELETE')
    OR has_table_privilege(current_user,'hub.fan_plan_prices','DELETE')
    THEN
      RAISE EXCEPTION 'Payabl fan HUB runtime privileges unsafe';
  END IF;
  denied:=false;
  BEGIN
    PERFORM hub.read_mobile_fan_next_lesson(gen_random_uuid(),'invalid',
      'parent',clock_timestamp()+interval '1 hour','lefteria_fc_academy','player');
  EXCEPTION WHEN insufficient_privilege THEN denied:=true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Parent accessed fan-only paid material'; END IF;
  IF NOT has_function_privilege(current_user,
       'hub.start_mobile_fan_lesson_schedule(uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
       'hub.read_mobile_fan_lesson_deliveries(uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_function_privilege(current_user,
       'hub.process_due_fan_lesson_schedules(integer)','EXECUTE')
    OR has_any_column_privilege(current_user,'hub.fan_lesson_schedules',
       'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.fan_lesson_delivery_inbox',
       'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.fan_lesson_schedules','DELETE')
    OR has_table_privilege(current_user,'hub.fan_lesson_delivery_inbox','DELETE')
  THEN
    RAISE EXCEPTION 'Fan lesson delivery runtime permissions unsafe';
  END IF;
  IF NOT has_function_privilege(current_user,
       'hub.start_mobile_player_quiz_track(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
       'hub.read_mobile_player_weekly_quiz(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
       'hub.read_mobile_player_classrooms(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.start_mobile_player_quiz_track_private(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.read_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.submit_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text,uuid,jsonb)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.start_mobile_academy_player_quiz_track(uuid,bigint,uuid,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.read_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.submit_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,
       'hub.read_mobile_player_classrooms_private(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
       'hub.read_mobile_academy_player_classrooms(uuid,bigint,uuid,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
       'hub.submit_mobile_player_weekly_quiz(uuid,text,text,timestamptz,text,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,
       'hub.assert_current_quiz_player(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_any_column_privilege(current_user,'hub.player_quiz_questions',
       'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.player_quiz_attempts',
       'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.player_quiz_questions','DELETE')
    OR has_table_privilege(current_user,'hub.player_quiz_attempts','DELETE')
    THEN
    RAISE EXCEPTION 'Player weekly quiz permissions are unsafe';
  END IF;
  denied := false;
  BEGIN
    PERFORM hub.read_mobile_player_weekly_quiz(gen_random_uuid(),'invalid','fan',
      clock_timestamp()+interval '1 hour','lefteria_fc_academy');
  EXCEPTION WHEN insufficient_privilege THEN denied := true;
  END;
  IF NOT denied THEN RAISE EXCEPTION 'Fan bypassed player weekly quiz boundary'; END IF;
  IF NOT has_function_privilege(current_user,'club.fan_reel_action(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer)','EXECUTE')
    OR has_function_privilege(current_user,'club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer)','EXECUTE')
    OR has_function_privilege(current_user,'club.visible_reel_comments(uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'club.reel_comment_payload(club.official_reel_comments,uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['club.official_fan_reels','club.official_reel_likes','club.official_reel_comments']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE'))
  THEN RAISE EXCEPTION 'Official Reel runtime privileges are invalid'; END IF;
  IF NOT has_function_privilege(current_user,'club.fan_match_engagement(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.fan_match_candidates(jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'club.fan_published_fixtures()','EXECUTE')
    OR has_function_privilege(current_user,'club.fan_prediction_board(uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['club.fan_score_predictions','club.fan_fixture_ballots']) entry(name)
      WHERE has_table_privilege(current_user,entry.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE'))
  THEN RAISE EXCEPTION 'Fan match runtime projection privileges are invalid'; END IF;
  IF NOT has_function_privilege(current_user,'public_sections.read_native_potm(text)','EXECUTE')
    OR NOT has_function_privilege(current_user,
       'club.read_mobile_potm_ballot(uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,
       'club.write_mobile_potm_ballot(uuid,text,text,timestamptz,text,integer,text)','EXECUTE')
    OR has_function_privilege(current_user,
       'club.lock_potm_fan(uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'club.potm_open_snapshot(date)','EXECUTE')
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['club.potm_periods','club.potm_ballots','club.potm_ballot_events']) t(name)
      WHERE has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,t.name,'DELETE,TRUNCATE,TRIGGER'))
  THEN RAISE EXCEPTION 'POTM runtime privileges unsafe'; END IF;
  denied:=false;
  BEGIN
    PERFORM club.read_mobile_potm_ballot(gen_random_uuid(),'35799000000',
      'fan',clock_timestamp()+interval '1 hour');
  EXCEPTION WHEN insufficient_privilege THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'POTM forged identity accepted'; END IF;
  denied:=false;
  BEGIN
    PERFORM club.write_mobile_potm_ballot(gen_random_uuid(),'35799000000',
      'parent',clock_timestamp()+interval '1 hour',to_char(clock_timestamp() AT TIME ZONE 'Asia/Nicosia','YYYY-MM'),0,'fake');
  EXCEPTION WHEN insufficient_privilege THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'POTM formal role bypass accepted'; END IF;
  IF public_sections.read_native_potm('1900-01') IS DISTINCT FROM '{"state":"unavailable","counts":[]}'::jsonb
  THEN RAISE EXCEPTION 'Native public tally accepted an unsupported month'; END IF;
  IF NOT has_function_privilege(current_user,'club.open_mobile_matchday_window(uuid,text,text,timestamptz,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.read_mobile_matchday(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer,integer,integer)','EXECUTE')
    OR has_table_privilege(current_user,'club.matchday_confirmed_scores','SELECT,INSERT,UPDATE,DELETE')
    OR NOT has_function_privilege(current_user,'club.mobile_rotation_alert(uuid,bigint,uuid,text,timestamptz,text,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.claim_rotation_alerts(integer)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.take_rotation_alert(text,uuid)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.finish_rotation_alert(text,uuid,text)','EXECUTE')
    OR has_table_privilege(current_user,'club.match_rotation_alert_devices','SELECT,INSERT,UPDATE,DELETE')
    OR has_function_privilege(current_user,'club.matchday_member_players(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.require_member_matchday(uuid,text,text,timestamptz,text)','EXECUTE')
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['club.matchday_windows','club.matchday_reports','club.matchday_ballots']) t(name)
      WHERE has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,t.name,'DELETE,TRUNCATE,TRIGGER'))
  THEN RAISE EXCEPTION 'Matchday runtime privileges unsafe'; END IF;
  denied:=false;
  BEGIN
    PERFORM club.read_mobile_matchday(gen_random_uuid(),'35799000000','parent',clock_timestamp()+interval '1 hour','fake');
  EXCEPTION WHEN insufficient_privilege THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Matchday forged identity accepted'; END IF;
  denied:=false;
  BEGIN
    PERFORM club.write_mobile_matchday(gen_random_uuid(),'35799000000','fan',clock_timestamp()+interval '1 hour','fake','vote','fake',NULL,NULL,NULL,NULL);
  EXCEPTION WHEN insufficient_privilege THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Matchday fan role bypass accepted'; END IF;
  IF NOT has_function_privilege(current_user,'club.read_staff_matchday(uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'club.review_staff_matchday_report(uuid,text,text,timestamptz,text,uuid,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.check_matchday_approved_statistics()','EXECUTE')
  THEN RAISE EXCEPTION 'Matchday review runtime privileges unsafe'; END IF;
  denied:=false;
  BEGIN
    PERFORM club.review_staff_matchday_report(gen_random_uuid(),'35799000000','parent',clock_timestamp()+interval '1 hour','fake',gen_random_uuid(),'approve','');
  EXCEPTION WHEN insufficient_privilege THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Parent bypassed matchday review authority'; END IF;
  IF NOT has_function_privilege(current_user,
       'club.read_mobile_coach_training_attendance(uuid,bigint,uuid,text,text,timestamptz,date)','EXECUTE')
     OR has_any_column_privilege(current_user,'club.academy_training_attendance','SELECT,INSERT,UPDATE')
     OR has_table_privilege(current_user,'club.academy_training_attendance','DELETE,TRUNCATE')
     OR EXISTS (SELECT 1 FROM pg_proc p CROSS JOIN LATERAL
       aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
       WHERE p.oid='club.read_mobile_coach_training_attendance(uuid,bigint,uuid,text,text,timestamptz,date)'::regprocedure
         AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'Mobile coach attendance execution or table boundary differs'; END IF;
  IF NOT has_function_privilege(current_user,'club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'Matchday award reader missing'; END IF;
  denied:=false;
  BEGIN
    PERFORM club.read_mobile_matchday_awards(gen_random_uuid(),'35799000000','player',clock_timestamp()+interval '1 hour',0);
  EXCEPTION WHEN insufficient_privilege THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Forged matchday award identity accepted'; END IF;
  IF has_table_privilege(current_user,'club.training_session_clocks','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES') OR
    has_table_privilege(current_user,'club.training_session_watches','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES') OR
    has_function_privilege(current_user,'club.require_training_clock_plan(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.mobile_training_clock(uuid,bigint,uuid,text,text,timestamptz,text,text,integer)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.mobile_pair_training_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.watch_training_clock(bytea,text,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'Training clock permissions are unsafe'; END IF;
  IF has_table_privilege(current_user,'club.match_rotation_watches','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,TRIGGER,REFERENCES') OR
    NOT has_function_privilege(current_user,'club.mobile_pair_rotation_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.watch_rotation_clock(bytea,text,integer,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'Watch pairing permissions are unsafe'; END IF;
  IF has_table_privilege(current_user,'club.match_rotation_clocks','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.match_rotation_events','SELECT,INSERT,UPDATE,DELETE') OR
    has_function_privilege(current_user,'club.match_ranked_roster(text,text,text)','EXECUTE') OR
    has_function_privilege(current_user,'club.build_match_rotation_periods(integer,integer,jsonb)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.mobile_match_rotation_clock(uuid,text,text,timestamptz,text,text,integer,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'Match rotation clock permissions are unsafe'; END IF;
  IF has_function_privilege(current_user,'club.read_player_attendance_achievements(uuid,text,text,timestamptz)','EXECUTE')
    THEN RAISE EXCEPTION 'Private attendance achievements helper executable by runtime'; END IF;
  IF has_function_privilege(current_user,'club.verified_player_match_statistics(text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.read_own_verified_match_statistics(uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'club.academy_verified_official_statistics(text,text)','EXECUTE')
    THEN RAISE EXCEPTION 'Verified statistics helpers must stay internal'; END IF;
  IF has_function_privilege(current_user,'club.read_player_achievement_collection(uuid,text,text,timestamptz)','EXECUTE')
    THEN RAISE EXCEPTION 'Private achievement collection helper executable by runtime'; END IF;
  IF NOT has_function_privilege(current_user,'club.ack_mobile_achievement_celebrations(uuid,text,text,timestamptz,text[])','EXECUTE')
    OR has_function_privilege(current_user,'club.decorate_player_achievement_celebrations(uuid,text,integer,jsonb)','EXECUTE')
    OR has_any_column_privilege(current_user,'club.player_achievement_seen','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'club.player_achievement_seen','DELETE,TRUNCATE,TRIGGER')
  THEN RAISE EXCEPTION 'Achievement acknowledgement permissions unsafe'; END IF;
  denied:=false;
  BEGIN
    PERFORM club.ack_mobile_achievement_celebrations(gen_random_uuid(),'35799000000','parent',clock_timestamp()+interval '1 hour',ARRAY[repeat('a',64)]);
  EXCEPTION WHEN insufficient_privilege THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Parent accessed player celebration acknowledgement'; END IF;
  IF has_table_privilege(current_user,'club.fan_community_profiles','SELECT,INSERT,UPDATE,DELETE') OR
    has_function_privilege(current_user,'club.fan_community_adult(uuid)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_community_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,text,text,text,text,bytea)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.read_fan_owner_cover(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    THEN RAISE EXCEPTION 'Fan owner profile permission boundary is unsafe'; END IF;
  IF has_table_privilege(current_user,'club.fan_content_checks','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_content_policy_settings','SELECT,INSERT,UPDATE,DELETE') OR
    has_function_privilege(current_user,'club.claim_fan_content_check()','EXECUTE') OR
    has_function_privilege(current_user,'club.finish_fan_content_check(uuid,uuid,text,text[],text[],text,jsonb)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_content_snapshot(uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_content_policy(text,text,integer,text[],text[])','EXECUTE') OR
    has_table_privilege(current_user,'club.fan_community_posts','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_community_post_images','SELECT,INSERT,UPDATE,DELETE') OR
    has_function_privilege(current_user,'club.fan_owner_post_view(club.fan_community_posts)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_owner_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,integer,bytea)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_owner_post_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'Fan owner post permissions are unsafe'; END IF;
  IF has_table_privilege(current_user,'club.fan_network_members','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_follows','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_exclusions','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_search_rates','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_messages','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_policy','SELECT,INSERT,UPDATE,DELETE') OR
    has_function_privilege(current_user,'club.fan_network_review(text,text,text,uuid,integer,boolean,integer)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_message_policy(text,integer,boolean)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_active(uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_age(uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_hidden(uuid,uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_owner_view(uuid)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_network_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,boolean,boolean,boolean)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_network_page(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,integer)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_network_relation(uuid,bigint,uuid,text,text,timestamptz,text,uuid)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_network_mail(uuid,bigint,uuid,text,text,timestamptz,uuid,bigint,uuid,text)','EXECUTE')
  THEN RAISE EXCEPTION 'Fan network privileges are unsafe'; END IF;
  IF NOT has_function_privilege(current_user,'club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['club.academy_sporting_control_release','club.academy_sporting_publication_consents','club.academy_sporting_publication_reviews']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'sporting_guardian_runtime_boundary'; END IF;
  IF has_function_privilege(current_user,'club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid)','EXECUTE')
    THEN RAISE EXCEPTION 'sporting_staff_mobile_runtime_boundary'; END IF;
  IF EXISTS(SELECT 1 FROM unnest(ARRAY['hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)','hub.training_school_release_permitted(text)','hub.enforce_training_school_calendar()']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_calendar','hub.training_school_calendar_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_calendar_mobile_runtime_boundary'; END IF;
  IF EXISTS(SELECT 1 FROM unnest(ARRAY['hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)','hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)','hub.pin_training_school_cadence()']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_cadence','hub.training_school_cadence_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_cadence_mobile_runtime_boundary'; END IF;
  IF EXISTS(SELECT 1 FROM unnest(ARRAY['hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)','hub.training_school_assessment_at(uuid)','hub.pin_training_school_assessment()']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_assessment','hub.training_school_assessment_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_assessment_mobile_runtime_boundary'; END IF;
  IF has_function_privilege(current_user,'hub.admin_training_school_settings_history(text,text,text,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'training_school_history_mobile_runtime_boundary'; END IF;
  IF EXISTS(SELECT 1 FROM unnest(ARRAY['hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)','hub.training_school_group_release_permitted(uuid,boolean)']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_group_calendar','hub.training_school_group_calendar_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_group_calendar_mobile_runtime_boundary'; END IF;
  IF EXISTS(SELECT 1 FROM unnest(ARRAY['hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)','hub.training_school_player_release_permitted(uuid,boolean)']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_player_calendar','hub.training_school_player_calendar_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_player_calendar_mobile_runtime_boundary'; END IF;
  IF has_function_privilege(current_user,'hub.admin_training_school_group_calendar_history(text,text,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'training_school_group_history_mobile_runtime_boundary'; END IF;
  IF has_function_privilege(current_user,'hub.admin_training_school_player_calendar_history(text,text,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'training_school_player_history_mobile_runtime_boundary'; END IF;
  IF has_function_privilege(current_user,'hub.read_admin_player_training_unit_timing(text,text,text)','EXECUTE')
    THEN RAISE EXCEPTION 'training_unit_timing_mobile_runtime_boundary'; END IF;
  IF has_function_privilege(current_user,'hub.read_admin_player_training_unit_history(text,text,text,integer,integer)','EXECUTE')
    THEN RAISE EXCEPTION 'training_unit_history_mobile_runtime_boundary'; END IF;
  RAISE NOTICE 'Runtime permission checks passed; all probe writes will roll back';
END
$checks$;
\ir public-sections-permissions-check.sql
ROLLBACK;
