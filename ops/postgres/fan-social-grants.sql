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
SELECT set_config('lefteria.fan_social_app_role', :'app_role', true);
SELECT set_config('lefteria.fan_social_admin_role', :'admin_auth_role', true);
DO $guard$
DECLARE name text; role_row pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres','template0','template1')
    OR current_setting('lefteria.fan_social_app_role')=current_setting('lefteria.fan_social_admin_role')
    THEN RAISE EXCEPTION 'distinct_fan_social_runtime_roles_required'; END IF;
  FOREACH name IN ARRAY ARRAY[current_setting('lefteria.fan_social_app_role'),current_setting('lefteria.fan_social_admin_role')]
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
      THEN RAISE EXCEPTION 'fan_social_runtime_role_unsafe'; END IF;
  END LOOP;
END $guard$;
GRANT USAGE ON SCHEMA club TO :"app_role", :"admin_auth_role";
REVOKE ALL ON club.fan_social_message_sources,club.fan_social_interests,club.fan_social_choices,club.fan_social_marks,club.fan_social_links,club.fan_social_mentions,
  club.fan_social_target_follows, club.fan_social_player_links,
  club.fan_social_likes, club.fan_social_comments, club.fan_social_video_jobs,
  club.fan_social_video_sources, club.fan_social_video_results,club.fan_content_checks,
  club.fan_content_policy_settings,club.fan_content_claim_receipts,
  club.fan_content_late_safety_signals FROM PUBLIC, :"app_role", :"admin_auth_role";
DO $revoke$
DECLARE item record; app_name text := current_setting('lefteria.fan_social_app_role');
  admin_name text := current_setting('lefteria.fan_social_admin_role'); columns text;
BEGIN
  FOR item IN SELECT c.oid,c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    WHERE n.nspname='club' AND c.relname IN ('fan_social_target_follows','fan_social_player_links','fan_social_likes',
      'fan_social_message_sources','fan_social_interests','fan_social_choices','fan_social_marks','fan_social_links','fan_social_mentions',
      'fan_social_comments','fan_social_video_jobs','fan_social_video_sources','fan_social_video_results',
      'fan_content_checks','fan_content_policy_settings','fan_content_claim_receipts','fan_content_late_safety_signals')
  LOOP
    SELECT string_agg(format('%I',a.attname),',' ORDER BY a.attnum) INTO columns
      FROM pg_attribute a WHERE a.attrelid=item.oid AND a.attnum>0 AND NOT a.attisdropped;
    EXECUTE format('REVOKE ALL PRIVILEGES (%s) ON TABLE club.%I FROM PUBLIC, %I, %I', columns, item.relname, app_name, admin_name);
  END LOOP;
  FOR item IN SELECT p.oid::regprocedure AS signature FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
    WHERE n.nspname='club' AND (p.proname LIKE 'fan_social_%' OR p.proname LIKE 'fan_content_%' OR
      p.proname IN ('enqueue_fan_video','claim_fan_video','finish_fan_video','claim_fan_content_check','finish_fan_content_check'))
  LOOP
    EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC, %I, %I', item.signature, app_name, admin_name);
  END LOOP;
END $revoke$;
GRANT EXECUTE ON FUNCTION
  club.fan_social_friends(uuid,bigint,uuid,text,text,timestamptz,text,integer),
  club.fan_social_stories(uuid,bigint,uuid,text,text,timestamptz,integer),
  club.fan_social_story(uuid,bigint,uuid,text,text,timestamptz,uuid,integer),
  club.fan_social_message_source(uuid,bigint,uuid,text,text,timestamptz,uuid,bigint),
  club.fan_social_send_reference(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,text,text,uuid,integer),
  club.fan_social_my_topics(uuid,bigint,uuid,text,text,timestamptz,integer,text,text),
  club.fan_social_feed_videos(uuid,bigint,uuid,text,text,timestamptz,text,text,integer),
  club.fan_social_day(uuid,bigint,uuid,text,text,timestamptz),
  club.fan_social_activity(uuid,bigint,uuid,text,text,timestamptz,text,integer),
  club.fan_social_thread_reply(uuid,bigint,uuid,text,text,timestamptz,uuid,integer,uuid,uuid,text),
  club.fan_social_thread(uuid,bigint,uuid,text,text,timestamptz,uuid,integer,uuid),
  club.fan_social_settings(uuid,bigint,uuid,text,text,timestamptz,integer,boolean,boolean,boolean,boolean),
  club.fan_social_timeline(uuid,bigint,uuid,text,text,timestamptz,text,integer,uuid,text),
  club.fan_social_distribution(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,boolean,uuid),
  club.fan_social_topics(uuid,bigint,uuid,text,text,timestamptz),
  club.fan_social_suggestions(uuid,bigint,uuid,text,text,timestamptz,text),
  club.fan_social_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,bytea,text,integer,uuid),
  club.fan_social_media(uuid,bigint,uuid,text,text,timestamptz,uuid,integer,uuid,text),
  club.fan_social_engagement(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer),
  club.fan_social_targets(uuid,bigint,uuid,text,text,timestamptz,text,text,text,text,text,integer,boolean),
  club.enqueue_fan_video(uuid,bigint,uuid,text,text,timestamptz,uuid,integer,uuid,text,bytea)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION
  club.fan_social_moderate(text,text,uuid,integer,uuid,boolean,text,integer),
  club.fan_social_moderator_media(text,uuid,integer,uuid,text),
  club.fan_content_policy(text,text,integer,text[],text[])
  TO :"admin_auth_role";
COMMIT;
