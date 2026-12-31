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
SELECT set_config('lefteria.footvers_profiles_app_role', :'app_role', true);
SELECT set_config('lefteria.footvers_profiles_admin_role', :'admin_auth_role', true);
DO $guard$
DECLARE name text; role_row pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres','template0','template1')
    OR current_setting('lefteria.footvers_profiles_app_role')=current_setting('lefteria.footvers_profiles_admin_role')
    THEN RAISE EXCEPTION 'distinct_footvers_profiles_runtime_roles_required'; END IF;
  FOREACH name IN ARRAY ARRAY[current_setting('lefteria.footvers_profiles_app_role'),current_setting('lefteria.footvers_profiles_admin_role')]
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
      THEN RAISE EXCEPTION 'footvers_profiles_runtime_role_unsafe'; END IF;
  END LOOP;
END $guard$;

-- Apply after the existing FootVers feature grants. The two runtime accounts
-- receive only the explicit member or staff entry points. The offline issuer is separate.
REVOKE ALL ON SCHEMA footvers,footvers_worker FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers_worker FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON ALL TABLES IN SCHEMA footvers FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON TABLE club.footvers_credit_keys,club.footvers_method_policy,
  club.footvers_method_history,club.footvers_profile_credits FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION club.footvers_reserve_credit(),club.footvers_paid_term(text,uuid),
  club.footvers_record_plan_credit(jsonb),club.footvers_record_profile_credit(jsonb),club.footvers_finance(text,text,jsonb),
  club.footvers_page_admin(text,text,jsonb),club.footvers_business_verification(text,text,jsonb),
  club.footvers_subscription_plans(text,text,jsonb),
  club.footvers_subscription_history(text,text),
  club.footvers_advertising_admin(text,text,jsonb),
  club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_wallet(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_ad_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[]),
  club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean),
  club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean,float8[]),
  club.footvers_member_plans(uuid,bigint,uuid,text,timestamptz,text,jsonb),
  club.footvers_member_orders(uuid,bigint,uuid,text,timestamptz,text,jsonb),
  club.footvers_purge_scans(),
  club.footvers_member_page(uuid,bigint,uuid,text,timestamptz,text,text,uuid,jsonb)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_wallet(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_ad_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),
  club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[]),
  club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean),
  club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean,float8[]),
  club.footvers_member_plans(uuid,bigint,uuid,text,timestamptz,text,jsonb),
  club.footvers_member_orders(uuid,bigint,uuid,text,timestamptz,text,jsonb),
  club.footvers_purge_scans(),
  club.footvers_member_page(uuid,bigint,uuid,text,timestamptz,text,text,uuid,jsonb)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION club.footvers_business_verification(text,text,jsonb),
  club.footvers_subscription_plans(text,text,jsonb),
  club.footvers_subscription_history(text,text),
  club.footvers_advertising_admin(text,text,jsonb),
  club.footvers_finance(text,text,jsonb),club.footvers_page_admin(text,text,jsonb)
  TO :"admin_auth_role";
DO $verify$
DECLARE
  app text := current_setting('lefteria.footvers_profiles_app_role');
  staff text := current_setting('lefteria.footvers_profiles_admin_role');
  member_call text := 'club.footvers_member_page(uuid,bigint,uuid,text,timestamptz,text,text,uuid,jsonb)';
  candidate text; relation text;
BEGIN
  IF EXISTS(SELECT 1 FROM pg_proc p WHERE oid IN (
      'club.footvers_member_plans(uuid,bigint,uuid,text,timestamptz,text,jsonb)'::regprocedure,
      'club.footvers_member_orders(uuid,bigint,uuid,text,timestamptz,text,jsonb)'::regprocedure,
      'club.footvers_subscription_plans(text,text,jsonb)'::regprocedure,
      'club.footvers_subscription_history(text,text)'::regprocedure,
      'club.footvers_record_plan_credit(jsonb)'::regprocedure,
      'club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure,
      'club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure,
      'club.footvers_wallet(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure,
      'club.footvers_ad_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure,
      'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[])'::regprocedure,
      'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean)'::regprocedure,
      'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean,float8[])'::regprocedure,
      'footvers_worker.claim(text)'::regprocedure,'footvers_worker.finish(text,uuid,text,jsonb)'::regprocedure,
      'footvers.forget_reconstruction()'::regprocedure,'footvers.close_reconstruction()'::regprocedure,
      'club.footvers_purge_scans()'::regprocedure,
      'footvers.reset_ad_preferences()'::regprocedure,
      'club.footvers_business_verification(text,text,jsonb)'::regprocedure,
      'club.footvers_advertising_admin(text,text,jsonb)'::regprocedure,
      'footvers.cancel_business_check()'::regprocedure,'footvers.detach_source()'::regprocedure,
      'footvers.record_social()'::regprocedure)
      AND (NOT p.prosecdef OR p.proowner<>(SELECT nspowner FROM pg_namespace WHERE nspname='footvers')
        OR replace(coalesce(array_to_string(p.proconfig,','),''),' ','')<>'search_path=pg_catalog,pg_temp'))
    THEN RAISE EXCEPTION 'footvers_business_owner_or_path_changed'; END IF;
  IF (SELECT count(*) FROM pg_trigger WHERE
        ((tgrelid='footvers.business_events'::regclass AND tgname='footvers_charge_impression'
          AND tgfoid='footvers.charge_impression()'::regprocedure AND tgtype=5)
        OR (tgrelid='footvers.footvers_campaigns'::regclass AND tgname='footvers_start_meter'
          AND tgfoid='footvers.start_meter()'::regprocedure AND tgtype=7)
        OR (tgrelid='footvers.ad_debits'::regclass AND tgname='footvers_day_spend'
          AND tgfoid='footvers.add_daily_spend()'::regprocedure AND tgtype=5)
        OR (tgrelid='club.footvers_payment_reversals'::regclass AND tgname='footvers_deposit_reversal'
          AND tgfoid='footvers.reverse_deposit()'::regprocedure AND tgtype=5)
        OR (tgrelid='footvers.deposit_credits'::regclass AND tgname='footvers_reserve_credit'
          AND tgfoid='club.footvers_reserve_credit()'::regprocedure AND tgtype=7)
        OR (tgrelid='footvers.deposit_credits'::regclass AND tgname='footvers_checkpoint_change'
          AND tgfoid='club.footvers_invalidate_checkpoint()'::regprocedure AND tgtype=29)
        OR (tgrelid='footvers.footvers_campaigns'::regclass AND tgname='footvers_lock_price'
          AND tgfoid='footvers.keep_ad_audience()'::regprocedure AND tgtype=19))
        AND tgenabled IN ('O','A') AND NOT tgisinternal)<>7
    OR (SELECT count(*) FROM pg_class WHERE oid IN ('footvers.ad_debits'::regclass,'footvers.ad_funding'::regclass,
        'footvers.ad_prices'::regclass,'footvers.ad_tariff'::regclass,'footvers.deposit_requests'::regclass,
        'footvers.deposit_credits'::regclass,'footvers.ad_daily'::regclass)
      AND relrowsecurity AND NOT relforcerowsecurity AND relowner=(SELECT nspowner FROM pg_namespace WHERE nspname='footvers'))<>7
    THEN RAISE EXCEPTION 'footvers_ad_meter_missing'; END IF;
  IF (SELECT count(*) FROM pg_class WHERE oid IN ('footvers.subscription_plans'::regclass,
        'footvers.subscription_plan_history'::regclass,'footvers.subscription_interests'::regclass,
        'footvers.subscription_orders'::regclass,'footvers.subscription_intake'::regclass)
      AND relrowsecurity AND NOT relforcerowsecurity AND relowner=(SELECT nspowner FROM pg_namespace WHERE nspname='footvers'))<>5
    THEN RAISE EXCEPTION 'footvers_plan_storage_invalid'; END IF;
  FOREACH candidate IN ARRAY ARRAY[app,staff] LOOP
    IF has_schema_privilege(candidate,'footvers','USAGE,CREATE')
      OR NOT has_schema_privilege(candidate,'club','USAGE')
      OR has_function_privilege(candidate,'club.footvers_member_plans(uuid,bigint,uuid,text,timestamptz,text,jsonb)','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_member_orders(uuid,bigint,uuid,text,timestamptz,text,jsonb)','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_subscription_plans(text,text,jsonb)','EXECUTE')<>(candidate=staff)
      OR has_function_privilege(candidate,'club.footvers_subscription_history(text,text)','EXECUTE')<>(candidate=staff)
      OR has_function_privilege(candidate,member_call,'EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_wallet(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_ad_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[])','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean)','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_world_scans(uuid,bigint,uuid,text,timestamptz,text,text,text,uuid,boolean,bytea[],boolean,float8[])','EXECUTE')<>(candidate=app)
      OR has_schema_privilege(candidate,'footvers_worker','USAGE,CREATE')
      OR has_function_privilege(candidate,'footvers_worker.claim(text)','EXECUTE')
      OR has_function_privilege(candidate,'footvers_worker.finish(text,uuid,text,jsonb)','EXECUTE')
      OR has_function_privilege(candidate,'club.footvers_purge_scans()','EXECUTE')<>(candidate=app)
      OR has_function_privilege(candidate,'club.footvers_business_verification(text,text,jsonb)','EXECUTE')<>(candidate=staff)
      OR has_function_privilege(candidate,'club.footvers_advertising_admin(text,text,jsonb)','EXECUTE')<>(candidate=staff)
      OR EXISTS(SELECT 1 FROM pg_proc p WHERE p.pronamespace='footvers'::regnamespace
        AND has_function_privilege(candidate,p.oid,'EXECUTE'))
      OR has_function_privilege(candidate,'club.footvers_finance(text,text,jsonb)','EXECUTE')<>(candidate=staff)
      OR has_function_privilege(candidate,'club.footvers_page_admin(text,text,jsonb)','EXECUTE')<>(candidate=staff)
      OR has_function_privilege(candidate,'club.footvers_record_profile_credit(jsonb)','EXECUTE')
      OR has_function_privilege(candidate,'club.footvers_record_plan_credit(jsonb)','EXECUTE')
      OR has_function_privilege(candidate,'club.footvers_paid_term(text,uuid)','EXECUTE')
      OR has_function_privilege(candidate,'club.footvers_reserve_credit()','EXECUTE')
      THEN RAISE EXCEPTION 'footvers_page_grants_overlap'; END IF;
    FOREACH relation IN ARRAY ARRAY['club.footvers_credit_keys','club.footvers_profile_credits',
      'club.footvers_method_policy','club.footvers_method_history','footvers.cards','footvers.official_pages',
      'footvers.world_scans','footvers.world_scan_frames','footvers.world_scan_pilot','footvers.world_reconstructions',
      'footvers.subscription_plans','footvers.subscription_plan_history','footvers.subscription_interests',
      'footvers.subscription_orders','footvers.subscription_intake',
      'footvers.ad_preferences','footvers.ad_estimates','footvers.ad_control_history',
      'footvers.ad_funding','footvers.ad_debits','footvers.ad_prices','footvers.ad_tariff',
      'footvers.deposit_requests','footvers.deposit_credits','footvers.ad_daily',
      'footvers.business_checks','footvers.page_posts','footvers.business_events','footvers.page_receipts',
      'footvers.shared_matches','footvers.directory_opt_ins','footvers.page_follows','footvers.matches'] LOOP
      IF has_any_column_privilege(candidate,relation,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(candidate,relation,'DELETE,TRUNCATE,TRIGGER')
        THEN RAISE EXCEPTION 'footvers_profile_tables_must_remain_private'; END IF;
    END LOOP;
  END LOOP;
END $verify$;
COMMIT;
