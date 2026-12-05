-- Owner-only, disposable local preview of four exact weekly slots.
\set ON_ERROR_STOP on
BEGIN;
SET LOCAL statement_timeout = '10s';
SET LOCAL lock_timeout = '3s';
DO $disposable$
BEGIN
  IF current_database() IS DISTINCT FROM 'lefteria_rewrite_identity_tests'
     OR current_user IS DISTINCT FROM 'lefteria_tests'
     OR session_user IS DISTINCT FROM 'lefteria_tests'
     OR (SELECT pg_catalog.pg_get_userbyid(datdba) FROM pg_catalog.pg_database
         WHERE datname=current_database()) IS DISTINCT FROM 'lefteria_tests'
     OR current_setting('port') IS DISTINCT FROM '54329'
     OR (inet_server_addr() IS NOT NULL AND host(inet_server_addr()) <> '127.0.0.1') THEN
    RAISE EXCEPTION 'training_pilot_readiness_requires_disposable_database';
  END IF;
END $disposable$;
\ir hub-training-pilot-readiness-probe.sql
SELECT unit_number, ready
  FROM pg_temp.training_pilot_readiness(
    :'policy'::integer, :'band', :'locale', :'position', :'audience')
  ORDER BY unit_number;
ROLLBACK;
