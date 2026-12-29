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
SELECT set_config('lefteria.footvers_world_app_role', :'app_role', true);
SELECT set_config('lefteria.footvers_world_admin_role', :'admin_auth_role', true);
DO $guard$
DECLARE name text; role_row pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres','template0','template1')
    OR current_setting('lefteria.footvers_world_app_role')=current_setting('lefteria.footvers_world_admin_role')
    THEN RAISE EXCEPTION 'distinct_footvers_world_runtime_roles_required'; END IF;
  FOREACH name IN ARRAY ARRAY[current_setting('lefteria.footvers_world_app_role'),current_setting('lefteria.footvers_world_admin_role')]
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
      THEN RAISE EXCEPTION 'footvers_world_runtime_role_unsafe'; END IF;
  END LOOP;
END $guard$;

-- Apply after the ordinary fan, FootVers identity and FootVers control grants.
-- Neither runtime receives direct access to private records, financial evidence,
-- review helpers, relationship checks or the other audience's entry point.
GRANT USAGE ON SCHEMA club TO :"app_role", :"admin_auth_role";
REVOKE ALL ON TABLE footvers.footvers_businesses,footvers.footvers_campaigns,
  club.footvers_payment_issuers,club.footvers_payment_credits,club.footvers_payment_reversals,
  club.footvers_payment_checkpoints,
  club.footvers_settlements,footvers.footvers_meetups,footvers.footvers_presence_leases
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION
  club.footvers_record_payment(jsonb),club.footvers_check_settlement(),
  club.footvers_record_checkpoint(jsonb),club.footvers_invalidate_checkpoint(),
  club.footvers_checkpoint_authority(text,bytea),club.footvers_payment_window(text),
  club.footvers_guard_paid_change(),
  club.footvers_credit_matches(footvers.footvers_campaigns,bytea),
  club.footvers_unreversed_credit(footvers.footvers_campaigns,bytea),
  club.footvers_can_withdraw_meetup(text,uuid,footvers.footvers_meetups),
  club.footvers_friends(uuid,uuid),club.footvers_venue(text,uuid,timestamptz,uuid),
  club.footvers_end_friendship(),club.footvers_end_contact(),club.footvers_pause_presence(),
  club.footvers_pages(text,uuid,boolean,boolean),
  club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean),
  club.footvers_snapshot_content(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean),
  club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean),
  club.footvers_decide(text,uuid,uuid,jsonb,boolean,boolean),club.footvers_lock_pair(uuid,uuid),
  club.footvers_meeting(text,uuid,text,jsonb),club.footvers_consent(text,uuid,bigint,uuid,timestamptz,text,jsonb),
  club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),club.footvers_world_admin(text,text,jsonb)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.footvers_world_admin(text,text,jsonb) TO :"admin_auth_role";

DO $verify$
DECLARE
  app text:=current_setting('lefteria.footvers_world_app_role');
  admin_name text:=current_setting('lefteria.footvers_world_admin_role');
  candidate text; relation text; helper text; definer oid;
BEGIN
  -- The entry points and triggers must execute as the trusted migration owner.
  -- Invoker-only helpers inherit that identity, never the API connection's role.
  SELECT relowner INTO STRICT definer FROM pg_class WHERE oid='footvers.footvers_businesses'::regclass;
  IF EXISTS(SELECT 1 FROM pg_proc p WHERE p.oid IN (
      'club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure,
      'club.footvers_world_admin(text,text,jsonb)'::regprocedure,
      'club.footvers_end_friendship()'::regprocedure,'club.footvers_end_contact()'::regprocedure,
      'club.footvers_pause_presence()'::regprocedure,'club.footvers_record_payment(jsonb)'::regprocedure,
      'club.footvers_record_checkpoint(jsonb)'::regprocedure)
      AND (NOT p.prosecdef OR p.proowner<>definer OR
        replace(coalesce(array_to_string(p.proconfig,','),''),' ','')<>'search_path=pg_catalog,pg_temp'))
    THEN RAISE EXCEPTION 'footvers_world_invalid_owner_or_search_path'; END IF;
  IF NOT EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid='club.footvers_settlements'::regclass
      AND tgname='footvers_payment_required' AND tgfoid='club.footvers_check_settlement()'::regprocedure
      AND tgenabled IN ('O','A') AND NOT tgisinternal)
    THEN RAISE EXCEPTION 'footvers_payment_gate_missing'; END IF;
  FOREACH relation IN ARRAY ARRAY['club.footvers_payment_issuers','club.footvers_payment_credits',
      'club.footvers_payment_reversals'] LOOP
    -- Row changes (29) and statement-level truncation (32) both invalidate coverage.
    IF (SELECT count(*) FROM pg_trigger WHERE tgrelid=relation::regclass
        AND tgfoid='club.footvers_invalidate_checkpoint()'::regprocedure
        AND ((tgname='footvers_checkpoint_change' AND tgtype=29)
          OR (tgname='footvers_checkpoint_clear' AND tgtype=32))
        AND tgenabled IN ('O','A') AND NOT tgisinternal)<>2
      THEN RAISE EXCEPTION 'footvers_checkpoint_invalidation_missing'; END IF;
  END LOOP;
  IF (SELECT count(*) FROM pg_trigger WHERE tgname='footvers_checkpoint_required'
      AND tgfoid='club.footvers_guard_paid_change()'::regprocedure
      AND ((tgrelid='club.footvers_settlements'::regclass AND tgtype=7)
        OR (tgrelid='footvers.footvers_meetups'::regclass AND tgtype=23))
      AND tgenabled IN ('O','A') AND NOT tgisinternal)<>2
    THEN RAISE EXCEPTION 'footvers_checkpoint_write_gate_missing'; END IF;
  IF NOT has_function_privilege(definer,'identity.assert_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(definer,'club.fan_network_active(uuid)','EXECUTE')
    OR NOT has_function_privilege(definer,'club.fan_network_hidden(uuid,uuid)','EXECUTE')
    THEN RAISE EXCEPTION 'footvers_world_authority_prerequisite_missing'; END IF;
  FOREACH candidate IN ARRAY ARRAY[app,admin_name] LOOP
    IF NOT has_schema_privilege(candidate,'club','USAGE')
      OR has_function_privilege(candidate,'club.footvers_world_admin(text,text,jsonb)','EXECUTE')<>(candidate=admin_name)
      OR has_function_privilege(candidate,'club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')<>(candidate=app)
      THEN RAISE EXCEPTION 'footvers_world_runtime_authority_overlap'; END IF;
    FOREACH relation IN ARRAY ARRAY['footvers.footvers_businesses','footvers.footvers_campaigns','club.footvers_settlements',
      'club.footvers_payment_issuers','club.footvers_payment_credits','club.footvers_payment_reversals',
      'club.footvers_payment_checkpoints',
      'footvers.footvers_meetups','footvers.footvers_presence_leases'] LOOP
      IF has_any_column_privilege(candidate,relation,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(candidate,relation,'DELETE,TRUNCATE,TRIGGER')
        OR NOT EXISTS(SELECT 1 FROM pg_class WHERE oid=relation::regclass AND relrowsecurity
          AND NOT relforcerowsecurity AND relowner=definer)
        THEN RAISE EXCEPTION 'footvers_world_private_table_exposed'; END IF;
    END LOOP;
    FOREACH helper IN ARRAY ARRAY['club.footvers_operator(text,text)','club.footvers_enabled(text,text)',
      'club.footvers_record_payment(jsonb)','club.footvers_check_settlement()',
      'club.footvers_record_checkpoint(jsonb)','club.footvers_invalidate_checkpoint()',
      'club.footvers_checkpoint_authority(text,bytea)','club.footvers_payment_window(text)',
      'club.footvers_guard_paid_change()',
      'club.footvers_credit_matches(footvers.footvers_campaigns,bytea)',
      'club.footvers_unreversed_credit(footvers.footvers_campaigns,bytea)',
      'club.footvers_can_withdraw_meetup(text,uuid,footvers.footvers_meetups)',
      'club.footvers_friends(uuid,uuid)','club.footvers_venue(text,uuid,timestamptz,uuid)',
      'club.footvers_end_friendship()','club.footvers_end_contact()','club.footvers_pause_presence()',
      'club.footvers_pages(text,uuid,boolean,boolean)',
      'club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean)',
      'club.footvers_snapshot_content(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean)',
      'club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean)',
      'club.footvers_decide(text,uuid,uuid,jsonb,boolean,boolean)','club.footvers_lock_pair(uuid,uuid)',
      'club.footvers_meeting(text,uuid,text,jsonb)','club.footvers_consent(text,uuid,bigint,uuid,timestamptz,text,jsonb)'] LOOP
      IF NOT has_function_privilege(definer,helper,'EXECUTE')
        THEN RAISE EXCEPTION 'footvers_world_owner_missing_internal_access'; END IF;
      IF has_function_privilege(candidate,helper,'EXECUTE')
        THEN RAISE EXCEPTION 'footvers_world_private_helper_exposed'; END IF;
    END LOOP;
  END LOOP;
END $verify$;
COMMIT;
