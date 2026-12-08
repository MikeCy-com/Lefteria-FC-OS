\set ON_ERROR_STOP on
\set ECHO none
-- Explicit operator staging command. Provision an isolated role first.
\if :{?fan_lesson_worker_role}
\else
  \echo 'fan_lesson_worker_role is required'
  \quit 2
\endif
BEGIN;
REVOKE ALL ON FUNCTION hub.claim_training_material_push(integer),
  hub.finish_training_material_push(uuid,uuid,text),hub.recheck_training_material_push(uuid,uuid),
  hub.may_dispatch_training_material_push(uuid,uuid),
  hub.training_material_push_quiet_open(text,integer,integer,timestamptz),
  hub.training_material_push_timezone_valid(text),hub.training_material_push_policy_open(uuid),
  hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer),
  hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer) FROM PUBLIC, :"fan_lesson_worker_role";
REVOKE ALL ON hub.training_material_push_quiet_hours FROM PUBLIC, :"fan_lesson_worker_role";
REVOKE ALL ON FUNCTION hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean), hub.training_academy_auto_release_gate(), hub.training_auto_academy_authority(text,integer,text,text), hub.training_academy_auto_legacy_clear(uuid,uuid), hub.process_due_training_academy_auto_release(integer) FROM PUBLIC, :"fan_lesson_worker_role";
REVOKE ALL ON hub.training_academy_auto_release FROM PUBLIC, :"fan_lesson_worker_role";
REVOKE ALL ON FUNCTION hub.process_due_fan_lesson_schedules(integer),
  hub.process_due_training_fan_quiz_notices(integer),
  hub.process_due_training_fan_auto_release(integer)
  FROM PUBLIC, :"fan_lesson_worker_role";
GRANT EXECUTE ON FUNCTION hub.process_due_fan_lesson_schedules(integer),
  hub.process_due_training_fan_quiz_notices(integer),
  hub.process_due_training_fan_auto_release(integer)
  TO :"fan_lesson_worker_role";
SELECT set_config('lefteria.fan_lesson_worker_role',
  :'fan_lesson_worker_role',false);
DO $fan_worker_boundary$
DECLARE name text:=current_setting('lefteria.fan_lesson_worker_role');
BEGIN
  IF NOT has_function_privilege(name,
      'hub.process_due_fan_lesson_schedules(integer)','EXECUTE')
    OR has_function_privilege(name,
      'hub.current_mobile_fan_lesson(uuid,text,text,timestamptz,text,text)','EXECUTE')
    OR has_any_column_privilege(name,'hub.fan_lesson_schedules',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(name,'hub.fan_lesson_delivery_inbox',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(name,'hub.fan_subscriptions',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(name,'finance.payment_requests',
      'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(name,'hub.fan_lesson_delivery_inbox','DELETE')
    OR NOT has_function_privilege(name,'hub.process_due_training_fan_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(name,'hub.process_due_training_academy_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(name,'hub.training_fan_auto_release_gate()','EXECUTE')
    OR has_function_privilege(name,'hub.claim_training_material_push(integer)','EXECUTE')
    OR has_function_privilege(name,'hub.finish_training_material_push(uuid,uuid,text)','EXECUTE')
    OR has_function_privilege(name,'hub.recheck_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(name,'hub.may_dispatch_training_material_push(uuid,uuid)','EXECUTE')
    OR has_function_privilege(name,'hub.training_material_push_quiet_open(text,integer,integer,timestamptz)','EXECUTE')
    OR has_function_privilege(name,'hub.training_material_push_timezone_valid(text)','EXECUTE')
    OR has_function_privilege(name,'hub.training_material_push_policy_open(uuid)','EXECUTE')
    OR has_function_privilege(name,'hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR has_function_privilege(name,'hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer)','EXECUTE')
    OR has_table_privilege(name,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(name,'hub.training_material_push_quiet_hours','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_function_privilege(name,'hub.training_auto_fan_authority(uuid,integer,text)','EXECUTE')
    OR has_function_privilege(name,'hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(name,'hub.training_academy_auto_release_gate()','EXECUTE')
    OR has_function_privilege(name,'hub.training_auto_academy_authority(text,integer,text,text)','EXECUTE')
    OR has_function_privilege(name,'hub.training_academy_auto_legacy_clear(uuid,uuid)','EXECUTE')
    OR has_function_privilege(name,'hub.process_due_training_academy_auto_release(integer)','EXECUTE')
    OR has_table_privilege(name,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(name,'hub.training_academy_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR NOT has_function_privilege(name,'hub.process_due_training_fan_auto_release(integer)','EXECUTE')
    OR has_function_privilege(name,'hub.prepare_training_quiz_notices(text,integer)','EXECUTE')
    OR has_function_privilege(name,'hub.prepare_training_academy_youth_quiz_notices(integer)','EXECUTE')
    OR has_function_privilege(name,'hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean)','EXECUTE')
    OR has_function_privilege(name,'hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean)','EXECUTE')
    OR has_function_privilege(name,'hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb)','EXECUTE')
    OR has_table_privilege(name,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(name,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(name,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(name,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(name,'hub.training_quiz_reminder_preferences','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(name,'hub.training_fan_auto_release','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(name,'hub.training_quiz_reminders','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(name,'hub.training_quiz_notice_queue','SELECT,INSERT,UPDATE,REFERENCES')
  THEN RAISE EXCEPTION 'Fan lesson worker role permissions unsafe'; END IF;
END $fan_worker_boundary$;
COMMIT;
