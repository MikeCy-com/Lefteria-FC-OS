\set ON_ERROR_STOP on
\if :{?app_role}
\else
  \quit 1
\endif
\if :{?admin_auth_role}
\else
  \quit 1
\endif
BEGIN;
SELECT set_config('lefteria.fan_advertising_app_role', :'app_role', true);
SELECT set_config('lefteria.fan_advertising_admin_role', :'admin_auth_role', true);
DO $guard$
DECLARE name text; role_row pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres','template0','template1')
    OR current_setting('lefteria.fan_advertising_app_role')=current_setting('lefteria.fan_advertising_admin_role')
    THEN RAISE EXCEPTION 'distinct_fan_advertising_runtime_roles_required'; END IF;
  FOREACH name IN ARRAY ARRAY[current_setting('lefteria.fan_advertising_app_role'),current_setting('lefteria.fan_advertising_admin_role')]
  LOOP
    SELECT * INTO role_row FROM pg_roles WHERE rolname=name;
    IF NOT FOUND OR octet_length(name) NOT BETWEEN 1 AND 63 OR lower(name)='public' OR lower(name)~'^pg_'
      OR name=current_user OR NOT role_row.rolcanlogin OR role_row.rolinherit OR role_row.rolsuper
      OR role_row.rolcreatedb OR role_row.rolcreaterole OR role_row.rolreplication OR role_row.rolbypassrls
      OR EXISTS(SELECT 1 FROM pg_auth_members WHERE member=role_row.oid OR roleid=role_row.oid)
      OR EXISTS(SELECT 1 FROM pg_database WHERE datdba=role_row.oid)
      OR EXISTS(SELECT 1 FROM pg_namespace WHERE nspowner=role_row.oid AND nspname!~'^pg_')
      OR EXISTS(SELECT 1 FROM pg_class WHERE relowner=role_row.oid AND relpersistence<>'t')
      OR EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE p.proowner=role_row.oid
        AND n.nspname!~'^pg_' AND n.nspname<>'information_schema')
      OR has_database_privilege(name,current_database(),'CREATE') OR has_database_privilege(name,current_database(),'TEMP')
      THEN RAISE EXCEPTION 'fan_advertising_runtime_role_unsafe'; END IF;
  END LOOP;
END $guard$;
GRANT USAGE ON SCHEMA club TO :"app_role";
GRANT USAGE ON SCHEMA marketing TO :"admin_auth_role";
REVOKE ALL ON marketing.fan_ad_placements,marketing.fan_feed_mix FROM PUBLIC, :"app_role", :"admin_auth_role";
DO $revoke$
DECLARE item record; columns text;
  app_name text:=current_setting('lefteria.fan_advertising_app_role');
  admin_name text:=current_setting('lefteria.fan_advertising_admin_role');
BEGIN
  SELECT string_agg(format('%I',a.attname),',' ORDER BY a.attnum) INTO columns
    FROM pg_attribute a WHERE a.attrelid='marketing.fan_ad_placements'::regclass AND a.attnum>0 AND NOT a.attisdropped;
  EXECUTE format('REVOKE ALL PRIVILEGES (%s) ON TABLE marketing.fan_ad_placements FROM PUBLIC,%I,%I',columns,app_name,admin_name);
  SELECT string_agg(format('%I',a.attname),',' ORDER BY a.attnum) INTO columns
    FROM pg_attribute a WHERE a.attrelid='marketing.fan_feed_mix'::regclass AND a.attnum>0 AND NOT a.attisdropped;
  EXECUTE format('REVOKE ALL PRIVILEGES (%s) ON TABLE marketing.fan_feed_mix FROM PUBLIC,%I,%I',columns,app_name,admin_name);
  FOR item IN SELECT p.oid::regprocedure signature FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
    WHERE n.nspname='marketing' AND (p.proname LIKE 'fan_ad_%' OR p.proname IN ('fan_feed_mix_admin','fan_feed_mix_valid')) OR n.nspname='club' AND p.proname IN ('fan_ad_feed','fan_ad_image','fan_feed_mix')
  LOOP EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC,%I,%I',item.signature,app_name,admin_name); END LOOP;
END $revoke$;
GRANT EXECUTE ON FUNCTION
  marketing.fan_feed_mix_admin(text,text,text,integer,jsonb),
  marketing.fan_ad_admin(text,text,text,uuid,integer,jsonb,bytea),
  marketing.fan_ad_admin_image(text,text,uuid,integer)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION
  club.fan_feed_mix(),
  club.fan_ad_feed(uuid,bigint,uuid,text,text,timestamptz),
  club.fan_ad_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer)
  TO :"app_role";
COMMIT;
