\set ON_ERROR_STOP on
\set ECHO none
-- Included by standard web-admin provisioning after all migrations.
-- No worker grants, scheduling activation, credentials, or direct table grants.
\if :{?app_role}
\else
\quit 1
\endif
\if :{?admin_auth_role}
\else
\quit 1
\endif
BEGIN;
SELECT set_config('lefteria.zev_admin_role', :'admin_auth_role',true),
       set_config('lefteria.zev_app_role', :'app_role',true);
DO $guard$
DECLARE name text:=current_setting('lefteria.zev_admin_role'); r pg_roles%ROWTYPE;
BEGIN
  SELECT * INTO r FROM pg_roles WHERE rolname=name;
  IF NOT FOUND OR name=current_user OR name=current_setting('lefteria.zev_app_role')
    OR NOT r.rolcanlogin OR r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole
    OR r.rolreplication OR r.rolbypassrls OR EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid)
    OR EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid)
    OR EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid)
  THEN RAISE EXCEPTION 'ZEV requires the restricted existing web-admin role'; END IF;
END $guard$;
REVOKE ALL ON SCHEMA zev FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON ALL TABLES IN SCHEMA zev FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA zev FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT USAGE ON SCHEMA zev TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION zev.admin_read_monitor(text),
  zev.admin_configure_monitor(text,boolean,integer,bigint),
  zev.admin_enqueue_monitor(text,uuid),zev.admin_cancel_monitor(text,uuid),
  zev.admin_read_brain(text,text,text),
  zev.admin_read_team(text),
  zev.admin_configure_team(text,bigint,jsonb,jsonb),
  zev.admin_reserve_meeting(text,uuid,bigint,uuid,text,text),
  zev.admin_finish_meeting(text,uuid,jsonb),
  zev.admin_put_brain_knowledge(text,uuid,bigint,text,text,text,text,text,text,date),
  zev.admin_create_brain_plan(text,uuid,text,text,text,text),
  zev.admin_finish_brain_plan(text,uuid,text),zev.admin_read_actions(text),
  zev.admin_execute_action(text,uuid,uuid,text,date,text,bigint,boolean),
  zev.admin_read_debtors(text,date,integer),zev.admin_read_research(text),
  zev.admin_reserve_research(text,uuid,text),zev.admin_finish_research(text,uuid,integer,jsonb),
  zev.admin_import_research(text,uuid,text),zev.admin_read_research_schedule(text),
  zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
  zev.admin_read_engineering(text),zev.admin_reserve_engineering(text,uuid),
  zev.admin_finish_engineering(text,uuid,text,jsonb),zev.admin_read_cycles(text),
  zev.admin_enqueue_cycle(text,uuid,uuid,integer,text,integer,integer),zev.admin_claim_cycle(text,uuid,uuid,integer),
  zev.admin_finish_cycle(text,uuid,integer,uuid,text,text),zev.admin_control_cycle(text,uuid,integer,text),
  zev.admin_read_cycle_builds(text),zev.admin_record_cycle_build(text,text,text,text,text),
  zev.admin_read_cycle_publications(text),zev.admin_record_cycle_publication(text,uuid,integer,integer,text,text,text,text),
  zev.admin_finish_cycle_with_build(text,uuid,integer,uuid,text,jsonb),zev.admin_read_build_dispatches(text),
  zev.admin_read_publication_dispatches(text),zev.admin_approve_publication_dispatch(text,uuid,integer,text,text),
  zev.admin_claim_followup(text,uuid,uuid,integer,text,text),zev.admin_finish_followup(text,uuid,uuid,integer,text,text),
  zev.admin_finish_followup_with_build(text,uuid,uuid,integer,text,jsonb),
  zev.admin_read_preview_release_status(text),
  zev.admin_read_preview_release_requests(text),zev.admin_create_preview_release_request(text,uuid,uuid,text,bigint,bigint,text,text),
  zev.admin_cancel_preview_release_request(text,uuid),zev.admin_read_cycle_history(text),
  zev.admin_read_native_evidence(text) TO :"admin_auth_role";
DO $verify$
DECLARE a text:=current_setting('lefteria.zev_admin_role'); m text:=current_setting('lefteria.zev_app_role');
BEGIN
  IF has_schema_privilege(m,'zev','USAGE') OR has_schema_privilege(a,'zev','CREATE')
    OR EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname='zev' AND c.relkind IN ('r','p','v','m','f')
        AND (has_table_privilege(a,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
          OR has_any_column_privilege(a,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
          OR has_table_privilege(m,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
          OR has_any_column_privilege(m,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')))
    OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
      WHERE n.nspname='zev' AND (has_function_privilege(m,p.oid,'EXECUTE')
        OR has_function_privilege(a,p.oid,'EXECUTE') IS DISTINCT FROM
          (p.oid IN ('zev.admin_read_monitor(text)'::regprocedure,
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
                     'zev.admin_read_native_evidence(text)'::regprocedure))))
  THEN RAISE EXCEPTION 'Unsafe effective ZEV administrator grants'; END IF;
END $verify$;
COMMIT;
