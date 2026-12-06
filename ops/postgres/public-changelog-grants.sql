\set ON_ERROR_STOP on
\set ECHO none
-- Owner-only, after the PublicChangelog migration. Included by the application
-- grants transaction. The runtime role may execute the public read and cannot
-- read or write public_content.changelog_entries directly.
\if :{?app_role}
\else
  DO $required$ BEGIN RAISE EXCEPTION 'public_changelog_app_role_required'; END $required$;
\endif
SELECT set_config('lefteria.changelog_runtime_role', :'app_role', true) AS changelog_runtime_role
\gset
REVOKE ALL ON TABLE public_content.changelog_entries FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION public_content.changelog_items_valid(text[]) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION public_content.read_public_changelog() FROM PUBLIC, :"app_role";
DO $public_changelog_reader_guard$
DECLARE
  p record;
  runtime_name text := current_setting('lefteria.changelog_runtime_role');
BEGIN
  IF to_regclass('public_content.changelog_entries') IS NULL
     OR to_regprocedure('public_content.read_public_changelog()') IS NULL THEN
    RAISE EXCEPTION 'public_changelog_migration_required';
  END IF;
  SELECT prosecdef, provolatile, proconfig INTO p
  FROM pg_catalog.pg_proc
  WHERE oid = 'public_content.read_public_changelog()'::regprocedure;
  IF NOT FOUND OR p.prosecdef IS DISTINCT FROM true
      OR p.provolatile IS DISTINCT FROM 's'
      OR NOT EXISTS (
          SELECT 1 FROM unnest(coalesce(p.proconfig, ARRAY[]::text[])) AS config(entry)
          WHERE regexp_replace(config.entry, '[[:space:]]', '', 'g') =
            'search_path=pg_catalog,pg_temp'
      ) THEN
    RAISE EXCEPTION 'Unreviewed public changelog function; deny runtime grant';
  END IF;
  IF NOT (SELECT relrowsecurity FROM pg_catalog.pg_class
          WHERE oid = 'public_content.changelog_entries'::regclass) THEN
    RAISE EXCEPTION 'Public changelog table must have row security enabled';
  END IF;
  IF has_any_column_privilege(runtime_name, 'public_content.changelog_entries', 'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(runtime_name, 'public_content.changelog_entries', 'DELETE,TRUNCATE,TRIGGER') THEN
    RAISE EXCEPTION 'Public changelog table cannot be directly exposed';
  END IF;
END
$public_changelog_reader_guard$;
GRANT EXECUTE ON FUNCTION public_content.read_public_changelog() TO :"app_role";
