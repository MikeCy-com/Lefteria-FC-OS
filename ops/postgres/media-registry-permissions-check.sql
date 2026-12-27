-- Included by web-admin-auth-permissions-check.sql after the role names are pinned.
-- Neither runtime role may read/write the registry directly; future access must
-- be through only the following explicitly reviewed owner-scoped functions.
DO $media_registry$
DECLARE
  mobile_name text := current_setting('lefteria.mobile_runtime_role');
  admin_name text := current_setting('lefteria.admin_auth_role');
  media_schema oid;
  assets_table oid;
  objects_table oid;
  usage_table oid;
BEGIN
  SELECT n.oid INTO media_schema FROM pg_namespace n WHERE n.nspname='media';
  IF media_schema IS NOT NULL THEN
    SELECT c.oid INTO assets_table FROM pg_class c
      WHERE c.relnamespace=media_schema AND c.relname='assets';
    SELECT c.oid INTO objects_table FROM pg_class c
      WHERE c.relnamespace=media_schema AND c.relname='asset_objects';
    SELECT c.oid INTO usage_table FROM pg_class c
      WHERE c.relnamespace=media_schema AND c.relname='organization_usage';
  END IF;
  IF media_schema IS NULL OR assets_table IS NULL OR objects_table IS NULL OR usage_table IS NULL THEN
    RAISE EXCEPTION 'media_registry_schema_missing';
  END IF;
  IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid=assets_table)
    OR NOT (SELECT relrowsecurity FROM pg_class WHERE oid=objects_table)
    OR NOT (SELECT relrowsecurity FROM pg_class WHERE oid=usage_table) THEN
    RAISE EXCEPTION 'media_registry_row_security_missing';
  END IF;
  IF NOT has_schema_privilege(mobile_name,media_schema,'USAGE')
    OR NOT has_schema_privilege(admin_name,media_schema,'USAGE')
    OR has_schema_privilege(mobile_name,media_schema,'CREATE')
    OR has_schema_privilege(admin_name,media_schema,'CREATE')
    OR has_table_privilege(mobile_name,assets_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(admin_name,assets_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(mobile_name,objects_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(admin_name,objects_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,assets_table,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(admin_name,assets_table,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(mobile_name,objects_table,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(admin_name,objects_table,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_table_privilege(mobile_name,usage_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(admin_name,usage_table,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(mobile_name,usage_table,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(admin_name,usage_table,'SELECT,INSERT,UPDATE,REFERENCES') THEN
    RAISE EXCEPTION 'media_registry_runtime_direct_access';
  END IF;
  IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid='media.shop_product_images'::regclass)
    OR EXISTS(SELECT 1 FROM unnest(ARRAY[mobile_name,admin_name]) r(role_name)
      WHERE has_table_privilege(r.role_name,'media.shop_product_images','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(r.role_name,'media.shop_product_images','SELECT,INSERT,UPDATE,REFERENCES'))
  THEN RAISE EXCEPTION 'media_shop_product_direct_access'; END IF;
  IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid='media.academy_group_photos'::regclass)
    OR EXISTS(SELECT 1 FROM unnest(ARRAY[mobile_name,admin_name]) r(role_name)
      WHERE has_table_privilege(r.role_name,'media.academy_group_photos','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
        OR has_any_column_privilege(r.role_name,'media.academy_group_photos','SELECT,INSERT,UPDATE,REFERENCES'))
  THEN RAISE EXCEPTION 'media_academy_group_photo_direct_access'; END IF;
  -- Check both required grants and denials; do not allow any other media routine.
  IF EXISTS (
    SELECT 1 FROM pg_proc p
    WHERE p.pronamespace=media_schema
      AND (has_function_privilege(mobile_name,p.oid,'EXECUTE') <>
             (p.oid IN ('media.read_public_asset(uuid,text)'::regprocedure,'media.read_published_news_asset(uuid,text)'::regprocedure,'media.read_published_sponsorship_asset(uuid,text)'::regprocedure,'media.read_published_club_image_asset(uuid,text)'::regprocedure,'media.read_published_shop_product_asset(uuid,text)'::regprocedure,'media.read_published_shop_product_images(text)'::regprocedure))
        OR has_function_privilege(admin_name,p.oid,'EXECUTE') <>
             (p.oid IN ('media.stage_website_page_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_website_page_asset(text,uuid,text)'::regprocedure,
                        'media.stage_news_draft_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_news_draft_asset(text,uuid,text)'::regprocedure,
                        'media.stage_news_article_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_news_article_asset(text,uuid,text)'::regprocedure,
                        'media.stage_sponsorship_asset(text,text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_sponsorship_asset(text,uuid,text)'::regprocedure,
                        'media.stage_club_image_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_club_image_asset(text,uuid,text)'::regprocedure,
                        'media.stage_pos_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_pos_product_asset(text,uuid,text)'::regprocedure,
                        'media.stage_shop_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_shop_product_asset(text,uuid,text)'::regprocedure,
                        'media.read_admin_shop_product_images(text,text)'::regprocedure,
                        'media.save_shop_product_image(text,text,text,bigint,uuid,text)'::regprocedure,
                        'media.stage_academy_group_photo(text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
                        'media.read_admin_academy_group_photo(text,text)'::regprocedure,
                        'media.read_admin_academy_group_photo_asset(text,uuid,text)'::regprocedure,
                        'media.save_academy_group_photo(text,text,bigint,uuid,text)'::regprocedure)))
  ) THEN
    RAISE EXCEPTION 'media_registry_unreviewed_function_grant';
  END IF;
END $media_registry$;
