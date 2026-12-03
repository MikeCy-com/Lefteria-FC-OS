\set ON_ERROR_STOP on
\set ECHO none
-- Operator only; dedicated migrated rewrite DB, after runtime role bootstrap.
-- Create a unique LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE
-- NOREPLICATION NOBYPASSRLS role with no memberships and a secret supplied
-- out of band. Never reuse the API, admin, worker or migration credentials.
\if :{?passing_verifier_role}
\else
  \echo 'passing_verifier_role is required'
  \quit 2
\endif
BEGIN;
\ir hub-passing-verifier-grant-boundary.sql
COMMIT;
