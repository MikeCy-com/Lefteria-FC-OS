\set ON_ERROR_STOP on
\set ECHO none
-- Owner-only, after the PublicAppInfo migration. Included by the application
-- grants transaction. The runtime role may execute the public read and cannot
-- read or write public_content.android_app_packages directly.
\if :{?app_role}
\else
  DO $required$ BEGIN RAISE EXCEPTION 'public_app_info_app_role_required'; END $required$;
\endif
SELECT set_config('lefteria.app_info_runtime_role', :'app_role', true) AS app_info_runtime_role
\gset
REVOKE ALL ON TABLE public_content.android_app_packages FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION public_content.read_public_app_info() FROM PUBLIC, :"app_role";
DO $public_app_info_reader_guard$
DECLARE
  p record;
  runtime_name text := current_setting('lefteria.app_info_runtime_role');
BEGIN
  IF to_regclass('public_content.android_app_packages') IS NULL
     OR to_regprocedure('public_content.read_public_app_info()') IS NULL THEN
    RAISE EXCEPTION 'public_app_info_migration_required';
  END IF;
  SELECT prosecdef, provolatile, proconfig INTO p
  FROM pg_catalog.pg_proc
  WHERE oid = 'public_content.read_public_app_info()'::regprocedure;
  IF NOT FOUND OR p.prosecdef IS DISTINCT FROM true
      OR p.provolatile IS DISTINCT FROM 's'
      OR NOT EXISTS (
          SELECT 1 FROM unnest(coalesce(p.proconfig, ARRAY[]::text[])) AS config(entry)
          WHERE regexp_replace(config.entry, '[[:space:]]', '', 'g') =
            'search_path=pg_catalog,pg_temp'
      ) THEN
    RAISE EXCEPTION 'Unreviewed public app info function; deny runtime grant';
  END IF;
  IF NOT (SELECT relrowsecurity FROM pg_catalog.pg_class
          WHERE oid = 'public_content.android_app_packages'::regclass) THEN
    RAISE EXCEPTION 'Public app package table must have row security enabled';
  END IF;
  IF has_any_column_privilege(runtime_name, 'public_content.android_app_packages', 'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(runtime_name, 'public_content.android_app_packages', 'DELETE,TRUNCATE,TRIGGER') THEN
    RAISE EXCEPTION 'Public app package table cannot be directly exposed';
  END IF;
END
$public_app_info_reader_guard$;
GRANT EXECUTE ON FUNCTION public_content.read_public_app_info() TO :"app_role";
