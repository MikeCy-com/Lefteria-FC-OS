\set ON_ERROR_STOP on
\set ECHO none
-- Migration first. This file is included within the checked runtime grants transaction.
\if :{?app_role}
\else
  DO $required$ BEGIN RAISE EXCEPTION 'public_first_team_live_app_role_required'; END $required$;
\endif
SELECT set_config('lefteria.live_runtime_role', :'app_role', true) AS live_runtime_role
\gset
REVOKE ALL ON FUNCTION club.read_public_first_team_live_match(),club.read_first_team_live_match(),
  club.is_unique_published_live_first_team(text) FROM PUBLIC, :"app_role";
DO $guard$
DECLARE
  runtime_name text := current_setting('lefteria.live_runtime_role');
  p pg_catalog.pg_proc%ROWTYPE;
BEGIN
  SELECT * INTO STRICT p FROM pg_catalog.pg_proc WHERE oid='club.read_public_first_team_live_match()'::regprocedure;
  IF NOT p.prosecdef OR p.provolatile <> 'v' OR p.prorettype <> 'jsonb'::regtype
    OR pg_catalog.regexp_replace(array_to_string(p.proconfig, ','), '[[:space:]]', '', 'g')
       IS DISTINCT FROM 'search_path=pg_catalog,pg_temp'
    OR btrim(p.prosrc, E' \n\r\t') <> 'SELECT club.read_first_team_live_match();'
    OR p.proowner <> (SELECT proowner FROM pg_catalog.pg_proc WHERE oid='club.read_first_team_live_match()'::regprocedure)
    OR has_function_privilege(runtime_name,'club.read_first_team_live_match()','EXECUTE')
    OR has_function_privilege(runtime_name,'club.is_unique_published_live_first_team(text)','EXECUTE')
    OR has_any_column_privilege(runtime_name,'club.first_team_live_match_current','SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(runtime_name,'club.first_team_live_match_revisions','SELECT,INSERT,UPDATE,REFERENCES')
  THEN RAISE EXCEPTION 'public_first_team_live_runtime_boundary_failed'; END IF;
END $guard$;
GRANT EXECUTE ON FUNCTION club.read_public_first_team_live_match() TO :"app_role";
