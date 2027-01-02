\set ON_ERROR_STOP on
\set ECHO none

-- ADMINISTRATOR-ONLY. This role belongs only to the opt-in web-admin auth
-- connection. Never reuse the mobile runtime connection or credentials.
-- Apply after migrations and identity-app-grants.sql in the dedicated database.
\if :{?admin_auth_role}
\else
  \echo 'admin_auth_role is required.'
  DO $required$ BEGIN RAISE EXCEPTION 'admin_auth_operator_input_required'; END; $required$;
\endif
\if :{?app_role}
\else
  \echo 'app_role must identify the existing separate mobile runtime role.'
  DO $required$ BEGIN RAISE EXCEPTION 'admin_auth_operator_input_required'; END; $required$;
\endif

SELECT current_database() AS admin_auth_database
\gset
BEGIN;
SELECT set_config('lefteria.admin_auth_role', :'admin_auth_role', true) AS admin_auth_role_setting,
       set_config('lefteria.mobile_runtime_role', :'app_role', true) AS mobile_runtime_role_setting
\gset
REVOKE ALL ON SCHEMA media FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON ALL TABLES IN SCHEMA media FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA media FROM PUBLIC, :"app_role", :"admin_auth_role";

DO $guard$
DECLARE
  auth_name text := current_setting('lefteria.admin_auth_role');
  mobile_name text := current_setting('lefteria.mobile_runtime_role');
  auth_role pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres','template0','template1')
      OR octet_length(auth_name) NOT BETWEEN 1 AND 63
      OR lower(auth_name)='public' OR lower(auth_name) ~ '^pg_'
      OR auth_name=mobile_name OR auth_name=current_user THEN
    RAISE EXCEPTION 'Admin authentication requires a distinct role and dedicated rewrite database';
  END IF;
  SELECT * INTO auth_role FROM pg_roles WHERE rolname=auth_name;
  IF NOT FOUND THEN RAISE EXCEPTION 'Create the admin-auth role before applying its grants'; END IF;
  IF NOT auth_role.rolcanlogin OR auth_role.rolinherit OR auth_role.rolsuper
      OR auth_role.rolcreatedb OR auth_role.rolcreaterole OR auth_role.rolreplication OR auth_role.rolbypassrls THEN
    RAISE EXCEPTION 'Admin-auth role attributes are unsafe; no attributes were changed';
  END IF;
  IF EXISTS (SELECT 1 FROM pg_auth_members WHERE member=auth_role.oid OR roleid=auth_role.oid) THEN
    RAISE EXCEPTION 'Admin-auth role must have no inbound or outbound role memberships';
  END IF;
  IF EXISTS (SELECT 1 FROM pg_database WHERE datdba=auth_role.oid)
      OR EXISTS (SELECT 1 FROM pg_namespace WHERE nspowner=auth_role.oid AND nspname !~ '^pg_')
      OR EXISTS (SELECT 1 FROM pg_class WHERE relowner=auth_role.oid AND relpersistence<>'t')
      OR EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
                 WHERE p.proowner=auth_role.oid AND n.nspname !~ '^pg_' AND n.nspname<>'information_schema') THEN
    RAISE EXCEPTION 'Admin-auth role must not own databases, schemas, persistent relations or routines';
  END IF;
  IF to_regclass('identity.admin_sessions') IS NULL OR to_regclass('identity.admin_auth_rate_buckets') IS NULL
      OR to_regclass('public_content.edits') IS NULL OR to_regprocedure('identity.lock_admin_club_authority(text,text)') IS NULL
      OR NOT EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid='audit.security_events'::regclass
                      AND attname='actor_realm' AND attnum>0 AND NOT attisdropped) THEN
    RAISE EXCEPTION 'Apply the web-admin EF migration first; auth grants never create schema';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname=mobile_name)
      OR NOT has_column_privilege(mobile_name,'identity.mobile_identities','id','SELECT')
      OR has_column_privilege(mobile_name,'identity.admin_accounts','password_hash','SELECT') THEN
    RAISE EXCEPTION 'A verified credential-denied mobile runtime role is required';
  END IF;
  -- Do not silently repurpose an existing mobile/data-reading role as auth.
  IF has_column_privilege(auth_name,'identity.mobile_identities','id','SELECT') THEN
    RAISE EXCEPTION 'A role with mobile identity access cannot become the admin-auth role';
  END IF;
END
$guard$;

-- PUBLIC rights cannot be cancelled with a per-role REVOKE. Mobile bootstrap
-- already removes inherited database CREATE/TEMP and schema CREATE rights.
-- Only the two new auth tables have PUBLIC/mobile grants reset here; existing
-- mobile projections and audit permissions remain unchanged.
REVOKE ALL PRIVILEGES ON DATABASE :"admin_auth_database" FROM :"admin_auth_role";
GRANT CONNECT ON DATABASE :"admin_auth_database" TO :"admin_auth_role";
REVOKE ALL PRIVILEGES ON SCHEMA public,identity,club,audit,migration,public_content,public_sections,pos FROM :"admin_auth_role";
GRANT USAGE ON SCHEMA identity,club,audit,public_content,pos,hub TO :"admin_auth_role";
-- Reapply the public reader after the initial revokes; admin may use only the two scoped wrappers.
GRANT USAGE ON SCHEMA media TO :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION media.read_public_asset(uuid,text), media.read_published_news_asset(uuid,text), media.read_published_sponsorship_asset(uuid,text), media.read_published_club_image_asset(uuid,text), media.read_published_shop_product_asset(uuid,text), media.read_published_shop_product_images(text) TO :"app_role";
GRANT EXECUTE ON FUNCTION media.stage_website_page_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_website_page_asset(text,uuid,text),
  media.stage_news_draft_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_news_draft_asset(text,uuid,text),
  media.stage_news_article_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_news_article_asset(text,uuid,text),
  media.stage_sponsorship_asset(text,text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_sponsorship_asset(text,uuid,text),
  media.stage_club_image_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_club_image_asset(text,uuid,text),
  media.stage_pos_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_pos_product_asset(text,uuid,text),
  media.stage_shop_product_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_shop_product_asset(text,uuid,text),
  media.read_admin_shop_product_images(text,text),
  media.save_shop_product_image(text,text,text,bigint,uuid,text),
  media.stage_academy_group_photo(text,text,uuid,text,text[],text[],integer[],integer[],bytea[]),
  media.read_admin_academy_group_photo(text,text),
  media.read_admin_academy_group_photo_asset(text,uuid,text),
  media.save_academy_group_photo(text,text,bigint,uuid,text) TO :"admin_auth_role";
\ir media-registry-permissions-check.sql
REVOKE ALL PRIVILEGES ON ALL TABLES IN SCHEMA public,identity,club,audit,migration,public_content,public_sections,pos FROM :"admin_auth_role";
REVOKE ALL PRIVILEGES ON ALL SEQUENCES IN SCHEMA public,identity,club,audit,migration,public_content,public_sections,pos FROM :"admin_auth_role";
REVOKE ALL PRIVILEGES ON identity.admin_sessions,identity.admin_auth_rate_buckets FROM PUBLIC, :"app_role";

-- Table-level REVOKE does not remove previous column grants.
DO $columns$
DECLARE
  target record;
  columns text;
  auth_name text := current_setting('lefteria.admin_auth_role');
  mobile_name text := current_setting('lefteria.mobile_runtime_role');
BEGIN
  FOR target IN
    SELECT n.nspname,c.relname,c.oid
    FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    WHERE n.nspname IN ('public','identity','club','audit','migration','public_content','public_sections','pos') AND c.relkind IN ('r','p','v','m','f')
  LOOP
    SELECT string_agg(format('%I',a.attname),', ' ORDER BY a.attnum) INTO columns
    FROM pg_attribute a WHERE a.attrelid=target.oid AND a.attnum>0 AND NOT a.attisdropped;
    IF columns IS NOT NULL THEN
      EXECUTE format('REVOKE ALL PRIVILEGES (%s) ON TABLE %I.%I FROM %I',columns,target.nspname,target.relname,auth_name);
      IF target.nspname='identity' AND target.relname IN ('admin_sessions','admin_auth_rate_buckets','admin_sms_enrollments','admin_sms_preferences','admin_sms_challenges','admin_sms_session_evidence','admin_sms_operator_events','admin_sms_operator_reviews') THEN
        EXECUTE format('REVOKE ALL PRIVILEGES (%s) ON TABLE %I.%I FROM PUBLIC, %I',columns,target.nspname,target.relname,mobile_name);
      END IF;
    END IF;
  END LOOP;
END
$columns$;

GRANT SELECT (id,username,display_name,role,is_active,invite_pending,otp2fa_enabled,password_hash)
ON identity.admin_accounts TO :"admin_auth_role";
GRANT SELECT ON identity.admin_organization_grants TO :"admin_auth_role";
GRANT SELECT (id,name) ON club.organizations TO :"admin_auth_role";
GRANT SELECT,INSERT ON identity.admin_sessions,identity.admin_auth_rate_buckets TO :"admin_auth_role";
GRANT UPDATE (revoked_at) ON identity.admin_sessions TO :"admin_auth_role";
GRANT UPDATE (tokens,updated_at) ON identity.admin_auth_rate_buckets TO :"admin_auth_role";
GRANT INSERT ON audit.security_events TO :"admin_auth_role";
GRANT SELECT ON public_content.documents,public_content.import_state,public_content.edits TO :"admin_auth_role";
GRANT SELECT ON public_content.published_news_routes TO :"admin_auth_role";
GRANT INSERT ON public_content.edits TO :"admin_auth_role";
GRANT UPDATE (data_json,version) ON public_content.edits TO :"admin_auth_role";
-- Private unpublished CMS drafts: never grant to the public/mobile role.
REVOKE ALL ON public_content.news_drafts FROM PUBLIC, :"app_role";
GRANT SELECT, INSERT ON public_content.news_drafts TO :"admin_auth_role";
GRANT UPDATE (data_json,version,updated_at) ON public_content.news_drafts TO :"admin_auth_role";
-- Native website page drafts and approved snapshots; public runtime has no table access.
REVOKE ALL ON public_content.website_pages FROM PUBLIC, :"app_role";
GRANT SELECT, INSERT ON public_content.website_pages TO :"admin_auth_role";
GRANT UPDATE (draft_json,published_json,published_at,version,updated_at)
  ON public_content.website_pages TO :"admin_auth_role";
-- Sponsor and partner editorial drafts stay private, with narrow publication rights.
REVOKE ALL ON public_content.sponsorship_editorial FROM PUBLIC, :"app_role";
GRANT SELECT,INSERT ON public_content.sponsorship_editorial TO :"admin_auth_role";
GRANT UPDATE (draft_json,published_json,published_at,version,updated_at)
  ON public_content.sponsorship_editorial TO :"admin_auth_role";
REVOKE ALL ON FUNCTION public_content.read_published_sponsorship(text)
  FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION public_content.current_sponsorship_exists(text,text,text)
  FROM PUBLIC, :"admin_auth_role", :"app_role";
GRANT EXECUTE ON FUNCTION public_content.current_sponsorship_exists(text,text,text)
  TO :"admin_auth_role";

REVOKE ALL ON FUNCTION identity.lock_admin_club_authority(text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.founding_admin_setup_available(), identity.create_founding_admin(uuid,text,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.admin_academy_office(text,text,jsonb) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.enroll_admin_academy_registration(text,jsonb) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.admin_academy_guardian_proof(text,text,jsonb) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.admin_academy_guardian_proof(text,text,jsonb) TO :"admin_auth_role";
-- Fan education human-proof review remains an internal migration-owner
-- boundary until owner safeguarding approval and the admin UI are reviewed.
REVOKE ALL ON FUNCTION hub.training_record_lesson_ready(),hub.training_project_lesson_ready(jsonb),
  hub.training_quiz_notice_gate(),
  hub.training_queue_quiz_notice(),
  hub.prepare_training_quiz_notices(text,integer),
  hub.process_due_training_academy_quiz_notices(integer),
  hub.process_due_training_fan_quiz_notices(integer) FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.mobile_training_delivery_with_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean),
  hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb),
  hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean),
  hub.mobile_training_passing_game(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid),
  hub.mobile_training_passing_history(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid),
  hub.mobile_training_guardian_earned_badges(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.mobile_training_guardian_learning_summary(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.mobile_training_guardian_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
  hub.mobile_training_passing_material(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid),
  hub.mobile_training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean),
  hub.mobile_training_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer),
  hub.mobile_training_fan_material_push_quiet_preference(uuid,bigint,uuid,text,text,timestamptz,text,text,text,integer,integer),
  hub.mobile_training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text),
  hub.mobile_training_cohort_demand(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_educational_celebrations(uuid,bigint,uuid,text,text,timestamptz,text,text),
  hub.mobile_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON TABLE hub.training_fan_age_reviews,hub.training_fan_review_events,
  hub.training_legacy_reviews,hub.training_legacy_links,hub.training_review_release,hub.training_age_policy_events,hub.training_lesson_band_events,hub.training_unit_versions,hub.training_learner_units,hub.training_unit_lesson_completions,hub.training_unit_assessments,hub.training_delivery_release,hub.training_lesson_ready_notices,hub.training_quiz_notice_queue,hub.training_quiz_reminder_preferences,hub.training_quiz_reminders,hub.training_fan_auto_release,hub.training_passing_scenario_versions,hub.training_passing_scenario_decisions,hub.training_passing_unit_mappings,hub.training_passing_runs,hub.training_passing_results
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean),
  hub.training_legacy_snapshot(uuid,text),
  hub.admin_review_training_legacy(text,uuid,text,text,text,uuid,boolean),
  hub.reconcile_training_legacy(uuid,bigint,uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON hub.training_academy_adult_lesson_revisions,hub.training_academy_adult_lesson_approvals FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON hub.training_academy_adult_publication_events FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text) TO :"admin_auth_role";
REVOKE ALL ON hub.training_academy_adult_learner_release, hub.training_academy_adult_learner_release_events FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON TABLE hub.training_academy_continuation_preparation_events,hub.training_academy_youth_cutoff_decision,hub.training_academy_paired_cutoff_events FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_youth_cutoff(text,text,boolean,uuid) FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_enable_training_academy_paired_cutoff(text,integer,integer,text,integer,uuid,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_enable_training_academy_paired_cutoff(text,integer,integer,text,integer,uuid,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_queue_training_cohort_brief(text,text,text,text) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_queue_training_cohort_brief(text,text,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.read_admin_player_training_progress(text,text,text) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_player_training_progress(text,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.read_admin_scoped_training_progress(text,text,text) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_scoped_training_progress(text,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_select_training_learner(text,text,text,text) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_select_training_learner(text,text,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean),
  hub.current_training_lesson_bands(integer,text),
  hub.valid_training_passing_definition(jsonb),
  hub.training_passing_policy_available(integer,text),
  hub.admin_review_training_passing_scenario(text,text,uuid,integer,integer,text,text,text,text,text,jsonb,text,uuid,uuid,text,boolean),
  hub.current_training_passing_scenario(uuid,integer,text,text,text),
  hub.admin_map_training_passing_unit(text,uuid,uuid,uuid,boolean),
  hub.training_passing_run(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid),
  hub.record_training_passing_result(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid,uuid,text,text,integer,integer,integer,integer,integer,integer,integer),
  hub.read_training_passing_verifier_authority(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,uuid),
  hub.read_training_passing_history(uuid,bigint,uuid,text,text,timestamptz),
  hub.read_training_passing_recommendation(uuid,bigint,uuid,text,text,timestamptz),
  hub.read_training_passing_material(uuid,bigint,uuid,text,text,timestamptz),
  hub.training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid),
  hub.training_material_push_preference(uuid,bigint,uuid,text,text,timestamptz,text,boolean),
  hub.training_material_push_eligible(uuid),
  hub.training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text),
  hub.training_fan_material_push_eligible(uuid),
  hub.training_material_push_target(text,uuid),
  hub.enqueue_training_material_push(text,uuid),
  hub.recheck_training_material_push(uuid),
  hub.scan_training_material_push(integer),
  hub.claim_training_material_push(integer),
  hub.finish_training_material_push(uuid,uuid,text),
  hub.recheck_training_material_push(uuid,uuid),
  hub.may_dispatch_training_material_push(uuid,uuid),
  hub.training_material_push_quiet_open(text,integer,integer,timestamptz),
  hub.training_material_push_timezone_valid(text),hub.training_material_push_policy_open(uuid),
  hub.read_training_educational_achievements(uuid,bigint,uuid,text,text,timestamptz),
  hub.training_passing_focus_v1(integer,integer),
  hub.training_quiz_fingerprint(uuid),
  hub.current_training_unit_version(integer,text,text,text,integer),
  hub.admin_review_training_unit(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean),
  hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz),
  hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid),
  hub.training_unit_assessment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,jsonb),
  hub.advance_training_unit(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid),
  hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean) TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean) TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION identity.enroll_admin_academy_registration(text,jsonb) TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION identity.admin_academy_office(text,text,jsonb) TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION identity.founding_admin_setup_available() TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION identity.create_founding_admin(uuid,text,text,text) TO :"admin_auth_role";
-- Super Admin creates scoped credentials only through an audited,
-- role-checking, owner-qualified SECURITY DEFINER function.
REVOKE ALL ON FUNCTION identity.create_managed_admin(text,uuid,text,text,text,text,text[])
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.create_managed_admin(text,uuid,text,text,text,text,text[])
  TO :"admin_auth_role";
-- Suspensions and restorations cannot bypass the Super Admin role or any
-- target organization; never expose direct account status UPDATE.
REVOKE ALL ON FUNCTION identity.set_managed_admin_status(text,uuid,text,boolean,boolean)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.set_managed_admin_status(text,uuid,text,boolean,boolean)
  TO :"admin_auth_role";
-- Password resets retain owner and session checks in the database.
REVOKE ALL ON FUNCTION identity.reset_managed_admin_password(text,text,uuid,text,boolean,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.reset_managed_admin_password(text,text,uuid,text,boolean,text)
  TO :"admin_auth_role";
-- Private marketing plans: exact routines only, never raw campaign rows.
GRANT USAGE ON SCHEMA marketing TO :"admin_auth_role";
REVOKE ALL ON TABLE marketing.campaign_drafts FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.require_campaign_admin(text,text,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.read_campaign_drafts(text,text,integer,integer),
  marketing.save_campaign_draft(text,text,uuid,integer,text,text,text,date,date,bigint,text,text[],text,boolean) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION marketing.read_campaign_drafts(text,text,integer,integer),
  marketing.save_campaign_draft(text,text,uuid,integer,text,text,text,date,date,bigint,text,text[],text,boolean) TO :"admin_auth_role";
-- Social consent and encrypted connection registry; never grant raw table access.
REVOKE ALL ON TABLE marketing.social_authorizations,marketing.social_connections FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.require_social_settings(text,text) FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.social_authorization_begin(text,text,text),
  marketing.social_authorization_consume(text,text),
  marketing.social_authorization_stage(text,text,text,jsonb),
  marketing.social_settings_read(text,text),
  marketing.social_authorization_select(text,text,text),
  marketing.social_connection_disconnect(text,text,uuid,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION marketing.social_authorization_begin(text,text,text),
  marketing.social_authorization_consume(text,text),
  marketing.social_authorization_stage(text,text,text,jsonb),
  marketing.social_settings_read(text,text),
  marketing.social_authorization_select(text,text,text),
  marketing.social_connection_disconnect(text,text,uuid,integer) TO :"admin_auth_role";
-- Exact contact-inbox operations. Public intake runs only through the app role.
REVOKE ALL ON TABLE marketing.website_contact_messages,marketing.website_contact_rate FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION public_content.submit_website_contact(uuid,text,text,text,text,text,text) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.read_website_contact_inbox(text,text,integer,integer),marketing.archive_website_contact(text,text,uuid,boolean,boolean) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION marketing.read_website_contact_inbox(text,text,integer,integer),marketing.archive_website_contact(text,text,uuid,boolean,boolean) TO :"admin_auth_role";
-- Exact social content planning routines, not delivery credentials.
REVOKE ALL ON TABLE marketing.social_post_plans,marketing.social_post_targets FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.social_plan_projection(uuid,text) FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.read_social_post_plans(text,text,timestamptz,timestamptz),marketing.save_social_post_plan(text,text,uuid,integer,text,timestamptz,jsonb,boolean) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION marketing.read_social_post_plans(text,text,timestamptz,timestamptz),marketing.save_social_post_plan(text,text,uuid,integer,text,timestamptz,jsonb,boolean) TO :"admin_auth_role";
-- Held delivery records only; no worker or credential privileges.
REVOKE ALL ON TABLE marketing.social_delivery_jobs FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.social_delivery_projection(text,uuid,integer) FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.read_social_delivery_jobs(text,text,uuid,integer),
  marketing.prepare_social_delivery_jobs(text,text,uuid,integer),
  marketing.cancel_held_social_delivery_jobs(text,text,uuid,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION marketing.read_social_delivery_jobs(text,text,uuid,integer),
  marketing.prepare_social_delivery_jobs(text,text,uuid,integer),
  marketing.cancel_held_social_delivery_jobs(text,text,uuid,integer) TO :"admin_auth_role";
-- Approval records are not a dispatch or provider capability.
REVOKE ALL ON TABLE marketing.social_delivery_approvals FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.approve_social_delivery_jobs(text,text,uuid,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION marketing.approve_social_delivery_jobs(text,text,uuid,integer) TO :"admin_auth_role";
-- Dispatch attempt credentials and outcomes are never available to web/mobile roles.
REVOKE ALL ON TABLE marketing.facebook_dispatch_entitlements,marketing.facebook_dispatch_attempts FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.guard_attempted_social_plan(),marketing.guard_attempted_social_job(),
  marketing.reserve_facebook_dispatch(text,uuid),marketing.complete_facebook_dispatch(text,uuid,uuid,uuid,text,text,text)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON TABLE marketing.facebook_worker_scopes FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION marketing.require_facebook_worker_scope(text,uuid) FROM PUBLIC, :"app_role", :"admin_auth_role";
-- Delegated role transitions never grant raw account UPDATE rights.
REVOKE ALL ON FUNCTION identity.change_managed_admin_role(text,uuid,text,boolean,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.change_managed_admin_role(text,uuid,text,boolean,text)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION identity.lock_admin_login_account(uuid,text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.lock_admin_login_account(uuid,text,text)
  TO :"admin_auth_role";
-- Optional staff SMS factor; only the web-admin boundary may call these routines.
REVOKE ALL ON identity.admin_sms_enrollments,identity.admin_sms_preferences,identity.admin_sms_challenges,
  identity.admin_sms_session_evidence,identity.admin_sms_operator_events,identity.admin_sms_operator_reviews FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION identity.require_admin_sms_operator(),
  identity.operator_admin_sms_status(uuid),
  identity.operator_change_admin_sms_enrollment(uuid,text,uuid,boolean,text,text,uuid,uuid,uuid,boolean) FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION identity.admin_sms_required(uuid),
  identity.admin_sms_session_allowed(uuid,uuid),
  identity.read_admin_own_sms_setting(text),
  identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer,text,text),
  identity.mark_admin_sms_delivered(text),
  identity.complete_admin_sms_challenge(text,text,text,text,uuid,text,text),
  identity.guard_admin_sms_session_insert(),identity.guard_admin_sms_enrollment() FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION identity.admin_sms_required(uuid),
  identity.admin_sms_session_allowed(uuid,uuid),
  identity.read_admin_own_sms_setting(text),
  identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer,text,text),
  identity.mark_admin_sms_delivered(text),
  identity.complete_admin_sms_challenge(text,text,text,text,uuid,text,text) TO :"admin_auth_role";
-- The verified current admin account may change only its own display name
-- or rotate its own password through audited account/session-locked routines.
-- Raw UPDATE of identity.admin_accounts is prohibited for both runtimes.
REVOKE ALL ON FUNCTION identity.write_admin_own_name(text,text,text),
  identity.write_admin_own_password(text,text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.write_admin_own_name(text,text,text),
  identity.write_admin_own_password(text,text,text)
  TO :"admin_auth_role";

-- Self-only non-verified contact details: no direct raw column read/write.
-- These values must never participate in login, invitations or recovery.
REVOKE ALL ON FUNCTION identity.read_admin_own_contact_email(text),
  identity.write_admin_own_contact_email(text,text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.read_admin_own_contact_email(text),
  identity.write_admin_own_contact_email(text,text,text)
  TO :"admin_auth_role";

-- Only self-scoped sanitized JPEG functions are callable from the web admin
-- runtime: no direct SELECT/INSERT/DELETE on identity.admin_profile_photos.
REVOKE ALL ON TABLE identity.admin_profile_photos FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION identity.read_admin_own_profile_photo(text),
  identity.write_admin_own_profile_photo(text,bytea)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.read_admin_own_profile_photo(text),
  identity.write_admin_own_profile_photo(text,bytea)
  TO :"admin_auth_role";




GRANT EXECUTE ON FUNCTION identity.lock_admin_club_authority(text,text) TO :"admin_auth_role";
-- Catalog and inbox reads enforce the current session and owner inside SQL.
-- Raw products, variants, categories and sales are NEVER granted.
REVOKE ALL ON FUNCTION pos.read_admin_catalog(text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION pos.read_admin_catalog(text,text) TO :"admin_auth_role";
-- The dashboard lists authorized sites, then reads bounded history per site.
-- Keep terminal setup, shift management and settlement outside this role.
-- Restored custom archives may omit ACLs. PostgreSQL defaults to PUBLIC
-- EXECUTE on functions, so reconstruct the full deny-by-default boundary
-- before granting only the two approved dashboard readers.
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA pos_cashier FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT USAGE ON SCHEMA pos_cashier TO :"admin_auth_role";
REVOKE ALL ON FUNCTION pos_cashier.read_admin_pos_sites(text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION pos_cashier.read_admin_pos_sites(text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION pos_cashier.read_admin_pos_site_sales(text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION pos_cashier.read_admin_pos_site_sales(text,text,text) TO :"admin_auth_role";
-- Only this exact audited function can change a POS category. Direct table
-- INSERT/UPDATE and checkout routines remain prohibited.
REVOKE ALL ON FUNCTION pos.write_admin_category(text,text,text,text,boolean,bigint) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION pos.write_admin_category(text,text,text,text,boolean,bigint) TO :"admin_auth_role";
-- A second exact, audited writer can replace a WHOLE product/variant set;
-- no direct table or sales privilege is added.
REVOKE ALL ON FUNCTION pos.write_admin_product(text,text,text,text,text,text,boolean,bigint,jsonb) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION pos.write_admin_product(text,text,text,text,text,text,boolean,bigint,jsonb) TO :"admin_auth_role";
-- Explicit announcement audience; no raw table or application-role draft access.
REVOKE ALL ON FUNCTION club.create_admin_announcement_draft(text,text,text,text,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.create_admin_announcement_draft(text,text,text,text,text,text,text) TO :"admin_auth_role";
-- Explicitly gated announcement drafts; no publish, delivery or raw draft SELECT.
REVOKE ALL ON FUNCTION club.create_admin_announcement_draft(text,text,text,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.create_admin_announcement_draft(text,text,text,text,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_announcement_drafts(text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_announcement_drafts(text,text) TO :"admin_auth_role";
-- Published notices are independent of private drafts; only manager
-- procedures, never the raw tables, are available to admin-auth.
REVOKE ALL ON TABLE club.app_announcements FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.app_announcement_admin_actor(text,text)
  FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.publish_admin_app_announcement(
  text,text,text,bigint) TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.read_admin_app_announcements(
  text,text) TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.remove_admin_app_announcement(
  text,text,text,bigint) TO :"admin_auth_role";
-- Management sessions cannot enumerate device endpoints, private keys or
-- delivery attempts; push authorization belongs exclusively to mobile.
REVOKE ALL ON TABLE club.mobile_push_subscriptions,
  club.app_announcement_push_attempts FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.save_mobile_push_subscription(
  uuid,text,text,timestamptz,text,text,text,text) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.remove_mobile_push_subscription(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.mobile_push_subscription_status(
  uuid,text,text,timestamptz) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.claim_app_announcement_push_attempts(integer)
  FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.check_app_announcement_push_lease(uuid,uuid)
  FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.finish_app_announcement_push_attempt(
  uuid,uuid,text,integer) FROM PUBLIC, :"admin_auth_role";

-- Web management never reads raw member notification events or
-- bypasses the member-only notification inbox.
REVOKE ALL ON TABLE club.app_announcement_notification_events
  FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_mobile_app_notification_inbox(
  uuid,text,text,timestamptz,integer) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.enqueue_app_announcement_notification()
  FROM PUBLIC, :"admin_auth_role";

-- Every raw banner or document is private. Only managers with the
-- exact club grant can mutate unpublished draft media via audited routines.
REVOKE ALL ON TABLE club.app_announcement_media
  FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_app_announcement_media(
  uuid,text,text,timestamptz,text,text,text,uuid) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.write_admin_app_announcement_media(
  text,text,text,bigint,uuid,text,text,text,bytea) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.write_admin_app_announcement_media(
  text,text,text,bigint,uuid,text,text,text,bytea) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.remove_admin_app_announcement_media(
  text,text,text,bigint,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.remove_admin_app_announcement_media(
  text,text,text,bigint,uuid) TO :"admin_auth_role";
-- Readers of official app notices are visible ONLY via this exact,
-- manager/organization/active-group verified helper, never direct mobile data.
REVOKE ALL ON TABLE club.app_announcement_read_receipts
  FROM PUBLIC, :"admin_auth_role", :"app_role";
-- Web Coach family reports are separately authored and do not open private evaluation tables.
GRANT USAGE ON SCHEMA academy_private TO :"admin_auth_role";
REVOKE ALL ON FUNCTION academy_private.family_report_web_coach(text,text),academy_private.family_report_web_players(text,text),
  academy_private.read_web_family_report_players(text,text),academy_private.publish_web_family_coach_report(text,text,text,uuid,text)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION academy_private.family_report_web_coach(text,text),academy_private.family_report_web_players(text,text) FROM :"admin_auth_role";
GRANT EXECUTE ON FUNCTION academy_private.read_web_family_report_players(text,text),
  academy_private.publish_web_family_coach_report(text,text,text,uuid,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_app_announcement_readers(text,text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_app_announcement_readers(text,text,text)
  TO :"admin_auth_role";
-- Live canonical team/Academy counts, without direct SELECT on player
-- identities or memberships. No messages and no delivery authority.
REVOKE ALL ON FUNCTION club.read_admin_audiences(text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_audiences(text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_calendar_month(text,text,date) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_calendar_month(text,text,date) TO :"admin_auth_role";
-- Manager-only roster creation; role/grant and atomic audit checked INSIDE
-- the reviewed function. No SELECT/INSERT rights on club player/team tables.
REVOKE ALL ON FUNCTION club.create_admin_group(text,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.create_admin_group(text,text,text,text) TO :"admin_auth_role";
-- Original profiled First Team creation and the new exact Academy location
-- transaction are separate reviewed functions. Both recheck the live
-- session and current permissions before any canonical insert.
REVOKE ALL ON FUNCTION club.create_admin_group_with_profile(
  text,text,text,text,uuid,jsonb) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.create_admin_group_with_profile(
  text,text,text,text,uuid,jsonb) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.create_admin_academy_location_group_with_profile(
  text,text,text,uuid,jsonb,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.create_admin_academy_location_group_with_profile(
  text,text,text,uuid,jsonb,uuid) TO :"admin_auth_role";
-- Exact team/location checks are performed by the current SQL profile
-- boundary, NOT by broad runtime table access.
REVOKE ALL ON FUNCTION club.rename_admin_group(text,text,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.rename_admin_group(text,text,text,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_first_team_profile(text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_first_team_profile(text,text)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.write_admin_first_team_profile(text,text,bigint,jsonb)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.write_admin_first_team_profile(text,text,bigint,jsonb)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_academy_group_profile(text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_academy_group_profile(text,text)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.write_admin_academy_group_profile(text,text,bigint,jsonb)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.write_admin_academy_group_profile(text,text,bigint,jsonb)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_academy_group_publicity(text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_academy_group_publicity(text,text)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.set_admin_academy_group_publicity(text,text,bigint,boolean)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.set_admin_academy_group_publicity(text,text,bigint,boolean)
  TO :"admin_auth_role";
-- Only an audited, per-player version-checked membership transaction is callable.
-- No raw roster or group table write privileges are granted.
REVOKE ALL ON FUNCTION club.write_admin_roster_assignment(text,text,text,jsonb,jsonb) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.write_admin_roster_assignment(text,text,text,jsonb,jsonb) TO :"admin_auth_role";
-- Audited, manager-only coach assignment replace; no direct staff DML.
REVOKE ALL ON FUNCTION club.write_admin_coach_assignment(text,text,text,jsonb,jsonb) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.write_admin_coach_assignment(text,text,text,jsonb,jsonb) TO :"admin_auth_role";
-- Super Admin-only registration: no raw staff or account writes.
REVOKE ALL ON FUNCTION club.create_admin_native_coach(
  text,text,uuid,text,text,text,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.create_admin_native_coach(
  text,text,uuid,text,text,text,uuid) TO :"admin_auth_role";
-- Manager-only active coach/staff assignment projection; no direct staff SELECT.
REVOKE ALL ON FUNCTION club.read_admin_coaches(text,text,integer,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_coaches(text,text,integer,integer) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.authorize_admin_academy_staff_portrait(text,text,boolean)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_academy_staff_portrait(text,text),
  club.write_admin_academy_staff_portrait(text,text,integer,bytea)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.read_admin_academy_staff_portrait(text,text),
  club.write_admin_academy_staff_portrait(text,text,integer,bytea) TO :"admin_auth_role";
-- Manager-only, paginated and minimized active player/group projection.
-- The web-admin role still cannot SELECT club.players directly.
REVOKE ALL ON FUNCTION club.search_admin_roster_players(text,text,integer,integer,text,text),
  club.search_admin_group_roster(text,text,text,integer,integer,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.search_admin_roster_players(text,text,integer,integer,text,text),
  club.search_admin_group_roster(text,text,text,integer,integer,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION club.read_admin_roster_players(text,text,integer,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_roster_players(text,text,integer,integer) TO :"admin_auth_role";
-- A separate manager-only projection reads ONLY the verified chosen group.
REVOKE ALL ON FUNCTION club.read_admin_group_roster(text,text,text,integer,integer)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_admin_group_roster(text,text,text,integer,integer)
  TO :"admin_auth_role";
\ir admin-club-lock-boundary.sql
\ir pos-catalog-reader-boundary.sql
\ir pos-inbox-reader-boundary.sql
\ir pos-category-writer-boundary.sql
\ir pos-product-writer-boundary.sql
\ir admin-audience-directory-boundary.sql
\ir admin-group-create-boundary.sql
\ir admin-player-directory-boundary.sql
\ir admin-group-roster-boundary.sql
\ir admin-roster-assignment-boundary.sql
\ir admin-coach-directory-boundary.sql
\ir admin-coach-assignment-boundary.sql
-- Manager-approved, position-aware weekly player quiz editorial.
-- Only these narrow functions may be called by the web admin account.
-- Never grant raw question, correct answer or attempt table access.
REVOKE ALL ON FUNCTION hub.authorize_admin_player_quiz(text,text,boolean)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.create_admin_player_quiz(text,text,uuid,integer,text,text,text,jsonb)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.list_admin_player_quizzes(text,text)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.detail_admin_player_quiz(text,text,uuid)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.approve_admin_player_quiz(text,text,uuid)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.publish_admin_player_quiz(text,text,uuid)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.create_admin_player_quiz(text,text,uuid,integer,text,text,text,jsonb)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.list_admin_player_quizzes(text,text)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.detail_admin_player_quiz(text,text,uuid)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.approve_admin_player_quiz(text,text,uuid)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.publish_admin_player_quiz(text,text,uuid)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.withdraw_admin_player_quiz(text,text,uuid)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.withdraw_admin_player_quiz(text,text,uuid)
  TO :"admin_auth_role";
REVOKE ALL ON TABLE hub.player_quizzes,hub.player_quiz_questions,
  hub.player_quiz_tracks,hub.player_quiz_attempts,
  hub.player_quiz_review_events FROM PUBLIC, :"app_role", :"admin_auth_role";

-- Verified player learning specialty may be changed by an active, exactly
-- organization-granted Super Admin only. Mobile has no writer privileges.
REVOKE ALL ON FUNCTION hub.assert_admin_learning_position_authority(text,text)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.read_admin_player_learning_position(text,text,text)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.set_admin_player_learning_position(text,text,text,text,bigint,text,text)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_player_learning_position(text,text,text)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.set_admin_player_learning_position(text,text,text,text,bigint,text,text)
  TO :"admin_auth_role";
REVOKE ALL ON TABLE hub.player_learning_specializations,
  hub.player_learning_specialization_events FROM PUBLIC, :"app_role", :"admin_auth_role";

-- Reviewed classroom curriculum classification is Super Admin-only in SQL.
REVOKE ALL ON FUNCTION hub.read_admin_classroom_curriculum(text,text,integer,integer)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.set_admin_classroom_lesson_subject(text,text,uuid,uuid,bigint,text,text)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_classroom_curriculum(text,text,integer,integer)
  TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.set_admin_classroom_lesson_subject(text,text,uuid,uuid,bigint,text,text)
  TO :"admin_auth_role";
REVOKE ALL ON TABLE hub.classroom_lesson_subjects,hub.classroom_lesson_subject_events
  FROM PUBLIC, :"app_role", :"admin_auth_role";

-- HUB editorial is exposed only through a scoped security-definer function.
-- Never grant direct hub table access or callable access to the mobile role.
REVOKE ALL ON FUNCTION hub.read_admin_editorial(text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_editorial(text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.create_admin_draft(text,text,uuid,uuid,text,text,text,boolean,boolean,smallint,smallint)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.create_admin_draft(text,text,uuid,uuid,text,text,text,boolean,boolean,smallint,smallint)
  TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.submit_admin_draft_review(text,text,uuid,bigint) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.submit_admin_draft_review(text,text,uuid,bigint) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.read_admin_editorial_detail(text,text,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_editorial_detail(text,text,uuid) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.request_admin_ai_education(text,text,uuid,text,smallint,smallint,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.request_admin_ai_education(text,text,uuid,text,smallint,smallint,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.reject_admin_hub_image(text,text,uuid,bigint,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.reject_admin_hub_image(text,text,uuid,bigint,uuid) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.read_admin_quarantined_image(text,text,uuid,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_quarantined_image(text,text,uuid,uuid) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.quarantine_admin_image(text,text,uuid,bigint,uuid,text,bytea) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.quarantine_admin_image(text,text,uuid,bigint,uuid,text,bytea) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.return_rejected_admin_draft(text,text,uuid,bigint) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.return_rejected_admin_draft(text,text,uuid,bigint) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.revise_admin_draft(text,text,uuid,bigint,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.revise_admin_draft(text,text,uuid,bigint,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.publish_admin_hub_content(text,text,uuid,bigint) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.publish_admin_hub_content(text,text,uuid,bigint) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.approve_admin_hub_content(text,text,uuid,bigint) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.approve_admin_hub_content(text,text,uuid,bigint) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.approve_admin_hub_visual(text,text,uuid,bigint) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.approve_admin_hub_visual(text,text,uuid,bigint) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.review_admin_text(text,text,uuid,bigint,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.review_admin_text(text,text,uuid,bigint,text) TO :"admin_auth_role";
-- Private aggregate-only HUB fan overview.
REVOKE ALL ON FUNCTION hub.read_admin_fan_subscription_overview(text,text)
  FROM PUBLIC, :"app_role", :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_fan_subscription_overview(text,text)
  TO :"admin_auth_role";
\ir admin-hub-fan-overview-boundary.sql
\ir admin-hub-editorial-boundary.sql
\ir admin-hub-quiz-boundary.sql
\ir admin-announcement-drafts-boundary.sql
\ir app-announcement-publishing-boundary.sql

DO $boundary$
DECLARE
  auth_name text := current_setting('lefteria.admin_auth_role');
  mobile_name text := current_setting('lefteria.mobile_runtime_role');
  target record;
  can_select boolean;
  can_insert boolean;
  can_update boolean;
BEGIN
  IF has_database_privilege(auth_name,current_database(),'CREATE') OR has_database_privilege(auth_name,current_database(),'TEMP')
      OR has_schema_privilege(auth_name,'migration','USAGE') THEN
    RAISE EXCEPTION 'Admin-auth role retains inherited DDL or migration access; review bootstrap';
  END IF;
  IF EXISTS (SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
              AND has_schema_privilege(auth_name,n.oid,'CREATE')) THEN
    RAISE EXCEPTION 'Admin-auth role retains schema CREATE privilege';
  END IF;
  IF EXISTS (SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
              WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef
                AND has_schema_privilege(auth_name,n.oid,'USAGE') AND has_function_privilege(auth_name,p.oid,'EXECUTE')
                AND p.oid NOT IN ('club.footvers_manage_settings(text,text,jsonb)'::regprocedure,
                  'club.footvers_world_admin(text,text,jsonb)'::regprocedure,
                  -- The optional FootVers grant scripts remain separate. Only these exact routines are recognized.
                  'academy_pricing.admin_card(text,boolean,uuid,text,text,integer[],integer,integer,integer,boolean)'::regprocedure,
                  'club.first_team_description_publication(text,text,bigint,bigint,boolean,text,text)'::regprocedure,
                  'club.footvers_report_queue(text,text,integer)'::regprocedure,
                  'club.footvers_safety_queue(text,text,integer)'::regprocedure,
                  'club.footvers_safety_inbox(text,text,text,uuid)'::regprocedure,
                  'club.footvers_safety_action(text,text,uuid,integer,text)'::regprocedure,
                  'club.footvers_report_dismiss(text,text,uuid,integer,uuid)'::regprocedure,
                  'club.footvers_business_verification(text,text,jsonb)'::regprocedure,
                  'club.footvers_advertising_admin(text,text,jsonb)'::regprocedure,
                  'club.footvers_finance(text,text,jsonb)'::regprocedure,
                  'club.footvers_subscription_plans(text,text,jsonb)'::regprocedure,
                  'club.footvers_subscription_history(text,text)'::regprocedure,
                  'club.footvers_page_admin(text,text,jsonb)'::regprocedure,
                  'media.stage_website_page_asset(text,text,text,uuid,text,text[],text[],integer[],integer[],bytea[])'::regprocedure,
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
                  'media.save_academy_group_photo(text,text,bigint,uuid,text)'::regprocedure,
                  'identity.founding_admin_setup_available()'::regprocedure,
                  'identity.admin_academy_office(text,text,jsonb)'::regprocedure,
                  'identity.enroll_admin_academy_registration(text,jsonb)'::regprocedure,
                  'identity.admin_academy_guardian_proof(text,text,jsonb)'::regprocedure,
                  'hub.read_admin_scoped_training_progress(text,text,text)'::regprocedure,
                  'hub.read_admin_player_training_progress(text,text,text)'::regprocedure,
                  'hub.read_admin_player_training_unit_timing(text,text,text)'::regprocedure,
                  'hub.read_admin_player_training_unit_history(text,text,text,integer,integer)'::regprocedure,
                  'hub.admin_queue_training_cohort_brief(text,text,text,text)'::regprocedure,
                  'hub.admin_manage_training_cohort_schedule(text,text,integer,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_cohort_release(text,text,integer,boolean,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_staff_release(text,text,integer,boolean,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_academy_adult_publication(text,text,integer,integer,text)'::regprocedure,
                  'hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean)'::regprocedure,
                  'hub.admin_enable_training_academy_paired_cutoff(text,integer,integer,text,integer,uuid,uuid,boolean)'::regprocedure,
                  'hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean)'::regprocedure,
                  'hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean)'::regprocedure,
                  'hub.admin_select_training_learner(text,text,text,text)'::regprocedure,
                  'hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean)'::regprocedure,
                  'hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean)'::regprocedure,
                  'hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)'::regprocedure,
                  'hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
                  'hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)'::regprocedure,
                  'hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)'::regprocedure,
                  'hub.admin_training_school_settings_history(text,text,text,integer)'::regprocedure,
                  'hub.read_playerx_progress(text,text)'::regprocedure,
                  'hub.search_playerx_learners(text,text,text,text,text,integer,integer)'::regprocedure,
                  'hub.read_playerx_learner(text,text,uuid)'::regprocedure,
                  'hub.change_playerx_access(text,text,uuid,text,text,bigint)'::regprocedure,
                  'zev.admin_read_monitor(text)'::regprocedure,
                  'zev.admin_configure_monitor(text,boolean,integer,bigint)'::regprocedure,
                  'zev.admin_enqueue_monitor(text,uuid)'::regprocedure,
                  'zev.admin_cancel_monitor(text,uuid)'::regprocedure,
                  'zev.admin_read_brain(text,text,text)'::regprocedure,
                     'zev.admin_read_team(text)'::regprocedure,
                     'zev.admin_configure_team(text,bigint,jsonb,jsonb)'::regprocedure,
                     'zev.admin_reserve_meeting(text,uuid,bigint,uuid,text,text)'::regprocedure,
                     'zev.admin_finish_meeting(text,uuid,jsonb)'::regprocedure,
                  'zev.admin_put_brain_knowledge(text,uuid,bigint,text,text,text,text,text,text,date)'::regprocedure,
                  'zev.admin_create_brain_plan(text,uuid,text,text,text,text)'::regprocedure,
                  'zev.admin_finish_brain_plan(text,uuid,text)'::regprocedure,
                  'zev.admin_read_actions(text)'::regprocedure,
                  'zev.admin_execute_action(text,uuid,uuid,text,date,text,bigint,boolean)'::regprocedure,
                  'zev.admin_read_debtors(text,date,integer)'::regprocedure,
                  'zev.admin_read_research(text)'::regprocedure,
                  'zev.admin_reserve_research(text,uuid,text)'::regprocedure,
                  'zev.admin_finish_research(text,uuid,integer,jsonb)'::regprocedure,
                  'zev.admin_import_research(text,uuid,text)'::regprocedure,
                  'zev.admin_read_research_schedule(text)'::regprocedure,
                  'zev.admin_configure_research_schedule(text,bigint,boolean,text,integer)'::regprocedure,
                  'zev.admin_read_engineering(text)'::regprocedure,
                  'zev.admin_reserve_engineering(text,uuid)'::regprocedure,
                  'zev.admin_finish_engineering(text,uuid,text,jsonb)'::regprocedure,
                  'hub.read_playerx_agents(text,text)'::regprocedure,
                  'hub.configure_playerx_agent(text,text,text,bigint,boolean,smallint,smallint,text)'::regprocedure,
                  'hub.run_playerx_agent(text,text,text,bigint,uuid)'::regprocedure,
                  'hub.read_admin_playerx_reading(text,text)'::regprocedure,
                  'hub.configure_playerx_reading(text,text,text,integer,bigint,boolean)'::regprocedure,
                  'hub.admin_playerx_studio(text,text,jsonb)'::regprocedure,
                  'hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb)'::regprocedure,
                  'hub.playerx_catalog(text,text,text,text,text,text,integer)'::regprocedure,
                  'hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean)'::regprocedure,
                  'hub.admin_playerx_payments(text,integer,boolean)'::regprocedure,
                  'hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
                  'hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
                  'hub.admin_training_school_group_calendar_history(text,text,integer)'::regprocedure,
                  'hub.admin_training_school_player_calendar_history(text,text,integer)'::regprocedure,
                  'identity.create_founding_admin(uuid,text,text,text)'::regprocedure,
                  'identity.create_managed_admin(text,uuid,text,text,text,text,text[])'::regprocedure,
                  'identity.set_managed_admin_status(text,uuid,text,boolean,boolean)'::regprocedure,
                  'identity.reset_managed_admin_password(text,text,uuid,text,boolean,text)'::regprocedure,
                  'marketing.read_campaign_drafts(text,text,integer,integer)'::regprocedure,
                  'marketing.read_website_contact_inbox(text,text,integer,integer)'::regprocedure,
                  'marketing.archive_website_contact(text,text,uuid,boolean,boolean)'::regprocedure,
                  'marketing.social_authorization_begin(text,text,text)'::regprocedure,
                  'marketing.social_authorization_consume(text,text)'::regprocedure,
                  'marketing.social_authorization_stage(text,text,text,jsonb)'::regprocedure,
                  'club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer)'::regprocedure,
                  'club.fan_network_review(text,text,text,uuid,integer,boolean,integer)'::regprocedure,
                  'club.fan_message_policy(text,integer,boolean)'::regprocedure,
                  'club.fan_social_moderate(text,text,uuid,integer,uuid,boolean,text,integer)'::regprocedure,
                  'club.fan_social_moderator_media(text,uuid,integer,uuid,text)'::regprocedure,
                  'marketing.fan_feed_mix_admin(text,text,text,integer,jsonb)'::regprocedure,
                  'marketing.fan_ad_admin(text,text,text,uuid,integer,jsonb,bytea)'::regprocedure,
                  'marketing.fan_ad_admin_image(text,text,uuid,integer)'::regprocedure,
                  'marketing.social_settings_read(text,text)'::regprocedure,
                  'marketing.social_authorization_select(text,text,text)'::regprocedure,
                  'marketing.social_connection_disconnect(text,text,uuid,integer)'::regprocedure,
                  'marketing.read_social_post_plans(text,text,timestamptz,timestamptz)'::regprocedure,
                  'marketing.save_social_post_plan(text,text,uuid,integer,text,timestamptz,jsonb,boolean)'::regprocedure,
                  'marketing.read_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.prepare_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.cancel_held_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.approve_social_delivery_jobs(text,text,uuid,integer)'::regprocedure,
                  'marketing.save_campaign_draft(text,text,uuid,integer,text,text,text,date,date,bigint,text,text[],text,boolean)'::regprocedure,
                  'identity.change_managed_admin_role(text,uuid,text,boolean,text)'::regprocedure,
                  'identity.lock_admin_login_account(uuid,text,text)'::regprocedure,
                  'identity.admin_sms_required(uuid)'::regprocedure,
                  'identity.admin_sms_session_allowed(uuid,uuid)'::regprocedure,
                  'identity.read_admin_own_sms_setting(text)'::regprocedure,
                  'identity.issue_admin_sms_challenge(uuid,text,text,text,text,text,text,integer,text,text)'::regprocedure,
                  'identity.mark_admin_sms_delivered(text)'::regprocedure,
                  'identity.complete_admin_sms_challenge(text,text,text,text,uuid,text,text)'::regprocedure,
                   'identity.write_admin_own_name(text,text,text)'::regprocedure,
                   'identity.write_admin_own_password(text,text,text)'::regprocedure,
                   'identity.read_admin_own_contact_email(text)'::regprocedure,
                   'identity.write_admin_own_contact_email(text,text,text)'::regprocedure,
                   'identity.read_admin_own_profile_photo(text)'::regprocedure,
                   'identity.write_admin_own_profile_photo(text,bytea)'::regprocedure,
                  'identity.lock_admin_club_authority(text,text)'::regprocedure,
                   'public_content.current_sponsorship_exists(text,text,text)'::regprocedure,
                  'pos.read_admin_catalog(text,text)'::regprocedure,
                  'pos_cashier.read_admin_pos_sites(text,text)'::regprocedure,
                  'pos_cashier.read_admin_pos_site_sales(text,text,text)'::regprocedure,
                  'pos.write_admin_category(text,text,text,text,boolean,bigint)'::regprocedure,
                  'pos.write_admin_product(text,text,text,text,text,text,boolean,bigint,jsonb)'::regprocedure,
                  'club.read_admin_audiences(text,text)'::regprocedure,
                  'club.read_admin_calendar_month(text,text,date)'::regprocedure,
                  'club.create_admin_group(text,text,text,text)'::regprocedure,
                  'club.create_admin_group_with_profile(text,text,text,text,uuid,jsonb)'::regprocedure,
                  'club.create_admin_academy_location_group_with_profile(text,text,text,uuid,jsonb,uuid)'::regprocedure,
                  'club.rename_admin_group(text,text,text,text,text)'::regprocedure,
                  'club.read_admin_first_team_profile(text,text)'::regprocedure,
                  'club.write_admin_first_team_profile(text,text,bigint,jsonb)'::regprocedure,
                  'club.read_admin_academy_group_profile(text,text)'::regprocedure,
                  'club.write_admin_academy_group_profile(text,text,bigint,jsonb)'::regprocedure,
                  'club.read_admin_academy_group_publicity(text,text)'::regprocedure,
                  'club.set_admin_academy_group_publicity(text,text,bigint,boolean)'::regprocedure,
                  'club.read_admin_roster_players(text,text,integer,integer)'::regprocedure,
                  'club.search_admin_roster_players(text,text,integer,integer,text,text)'::regprocedure,
                  'club.search_admin_group_roster(text,text,text,integer,integer,text)'::regprocedure,
                   'club.read_admin_group_roster(text,text,text,integer,integer)'::regprocedure,
                  'club.write_admin_roster_assignment(text,text,text,jsonb,jsonb)'::regprocedure,
                  'club.read_admin_coaches(text,text,integer,integer)'::regprocedure,
                  'club.read_admin_academy_staff_portrait(text,text)'::regprocedure,
                  'club.write_admin_academy_staff_portrait(text,text,integer,bytea)'::regprocedure,
                  'club.create_admin_native_coach(text,text,uuid,text,text,text,uuid)'::regprocedure,
                  'club.write_admin_coach_assignment(text,text,text,jsonb,jsonb)'::regprocedure,
                  'hub.read_admin_editorial(text,text)'::regprocedure,
                  'hub.read_admin_fan_subscription_overview(text,text)'::regprocedure,
                  'hub.create_admin_draft(text,text,uuid,uuid,text,text,text,boolean,boolean,smallint,smallint)'::regprocedure,
                  'hub.submit_admin_draft_review(text,text,uuid,bigint)'::regprocedure,
                  'hub.read_admin_editorial_detail(text,text,uuid)'::regprocedure,
                  'hub.publish_admin_hub_content(text,text,uuid,bigint)'::regprocedure,
                   'hub.approve_admin_hub_content(text,text,uuid,bigint)'::regprocedure,
                   'hub.approve_admin_hub_visual(text,text,uuid,bigint)'::regprocedure,
                   'hub.review_admin_text(text,text,uuid,bigint,text)'::regprocedure,
                  'hub.revise_admin_draft(text,text,uuid,bigint,text,text)'::regprocedure,
                  'hub.return_rejected_admin_draft(text,text,uuid,bigint)'::regprocedure,
                  'hub.quarantine_admin_image(text,text,uuid,bigint,uuid,text,bytea)'::regprocedure,
                  'hub.read_admin_quarantined_image(text,text,uuid,uuid)'::regprocedure,
                  'hub.reject_admin_hub_image(text,text,uuid,bigint,uuid)'::regprocedure,
                  'hub.request_admin_ai_education(text,text,uuid,text,smallint,smallint,text,text)'::regprocedure,
                  'hub.read_admin_player_learning_position(text,text,text)'::regprocedure,
                   'hub.set_admin_player_learning_position(text,text,text,text,bigint,text,text)'::regprocedure,
                   'hub.read_admin_classroom_curriculum(text,text,integer,integer)'::regprocedure,
                   'hub.set_admin_classroom_lesson_subject(text,text,uuid,uuid,bigint,text,text)'::regprocedure,
                   'hub.create_admin_player_quiz(text,text,uuid,integer,text,text,text,jsonb)'::regprocedure,
                  'hub.list_admin_player_quizzes(text,text)'::regprocedure,
                  'hub.detail_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'hub.approve_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'hub.publish_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'hub.withdraw_admin_player_quiz(text,text,uuid)'::regprocedure,
                  'club.create_admin_announcement_draft(text,text,text,text,text,text)'::regprocedure,
                  'club.create_admin_announcement_draft(text,text,text,text,text,text,text)'::regprocedure,
                  'club.read_admin_announcement_drafts(text,text)'::regprocedure,
                  'club.publish_admin_app_announcement(text,text,text,bigint)'::regprocedure,
                  'club.read_admin_app_announcements(text,text)'::regprocedure,
                  'academy_private.read_web_family_report_players(text,text)'::regprocedure,
                  'academy_private.publish_web_family_coach_report(text,text,text,uuid,text)'::regprocedure,
                  'club.read_admin_app_announcement_readers(text,text,text)'::regprocedure,
                  'club.write_admin_app_announcement_media(text,text,text,bigint,uuid,text,text,text,bytea)'::regprocedure,
                  'club.remove_admin_app_announcement_media(text,text,text,bigint,uuid)'::regprocedure,
                  'club.remove_admin_app_announcement(text,text,text,bigint)'::regprocedure)) THEN
    RAISE EXCEPTION 'Review unexpected callable security-definer routines before enabling admin auth';
  END IF;
  FOR target IN
    SELECT n.nspname,c.relname,c.oid,a.attnum,a.attname
    FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    JOIN pg_attribute a ON a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
    WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND c.relkind IN ('r','p','v','m','f')
  LOOP
    can_select := (target.nspname='identity' AND target.relname IN ('admin_sessions','admin_auth_rate_buckets','admin_organization_grants'))
      OR (target.nspname='identity' AND target.relname='admin_accounts' AND target.attname IN
          ('id','username','display_name','role','is_active','invite_pending','otp2fa_enabled','password_hash'))
      OR (target.nspname='club' AND target.relname='organizations' AND target.attname IN ('id','name'));
    can_select := can_select OR (target.nspname='public_content' AND target.relname IN ('documents','import_state','edits','news_drafts','website_pages','sponsorship_editorial','published_news_routes'));
    can_insert := (target.nspname='identity' AND target.relname IN ('admin_sessions','admin_auth_rate_buckets'))
      OR (target.nspname='audit' AND target.relname='security_events');
    can_insert := can_insert OR (target.nspname='public_content' AND target.relname IN ('edits','news_drafts','website_pages','sponsorship_editorial'));
    can_update := (target.nspname='identity' AND target.relname='admin_sessions' AND target.attname='revoked_at')
      OR (target.nspname='identity' AND target.relname='admin_auth_rate_buckets' AND target.attname IN ('tokens','updated_at'));
    can_update := can_update OR (target.nspname='public_content' AND
      (target.relname='edits' AND target.attname IN ('data_json','version') OR
       target.relname='news_drafts' AND target.attname IN ('data_json','version','updated_at') OR
       target.relname='website_pages' AND target.attname IN ('draft_json','published_json','published_at','version','updated_at') OR
        target.relname='sponsorship_editorial' AND target.attname IN ('draft_json','published_json','published_at','version','updated_at')));
    IF has_column_privilege(auth_name,target.oid,target.attnum,'SELECT')<>can_select
        OR has_column_privilege(auth_name,target.oid,target.attnum,'INSERT')<>can_insert
        OR has_column_privilege(auth_name,target.oid,target.attnum,'UPDATE')<>can_update
        OR has_column_privilege(auth_name,target.oid,target.attnum,'REFERENCES')
        OR has_table_privilege(auth_name,target.oid,'DELETE,TRUNCATE,TRIGGER') THEN
      RAISE EXCEPTION 'Admin-auth effective table/column privileges exceed the explicit auth boundary';
    END IF;
  END LOOP;
  IF EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
              WHERE c.relkind='S' AND n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
                AND CASE WHEN c.relkind='S' THEN has_sequence_privilege(auth_name,c.oid,'USAGE,SELECT,UPDATE') ELSE false END) THEN
    RAISE EXCEPTION 'Admin-auth role retains unexpected sequence access';
  END IF;
  IF has_column_privilege(mobile_name,'identity.admin_accounts','password_hash','SELECT')
      OR has_any_column_privilege(mobile_name,'identity.admin_sessions','SELECT,INSERT,UPDATE,REFERENCES')
      OR has_any_column_privilege(mobile_name,'identity.admin_auth_rate_buckets','SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(mobile_name,'identity.admin_sessions','DELETE,TRUNCATE,TRIGGER')
      OR has_table_privilege(mobile_name,'identity.admin_auth_rate_buckets','DELETE,TRUNCATE,TRIGGER') THEN
    RAISE EXCEPTION 'Mobile runtime must remain outside credentials and web-admin session state';
  END IF;
END
$boundary$;
REVOKE ALL ON FUNCTION hub.training_fan_auto_release_gate(),hub.training_auto_fan_authority(uuid,integer,text),hub.process_due_training_fan_auto_release(integer) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean), hub.training_academy_auto_release_gate(), hub.training_auto_academy_authority(text,integer,text,text), hub.training_academy_auto_legacy_clear(uuid,uuid), hub.process_due_training_academy_auto_release(integer) FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON hub.training_academy_auto_release FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON hub.training_material_push_quiet_hours FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON club.fan_network_members,club.fan_network_follows,club.fan_network_exclusions,club.fan_network_search_rates,club.fan_network_messages,club.fan_network_policy FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.fan_network_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,boolean,boolean,boolean),
  club.fan_network_page(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,integer),
  club.fan_network_relation(uuid,bigint,uuid,text,text,timestamptz,text,uuid),
  club.fan_network_mail(uuid,bigint,uuid,text,text,timestamptz,uuid,bigint,uuid,text),
  club.fan_network_active(uuid),
  club.fan_network_age(uuid),
  club.fan_network_hidden(uuid,uuid),
  club.fan_network_owner_view(uuid) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.fan_network_review(text,text,text,uuid,integer,boolean,integer),
  club.fan_message_policy(text,integer,boolean) TO :"admin_auth_role";
REVOKE ALL ON club.official_fan_reels,club.official_reel_likes,club.official_reel_comments FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.visible_reel_comments(uuid,uuid),club.reel_comment_payload(club.official_reel_comments,uuid),
  club.fan_reel_action(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer) TO :"admin_auth_role";
-- Guardian decisions remain a Mobile-only capability.
REVOKE ALL ON TABLE club.academy_sporting_control_release,club.academy_sporting_publication_consents,club.academy_sporting_publication_reviews FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid),club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid) FROM PUBLIC, :"admin_auth_role";
-- One exact staff facade; the underlying review and all evidence stay private.
REVOKE ALL ON FUNCTION club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid),club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid) TO :"admin_auth_role";
-- One exact school-calendar facade; no raw calendar or evidence access.
REVOKE ALL ON TABLE hub.training_school_calendar,hub.training_school_calendar_events FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid),hub.training_school_release_permitted(text),hub.enforce_training_school_calendar() FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid) TO :"admin_auth_role";
-- Only the exact school cadence management facade is callable.
REVOKE ALL ON TABLE hub.training_school_cadence,hub.training_school_cadence_events FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid),hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz),hub.pin_training_school_cadence() FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid) TO :"admin_auth_role";
-- Assessment configuration and pins remain private to the exact admin facade.
REVOKE ALL ON TABLE hub.training_school_assessment,hub.training_school_assessment_events FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid),hub.training_school_assessment_at(uuid),hub.pin_training_school_assessment() FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_settings_history(text,text,text,integer) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_settings_history(text,text,text,integer) TO :"admin_auth_role";
-- One exact group-calendar facade; no raw decisions or direct release predicate.
REVOKE ALL ON TABLE hub.training_school_group_calendar,hub.training_school_group_calendar_events FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid),hub.training_school_group_release_permitted(uuid,boolean) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid) TO :"admin_auth_role";
REVOKE ALL ON TABLE hub.training_school_player_calendar,hub.training_school_player_calendar_events FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid),hub.training_school_player_release_permitted(uuid,boolean) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_group_calendar_history(text,text,integer) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_group_calendar_history(text,text,integer) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_player_calendar_history(text,text,integer) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.admin_training_school_player_calendar_history(text,text,integer) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.read_admin_player_training_unit_timing(text,text,text) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_player_training_unit_timing(text,text,text) TO :"admin_auth_role";
REVOKE ALL ON FUNCTION hub.read_admin_player_training_unit_history(text,text,text,integer,integer) FROM PUBLIC, :"admin_auth_role";
GRANT EXECUTE ON FUNCTION hub.read_admin_player_training_unit_history(text,text,text,integer,integer) TO :"admin_auth_role";
-- Academy registration fee publication is independent of billing and intake.
REVOKE ALL ON TABLE academy_pricing.current_revision,academy_pricing.cards FROM PUBLIC, :"admin_auth_role";
REVOKE ALL ON FUNCTION academy_pricing.current_card() FROM PUBLIC, :"admin_auth_role";
GRANT USAGE ON SCHEMA academy_pricing TO :"admin_auth_role";
GRANT EXECUTE ON FUNCTION academy_pricing.admin_card(text,boolean,uuid,text,text,integer[],integer,integer,integer,boolean) TO :"admin_auth_role";
COMMIT;
-- Keep the existing app/admin provisioning entry point complete. The fan
-- bindings run in their own guarded transaction and never grant worker access.
\ir fan-social-grants.sql
\ir fan-advertising-grants.sql
\ir playerx-manager-grants.sql
\ir zev-admin-grants.sql
