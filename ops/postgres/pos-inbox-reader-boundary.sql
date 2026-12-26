-- Shared by provisioning and the restricted web-admin connection probe.
-- Schema USAGE must not make any other cashier operation accessible.
DO $pos_inbox$
DECLARE
  auth_name text := current_setting('lefteria.admin_auth_role');
  mobile_name text := current_setting('lefteria.mobile_runtime_role');
  readers oid[] := ARRAY[
    'pos_cashier.read_admin_pos_sites(text,text)'::regprocedure::oid,
    'pos_cashier.read_admin_pos_site_sales(text,text,text)'::regprocedure::oid
  ];
  cashier oid := 'pos_cashier'::regnamespace;
BEGIN
  IF NOT has_schema_privilege(auth_name,cashier,'USAGE')
    OR has_schema_privilege(auth_name,cashier,'CREATE')
    OR has_schema_privilege(mobile_name,cashier,'USAGE,CREATE')
    OR EXISTS (
      SELECT 1 FROM pg_proc p WHERE p.pronamespace=cashier AND (
        has_function_privilege(auth_name,p.oid,'EXECUTE') <> (p.oid=ANY(readers))
        OR has_function_privilege(mobile_name,p.oid,'EXECUTE')
      )
    )
  THEN RAISE EXCEPTION 'Unexpected POS inbox schema or routine privileges'; END IF;

  IF EXISTS (
    SELECT 1 FROM pg_proc p WHERE p.oid=ANY(readers) AND (
      NOT p.prosecdef OR p.prokind<>'f' OR p.prorettype<>'jsonb'::regtype
      OR p.proowner<>(SELECT relowner FROM pg_class WHERE oid='pos_cashier.sales'::regclass)
      OR NOT EXISTS (
        SELECT 1 FROM unnest(p.proconfig) AS conf(entry)
        WHERE regexp_replace(conf.entry,'[[:space:]]','','g')='search_path=pg_catalog,pg_temp'
      )
      OR EXISTS (
        SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
        WHERE acl.grantee=0 AND acl.privilege_type='EXECUTE'
      )
    )
  ) THEN RAISE EXCEPTION 'Unsafe POS inbox reader definition'; END IF;

  IF EXISTS (
    SELECT 1 FROM pg_class c
    WHERE (c.relnamespace=cashier OR c.oid='pos.academy_football_location_links'::regclass)
      AND c.relkind IN ('r','p','v','m','f')
      AND (has_any_column_privilege(auth_name,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(auth_name,c.oid,'DELETE,TRUNCATE,TRIGGER')
        OR has_any_column_privilege(mobile_name,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(mobile_name,c.oid,'DELETE,TRUNCATE,TRIGGER'))
  ) THEN RAISE EXCEPTION 'POS inbox must not expose raw cashier or site mapping data'; END IF;
END $pos_inbox$;
