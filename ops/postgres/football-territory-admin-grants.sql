\set ON_ERROR_STOP on
-- OPERATOR-APPROVED, for the dedicated WebAdmin login and mobile app roles.
-- Apply only after the territory admin migration and web-admin auth bootstrap.
\if :{?admin_auth_role}
\else
  DO $required$ BEGIN RAISE EXCEPTION 'football_admin_role_required'; END $required$;
\endif
\if :{?app_role}
\else
  DO $required$ BEGIN RAISE EXCEPTION 'football_mobile_role_required'; END $required$;
\endif
BEGIN;
SELECT set_config('lefteria.football_admin_role', :'admin_auth_role', true),
       set_config('lefteria.football_mobile_role', :'app_role', true);
DO $guard$
DECLARE
  a text:=current_setting('lefteria.football_admin_role');
  m text:=current_setting('lefteria.football_mobile_role');
  f oid;
  c record;
BEGIN
  IF a=m OR a=current_user OR m=current_user OR
    NOT EXISTS(SELECT 1 FROM pg_roles WHERE rolname=a
      AND rolcanlogin AND NOT rolsuper AND NOT rolbypassrls AND NOT rolinherit)
    OR NOT EXISTS(SELECT 1 FROM pg_roles WHERE rolname=m AND NOT rolsuper)
  THEN RAISE EXCEPTION 'football_admin_roles_invalid'; END IF;
  FOREACH f IN ARRAY ARRAY[
    'club.authorize_admin_football(text,text)'::regprocedure::oid,
    'club.admin_football_allowed(uuid,text,text,uuid,uuid,boolean)'::regprocedure::oid,
    'club.read_admin_football_directory(text,text)'::regprocedure::oid,
    'club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure::oid,
    'club.write_admin_match_publication(text,text,uuid,integer,text,integer,integer,boolean)'::regprocedure::oid,
    'club.read_admin_first_team_live_match(text,uuid)'::regprocedure::oid,
    'club.write_admin_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean)'::regprocedure::oid
  ] LOOP
    IF NOT EXISTS(SELECT 1 FROM pg_proc p WHERE p.oid=f
      AND p.prosecdef AND p.proowner=(
        SELECT relowner FROM pg_class WHERE oid='club.football_cities'::regclass)
      AND EXISTS(SELECT 1 FROM unnest(coalesce(p.proconfig,ARRAY[]::text[])) AS conf(entry)
        WHERE regexp_replace(conf.entry,'[[:space:]]','','g')='search_path=pg_catalog,pg_temp'))
      OR EXISTS(SELECT 1 FROM pg_proc p,
        LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
        WHERE p.oid=f AND acl.grantee=0 AND acl.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'football_admin_function_unprotected'; END IF;
  END LOOP;
  FOR c IN SELECT unnest(ARRAY[
    'football_cities','football_locations','football_operational_scopes',
    'academy_group_location_assignments','football_opponents',
    'football_playing_fields','football_training_bases','football_match_drafts',
    'football_match_publications','football_match_publication_revisions',
    'first_team_live_match_current','first_team_live_match_revisions',
    'football_city_admin_grants','football_location_admin_grants',
    'football_team_admin_grants']) AS name
  LOOP
    IF has_any_column_privilege(a,format('club.%I',c.name),'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(a,format('club.%I',c.name),'DELETE,TRUNCATE,TRIGGER')
      OR has_any_column_privilege(m,format('club.%I',c.name),'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(m,format('club.%I',c.name),'DELETE,TRUNCATE,TRIGGER')
    THEN RAISE EXCEPTION 'football_catalog_direct_table_privilege'; END IF;
  END LOOP;
END $guard$;

GRANT USAGE ON SCHEMA club TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.read_admin_football_directory(text,text)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.create_admin_football_resource(text,text,text,jsonb)
  TO :"admin_auth_role";
-- Helpers always execute within the owner-definer SQL; never grant their
-- callable signatures or private table SELECT to a browser-facing role.
REVOKE ALL ON FUNCTION club.authorize_admin_football(text,text),
  club.admin_football_allowed(uuid,text,text,uuid,uuid,boolean),
  club.selected_academy_match_season_name(text), club.academy_match_record_seasons(),
  club.reject_match_season_change()
  FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.read_admin_football_directory(text,text),
  club.create_admin_football_resource(text,text,text,jsonb)
  FROM :"app_role";
-- Exact per-team settings, never direct access to private configuration rows.
REVOKE ALL ON TABLE club.group_match_timing FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.require_admin_match_timing_host(text,text,text),club.freeze_match_timing()
  FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.read_admin_group_match_timing(text,text,text),
  club.write_admin_group_match_timing(text,text,text,integer,integer,integer)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.read_admin_group_match_timing(text,text,text),
  club.write_admin_group_match_timing(text,text,text,integer,integer,integer) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.write_admin_match_publication(text,text,uuid,integer,text,integer,integer,boolean)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.write_admin_match_publication(text,text,uuid,integer,text,integer,integer,boolean)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.match_fixture_visible(club.football_match_drafts)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_first_team_live_match(text,uuid),
  club.write_admin_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.read_admin_first_team_live_match(text,uuid),
  club.write_admin_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.write_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean),
  club.read_first_team_live_match(),club.is_unique_published_live_first_team(text)
  FROM PUBLIC, :"admin_auth_role", :"app_role";
-- The new official statistics reader is an internal owner-only building
-- block. Do not expose it directly to the shared app or WebAdmin runtime.
REVOKE ALL ON FUNCTION club.academy_verified_official_statistics(text,text)
  FROM PUBLIC, :"admin_auth_role", :"app_role";
DO $official_guard$
BEGIN
  IF has_function_privilege(current_setting('lefteria.football_admin_role'),
       'club.academy_verified_official_statistics(text,text)','EXECUTE')
    OR has_function_privilege(current_setting('lefteria.football_mobile_role'),
       'club.academy_verified_official_statistics(text,text)','EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p
      CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='club.academy_verified_official_statistics(text,text)'::regprocedure
        AND a.grantee=0 AND a.privilege_type='EXECUTE')
  THEN RAISE EXCEPTION 'academy_official_stats_runtime_permission'; END IF;
END $official_guard$;
-- Sporting publication authority is private until a separately reviewed
-- release adds a bounded endpoint and exact runtime grants.
REVOKE ALL ON TABLE club.academy_sporting_publication_consents,club.academy_sporting_publication_reviews
  FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.current_academy_sporting_consent(text),
  club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid),
  club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid),
  club.academy_sporting_publication_allowed(text),
  club.read_approved_academy_official_statistics(text,text)
  FROM PUBLIC, :"admin_auth_role", :"app_role";
DO $sporting_guard$
DECLARE role_name text; signature text; relation_name text;
BEGIN
  FOREACH role_name IN ARRAY ARRAY[current_setting('lefteria.football_admin_role'),current_setting('lefteria.football_mobile_role')] LOOP
    FOREACH signature IN ARRAY ARRAY[
      'club.current_academy_sporting_consent(text)',
      'club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid)',
      'club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid)',
      'club.academy_sporting_publication_allowed(text)',
      'club.read_approved_academy_official_statistics(text,text)'] LOOP
      IF has_function_privilege(role_name,signature,'EXECUTE')
        OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL
          aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
          WHERE p.oid=signature::regprocedure AND a.grantee=0 AND a.privilege_type='EXECUTE')
        THEN RAISE EXCEPTION 'academy_sporting_publication_runtime_function_permission'; END IF;
    END LOOP;
    FOREACH relation_name IN ARRAY ARRAY['club.academy_sporting_publication_consents','club.academy_sporting_publication_reviews'] LOOP
      IF has_table_privilege(role_name,relation_name,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(role_name,relation_name,'SELECT,INSERT,UPDATE,REFERENCES')
        THEN RAISE EXCEPTION 'academy_sporting_publication_runtime_table_permission'; END IF;
    END LOOP;
  END LOOP;
END $sporting_guard$;
REVOKE ALL ON TABLE public_content.academy_sporting_profile_release FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION public_content.read_academy_sporting_profile(text) FROM PUBLIC, :"admin_auth_role";
DO $sporting_release_guard$
DECLARE role_name text;
BEGIN
  FOREACH role_name IN ARRAY ARRAY[current_setting('lefteria.football_admin_role'),current_setting('lefteria.football_mobile_role')] LOOP
    IF has_table_privilege(role_name,'public_content.academy_sporting_profile_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(role_name,'public_content.academy_sporting_profile_release','SELECT,INSERT,UPDATE,REFERENCES')
      THEN RAISE EXCEPTION 'academy_sporting_profile_release_role_permission'; END IF;
  END LOOP;
  IF has_function_privilege(current_setting('lefteria.football_admin_role'),
      'public_content.read_academy_sporting_profile(text)','EXECUTE')
    THEN RAISE EXCEPTION 'academy_sporting_profile_admin_runtime_permission'; END IF;
END $sporting_release_guard$;
COMMIT;
