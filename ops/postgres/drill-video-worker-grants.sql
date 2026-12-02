\set ON_ERROR_STOP on
\set ECHO none
-- Explicit isolated operator action; not called by deployment.
\if :{?video_worker_role}
\else
  \quit 1
\endif
BEGIN;
SELECT set_config('lefteria.video_worker_role',:'video_worker_role',true);
DO $guard$
DECLARE n text:=current_setting('lefteria.video_worker_role');r pg_roles%ROWTYPE;
BEGIN
  SELECT * INTO r FROM pg_roles WHERE rolname=n;
  IF NOT FOUND OR n=current_user OR NOT r.rolcanlogin OR r.rolinherit OR r.rolsuper OR r.rolcreatedb
    OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls OR EXISTS(SELECT 1 FROM pg_auth_members WHERE member=r.oid)
    OR has_database_privilege(n,current_database(),'CREATE') OR has_database_privilege(n,current_database(),'TEMP')
    THEN RAISE EXCEPTION 'dedicated_video_worker_required'; END IF;
END $guard$;
GRANT USAGE ON SCHEMA club TO :"video_worker_role";
GRANT EXECUTE ON FUNCTION club.claim_drill_video(),club.finish_drill_video(uuid,uuid,text,bytea,bytea,integer,integer,integer)
  TO :"video_worker_role";
DO $verify$
DECLARE n text:=current_setting('lefteria.video_worker_role');
BEGIN
  IF EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace s ON s.oid=c.relnamespace
    WHERE s.nspname NOT LIKE 'pg_%' AND s.nspname<>'information_schema' AND c.relkind IN ('r','p','v','m','f')
      AND (has_table_privilege(n,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(n,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')))
    OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace s ON s.oid=p.pronamespace
      WHERE p.prosecdef AND s.nspname NOT LIKE 'pg_%' AND s.nspname<>'information_schema'
        AND has_schema_privilege(n,s.oid,'USAGE') AND has_function_privilege(n,p.oid,'EXECUTE')
        AND p.oid NOT IN ('club.claim_drill_video()'::regprocedure,'club.finish_drill_video(uuid,uuid,text,bytea,bytea,integer,integer,integer)'::regprocedure))
    THEN RAISE EXCEPTION 'video_worker_privileges_unsafe'; END IF;
END $verify$;
COMMIT;
