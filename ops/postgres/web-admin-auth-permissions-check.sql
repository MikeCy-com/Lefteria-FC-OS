\set ON_ERROR_STOP on
\set ECHO none

-- Connect as the dedicated auth role to a disposable test database, with both
-- -v admin_auth_role=<auth-role> and -v app_role=<mobile-role>. Every probe write
-- is rolled back. No credentials or existing account/profile values are output.
\if :{?admin_auth_role}
\else
  \echo 'admin_auth_role is required.'
  DO $required$ BEGIN RAISE EXCEPTION 'admin_auth_operator_input_required'; END; $required$;
\endif
\if :{?app_role}
\else
  \echo 'app_role is required to verify the mobile credential boundary.'
  DO $required$ BEGIN RAISE EXCEPTION 'admin_auth_operator_input_required'; END; $required$;
\endif
BEGIN;
SELECT set_config('lefteria.admin_auth_role', :'admin_auth_role', true) AS admin_auth_role_setting,
       set_config('lefteria.mobile_runtime_role', :'app_role', true) AS mobile_runtime_role_setting
\gset
\ir media-registry-permissions-check.sql
\ir admin-club-lock-boundary.sql
\ir admin-self-profile-boundary.sql
\ir admin-managed-status-boundary.sql
\ir admin-managed-role-boundary.sql
\ir admin-contact-email-boundary.sql
\ir admin-self-photo-boundary.sql
\ir pos-catalog-reader-boundary.sql
\ir pos-inbox-reader-boundary.sql
\ir pos-category-writer-boundary.sql
\ir pos-product-writer-boundary.sql
\ir admin-audience-directory-boundary.sql
\ir admin-group-create-boundary.sql
\ir admin-player-directory-boundary.sql
\ir admin-group-roster-boundary.sql
\ir admin-roster-assignment-boundary.sql
\ir admin-coach-directory-boundary.sql
\ir admin-coach-assignment-boundary.sql
\ir admin-native-coach-boundary.sql
\ir admin-announcement-drafts-boundary.sql
\ir app-announcement-publishing-boundary.sql

DO $checks$
DECLARE
  auth_role pg_roles%ROWTYPE;
  mobile_name text := current_setting('lefteria.mobile_runtime_role');
  denied boolean;
  target text;
  target_id oid;
  probe_id uuid := gen_random_uuid();
  probe_admin uuid;
  probe_digest text := replace(gen_random_uuid()::text,'-','') || replace(gen_random_uuid()::text,'-','');
  probe_bucket text := replace(gen_random_uuid()::text,'-','') || replace(gen_random_uuid()::text,'-','');
  probe_time timestamptz := clock_timestamp();
BEGIN
  IF current_user<>current_setting('lefteria.admin_auth_role') OR current_user=mobile_name
      OR current_database() IN ('postgres','template0','template1') THEN
    RAISE EXCEPTION 'Connect as the distinct unprivileged admin-auth role in a disposable rewrite database';
  END IF;
  SELECT * INTO STRICT auth_role FROM pg_roles WHERE rolname=current_user;
  IF NOT auth_role.rolcanlogin OR auth_role.rolinherit OR auth_role.rolsuper OR auth_role.rolcreatedb
      OR auth_role.rolcreaterole OR auth_role.rolreplication OR auth_role.rolbypassrls
      OR EXISTS (SELECT 1 FROM pg_auth_members WHERE member=auth_role.oid OR roleid=auth_role.oid)
      OR EXISTS (SELECT 1 FROM pg_database WHERE datdba=auth_role.oid)
      OR EXISTS (SELECT 1 FROM pg_namespace WHERE nspowner=auth_role.oid AND nspname !~ '^pg_')
      OR EXISTS (SELECT 1 FROM pg_class WHERE relowner=auth_role.oid AND relpersistence<>'t')
      OR EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
                  WHERE p.proowner=auth_role.oid AND n.nspname !~ '^pg_' AND n.nspname<>'information_schema') THEN
    RAISE EXCEPTION 'Admin-auth role attributes, ownership or memberships are unsafe';
  END IF;
  IF has_database_privilege(current_user,current_database(),'CREATE') OR has_database_privilege(current_user,current_database(),'TEMP')
      OR has_schema_privilege(current_user,'migration','USAGE')
      OR EXISTS (SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
                  AND has_schema_privilege(current_user,n.oid,'CREATE')) THEN
    RAISE EXCEPTION 'Admin-auth role has DDL or migration privileges';
  END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'club.read_public_first_team_live_match()','EXECUTE')
    OR has_function_privilege(current_user,'hub.current_training_lesson_bands(integer,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_academy_lesson_continue_read_v2(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.valid_training_passing_definition(jsonb)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.valid_training_passing_definition(jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_passing_policy_available(integer,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_passing_policy_available(integer,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_review_training_passing_scenario(text,text,uuid,integer,integer,text,text,text,text,text,jsonb,text,uuid,uuid,text,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_review_training_passing_scenario(text,text,uuid,integer,integer,text,text,text,text,text,jsonb,text,uuid,uuid,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.current_training_passing_scenario(uuid,integer,text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_map_training_passing_unit(text,uuid,uuid,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_map_training_passing_unit(text,uuid,uuid,uuid,boolean)','EXECUTE')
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
    OR NOT has_function_privilege(current_user,'hub.read_admin_scoped_training_progress(text,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_admin_scoped_training_progress(text,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.capture_training_unit_origin()','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.read_admin_player_training_progress(text,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_admin_player_training_progress(text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_staff_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_staff_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_staff_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_staff_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_educational_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_educational_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_educational_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_educational_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_educational_celebration_receipts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_educational_celebration_receipts','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_educational_celebration_receipts','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_educational_celebration_receipts','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.authorize_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_educational_achievement_evidence(uuid,timestamptz)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.authorize_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.authorize_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_training_passing_material(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_material_push_eligible(uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_fan_material_push_eligible(uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_material_push_target(text,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.enqueue_training_material_push(text,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.recheck_training_material_push(uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.scan_training_material_push(integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.claim_training_material_push(integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.finish_training_material_push(uuid,uuid,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.recheck_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.may_dispatch_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_material_push_quiet_open(text,integer,integer,timestamptz)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_material_push_timezone_valid(text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_material_push_policy_open(uuid)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_material_push_scan_state','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_material_push_scan_state','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_material_push_queue','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_material_push_queue','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_fan_material_push_devices','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_fan_material_push_devices','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_material_push_preferences','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_material_push_preferences','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_material_acknowledgments','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_material_acknowledgments','SELECT,INSERT,UPDATE,REFERENCES')
    OR NOT has_function_privilege(current_user,'hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_schedule_revocations','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_schedule_revocations','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_cohort_schedule_revocations','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_cohort_schedule_revocations','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.run_training_cohort_schedule()','EXECUTE')
    OR has_function_privilege(current_user,'hub.expire_training_cohort_demand()','EXECUTE')
    OR has_function_privilege(current_user,'hub.queue_training_cohort_brief_internal(uuid,text,text,text,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_schedule_approvals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_schedule_approvals','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_cohort_schedule_runs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_schedule_runs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.run_training_cohort_schedule()','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.expire_training_cohort_demand()','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.queue_training_cohort_brief_internal(uuid,text,text,text,text)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_cohort_schedule_approvals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_cohort_schedule_approvals','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_cohort_schedule_runs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_cohort_schedule_runs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_cohort_release_current()','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_cohort_release_current()','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_cohort_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_cohort_release_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.record_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.admin_queue_training_cohort_brief(text,text,text,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_cohort_demand_signals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_demand_signals','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_cohort_demand_briefs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_cohort_demand_briefs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.record_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_queue_training_cohort_brief(text,text,text,text)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_cohort_demand_signals','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_cohort_demand_signals','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_cohort_demand_briefs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_cohort_demand_briefs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_passing_focus_v1(integer,integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_training_passing_history(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_passing_history(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_passing_material(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_passing_history(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_passing_material(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_passing_game(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_passing_game(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_training_passing_verifier_authority(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.record_training_passing_result(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid,uuid,text,text,integer,integer,integer,integer,integer,integer,integer)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_passing_results','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_passing_results','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_passing_results','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_passing_results','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_passing_unit_mappings','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_passing_unit_mappings','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_passing_unit_mappings','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_passing_unit_mappings','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_passing_runs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_passing_runs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_passing_runs','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_passing_runs','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.current_training_passing_scenario(uuid,integer,text,text,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_passing_scenario_versions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_passing_scenario_versions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_passing_scenario_versions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_passing_scenario_versions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_passing_scenario_decisions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_passing_scenario_decisions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,'hub.training_passing_scenario_decisions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_passing_scenario_decisions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_quiz_fingerprint(uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_quiz_fingerprint(uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.current_training_unit_version(integer,text,text,text,integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.current_training_unit_version(integer,text,text,text,integer)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_review_training_unit(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_review_training_unit(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_fan_legacy_start(uuid,uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_fan_legacy_cutovers','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_fan_legacy_cutovers','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_academy_legacy_start(uuid,uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_academy_legacy_cutovers','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_academy_legacy_cutovers','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_fan_auto_release_gate()','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_auto_fan_authority(uuid,integer,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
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
    OR has_table_privilege(current_user,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(current_user,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(current_user,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(current_user,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(current_user,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.training_fan_auto_release_gate()','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_auto_fan_authority(uuid,integer,text)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_academy_auto_release_gate()','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_auto_academy_authority(text,integer,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_academy_auto_legacy_clear(uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.process_due_training_academy_auto_release(integer)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.process_due_training_fan_auto_release(integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_quiz_notice_gate()','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_queue_quiz_notice()','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.prepare_training_quiz_notices(text,integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.prepare_training_academy_youth_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.process_due_training_academy_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.process_due_training_fan_quiz_notices(integer)','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(mobile_name,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(mobile_name,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(mobile_name,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(mobile_name,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(mobile_name,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(mobile_name,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_project_lesson_ready(jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_record_lesson_ready()','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_lesson_ready_notices','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_lesson_ready_notices','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.training_project_lesson_ready(jsonb)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_record_lesson_ready()','EXECUTE')
    OR has_table_privilege(mobile_name,'hub.training_lesson_ready_notices','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,'hub.training_lesson_ready_notices','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.recover_training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.recover_training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.release_training_reclassified_unit(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.release_training_reclassified_unit(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_unit_assessment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_unit_assessment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.advance_training_unit(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.advance_training_unit(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_delivery_with_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_function_privilege(current_user,'hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_delivery_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_delivery_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_unit_assessments','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_unit_assessments','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_learner_units','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_learner_units','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_unit_lesson_completions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_unit_lesson_completions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_unit_versions','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_unit_versions','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(mobile_name,'hub.current_training_lesson_bands(integer,text)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_lesson_band_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_lesson_band_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR NOT has_function_privilege(current_user,'hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_age_policy_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_age_policy_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR NOT has_function_privilege(current_user,'hub.admin_select_training_learner(text,text,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_select_training_learner(text,text,text,text)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean)','EXECUTE')
    OR NOT has_function_privilege(current_user,'hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_review_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_review_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_fan_age_reviews','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_fan_age_reviews','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_fan_review_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_fan_review_events','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'hub.training_legacy_snapshot(uuid,text)','EXECUTE')
    OR has_function_privilege(current_user,'hub.admin_review_training_legacy(text,uuid,text,text,text,uuid,boolean)','EXECUTE')
    OR has_function_privilege(current_user,'hub.reconcile_training_legacy(uuid,bigint,uuid,text,text,timestamptz)','EXECUTE')
    OR has_table_privilege(current_user,'hub.training_legacy_reviews','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_legacy_reviews','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(current_user,'hub.training_legacy_links','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'hub.training_legacy_links','SELECT,INSERT,UPDATE,REFERENCES')
  THEN RAISE EXCEPTION 'Training Hub human review authority exposed prematurely'; END IF;
  IF has_function_privilege(mobile_name,'identity.write_admin_own_name(text,text,text)','EXECUTE')
      OR has_function_privilege(mobile_name,'identity.write_admin_own_password(text,text,text)','EXECUTE')
      OR NOT has_function_privilege(current_user,'identity.write_admin_own_name(text,text,text)','EXECUTE')
      OR NOT has_function_privilege(current_user,'identity.write_admin_own_password(text,text,text)','EXECUTE')
      OR EXISTS(
        SELECT 1 FROM pg_proc p WHERE p.oid IN (
          'identity.write_admin_own_name(text,text,text)'::regprocedure,
                  'identity.read_admin_own_contact_email(text)'::regprocedure,
                  'identity.write_admin_own_contact_email(text,text,text)'::regprocedure,
                  'identity.read_admin_own_profile_photo(text)'::regprocedure,
                  'identity.write_admin_own_profile_photo(text,bytea)'::regprocedure,
          'identity.write_admin_own_password(text,text,text)'::regprocedure
        ) AND (NOT p.prosecdef OR
          EXISTS(SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
            WHERE a.grantee=0 AND a.privilege_type='EXECUTE'))
      ) THEN
    RAISE EXCEPTION 'Self-profile function grants or SECURITY DEFINER boundary invalid';
  END IF;
  IF has_column_privilege(mobile_name,'identity.admin_accounts','password_hash','SELECT')
      OR has_any_column_privilege(mobile_name,'identity.admin_sessions','SELECT,INSERT,UPDATE,REFERENCES')
      OR has_any_column_privilege(mobile_name,'identity.admin_auth_rate_buckets','SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(mobile_name,'identity.admin_sessions','DELETE,TRUNCATE,TRIGGER')
      OR has_table_privilege(mobile_name,'identity.admin_auth_rate_buckets','DELETE,TRUNCATE,TRIGGER') THEN
    RAISE EXCEPTION 'Mobile runtime can access web-admin credentials or authentication state';
  END IF;
  -- The private editorial content and evidence are only reachable through
  -- the fixed current-session WebAdmin wrapper, not by either role directly.
  IF NOT has_function_privilege(current_user,'hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_proc p
      CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
      WHERE p.oid='hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean)'::regprocedure
        AND acl.privilege_type='EXECUTE'
        AND acl.grantee NOT IN (p.proowner, (SELECT oid FROM pg_roles WHERE rolname=current_user)))
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['hub.training_academy_adult_lesson_revisions',
                                         'hub.training_academy_adult_lesson_approvals']) AS t(name)
      WHERE NOT row_security_active(t.name::regclass)
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_any_column_privilege(mobile_name,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,t.name,'DELETE,TRUNCATE,TRIGGER')
        OR has_table_privilege(mobile_name,t.name,'DELETE,TRUNCATE,TRIGGER'))
  THEN RAISE EXCEPTION 'Invalid restricted Academy adult editorial permissions'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_proc p
      CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
      WHERE p.oid='hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text)'::regprocedure
        AND acl.privilege_type='EXECUTE'
        AND acl.grantee NOT IN (p.proowner, (SELECT oid FROM pg_roles WHERE rolname=current_user)))
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['hub.training_academy_adult_publication_events']) AS t(name)
      WHERE NOT row_security_active(t.name::regclass)
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_any_column_privilege(mobile_name,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,t.name,'DELETE,TRUNCATE,TRIGGER')
        OR has_table_privilege(mobile_name,t.name,'DELETE,TRUNCATE,TRIGGER'))
  THEN RAISE EXCEPTION 'Invalid restricted Academy adult publication permissions'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean)','EXECUTE')
    OR EXISTS (SELECT 1 FROM pg_proc p
      CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
      WHERE p.oid='hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean)'::regprocedure
        AND acl.privilege_type='EXECUTE'
        AND (acl.grantee NOT IN (p.proowner, (SELECT oid FROM pg_roles WHERE rolname=current_user))
          OR (acl.grantee<>(p.proowner) AND acl.is_grantable)))
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['hub.training_academy_adult_learner_release',
                                         'hub.training_academy_adult_learner_release_events']) AS t(name)
      WHERE NOT row_security_active(t.name::regclass)
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_any_column_privilege(mobile_name,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,t.name,'DELETE,TRUNCATE,TRIGGER')
        OR has_table_privilege(mobile_name,t.name,'DELETE,TRUNCATE,TRIGGER'))
  THEN RAISE EXCEPTION 'Invalid restricted Academy adult learner release permissions'; END IF;
  IF EXISTS (SELECT 1 FROM unnest(ARRAY[
      'hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean)',
      'hub.admin_enable_training_academy_paired_cutoff(text,integer,integer,text,integer,uuid,uuid,boolean)'
    ]) room(fn)
      WHERE NOT has_function_privilege(current_user,room.fn,'EXECUTE')
        OR has_function_privilege(mobile_name,room.fn,'EXECUTE')
        OR EXISTS(SELECT 1 FROM pg_proc p
          CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
          WHERE p.oid=room.fn::regprocedure AND acl.privilege_type='EXECUTE'
            AND (acl.grantee NOT IN(p.proowner,(SELECT oid FROM pg_roles WHERE rolname=current_user))
              OR (acl.grantee<>p.proowner AND acl.is_grantable))))
    OR has_function_privilege(current_user,'hub.admin_manage_training_academy_youth_cutoff(text,text,boolean,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_manage_training_academy_youth_cutoff(text,text,boolean,uuid)','EXECUTE')
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['hub.training_academy_continuation_preparation_events',
        'hub.training_academy_youth_cutoff_decision','hub.training_academy_paired_cutoff_events']) AS t(name)
      WHERE NOT row_security_active(t.name::regclass)
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_any_column_privilege(mobile_name,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,t.name,'DELETE,TRUNCATE,TRIGGER')
        OR has_table_privilege(mobile_name,t.name,'DELETE,TRUNCATE,TRIGGER'))
  THEN RAISE EXCEPTION 'Invalid restricted Academy paired cutoff permissions'; END IF;
  IF NOT row_security_active('club.development_goal_family_shares')
    OR has_table_privilege(current_user,'club.development_goal_family_shares','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(current_user,'club.development_goal_family_shares','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(current_user,'club.academy_verified_official_statistics(text,text)','EXECUTE')
    OR has_function_privilege(current_user,'club.read_mobile_athletic_goals(uuid,bigint,uuid,text,text,timestamptz,text)','EXECUTE')
    OR EXISTS (SELECT 1 FROM (VALUES
      ('club.read_admin_goal_family_shares(text,text,text)'),
      ('club.set_admin_goal_family_share(text,text,text,uuid,uuid,integer,integer,boolean)')) AS f(signature)
      WHERE NOT has_function_privilege(current_user,f.signature,'EXECUTE')
        OR has_function_privilege(mobile_name,f.signature,'EXECUTE'))
  THEN RAISE EXCEPTION 'Invalid restricted athletic goal sharing permissions'; END IF;
  -- The owner-only slug foundation must not grant even the admin-auth
  -- connection direct table access or the invoker claim capability.
  IF has_function_privilege(current_user,'public_content.claim_news_slug(text,text,text,bigint)','EXECUTE')
    OR has_function_privilege(mobile_name,'public_content.claim_news_slug(text,text,text,bigint)','EXECUTE')
    OR EXISTS (SELECT 1 FROM unnest(ARRAY['public_content.news_slug_aliases','public_content.news_slug_current']) AS t(name)
      WHERE has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_any_column_privilege(mobile_name,t.name,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,t.name,'DELETE,TRUNCATE,TRIGGER')
        OR has_table_privilege(mobile_name,t.name,'DELETE,TRUNCATE,TRIGGER'))
  THEN RAISE EXCEPTION 'Owner-only news slug registry privilege leak'; END IF;
  denied := false;
  BEGIN EXECUTE format('SET LOCAL ROLE %I',mobile_name);
  EXCEPTION WHEN insufficient_privilege THEN denied := true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Admin-auth role can assume the mobile runtime role'; END IF;
  IF EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
              WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef
                AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE')
                AND p.oid NOT IN ('club.footvers_manage_settings(text,text,jsonb)'::regprocedure,
                  'club.footvers_world_admin(text,text,jsonb)'::regprocedure,
                  -- The optional FootVers grant scripts remain separate. Only these exact routines are recognized.
                  'academy_pricing.admin_card(text,boolean,uuid,text,text,integer[],integer,integer,integer,boolean)'::regprocedure,
                  'club.first_team_description_publication(text,text,bigint,bigint,boolean,text,text)'::regprocedure,
                  'club.footvers_report_queue(text,text,integer)'::regprocedure,
                  'club.footvers_safety_queue(text,text,integer)'::regprocedure,
                  'club.footvers_safety_inbox(text,text,text,uuid)'::regprocedure,
                  'club.footvers_safety_action(text,text,uuid,integer,text)'::regprocedure,
                  'club.footvers_report_dismiss(text,text,uuid,integer,uuid)'::regprocedure,
                  'club.footvers_business_verification(text,text,jsonb)'::regprocedure,
                  'club.footvers_advertising_admin(text,text,jsonb)'::regprocedure,
                  'club.footvers_finance(text,text,jsonb)'::regprocedure,
                  'club.footvers_subscription_plans(text,text,jsonb)'::regprocedure,
                  'club.footvers_subscription_history(text,text)'::regprocedure,
                  'club.footvers_page_admin(text,text,jsonb)'::regprocedure,
                  'media.stage_website_page_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_website_page_asset(text,uuid,text)'::regprocedure,
                  'media.stage_news_draft_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_news_draft_asset(text,uuid,text)'::regprocedure,
                  'media.stage_news_article_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_news_article_asset(text,uuid,text)'::regprocedure,
                  'media.stage_sponsorship_asset(text,text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_sponsorship_asset(text,uuid,text)'::regprocedure,
                  'media.stage_club_image_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_club_image_asset(text,uuid,text)'::regprocedure,
                  'media.stage_pos_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_pos_product_asset(text,uuid,text)'::regprocedure,
                  'media.stage_shop_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_shop_product_asset(text,uuid,text)'::regprocedure,
                  'media.read_admin_shop_product_images(text,text)'::regprocedure,
                  'media.save_shop_product_image(text,text,text,bigint,uuid,text)'::regprocedure,
                  'media.stage_academy_group_photo(text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                  'media.read_admin_academy_group_photo(text,text)'::regprocedure,
                  'media.read_admin_academy_group_photo_asset(text,uuid,text)'::regprocedure,
                  'media.save_academy_group_photo(text,text,bigint,uuid,text)'::regprocedure,
                  'identity.founding_admin_setup_available()'::regprocedure,
                  'identity.admin_academy_office(text,text,jsonb)'::regprocedure,
                  'identity.enroll_admin_academy_registration(text,jsonb)'::regprocedure,
                  'identity.admin_academy_guardian_proof(text,text,jsonb)'::regprocedure,
                  'hub.read_admin_scoped_training_progress(text,text,text)'::regprocedure,
                  'hub.read_admin_player_training_progress(text,text,text)'::regprocedure,
                  'hub.read_admin_player_training_unit_timing(text,text,text)'::regprocedure,
                  'hub.read_admin_player_training_unit_history(text,text,text,integer,integer)'::regprocedure,
                  'hub.admin_queue_training_cohort_brief(text,text,text,text)'::regprocedure,
                  'hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text)'::regprocedure,
                  'hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean)'::regprocedure,
                  'hub.admin_enable_training_academy_paired_cutoff(text,integer,integer,text,integer,uuid,uuid,boolean)'::regprocedure,
                  'hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean)'::regprocedure,
                  'hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean)'::regprocedure,
                  'hub.admin_select_training_learner(text,text,text,text)'::regprocedure,
                  'hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean)'::regprocedure,
                  'hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)'::regprocedure,
                  'hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
                  'hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)'::regprocedure,
                  'hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)'::regprocedure,
                  'hub.admin_training_school_settings_history(text,text,text,integer)'::regprocedure,
                  'hub.read_playerx_progress(text,text)'::regprocedure,
                  'hub.search_playerx_learners(text,text,text,text,text,integer,integer)'::regprocedure,
                  'hub.read_playerx_learner(text,text,uuid)'::regprocedure,
                  'hub.change_playerx_access(text,text,uuid,text,text,bigint)'::regprocedure,
                  'zev.admin_read_monitor(text)'::regprocedure,
                  'zev.admin_configure_monitor(text,boolean,integer,bigint)'::regprocedure,
                  'zev.admin_enqueue_monitor(text,uuid)'::regprocedure,
                  'zev.admin_cancel_monitor(text,uuid)'::regprocedure,
                  'zev.admin_read_brain(text,text,text)'::regprocedure,
                     'zev.admin_read_team(text)'::regprocedure,
                     'zev.admin_configure_team(text,bigint,jsonb,jsonb)'::regprocedure,
                     'zev.admin_reserve_meeting(text,uuid,bigint,uuid,text,text)'::regprocedure,
                     'zev.admin_finish_meeting(text,uuid,jsonb)'::regprocedure,
                  'zev.admin_put_brain_knowledge(text,uuid,bigint,text,text,text,text,text,text,date)'::regprocedure,
                  'zev.admin_create_brain_plan(text,uuid,text,text,text,text)'::regprocedure,
                  'zev.admin_finish_brain_plan(text,uuid,text)'::regprocedure,
                  'zev.admin_read_actions(text)'::regprocedure,
                  'zev.admin_execute_action(text,uuid,uuid,text,date,text,bigint,boolean)'::regprocedure,
                  'zev.admin_read_debtors(text,date,integer)'::regprocedure,
                  'zev.admin_read_research(text)'::regprocedure,
                  'zev.admin_reserve_research(text,uuid,text)'::regprocedure,
                  'zev.admin_finish_research(text,uuid,integer,jsonb)'::regprocedure,
                  'zev.admin_import_research(text,uuid,text)'::regprocedure,
                  'zev.admin_read_research_schedule(text)'::regprocedure,
                  'zev.admin_configure_research_schedule(text,bigint,boolean,text,integer)'::regprocedure,
                  'zev.admin_read_engineering(text)'::regprocedure,
                  'zev.admin_reserve_engineering(text,uuid)'::regprocedure,
                  'zev.admin_finish_engineering(text,uuid,text,jsonb)'::regprocedure,
                  'zev.admin_read_cycles(text)'::regprocedure,
                  'zev.admin_enqueue_cycle(text,uuid,uuid,integer,text,integer,integer)'::regprocedure,
                  'zev.admin_claim_cycle(text,uuid,uuid,integer)'::regprocedure,
                  'zev.admin_finish_cycle(text,uuid,integer,uuid,text,text)'::regprocedure,
                  'zev.admin_control_cycle(text,uuid,integer,text)'::regprocedure,
                  'zev.admin_read_cycle_builds(text)'::regprocedure,
                  'zev.admin_record_cycle_build(text,text,text,text,text)'::regprocedure,
                  'zev.admin_read_cycle_publications(text)'::regprocedure,
                  'zev.admin_record_cycle_publication(text,uuid,integer,integer,text,text,text,text)'::regprocedure,
                  'zev.admin_finish_cycle_with_build(text,uuid,integer,uuid,text,jsonb)'::regprocedure,
                  'zev.admin_read_build_dispatches(text)'::regprocedure,
                  'zev.admin_read_publication_dispatches(text)'::regprocedure,
                  'zev.admin_approve_publication_dispatch(text,uuid,integer,text,text)'::regprocedure,
                  'zev.admin_claim_followup(text,uuid,uuid,integer,text,text)'::regprocedure,
                  'zev.admin_finish_followup(text,uuid,uuid,integer,text,text)'::regprocedure,
                  'zev.admin_finish_followup_with_build(text,uuid,uuid,integer,text,jsonb)'::regprocedure,
                  'zev.admin_read_preview_release_status(text)'::regprocedure,
                  'zev.admin_read_preview_release_requests(text)'::regprocedure,
                  'zev.admin_create_preview_release_request(text,uuid,uuid,text,bigint,bigint,text,text)'::regprocedure,
                  'zev.admin_cancel_preview_release_request(text,uuid)'::regprocedure,
                  'zev.admin_read_cycle_history(text)'::regprocedure,
                  'zev.admin_read_native_evidence(text)'::regprocedure,
                  'hub.read_playerx_agents(text,text)'::regprocedure,
                  'hub.configure_playerx_agent(text,text,text,bigint,boolean,smallint,smallint,text)'::regprocedure,
                  'hub.run_playerx_agent(text,text,text,bigint,uuid)'::regprocedure,
                  'hub.read_admin_playerx_reading(text,text)'::regprocedure,
                  'hub.configure_playerx_reading(text,text,text,integer,bigint,boolean)'::regprocedure,
                  'hub.admin_playerx_studio(text,text,jsonb)'::regprocedure,
                  'hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb)'::regprocedure,
                  'hub.playerx_catalog(text,text,text,text,text,text,integer)'::regprocedure,
                  'hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean)'::regprocedure,
                  'hub.admin_playerx_payments(text,integer,boolean)'::regprocedure,
                  'hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
                  'hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
                  'hub.admin_training_school_group_calendar_history(text,text,integer)'::regprocedure,
                  'hub.admin_training_school_player_calendar_history(text,text,integer)'::regprocedure,
                  'identity.create_founding_admin(uuid,text,text,text)'::regprocedure,
                  'identity.create_managed_admin(text,uuid,text,text,text,text,text[])'::regprocedure,
                  'identity.set_managed_admin_status(text,uuid,text,boolean,boolean)'::regprocedure,
                  'identity.reset_managed_admin_password(text,text,uuid,text,boolean,text)'::regprocedure,
                  'marketing.read_campaign_drafts(text,text,integer,integer)'::regprocedure,
                  'marketing.read_website_contact_inbox(text,text,integer,integer)'::regprocedure,
                  'marketing.archive_website_contact(text,text,uuid,boolean,boolean)'::regprocedure,
                  'marketing.social_authorization_begin(text,text,text)'::regprocedure,
                  'marketing.social_authorization_consume(text,text)'::regprocedure,
                  'marketing.social_authorization_stage(text,text,text,jsonb)'::regprocedure,
                  'club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid)'::regprocedure,
                  'club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer)'::regprocedure,
                  'club.fan_network_review(text,text,text,uuid,integer,boolean,integer)'::regprocedure,
                  'club.fan_message_policy(text,integer,boolean)'::regprocedure,
                  'club.fan_social_moderate(text,text,uuid,integer,uuid,boolean,text,integer)'::regprocedure,
                  'club.fan_social_moderator_media(text,uuid,integer,uuid,text)'::regprocedure,
                  'club.fan_content_policy(text,text,integer,text[],text[])'::regprocedure,
                  'marketing.fan_feed_mix_admin(text,text,text,integer,jsonb)'::regprocedure,
                  'marketing.fan_ad_admin(text,text,text,uuid,integer,jsonb,bytea)'::regprocedure,
                  'marketing.fan_ad_admin_image(text,text,uuid,integer)'::regprocedure,
                  'marketing.social_settings_read(text,text)'::regprocedure,
                  'marketing.social_authorization_select(text,text,text)'::regprocedure,
                  'marketing.social_connection_disconnect(text,text,uuid,integer)'::regprocedure,
                  'marketing.read_social_post_plans(text,text,timestamptz,timestamptz)'::regprocedure,
                  'marketing.save_social_post_plan(text,text,uuid,integer,text,timestamptz,jsonb,boolean)'::regprocedure,
                  'marketing.read_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.prepare_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.cancel_held_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.approve_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.save_campaign_draft(text,text,uuid,integer,text,text,text,date,date,bigint,text,text[],text,boolean)'::regprocedure,
                  'identity.change_managed_admin_role(text,uuid,text,boolean,text)'::regprocedure,
                  'identity.lock_admin_login_account(uuid,text,text)'::regprocedure,
                  'identity.admin_sms_required(uuid)'::regprocedure,
                  'identity.admin_sms_session_allowed(uuid,uuid)'::regprocedure,
                  'identity.read_admin_own_sms_setting(text)'::regprocedure,
                  'identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer,text,text)'::regprocedure,
                  'identity.mark_admin_sms_delivered(text)'::regprocedure,
                  'identity.complete_admin_sms_challenge(text,text,text,text,uuid,text,text)'::regprocedure,
                  'identity.write_admin_own_name(text,text,text)'::regprocedure,
                  'identity.write_admin_own_password(text,text,text)'::regprocedure,
                  'identity.read_admin_own_contact_email(text)'::regprocedure,
                  'identity.write_admin_own_contact_email(text,text,text)'::regprocedure,
                  'identity.read_admin_own_profile_photo(text)'::regprocedure,
                  'identity.write_admin_own_profile_photo(text,bytea)'::regprocedure,
                  'identity.lock_admin_club_authority(text,text)'::regprocedure,
                   'public_content.current_sponsorship_exists(text,text,text)'::regprocedure,
                  'pos.read_admin_catalog(text,text)'::regprocedure,
                  'pos_cashier.read_admin_pos_sites(text,text)'::regprocedure,
                  'pos_cashier.read_admin_pos_site_sales(text,text,text)'::regprocedure,
                  'pos.write_admin_category(text,text,text,text,boolean,bigint)'::regprocedure,
                  'pos.write_admin_product(text,text,text,text,text,text,boolean,bigint,jsonb)'::regprocedure,
                  'club.read_admin_audiences(text,text)'::regprocedure,
                  'club.read_admin_calendar_month(text,text,date)'::regprocedure,
                  'club.create_admin_group(text,text,text,text)'::regprocedure,
                  'club.create_admin_group_with_profile(text,text,text,text,uuid,jsonb)'::regprocedure,
                  'club.create_admin_academy_location_group_with_profile(text,text,text,uuid,jsonb,uuid)'::regprocedure,
                  'club.rename_admin_group(text,text,text,text,text)'::regprocedure,
                  'club.read_admin_first_team_profile(text,text)'::regprocedure,
                  'club.write_admin_first_team_profile(text,text,bigint,jsonb)'::regprocedure,
                  'club.read_admin_academy_group_profile(text,text)'::regprocedure,
                  'club.write_admin_academy_group_profile(text,text,bigint,jsonb)'::regprocedure,
                  'club.read_admin_academy_group_publicity(text,text)'::regprocedure,
                  'club.set_admin_academy_group_publicity(text,text,bigint,boolean)'::regprocedure,
                   'club.read_admin_football_directory(text,text)'::regprocedure,
                   'club.read_admin_group_match_timing(text,text,text)'::regprocedure,
                   'club.write_admin_group_match_timing(text,text,text,integer,integer,integer)'::regprocedure,
                   'club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure,
                   'club.write_admin_match_publication(text,text,uuid,integer,text,integer,integer,boolean)'::regprocedure,
                   'club.read_admin_first_team_live_match(text,uuid)'::regprocedure,
                   'club.write_admin_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean)'::regprocedure,
                   'club.read_admin_football_access(text,text)'::regprocedure,
                   'club.write_admin_football_access(text,text,uuid,text,uuid,text,boolean)'::regprocedure,
                   'club.read_admin_football_location_metrics(text,text)'::regprocedure,
                   'finance.assign_admin_academy_issue_site(text,text,text,uuid,uuid,text)'::regprocedure,
                   'finance.read_admin_academy_location_finance(text,text,date)'::regprocedure,
                   'finance.read_admin_academy_unallocated_issues(text,text,date)'::regprocedure,
                    'finance.read_admin_accounting_overview(text,text,date)'::regprocedure,
                    'finance.create_admin_supplier_bill(text,text,uuid,text,text,text,text,date,bigint,uuid)'::regprocedure,
                    'finance.read_admin_supplier_bills(text,text,date)'::regprocedure,
                    'finance.read_admin_supplier_site_totals(text,text,date)'::regprocedure,
                    'finance.read_admin_supplier_site_payables(text,text,date)'::regprocedure,
                    'finance.create_admin_supplier_payment_request(text,text,uuid,uuid,bigint,date,text,text)'::regprocedure,
                    'finance.review_admin_supplier_payment_request(text,text,uuid,boolean,text)'::regprocedure,
                    'finance.read_admin_supplier_payment_register(text,text,date)'::regprocedure,
                    'finance.create_admin_supplier_credit_request(text,text,uuid,uuid,text,date,bigint,text)'::regprocedure,
                    'finance.review_admin_supplier_credit_request(text,text,uuid,boolean,text)'::regprocedure,
                    'finance.read_admin_supplier_payable_position(text,text,date)'::regprocedure,
                    'finance.create_admin_supplier_approval_reversal(text,text,uuid,text,uuid,text)'::regprocedure,
                    'finance.review_admin_supplier_approval_reversal(text,text,uuid,boolean,text)'::regprocedure,
                  'club.admin_academy_player_lifecycle(text,text,text,integer,uuid,text)'::regprocedure,
                  'club.search_admin_archived_academy_players(text,text,integer,integer)'::regprocedure,
                  'club.read_admin_academy_player_profile(text,text)'::regprocedure,
                  'club.write_admin_academy_player_profile(text,text,integer,text,text,integer)'::regprocedure,
                  'club.write_admin_academy_player_details(text,text,integer,text,text,integer,text,text,date,text,integer,numeric)'::regprocedure,
                  'club.write_admin_academy_player_contact(text,text,integer,text,text,text,text)'::regprocedure,
                  'club.rename_admin_academy_player(text,text,text,text)'::regprocedure,
                  'club.write_admin_academy_player_sporting(text,text,text,integer,text,integer)'::regprocedure,
                  'club.read_admin_academy_player_portrait(text,text)'::regprocedure,
                  'club.write_admin_academy_player_portrait(text,text,bytea)'::regprocedure,
                  'club.read_admin_roster_players(text,text,integer,integer)'::regprocedure,
                  'club.search_admin_roster_players(text,text,integer,integer,text,text)'::regprocedure,
                  'club.search_admin_group_roster(text,text,text,integer,integer,text)'::regprocedure,
                  'club.read_admin_group_roster(text,text,text,integer,integer)'::regprocedure,
                  'club.admin_home_birthday(text,text,text,integer,boolean,date)'::regprocedure,
                  'club.read_admin_player_birthday_preferences(text,text,text)'::regprocedure,
                  'club.write_admin_player_birthday_preferences(text,text,text,integer,boolean,text,text,text)'::regprocedure,
                  'club.read_admin_goal_family_shares(text,text,text)'::regprocedure,
                  'club.set_admin_goal_family_share(text,text,text,uuid,uuid,integer,integer,boolean)'::regprocedure,
                  'club.read_admin_player_development_goals(text,text,text)'::regprocedure,
                  'club.read_admin_player_development_goals_manager(text,text,text)'::regprocedure,
                  'club.create_admin_player_development_goal(text,text,text,uuid,text,text,text,date,uuid)'::regprocedure,
                  'club.update_admin_player_development_goal(text,text,text,uuid,uuid,integer,integer,boolean,text)'::regprocedure,
                  'club.write_admin_roster_assignment(text,text,text,jsonb,jsonb)'::regprocedure,
                  'club.read_admin_coaches(text,text,integer,integer)'::regprocedure,
                  'club.read_admin_academy_staff_portrait(text,text)'::regprocedure,
                  'club.write_admin_academy_staff_portrait(text,text,integer,bytea)'::regprocedure,
                  'club.create_admin_native_coach(text,text,uuid,text,text,text,uuid)'::regprocedure,
                  'club.write_admin_coach_assignment(text,text,text,jsonb,jsonb)'::regprocedure,
                  'hub.read_admin_editorial(text,text)'::regprocedure,
                  'hub.read_admin_fan_subscription_overview(text,text)'::regprocedure,
                  'hub.create_admin_draft(text,text,uuid,uuid,text,text,text,boolean,boolean,smallint,smallint)'::regprocedure,
                  'hub.submit_admin_draft_review(text,text,uuid,bigint)'::regprocedure,
                  'hub.read_admin_editorial_detail(text,text,uuid)'::regprocedure,
                  'hub.publish_admin_hub_content(text,text,uuid,bigint)'::regprocedure,
                  'hub.approve_admin_hub_content(text,text,uuid,bigint)'::regprocedure,
                  'hub.approve_admin_hub_visual(text,text,uuid,bigint)'::regprocedure,
                  'hub.review_admin_text(text,text,uuid,bigint,text)'::regprocedure,
    'hub.revise_admin_draft(text,text,uuid,bigint,text,text)'::regprocedure,
    'hub.return_rejected_admin_draft(text,text,uuid,bigint)'::regprocedure,
    'hub.quarantine_admin_image(text,text,uuid,bigint,uuid,text,bytea)'::regprocedure,
    'hub.read_admin_quarantined_image(text,text,uuid,uuid)'::regprocedure,
    'hub.reject_admin_hub_image(text,text,uuid,bigint,uuid)'::regprocedure,
    'hub.request_admin_ai_education(text,text,uuid,text,smallint,smallint,text,text)'::regprocedure,
                  'hub.read_admin_player_learning_position(text,text,text)'::regprocedure,
                  'hub.set_admin_player_learning_position(text,text,text,text,bigint,text,text)'::regprocedure,
                  'hub.read_admin_classroom_curriculum(text,text,integer,integer)'::regprocedure,
                  'hub.set_admin_classroom_lesson_subject(text,text,uuid,uuid,bigint,text,text)'::regprocedure,
                  'hub.create_admin_player_quiz(text,text,uuid,integer,text,text,text,jsonb)'::regprocedure,
                  'hub.list_admin_player_quizzes(text,text)'::regprocedure,
                  'hub.detail_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'hub.approve_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'hub.publish_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'hub.withdraw_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'club.create_admin_announcement_draft(text,text,text,text,text,text)'::regprocedure,
                  'club.create_admin_announcement_draft(text,text,text,text,text,text,text)'::regprocedure,
                  'club.read_admin_announcement_drafts(text,text)'::regprocedure,
                  'club.publish_admin_app_announcement(text,text,text,bigint)'::regprocedure,
                  'club.read_admin_app_announcements(text,text)'::regprocedure,
                  'academy_private.read_web_family_report_players(text,text)'::regprocedure,
                  'academy_private.publish_web_family_coach_report(text,text,text,uuid,text)'::regprocedure,
                  'club.read_admin_app_announcement_readers(text,text,text)'::regprocedure,
                  'club.write_admin_app_announcement_media(text,text,text,bigint,uuid,text,text,text,bytea)'::regprocedure,
                  'club.remove_admin_app_announcement_media(text,text,text,bigint,uuid)'::regprocedure,
                  'club.remove_admin_app_announcement(text,text,text,bigint)'::regprocedure,
                  'club.read_admin_academy_training_sessions(text,text,text,date,date)'::regprocedure,
                  'club.read_admin_academy_training_attendance(text,text,text)'::regprocedure,
                  'club.read_admin_academy_player_attendance_history(text,text,text,date,date)'::regprocedure,
                  'club.record_admin_academy_training_attendance(text,text,text,text,text,integer)'::regprocedure,
                  'club.read_central_academy_drills(text,text,text,text,text,integer)'::regprocedure,
                  'club.read_admin_training_drills(text,text,uuid,integer)'::regprocedure,
                  'club.write_admin_training_drills(text,text,uuid,integer,jsonb)'::regprocedure,
                  'club.approve_admin_training_drill_plan(text,text,uuid,integer,text,boolean)'::regprocedure,
                  'club.read_admin_coach_training_groups(text)'::regprocedure,
                  'club.submit_admin_training_plan(text,text,uuid,integer,boolean)'::regprocedure,
                  'club.read_coach_drill_proposals(text,integer)'::regprocedure,
                  'club.submit_coach_drill_proposal(text,uuid,text,text,text,integer,text,text)'::regprocedure,
                  'club.submit_coach_drill_proposal_content(text,uuid,text,text,text,integer,text,text,jsonb)'::regprocedure,
                  'club.read_admin_training_delivery(text,text,uuid,integer)'::regprocedure,
                  'club.write_admin_training_delivery(text,text,uuid,integer,integer,jsonb)'::regprocedure,
                  'club.submit_linked_coach_drill_proposal(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text)'::regprocedure,
                  'club.submit_linked_coach_drill_proposal_content(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text,jsonb)'::regprocedure,
                  'club.apply_coach_drill_revision(text,uuid,integer,integer)'::regprocedure,
                  'club.write_central_academy_drill(text,uuid,integer,text,text,text,text,integer,text,text)'::regprocedure,
                  'club.write_central_academy_drill_content(text,uuid,integer,text,text,text,text,integer,text,text,jsonb)'::regprocedure,
                  'club.authorize_drill_image_upload(text,uuid,integer)'::regprocedure,
                  'club.write_drill_image(text,uuid,integer,uuid,bytea)'::regprocedure,
                  'club.read_drill_image(text,uuid,integer,uuid)'::regprocedure,
                  'club.list_drill_images(text,uuid,integer,integer)'::regprocedure,
                  'club.enqueue_drill_video(text,uuid,integer,uuid,bytea)'::regprocedure,
                  'club.list_drill_videos(text,uuid,integer)'::regprocedure,
                  'club.read_drill_video(text,uuid,integer,uuid,text)'::regprocedure,
                  'club.read_admin_academy_training_plans(text,text,text,date,date)'::regprocedure,
                  'club.write_admin_academy_training_plan(text,text,uuid,text,date,time,integer,text,text,text,integer,boolean)'::regprocedure,
                  'club.write_admin_academy_training_plan_metadata(text,text,uuid,text,date,time,integer,text,text,text,integer,boolean,text,text,text[])'::regprocedure,
                  'club.read_admin_academy_training_plan_approvals(text,text,text,date,date)'::regprocedure,
                  'club.approve_admin_academy_training_plan(text,text,uuid,integer)'::regprocedure,
                  'club.preview_admin_academy_training_distribution(text,text,uuid,integer)'::regprocedure,
                  'club.publish_admin_academy_training_plan(text,text,uuid,integer,boolean)'::regprocedure,
                  'club.read_admin_academy_training_publications(text,text,text,date,date)'::regprocedure,
                  'club.cancel_admin_academy_training_publication(text,text,uuid,integer,text,boolean)'::regprocedure,
                  'club.os_native_training_primary_member(text,text,text)'::regprocedure,
                  'marketing.read_admin_academy_leads(text,text,integer,integer,text)'::regprocedure,
                  'marketing.read_admin_academy_referral_report(text,text)'::regprocedure,
                  'marketing.update_admin_academy_lead_status(text,text,uuid,text,text)'::regprocedure,
                   'finance.create_admin_payment_request(text,text,uuid,uuid,text,text,bigint,text,text,text)'::regprocedure,
                   'finance.ready_admin_payment_request(text,text,uuid,text,text)'::regprocedure,
                   'finance.read_admin_payment_requests(text,text)'::regprocedure,
                   'finance.issue_admin_training_fee(text,text,uuid,text,date,bigint,text,text,text)'::regprocedure,
                   'finance.attach_admin_training_fee_payment(text,text,uuid,uuid)'::regprocedure,
                   'finance.read_admin_training_fees(text,text)'::regprocedure,
                   'finance.read_admin_player_training_fees(text,text,text)'::regprocedure,
                   'finance.cancel_admin_future_training_fee(text,text,uuid,uuid,text)'::regprocedure,
                   'finance.cancel_admin_player_future_fees(text,text,text,uuid[],uuid[],text)'::regprocedure,
                   'finance.reserve_admin_training_fee_sms(text,text,uuid,uuid)'::regprocedure,
                   'finance.finish_admin_training_fee_sms(text,text,uuid,boolean,text)'::regprocedure,
                   'finance.record_admin_training_fee_cash(text,text,uuid,uuid,text)'::regprocedure,
                   'finance.read_admin_invoice_pdf(text,text,uuid[])'::regprocedure)
                AND (n.nspname||'.'||p.proname||'('||replace(pg_catalog.oidvectortypes(p.proargtypes),' ','')||')') NOT IN (
                  'engagement.admin_list_polls(text,text)',
                  'engagement.admin_read_poll(text,text,uuid)',
                  'engagement.admin_create_poll(text,text,jsonb)',
                  'engagement.admin_update_poll(text,text,uuid,jsonb)',
                  'engagement.admin_delete_poll(text,text,uuid)')) THEN
    RAISE EXCEPTION 'Admin-auth role can execute an unexpected security-definer routine';
  END IF;

  -- Enrollment/recovery is reserved for the directly connected migration owner.
  FOREACH target IN ARRAY ARRAY['identity.require_admin_sms_operator()',
    'identity.operator_admin_sms_status(uuid)',
    'identity.operator_change_admin_sms_enrollment(uuid,text,uuid,boolean,text,text,uuid,uuid,uuid,boolean)'] LOOP
    IF has_function_privilege(current_user,target,'EXECUTE')
      OR has_function_privilege(mobile_name,target,'EXECUTE')
    THEN RAISE EXCEPTION 'SMS operator function authority leaked'; END IF;
  END LOOP;
  -- SMS functions are available only to the dedicated web-admin role.
  FOREACH target IN ARRAY ARRAY['identity.admin_sms_required(uuid)',
    'identity.admin_sms_session_allowed(uuid,uuid)',
    'identity.read_admin_own_sms_setting(text)',
    'identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer,text,text)',
    'identity.mark_admin_sms_delivered(text)',
    'identity.complete_admin_sms_challenge(text,text,text,text,uuid,text,text)'] LOOP
    IF NOT has_function_privilege(current_user,target,'EXECUTE')
      OR has_function_privilege(mobile_name,target,'EXECUTE') THEN
      RAISE EXCEPTION 'Unexpected SMS function authority'; END IF;
  END LOOP;
  FOREACH target IN ARRAY ARRAY['identity.admin_sms_enrollments','identity.admin_sms_preferences',
    'identity.admin_sms_challenges','identity.admin_sms_session_evidence','identity.admin_sms_operator_events','identity.admin_sms_operator_reviews'] LOOP
    IF has_any_column_privilege(current_user,target,'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_any_column_privilege(mobile_name,target,'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(current_user,target,'DELETE,TRUNCATE,TRIGGER')
      OR has_table_privilege(mobile_name,target,'DELETE,TRUNCATE,TRIGGER') THEN
      RAISE EXCEPTION 'Direct SMS table authority was granted'; END IF;
  END LOOP;
  PERFORM id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash FROM identity.admin_accounts LIMIT 1;
  PERFORM admin_account_id,organization_id FROM identity.admin_organization_grants LIMIT 1;
  PERFORM id,name FROM club.organizations LIMIT 1;
  PERFORM id,token_digest,admin_account_id,credential_digest,created_at,expires_at,revoked_at FROM identity.admin_sessions LIMIT 1;
  PERFORM key,tokens,updated_at FROM identity.admin_auth_rate_buckets LIMIT 1;
  IF has_any_column_privilege(current_user,'identity.admin_accounts','INSERT,UPDATE,REFERENCES')
      OR has_any_column_privilege(current_user,'identity.admin_organization_grants','INSERT,UPDATE,REFERENCES')
      OR has_any_column_privilege(current_user,'club.organizations','INSERT,UPDATE,REFERENCES')
      OR has_any_column_privilege(current_user,'audit.security_events','SELECT,UPDATE,REFERENCES')
      OR EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid='identity.admin_sessions'::regclass
                  AND a.attnum>0 AND NOT a.attisdropped AND a.attname<>'revoked_at'
                  AND has_column_privilege(current_user,a.attrelid,a.attnum,'UPDATE'))
      OR EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid='identity.admin_auth_rate_buckets'::regclass
                  AND a.attnum>0 AND NOT a.attisdropped AND a.attname NOT IN ('tokens','updated_at')
                  AND has_column_privilege(current_user,a.attrelid,a.attnum,'UPDATE')) THEN
    RAISE EXCEPTION 'Admin-auth column mutation privileges exceed their exact allowlist';
  END IF;
  denied := false;
  BEGIN PERFORM normalized_phone,legacy_id,active_organization_id FROM identity.admin_accounts LIMIT 1;
  EXCEPTION WHEN insufficient_privilege THEN denied := true; END;
  IF NOT denied THEN RAISE EXCEPTION 'Admin-auth role exceeded the credential/status projection'; END IF;

  FOREACH target IN ARRAY ARRAY['identity.mobile_identities','identity.mobile_avatars','identity.otp_challenges',
    'identity.auth_rate_buckets','identity.fan_registration_evidence','identity.canonical_contact_bindings',
    'identity.mobile_record_links','identity.admin_staff_links','identity.imported_mobile_subjects',
    'club.players','club.staff','club.academy_staff_private_profiles','club.calendar_items','club.calendar_responses',
    'migration.roster_source_documents','migration.staff_source_documents','migration.contact_provenance',
    'migration.account_source_documents','migration.account_import_state','migration.account_import_issues',
    'migration.legacy_account_mappings','migration.imported_admin_grants',
    'migration.calendar_source_documents','migration.calendar_import_issues',
    'pos.categories','pos.products','pos.product_variants']
  LOOP
    SELECT c.oid INTO STRICT target_id FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    WHERE n.nspname=split_part(target,'.',1) AND c.relname=split_part(target,'.',2);
    IF has_any_column_privilege(current_user,target_id,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(current_user,target_id,'DELETE,TRUNCATE,TRIGGER') THEN
      RAISE EXCEPTION 'Admin-auth role can access a mobile, club-private or source-archive relation';
    END IF;
    denied := false;
    BEGIN EXECUTE format('SELECT 1 FROM %s LIMIT 1',target);
    EXCEPTION WHEN insufficient_privilege THEN denied := true; END;
    IF NOT denied THEN RAISE EXCEPTION 'Admin-auth role can query a forbidden relation'; END IF;
  END LOOP;

  -- A missing schema or function grant also raises 42501. Require the exact
  -- session rejection from both readers on the real web-admin connection.
  BEGIN
    PERFORM pos_cashier.read_admin_pos_sites(NULL,'lefteria_fc_academy');
    RAISE EXCEPTION 'POS site directory accepted an absent session';
  EXCEPTION WHEN insufficient_privilege THEN
    IF SQLERRM <> 'football_admin_invalid_session' THEN RAISE; END IF;
  END;
  BEGIN
    PERFORM pos_cashier.read_admin_pos_site_sales(NULL,'lefteria_fc_academy','probe_site');
    RAISE EXCEPTION 'POS site sales accepted an absent session';
  EXCEPTION WHEN insufficient_privilege THEN
    IF SQLERRM <> 'football_admin_invalid_session' THEN RAISE; END IF;
  END;

  -- A real fictional session is inserted when an owner-seeded account exists.
  -- On an empty fixture, the deliberate foreign-key refusal proves INSERT is
  -- authorized without giving this role permission to manufacture an admin.
  SELECT id INTO probe_admin FROM identity.admin_accounts ORDER BY id LIMIT 1;
  IF probe_admin IS NULL THEN
    denied := false;
    BEGIN
      INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at,revoked_at)
      VALUES (probe_id,probe_digest,gen_random_uuid(),repeat('a',64),probe_time,probe_time+interval '1 hour',NULL);
    EXCEPTION WHEN foreign_key_violation THEN denied := true; END;
    IF NOT denied THEN RAISE EXCEPTION 'An unknown admin unexpectedly accepted an authentication session'; END IF;
    RAISE NOTICE 'Empty-account fixture verified authorized session INSERT reaches the foreign-key guard';
  ELSE
    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at,revoked_at)
    VALUES (probe_id,probe_digest,probe_admin,repeat('a',64),probe_time,probe_time+interval '1 hour',NULL);
    UPDATE identity.admin_sessions SET revoked_at=probe_time WHERE id=probe_id;
    IF NOT EXISTS (SELECT 1 FROM identity.admin_sessions WHERE id=probe_id AND revoked_at=probe_time) THEN
      RAISE EXCEPTION 'Admin-auth role could not create/read/revoke its fictional session';
    END IF;
  END IF;
  INSERT INTO identity.admin_auth_rate_buckets(key,tokens,updated_at) VALUES (probe_bucket,9,probe_time);
  UPDATE identity.admin_auth_rate_buckets SET tokens=8,updated_at=probe_time+interval '1 second' WHERE key=probe_bucket;
  IF NOT EXISTS (SELECT 1 FROM identity.admin_auth_rate_buckets WHERE key=probe_bucket AND tokens=8) THEN
    RAISE EXCEPTION 'Admin-auth role could not maintain its fictional throttle bucket';
  END IF;
  INSERT INTO audit.security_events(id,occurred_at,actor_realm,action,outcome)
  VALUES (gen_random_uuid(),probe_time,'admin','permissions.web_admin_probe','success');

  FOREACH target IN ARRAY ARRAY[
    'INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active) SELECT gen_random_uuid(),''permission_probe'',''Permission probe'',''super_admin'',true WHERE false',
    'UPDATE identity.admin_accounts SET role=''super_admin'' WHERE false',
    'UPDATE identity.admin_accounts SET password_hash=password_hash WHERE false',
    'UPDATE identity.admin_accounts SET is_active=true WHERE false',
    'UPDATE identity.admin_accounts SET active_organization_id=NULL WHERE false',
    'DELETE FROM identity.admin_accounts WHERE false',
    'INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) SELECT gen_random_uuid(),''lefteria_fc'' WHERE false',
    'UPDATE identity.admin_organization_grants SET organization_id=organization_id WHERE false',
    'DELETE FROM identity.admin_organization_grants WHERE false',
    'INSERT INTO club.organizations(id,name) SELECT ''permission_probe'',''Permission probe'' WHERE false',
    'UPDATE club.organizations SET name=name WHERE false',
    'UPDATE identity.admin_sessions SET id=id WHERE false',
    'UPDATE identity.admin_sessions SET token_digest=token_digest WHERE false',
    'UPDATE identity.admin_sessions SET admin_account_id=admin_account_id WHERE false',
    'UPDATE identity.admin_sessions SET credential_digest=credential_digest WHERE false',
    'UPDATE identity.admin_sessions SET expires_at=expires_at WHERE false',
    'UPDATE identity.admin_sessions SET created_at=created_at WHERE false',
    'DELETE FROM identity.admin_sessions WHERE false',
    'UPDATE identity.admin_auth_rate_buckets SET key=key WHERE false',
    'DELETE FROM identity.admin_auth_rate_buckets WHERE false',
    'SELECT 1 FROM audit.security_events LIMIT 1',
    'UPDATE audit.security_events SET outcome=''denied'' WHERE false',
    'DELETE FROM audit.security_events WHERE false']
  LOOP
    denied := false;
    BEGIN EXECUTE target;
    EXCEPTION WHEN insufficient_privilege THEN denied := true; END;
    IF NOT denied THEN RAISE EXCEPTION 'Admin-auth role exceeded its session/throttle/audit mutation boundary'; END IF;
  END LOOP;
  FOREACH target IN ARRAY ARRAY['identity.admin_accounts','identity.admin_organization_grants','club.organizations',
    'identity.admin_sessions','identity.admin_auth_rate_buckets','audit.security_events']
  LOOP
    IF has_table_privilege(current_user,target,'DELETE,TRUNCATE,REFERENCES,TRIGGER') THEN
      RAISE EXCEPTION 'Admin-auth role retains delete, truncate, reference or trigger privileges';
    END IF;
  END LOOP;
  IF has_table_privilege(current_user,'club.fan_network_members','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_follows','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_exclusions','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_search_rates','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_messages','SELECT,INSERT,UPDATE,DELETE') OR
    has_table_privilege(current_user,'club.fan_network_policy','SELECT,INSERT,UPDATE,DELETE') OR
    has_function_privilege(current_user,'club.fan_network_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,boolean,boolean,boolean)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_page(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,integer)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_relation(uuid,bigint,uuid,text,text,timestamptz,text,uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_mail(uuid,bigint,uuid,text,text,timestamptz,uuid,bigint,uuid,text)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_active(uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_age(uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_hidden(uuid,uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_network_owner_view(uuid)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer)','EXECUTE') OR
    has_function_privilege(current_user,'club.fan_reel_action(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer)','EXECUTE') OR
    has_function_privilege(current_user,'club.visible_reel_comments(uuid,uuid)','EXECUTE') OR
    has_function_privilege(current_user,'club.reel_comment_payload(club.official_reel_comments,uuid)','EXECUTE') OR
    EXISTS(SELECT 1 FROM unnest(ARRAY['club.official_fan_reels','club.official_reel_likes','club.official_reel_comments']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE')) OR
    NOT has_function_privilege(current_user,'club.fan_network_review(text,text,text,uuid,integer,boolean,integer)','EXECUTE') OR
    NOT has_function_privilege(current_user,'club.fan_message_policy(text,integer,boolean)','EXECUTE')
  THEN RAISE EXCEPTION 'Fan network privileges are unsafe'; END IF;
  IF has_function_privilege(current_user,'club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid)','EXECUTE')
    OR NOT has_function_privilege(mobile_name,'club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['club.academy_sporting_control_release','club.academy_sporting_publication_consents','club.academy_sporting_publication_reviews']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'sporting_guardian_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['club.academy_sporting_control_release','club.academy_sporting_publication_consents',
      'club.academy_sporting_publication_reviews','public_content.academy_sporting_profile_release']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'sporting_staff_admin_runtime_boundary'; END IF;
  IF has_function_privilege(current_user,'hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint)','EXECUTE') OR
     has_function_privilege(current_user,'hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean)','EXECUTE') OR
     has_function_privilege(current_user,'hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text)','EXECUTE') OR
     NOT has_function_privilege(mobile_name,'hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint)','EXECUTE') OR
     NOT has_function_privilege(mobile_name,'hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean)','EXECUTE') OR
     NOT has_function_privilege(mobile_name,'hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text)','EXECUTE') OR
     has_function_privilege(current_user,'identity.playerx_school_code(text,bytea)','EXECUTE') OR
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
      WHERE NOT has_function_privilege(current_user,f.name,'EXECUTE')
        OR has_function_privilege(mobile_name,f.name,'EXECUTE'))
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
      WHERE has_function_privilege(current_user,f.name,'EXECUTE') OR has_function_privilege(mobile_name,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.playerx_payment_settings',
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
        'hub.playerx_agent_events',
        'identity.playerx_sessions','identity.playerx_handoffs']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'playerx_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_release_permitted(text)','hub.enforce_training_school_calendar()']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE') OR has_function_privilege(mobile_name,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_calendar','hub.training_school_calendar_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_calendar_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz)','hub.pin_training_school_cadence()']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE') OR has_function_privilege(mobile_name,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_cadence','hub.training_school_cadence_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_cadence_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)','EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_assessment_at(uuid)','hub.pin_training_school_assessment()']) f(name)
      WHERE has_function_privilege(current_user,f.name,'EXECUTE') OR has_function_privilege(mobile_name,f.name,'EXECUTE'))
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_assessment','hub.training_school_assessment_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_assessment_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_settings_history(text,text,text,integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_settings_history(text,text,text,integer)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.admin_training_school_settings_history(text,text,text,integer)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'training_school_history_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_school_group_release_permitted(uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_school_group_release_permitted(uuid,boolean)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid IN ('hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
        'hub.training_school_group_release_permitted(uuid,boolean)'::regprocedure)
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_group_calendar','hub.training_school_group_calendar_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_group_calendar_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
    OR has_function_privilege(current_user,'hub.training_school_player_release_permitted(uuid,boolean)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.training_school_player_release_permitted(uuid,boolean)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid IN ('hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
        'hub.training_school_player_release_permitted(uuid,boolean)'::regprocedure)
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM unnest(ARRAY['hub.training_school_player_calendar','hub.training_school_player_calendar_events']) t(name)
      WHERE has_table_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(current_user,t.name,'SELECT,INSERT,UPDATE,REFERENCES'))
    THEN RAISE EXCEPTION 'training_school_player_calendar_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_group_calendar_history(text,text,integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_group_calendar_history(text,text,integer)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.admin_training_school_group_calendar_history(text,text,integer)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'training_school_group_history_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.admin_training_school_player_calendar_history(text,text,integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.admin_training_school_player_calendar_history(text,text,integer)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.admin_training_school_player_calendar_history(text,text,integer)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'training_school_player_history_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.read_admin_player_training_unit_timing(text,text,text)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_admin_player_training_unit_timing(text,text,text)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.read_admin_player_training_unit_timing(text,text,text)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'training_unit_timing_admin_runtime_boundary'; END IF;
  IF NOT has_function_privilege(current_user,'hub.read_admin_player_training_unit_history(text,text,text,integer,integer)','EXECUTE')
    OR has_function_privilege(mobile_name,'hub.read_admin_player_training_unit_history(text,text,text,integer,integer)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
      aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='hub.read_admin_player_training_unit_history(text,text,text,integer,integer)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'training_unit_history_admin_runtime_boundary'; END IF;
  RAISE NOTICE 'Web-admin auth permission checks passed; all fictional probe writes will roll back';
END
$checks$;
ROLLBACK;
