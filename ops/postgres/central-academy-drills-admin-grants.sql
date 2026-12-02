\set ON_ERROR_STOP on
\set ECHO none
-- Explicit operator gate: isolated staging only after migration/role checks.
\if :{?admin_auth_role}
\else
  DO $required$ BEGIN RAISE EXCEPTION 'admin_auth_role_required'; END $required$;
\endif
\if :{?app_role}
\else
  DO $required$ BEGIN RAISE EXCEPTION 'mobile_runtime_role_required'; END $required$;
\endif
BEGIN;
SELECT set_config('lefteria.drill_admin_role',:'admin_auth_role',true);
SELECT set_config('lefteria.drill_mobile_role',:'app_role',true);
DO $check$
DECLARE a text:=current_setting('lefteria.drill_admin_role');m text:=current_setting('lefteria.drill_mobile_role');p oid;
BEGIN
  IF a=m OR a=current_user OR m=current_user OR
    (SELECT count(*) FROM pg_roles WHERE rolname IN(a,m) AND rolcanlogin AND NOT rolinherit AND NOT rolsuper AND NOT rolbypassrls)<>2
  THEN RAISE EXCEPTION 'drill_role_preconditions'; END IF;
  FOREACH p IN ARRAY ARRAY[
    'club.read_central_academy_drills(text,text,text,text,text,integer)'::regprocedure::oid,
    'club.write_central_academy_drill(text,uuid,integer,text,text,text,text,integer,text,text)'::regprocedure::oid,
    'club.write_central_academy_drill_content(text,uuid,integer,text,text,text,text,integer,text,text,jsonb)'::regprocedure::oid,
    'club.read_admin_training_drills(text,text,uuid,integer)'::regprocedure::oid,
    'club.write_admin_training_drills(text,text,uuid,integer,jsonb)'::regprocedure::oid,
    'club.approve_admin_training_drill_plan(text,text,uuid,integer,text,boolean)'::regprocedure::oid,
    'club.read_admin_coach_training_groups(text)'::regprocedure::oid,
    'club.submit_admin_training_plan(text,text,uuid,integer,boolean)'::regprocedure::oid,
    'club.read_coach_drill_proposals(text,integer)'::regprocedure::oid,
    'club.submit_coach_drill_proposal(text,uuid,text,text,text,integer,text,text)'::regprocedure::oid,
    'club.submit_coach_drill_proposal_content(text,uuid,text,text,text,integer,text,text,jsonb)'::regprocedure::oid,
    'club.read_admin_training_delivery(text,text,uuid,integer)'::regprocedure::oid,
    'club.write_admin_training_delivery(text,text,uuid,integer,integer,jsonb)'::regprocedure::oid,
    'club.submit_linked_coach_drill_proposal(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text)'::regprocedure::oid,
    'club.submit_linked_coach_drill_proposal_content(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text,jsonb)'::regprocedure::oid,
    'club.apply_coach_drill_revision(text,uuid,integer,integer)'::regprocedure::oid
  ] LOOP
    IF NOT (SELECT prosecdef AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(proacl,acldefault('f',proowner)))
      WHERE grantee=0 AND privilege_type='EXECUTE') FROM pg_proc WHERE oid=p)
    THEN RAISE EXCEPTION 'drill_definer_boundary'; END IF;
  END LOOP;
END $check$;
GRANT USAGE ON SCHEMA club TO :"admin_auth_role";
REVOKE ALL ON club.academy_coaching_drills,club.academy_coaching_drill_versions,club.academy_training_plan_submissions,club.academy_coach_drill_proposals,club.academy_training_delivery_revisions FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.valid_drill_coaching_content(jsonb),club.valid_drill_animation(jsonb),club.require_central_academy_drills(text,boolean),club.central_academy_drill_view(club.academy_coaching_drills),club.require_training_drill_group(uuid,text),club.guard_training_drill_plan(),club.snapshot_training_drill_event(),club.require_training_drill_review_rollout(),club.training_drill_plan_view(club.academy_training_plan_drafts),club.require_training_assigned_group(uuid,text),club.require_training_draft_actor(text,text,text),club.require_drill_proposal_coach(text),club.training_delivery_view(club.academy_training_plan_drafts),club.guard_training_delivery_duration(),club.coach_drill_proposal_view(club.academy_coaching_drills,club.academy_coach_drill_proposals),club.coach_training_week_allows(date),club.training_delivery_game_minutes(jsonb),club.training_delivery_complete(jsonb,integer),club.require_complete_training_delivery(jsonb,integer) FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.read_central_academy_drills(text,text,text,text,text,integer),club.write_central_academy_drill(text,uuid,integer,text,text,text,text,integer,text,text),club.write_central_academy_drill_content(text,uuid,integer,text,text,text,text,integer,text,text,jsonb),club.read_admin_training_drills(text,text,uuid,integer),club.write_admin_training_drills(text,text,uuid,integer,jsonb),club.approve_admin_training_drill_plan(text,text,uuid,integer,text,boolean),club.read_admin_coach_training_groups(text),club.submit_admin_training_plan(text,text,uuid,integer,boolean),club.read_coach_drill_proposals(text,integer),club.submit_coach_drill_proposal(text,uuid,text,text,text,integer,text,text),club.submit_coach_drill_proposal_content(text,uuid,text,text,text,integer,text,text,jsonb),club.read_admin_training_delivery(text,text,uuid,integer),club.write_admin_training_delivery(text,text,uuid,integer,integer,jsonb),club.submit_linked_coach_drill_proposal(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text),club.submit_linked_coach_drill_proposal_content(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text,jsonb),club.apply_coach_drill_revision(text,uuid,integer,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_central_academy_drills(text,text,text,text,text,integer),club.write_central_academy_drill(text,uuid,integer,text,text,text,text,integer,text,text),club.write_central_academy_drill_content(text,uuid,integer,text,text,text,text,integer,text,text,jsonb),club.read_admin_training_drills(text,text,uuid,integer),club.write_admin_training_drills(text,text,uuid,integer,jsonb),club.approve_admin_training_drill_plan(text,text,uuid,integer,text,boolean),club.read_admin_coach_training_groups(text),club.submit_admin_training_plan(text,text,uuid,integer,boolean),club.read_coach_drill_proposals(text,integer),club.submit_coach_drill_proposal(text,uuid,text,text,text,integer,text,text),club.submit_coach_drill_proposal_content(text,uuid,text,text,text,integer,text,text,jsonb),club.read_admin_training_delivery(text,text,uuid,integer),club.write_admin_training_delivery(text,text,uuid,integer,integer,jsonb),club.submit_linked_coach_drill_proposal(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text),club.submit_linked_coach_drill_proposal_content(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text,jsonb),club.apply_coach_drill_revision(text,uuid,integer,integer) TO :"admin_auth_role";
DO $verify$
DECLARE a text:=current_setting('lefteria.drill_admin_role');m text:=current_setting('lefteria.drill_mobile_role');p oid;t oid;
BEGIN
  FOREACH t IN ARRAY ARRAY['club.academy_coaching_drills'::regclass::oid,'club.academy_coaching_drill_versions'::regclass::oid,'club.academy_training_plan_submissions'::regclass::oid,'club.academy_coach_drill_proposals'::regclass::oid,'club.academy_training_delivery_revisions'::regclass::oid] LOOP
    IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid=t)
      OR has_table_privilege(a,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE') OR has_table_privilege(m,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE')
    THEN RAISE EXCEPTION 'drill_table_exposed'; END IF;
  END LOOP;
  FOREACH p IN ARRAY ARRAY[
    'club.read_central_academy_drills(text,text,text,text,text,integer)'::regprocedure::oid,
    'club.write_central_academy_drill(text,uuid,integer,text,text,text,text,integer,text,text)'::regprocedure::oid,
    'club.write_central_academy_drill_content(text,uuid,integer,text,text,text,text,integer,text,text,jsonb)'::regprocedure::oid,
    'club.read_admin_training_drills(text,text,uuid,integer)'::regprocedure::oid,
    'club.write_admin_training_drills(text,text,uuid,integer,jsonb)'::regprocedure::oid,
    'club.approve_admin_training_drill_plan(text,text,uuid,integer,text,boolean)'::regprocedure::oid,
    'club.read_admin_coach_training_groups(text)'::regprocedure::oid,
    'club.submit_admin_training_plan(text,text,uuid,integer,boolean)'::regprocedure::oid,
    'club.read_coach_drill_proposals(text,integer)'::regprocedure::oid,
    'club.submit_coach_drill_proposal(text,uuid,text,text,text,integer,text,text)'::regprocedure::oid,
    'club.submit_coach_drill_proposal_content(text,uuid,text,text,text,integer,text,text,jsonb)'::regprocedure::oid,
    'club.read_admin_training_delivery(text,text,uuid,integer)'::regprocedure::oid,
    'club.write_admin_training_delivery(text,text,uuid,integer,integer,jsonb)'::regprocedure::oid,
    'club.submit_linked_coach_drill_proposal(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text)'::regprocedure::oid,
    'club.submit_linked_coach_drill_proposal_content(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text,jsonb)'::regprocedure::oid,
    'club.apply_coach_drill_revision(text,uuid,integer,integer)'::regprocedure::oid
  ] LOOP
    IF NOT has_function_privilege(a,p,'EXECUTE') OR has_function_privilege(m,p,'EXECUTE') THEN RAISE EXCEPTION 'drill_execute_boundary'; END IF;
  END LOOP;
  FOREACH p IN ARRAY ARRAY['club.valid_drill_coaching_content(jsonb)'::regprocedure::oid,'club.valid_drill_animation(jsonb)'::regprocedure::oid,'club.require_central_academy_drills(text,boolean)'::regprocedure::oid,
    'club.central_academy_drill_view(club.academy_coaching_drills)'::regprocedure::oid,
    'club.require_training_drill_group(uuid,text)'::regprocedure::oid,
    'club.guard_training_drill_plan()'::regprocedure::oid,
    'club.snapshot_training_drill_event()'::regprocedure::oid,
    'club.require_training_drill_review_rollout()'::regprocedure::oid,
    'club.training_drill_plan_view(club.academy_training_plan_drafts)'::regprocedure::oid,
    'club.require_training_assigned_group(uuid,text)'::regprocedure::oid,
    'club.require_training_draft_actor(text,text,text)'::regprocedure::oid,
    'club.require_drill_proposal_coach(text)'::regprocedure::oid,
    'club.training_delivery_view(club.academy_training_plan_drafts)'::regprocedure::oid,
    'club.guard_training_delivery_duration()'::regprocedure::oid,
    'club.coach_drill_proposal_view(club.academy_coaching_drills,club.academy_coach_drill_proposals)'::regprocedure::oid,
    'club.coach_training_week_allows(date)'::regprocedure::oid,
    'club.training_delivery_game_minutes(jsonb)'::regprocedure::oid,
    'club.training_delivery_complete(jsonb,integer)'::regprocedure::oid,
    'club.require_complete_training_delivery(jsonb,integer)'::regprocedure::oid] LOOP
    IF has_function_privilege(a,p,'EXECUTE') OR has_function_privilege(m,p,'EXECUTE') THEN RAISE EXCEPTION 'drill_private_helper_exposed'; END IF;
  END LOOP;
END $verify$;

-- Image bytes and version links remain private even for the web-admin login.
REVOKE ALL ON club.academy_drill_images,club.academy_drill_image_versions FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.link_new_drill_image(),club.carry_drill_image_versions() FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.authorize_drill_image_upload(text,uuid,integer),
  club.write_drill_image(text,uuid,integer,uuid,bytea),
  club.read_drill_image(text,uuid,integer,uuid), club.list_drill_images(text,uuid,integer,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.authorize_drill_image_upload(text,uuid,integer),
  club.write_drill_image(text,uuid,integer,uuid,bytea),
  club.read_drill_image(text,uuid,integer,uuid), club.list_drill_images(text,uuid,integer,integer) TO :"admin_auth_role";
DO $image_boundary$
DECLARE a text:=current_setting('lefteria.drill_admin_role');m text:=current_setting('lefteria.drill_mobile_role');p oid;
  t oid;
BEGIN
  FOREACH t IN ARRAY ARRAY['club.academy_drill_images'::regclass::oid,'club.academy_drill_image_versions'::regclass::oid] LOOP
  IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid=t)
    OR has_table_privilege(a,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(m,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(a,t,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(m,t,'SELECT,INSERT,UPDATE,REFERENCES')
    THEN RAISE EXCEPTION 'drill_image_table_exposed'; END IF;
  END LOOP;
  FOREACH p IN ARRAY ARRAY['club.link_new_drill_image()'::regprocedure::oid,'club.carry_drill_image_versions()'::regprocedure::oid] LOOP
    IF has_function_privilege(a,p,'EXECUTE') OR has_function_privilege(m,p,'EXECUTE')
      THEN RAISE EXCEPTION 'drill_image_trigger_exposed'; END IF;
  END LOOP;
  FOREACH p IN ARRAY ARRAY[
    'club.authorize_drill_image_upload(text,uuid,integer)'::regprocedure::oid,
    'club.write_drill_image(text,uuid,integer,uuid,bytea)'::regprocedure::oid,
    'club.read_drill_image(text,uuid,integer,uuid)'::regprocedure::oid,
    'club.list_drill_images(text,uuid,integer,integer)'::regprocedure::oid
  ] LOOP
    IF NOT (SELECT prosecdef AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(proacl,acldefault('f',proowner)))
      WHERE grantee=0 AND privilege_type='EXECUTE') FROM pg_proc WHERE oid=p)
      OR NOT has_function_privilege(a,p,'EXECUTE') OR has_function_privilege(m,p,'EXECUTE')
      THEN RAISE EXCEPTION 'drill_image_execute_boundary'; END IF;
  END LOOP;
END $image_boundary$;
-- Only the reviewed enqueue routine is accessible; no direct raw data access.
REVOKE ALL ON club.academy_drill_video_jobs,club.academy_drill_video_sources FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.enqueue_drill_video(text,uuid,integer,uuid,bytea) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.enqueue_drill_video(text,uuid,integer,uuid,bytea) TO :"admin_auth_role";
DO $video_boundary$
DECLARE a text:=current_setting('lefteria.drill_admin_role');m text:=current_setting('lefteria.drill_mobile_role');t oid;
  p oid:='club.enqueue_drill_video(text,uuid,integer,uuid,bytea)'::regprocedure::oid;
BEGIN
  FOREACH t IN ARRAY ARRAY['club.academy_drill_video_jobs'::regclass::oid,'club.academy_drill_video_sources'::regclass::oid] LOOP
    IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid=t)
      OR has_table_privilege(a,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_table_privilege(m,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
      OR has_any_column_privilege(a,t,'SELECT,INSERT,UPDATE,REFERENCES')
      OR has_any_column_privilege(m,t,'SELECT,INSERT,UPDATE,REFERENCES')
      THEN RAISE EXCEPTION 'drill_video_quarantine_exposed'; END IF;
  END LOOP;
  IF NOT (SELECT prosecdef AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(proacl,acldefault('f',proowner)))
      WHERE grantee=0 AND privilege_type='EXECUTE') FROM pg_proc WHERE oid=p)
    OR NOT has_function_privilege(a,p,'EXECUTE') OR has_function_privilege(m,p,'EXECUTE')
    THEN RAISE EXCEPTION 'drill_video_enqueue_boundary'; END IF;
END $video_boundary$;
REVOKE ALL ON club.academy_drill_video_results FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.drill_video_target_current(uuid,integer),club.claim_drill_video(),
  club.finish_drill_video(uuid,uuid,text,bytea,bytea,integer,integer,integer) FROM PUBLIC, :"admin_auth_role", :"app_role";
DO $worker_boundary$
DECLARE a text:=current_setting('lefteria.drill_admin_role');m text:=current_setting('lefteria.drill_mobile_role');p oid;
  t oid:='club.academy_drill_video_results'::regclass::oid;
BEGIN
  IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid=t)
    OR has_table_privilege(a,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege(m,t,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(a,t,'SELECT,INSERT,UPDATE,REFERENCES')
    OR has_any_column_privilege(m,t,'SELECT,INSERT,UPDATE,REFERENCES')
    THEN RAISE EXCEPTION 'drill_video_results_exposed'; END IF;
  FOREACH p IN ARRAY ARRAY['club.drill_video_target_current(uuid,integer)'::regprocedure::oid,
    'club.claim_drill_video()'::regprocedure::oid,
    'club.finish_drill_video(uuid,uuid,text,bytea,bytea,integer,integer,integer)'::regprocedure::oid] LOOP
    IF has_function_privilege(a,p,'EXECUTE') OR has_function_privilege(m,p,'EXECUTE')
      OR EXISTS(SELECT 1 FROM pg_proc f CROSS JOIN LATERAL aclexplode(coalesce(f.proacl,acldefault('f',f.proowner))) acl
        WHERE f.oid=p AND acl.grantee=0 AND acl.privilege_type='EXECUTE')
      THEN RAISE EXCEPTION 'drill_video_worker_exposed'; END IF;
  END LOOP;
END $worker_boundary$;
REVOKE ALL ON FUNCTION club.list_drill_videos(text,uuid,integer),club.read_drill_video(text,uuid,integer,uuid,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.list_drill_videos(text,uuid,integer),club.read_drill_video(text,uuid,integer,uuid,text) TO :"admin_auth_role";
DO $delivery_boundary$
DECLARE a text:=current_setting('lefteria.drill_admin_role');m text:=current_setting('lefteria.drill_mobile_role');p oid;
BEGIN
  FOREACH p IN ARRAY ARRAY['club.list_drill_videos(text,uuid,integer)'::regprocedure::oid,
    'club.read_drill_video(text,uuid,integer,uuid,text)'::regprocedure::oid] LOOP
    IF NOT (SELECT prosecdef AND NOT EXISTS(SELECT 1 FROM aclexplode(coalesce(proacl,acldefault('f',proowner)))
      WHERE grantee=0 AND privilege_type='EXECUTE') FROM pg_proc WHERE oid=p)
      OR NOT has_function_privilege(a,p,'EXECUTE') OR has_function_privilege(m,p,'EXECUTE')
      THEN RAISE EXCEPTION 'drill_video_delivery_boundary'; END IF;
  END LOOP;
END $delivery_boundary$;
COMMIT;
