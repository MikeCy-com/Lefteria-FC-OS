\set ON_ERROR_STOP on
\set ECHO none
-- OPERATOR ONLY, isolated staging. The role must be independently created
-- with CONNECT and USAGE on hub, no raw table/other function permissions.
\if :{?learning_worker_role}
\else
  \echo 'learning_worker_role is required'
  \quit 2
\endif
BEGIN;
REVOKE ALL ON FUNCTION hub.claim_training_material_push(integer),
  hub.finish_training_material_push(uuid,uuid,text),hub.recheck_training_material_push(uuid,uuid),
  hub.may_dispatch_training_material_push(uuid,uuid),
  hub.training_material_push_quiet_open(text,integer,integer,timestamptz),
  hub.training_material_push_timezone_valid(text),hub.training_material_push_policy_open(uuid),
  hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer),
  hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer) FROM PUBLIC, :"learning_worker_role";
REVOKE ALL ON hub.training_material_push_quiet_hours FROM PUBLIC, :"learning_worker_role";
REVOKE ALL ON FUNCTION hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean), hub.training_academy_auto_release_gate(), hub.training_auto_academy_authority(text,integer,text,text), hub.training_academy_auto_legacy_clear(uuid,uuid), hub.process_due_training_academy_auto_release(integer) FROM PUBLIC, :"learning_worker_role";
REVOKE ALL ON FUNCTION hub.training_academy_auto_birth_is_youth(date,date),
  hub.try_training_academy_auto_birth(text),hub.training_academy_youth_cutoff_enabled(),
  hub.training_academy_dob_key(text) FROM PUBLIC, :"learning_worker_role";
REVOKE ALL ON hub.training_academy_auto_release FROM PUBLIC, :"learning_worker_role";
GRANT EXECUTE ON FUNCTION hub.process_due_training_academy_auto_release(integer) TO :"learning_worker_role";
REVOKE ALL ON FUNCTION hub.training_academy_legacy_schedule_is_youth(date,date),
  hub.training_academy_legacy_schedule_birth_hint(uuid),
  hub.try_training_academy_legacy_schedule_birth(uuid) FROM PUBLIC, :"learning_worker_role";
REVOKE ALL ON FUNCTION hub.process_due_mobile_lesson_schedules(integer),
  hub.process_due_training_academy_quiz_notices(integer),
  hub.prepare_training_academy_youth_quiz_notices(integer)
  FROM PUBLIC, :"learning_worker_role";
GRANT EXECUTE ON FUNCTION hub.process_due_mobile_lesson_schedules(integer),
  hub.process_due_training_academy_quiz_notices(integer)
  TO :"learning_worker_role";
SELECT set_config('lefteria.learning_worker_role', :'learning_worker_role', false);
DO $worker_least_privilege$
DECLARE role_name text:=current_setting('lefteria.learning_worker_role');
BEGIN
  IF has_any_column_privilege(role_name,'hub.learning_schedules',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(role_name,'hub.learning_delivery_inbox',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(role_name,'hub.learning_schedules','DELETE')
    OR has_table_privilege(role_name,'hub.learning_delivery_inbox','DELETE')
    OR NOT has_function_privilege(role_name,
      'hub.process_due_mobile_lesson_schedules(integer)','EXECUTE')
    OR has_function_privilege(role_name,
      'hub.current_mobile_education_lesson(uuid,text,text,timestamptz,text)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_academy_legacy_schedule_is_youth(date,date)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_academy_legacy_schedule_birth_hint(uuid)','EXECUTE')
    OR has_function_privilege(role_name,'hub.try_training_academy_legacy_schedule_birth(uuid)','EXECUTE')
    OR NOT has_function_privilege(role_name,'hub.process_due_training_academy_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(role_name,'hub.process_due_training_fan_quiz_notices(integer)','EXECUTE')
    OR NOT has_function_privilege(role_name,'hub.process_due_training_academy_auto_release(integer)','EXECUTE')
    OR has_function_privilege(role_name,'hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_academy_auto_release_gate()','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_auto_academy_authority(text,integer,text,text)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_academy_auto_legacy_clear(uuid,uuid)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_academy_auto_birth_is_youth(date,date)','EXECUTE')
    OR has_function_privilege(role_name,'hub.try_training_academy_auto_birth(text)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_academy_youth_cutoff_enabled()','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_academy_dob_key(text)','EXECUTE')
    OR has_table_privilege(role_name,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(role_name,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(role_name,'hub.training_fan_auto_release_gate()','EXECUTE')
    OR has_function_privilege(role_name,'hub.claim_training_material_push(integer)','EXECUTE')
    OR has_function_privilege(role_name,'hub.finish_training_material_push(uuid,uuid,text)','EXECUTE')
    OR has_function_privilege(role_name,'hub.recheck_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(role_name,'hub.may_dispatch_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_material_push_quiet_open(text,integer,integer,timestamptz)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_material_push_timezone_valid(text)','EXECUTE')
    OR has_function_privilege(role_name,'hub.training_material_push_policy_open(uuid)','EXECUTE')
    OR has_function_privilege(role_name,'hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR has_function_privilege(role_name,'hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR has_table_privilege(role_name,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(role_name,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(role_name,'hub.training_auto_fan_authority(uuid,integer,text)','EXECUTE')
    OR has_function_privilege(role_name,'hub.process_due_training_fan_auto_release(integer)','EXECUTE')
    OR has_function_privilege(role_name,'hub.prepare_training_quiz_notices(text,integer)','EXECUTE')
    OR has_function_privilege(role_name,'hub.prepare_training_academy_youth_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(role_name,'hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(role_name,'hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean)','EXECUTE')
    OR has_function_privilege(role_name,'hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_table_privilege(role_name,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(role_name,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(role_name,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(role_name,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(role_name,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(role_name,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(role_name,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(role_name,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,REFERENCES')
  THEN
    RAISE EXCEPTION 'Learning worker role is too powerful';
  END IF;
END $worker_least_privilege$;
COMMIT;
