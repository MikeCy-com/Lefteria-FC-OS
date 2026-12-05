-- Internal include: run in an administrator transaction, after migrations.
-- cohort_scheduler_role must name a separately provisioned login.
SELECT set_config('lefteria.cohort_scheduler_role', :'cohort_scheduler_role', true) AS cohort_scheduler_setting
\gset
DO $guard$
DECLARE r pg_roles%ROWTYPE;
BEGIN
  SELECT * INTO r FROM pg_roles WHERE rolname=current_setting('lefteria.cohort_scheduler_role');
  IF NOT FOUND OR current_database() IN ('postgres','template0','template1')
    OR r.rolname=current_user OR lower(r.rolname)='public' OR lower(r.rolname) ~ '^pg_'
    OR NOT r.rolcanlogin OR r.rolinherit OR r.rolsuper OR r.rolcreatedb OR r.rolcreaterole
    OR r.rolreplication OR r.rolbypassrls
    OR EXISTS(SELECT 1 FROM pg_auth_members WHERE member=r.oid OR roleid=r.oid)
    OR EXISTS(SELECT 1 FROM pg_database WHERE datdba=r.oid)
    OR EXISTS(SELECT 1 FROM pg_namespace WHERE nspowner=r.oid)
    OR EXISTS(SELECT 1 FROM pg_class WHERE relowner=r.oid AND relpersistence<>'t')
    OR EXISTS(SELECT 1 FROM pg_proc WHERE proowner=r.oid)
    THEN RAISE EXCEPTION 'Unsafe AI cohort scheduler role'; END IF;
  -- Reject existing grants, including a reused mobile/admin role, rather than
  -- silently stripping or repurposing that account. Column ACLs count too.
  IF EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
      AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN
        has_table_privilege(r.oid,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(r.oid,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
        ELSE false END)
    OR EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
      AND CASE WHEN c.relkind='S' THEN
        has_sequence_privilege(r.oid,c.oid,'USAGE,SELECT,UPDATE')
        ELSE false END)
    OR EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_'
      AND n.nspname<>'information_schema' AND has_schema_privilege(r.oid,n.oid,'CREATE'))
    THEN RAISE EXCEPTION 'AI cohort scheduler must not have data or schema write privileges'; END IF;
  IF EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
      WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
      AND p.prosecdef AND has_schema_privilege(r.oid,n.oid,'USAGE')
      AND has_function_privilege(r.oid,p.oid,'EXECUTE')
      AND p.oid NOT IN ('hub.run_training_cohort_schedule()'::regprocedure,
        'hub.expire_training_cohort_demand()'::regprocedure))
    THEN RAISE EXCEPTION 'AI cohort scheduler has unrelated privileged function access'; END IF;
END $guard$;
GRANT USAGE ON SCHEMA hub TO :"cohort_scheduler_role";
REVOKE ALL ON FUNCTION hub.run_training_cohort_schedule() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION hub.run_training_cohort_schedule() TO :"cohort_scheduler_role";
REVOKE ALL ON FUNCTION hub.expire_training_cohort_demand() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION hub.expire_training_cohort_demand() TO :"cohort_scheduler_role";
DO $verify$
DECLARE r oid:=(SELECT oid FROM pg_roles WHERE rolname=current_setting('lefteria.cohort_scheduler_role'));
BEGIN
  IF NOT has_function_privilege(r,'hub.run_training_cohort_schedule()','EXECUTE')
    OR NOT has_function_privilege(r,'hub.expire_training_cohort_demand()','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
      WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
      AND p.prosecdef AND has_schema_privilege(r,n.oid,'USAGE')
      AND has_function_privilege(r,p.oid,'EXECUTE')
      AND p.oid NOT IN ('hub.run_training_cohort_schedule()'::regprocedure,
        'hub.expire_training_cohort_demand()'::regprocedure))
    THEN RAISE EXCEPTION 'AI cohort scheduler permission boundary unsafe'; END IF;
END $verify$;
