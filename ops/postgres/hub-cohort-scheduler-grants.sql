\set ON_ERROR_STOP on
\set ECHO none
-- Explicit operator-only provision in an isolated migrated preview database.
-- Never use the API, owner, AI worker or delivery worker account.
\if :{?cohort_scheduler_role}
\else
\echo 'cohort_scheduler_role is required; refusing grants'
\quit 1
\endif
BEGIN;
\ir hub-cohort-scheduler-grant-boundary.sql
COMMIT;
