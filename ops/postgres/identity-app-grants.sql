\set ON_ERROR_STOP on
\set ECHO none

-- ADMINISTRATOR-ONLY. The current database must be dedicated to this rewrite.
-- This revokes PUBLIC temporary/create rights within that database and binds the
-- runtime policies to app_role. Apply after migrations, never as the API role.
\if :{?app_role}
\else
  \echo 'app_role is required.'
  \quit 2
\endif

SELECT current_database() AS identity_database
\gset
BEGIN;
SELECT set_config('lefteria.runtime_role', :'app_role', true)
\gset
REVOKE ALL ON SCHEMA media FROM PUBLIC, :"app_role";
REVOKE ALL ON ALL TABLES IN SCHEMA media FROM PUBLIC, :"app_role";
REVOKE ALL ON ALL FUNCTIONS IN SCHEMA media FROM PUBLIC, :"app_role";

DO $guard$
DECLARE
  runtime_name text := current_setting('lefteria.runtime_role');
  runtime_role pg_roles%ROWTYPE;
BEGIN
  IF current_database() IN ('postgres', 'template0', 'template1') THEN
    RAISE EXCEPTION 'Identity grants require a dedicated application database';
  END IF;
  SELECT * INTO runtime_role FROM pg_roles WHERE rolname = runtime_name;
  IF NOT FOUND THEN
    RAISE EXCEPTION 'Runtime role must be created by an administrator first';
  END IF;
  IF runtime_role.rolsuper OR runtime_role.rolcreatedb OR runtime_role.rolcreaterole
      OR runtime_role.rolreplication OR runtime_role.rolbypassrls THEN
    RAISE EXCEPTION 'Refusing a privileged runtime role; no role attributes were changed';
  END IF;
  IF EXISTS (SELECT 1 FROM pg_auth_members WHERE member = runtime_role.oid) THEN
    RAISE EXCEPTION 'Runtime role must have no role memberships, including SET ROLE paths';
  END IF;
  IF EXISTS (SELECT 1 FROM pg_database WHERE datdba = runtime_role.oid)
      OR EXISTS (SELECT 1 FROM pg_namespace WHERE nspowner = runtime_role.oid
                   AND nspname NOT LIKE 'pg_%')
      OR EXISTS (SELECT 1 FROM pg_class WHERE relowner = runtime_role.oid
                   AND relpersistence <> 't') THEN
    RAISE EXCEPTION 'Runtime role must not own a database, schema or persistent relation';
  END IF;
  IF EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
             WHERE (n.nspname,c.relname) IN (('identity','mobile_identities'),('club','calendar_responses'))
               AND c.relforcerowsecurity) THEN
    RAISE EXCEPTION 'Review owner import behavior before applying to a FORCE RLS table';
  END IF;
END
$guard$;

-- PUBLIC privileges are inherited even by NOINHERIT roles; per-role REVOKE
-- cannot cancel them. These changes are scoped to the dedicated current DB.
REVOKE CREATE, TEMPORARY ON DATABASE :"identity_database" FROM PUBLIC;
REVOKE CREATE ON SCHEMA public, identity, club, audit, public_content FROM PUBLIC;
REVOKE CREATE ON SCHEMA public FROM :"app_role";
REVOKE ALL PRIVILEGES ON SCHEMA migration FROM PUBLIC, :"app_role";
REVOKE ALL PRIVILEGES ON DATABASE :"identity_database" FROM :"app_role";
GRANT CONNECT ON DATABASE :"identity_database" TO :"app_role";
REVOKE ALL PRIVILEGES ON SCHEMA identity, club, audit FROM :"app_role";
GRANT USAGE ON SCHEMA identity, club, audit, public_content TO :"app_role";
-- Public media is readable only through the published-page projection.
GRANT USAGE ON SCHEMA media TO :"app_role";
GRANT EXECUTE ON FUNCTION media.read_public_asset(uuid,text), media.read_published_news_asset(uuid,text), media.read_published_sponsorship_asset(uuid,text), media.read_published_club_image_asset(uuid,text), media.read_published_shop_product_asset(uuid,text), media.read_published_shop_product_images(text) TO :"app_role";

REVOKE ALL PRIVILEGES ON TABLE
  identity.mobile_identities, identity.mobile_avatars, identity.admin_accounts,
  identity.admin_organization_grants, identity.otp_challenges,
  identity.auth_rate_buckets, club.organizations, audit.security_events,
  club.teams, club.academy_groups, club.players, club.player_academy_groups,
  club.roster_import_state, migration.roster_source_documents,
  club.staff, club.staff_teams, club.staff_academy_groups, club.academy_group_coaches,
  migration.staff_relationship_import_state, migration.staff_source_documents, migration.contact_provenance,
  identity.fan_registration_evidence, identity.canonical_contact_bindings, identity.mobile_record_links, identity.admin_staff_links,
  migration.account_import_state, migration.account_source_documents, migration.account_import_issues,
  migration.legacy_account_mappings, migration.imported_admin_grants, identity.imported_mobile_subjects,
  club.calendar_import_state,club.calendar_items,club.calendar_item_scopes,club.calendar_item_guests,
  club.calendar_responses,migration.calendar_source_documents,migration.calendar_import_issues,
  public_content.documents,public_content.import_state,migration.public_content_import_evidence,migration.public_content_source_documents,
  identity.admin_sessions,identity.admin_auth_rate_buckets,public_content.edits,
  identity.admin_sms_enrollments,
  identity.admin_sms_preferences,
  identity.admin_sms_challenges,
  identity.admin_sms_session_evidence,
  identity.admin_sms_operator_events,
  identity.admin_sms_operator_reviews,
  identity.family_invitations,identity.family_invitation_events,
  identity.family_delegated_player_grants
FROM PUBLIC, :"app_role";

-- Also remove prior column grants, which a table-level REVOKE does not remove.
DO $columns$
DECLARE
  target record;
  column_names text;
BEGIN
  FOR target IN
    SELECT n.nspname, c.relname, c.oid
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE (n.nspname, c.relname) IN (
      ('identity','mobile_identities'), ('identity','mobile_avatars'), ('identity','admin_accounts'),
      ('identity','admin_organization_grants'), ('identity','otp_challenges'),
      ('identity','auth_rate_buckets'), ('club','organizations'), ('audit','security_events'),
      ('club','teams'), ('club','academy_groups'), ('club','players'), ('club','player_academy_groups'),
      ('club','roster_import_state'), ('migration','roster_source_documents'),
      ('club','staff'), ('club','staff_teams'), ('club','staff_academy_groups'), ('club','academy_group_coaches'),
      ('migration','staff_relationship_import_state'), ('migration','staff_source_documents'), ('migration','contact_provenance'),
      ('identity','fan_registration_evidence'), ('identity','canonical_contact_bindings'), ('identity','mobile_record_links'), ('identity','admin_staff_links'),
      ('migration','account_import_state'), ('migration','account_source_documents'), ('migration','account_import_issues'),
      ('migration','legacy_account_mappings'), ('migration','imported_admin_grants'), ('identity','imported_mobile_subjects'),
      ('club','calendar_import_state'),('club','calendar_items'),('club','calendar_item_scopes'),('club','calendar_item_guests'),
      ('club','calendar_responses'),('migration','calendar_source_documents'),('migration','calendar_import_issues'),
      ('public_content','documents'),('public_content','import_state'),('migration','public_content_import_evidence'),
      ('migration','public_content_source_documents'),('identity','admin_sessions'),('identity','admin_auth_rate_buckets'),('public_content','edits'),
      ('identity','admin_sms_enrollments'),
      ('identity','admin_sms_preferences'),
      ('identity','admin_sms_challenges'),
      ('identity','admin_sms_session_evidence'),
      ('identity','admin_sms_operator_events'),
      ('identity','admin_sms_operator_reviews'),
      ('identity','family_invitations'),('identity','family_invitation_events'),
      ('identity','family_delegated_player_grants'))
  LOOP
    SELECT string_agg(format('%I', a.attname), ', ' ORDER BY a.attnum)
      INTO column_names
      FROM pg_attribute a WHERE a.attrelid = target.oid AND a.attnum > 0 AND NOT a.attisdropped;
    EXECUTE format('REVOKE ALL PRIVILEGES (%s) ON TABLE %I.%I FROM PUBLIC, %I',
      column_names, target.nspname, target.relname, current_setting('lefteria.runtime_role'));
  END LOOP;
END
$columns$;

-- SMS operator procedures must never be executable by the mobile runtime.
REVOKE ALL ON FUNCTION identity.require_admin_sms_operator(),
  identity.operator_admin_sms_status(uuid),
  identity.operator_change_admin_sms_enrollment(uuid,text,uuid,boolean,text,text,uuid,uuid,uuid,boolean) FROM PUBLIC, :"app_role";
-- Read-only release-schema proof: the application has no permission to
-- inspect the private EF migration history directly. A SECURITY DEFINER
-- function returns only yes/no for the compiled migration baseline.
REVOKE ALL ON FUNCTION identity.runtime_schema_ready(text,integer)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.runtime_schema_ready(text,integer)
  TO :"app_role";
GRANT SELECT, INSERT ON identity.mobile_identities TO :"app_role";
GRANT SELECT ON public_content.documents,public_content.import_state TO :"app_role";
GRANT SELECT ON public_content.published_news_routes TO :"app_role";
GRANT SELECT ON public_content.published_team_routes TO :"app_role";
GRANT EXECUTE ON FUNCTION public_content.read_published_match_routes(text,text[]) TO :"app_role";
GRANT EXECUTE ON FUNCTION public_content.lookup_published_match_routes(text,text[]) TO :"app_role";
-- No public table access: only human-approved snapshots through this fixed projection.
REVOKE ALL ON public_content.website_pages FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION public_content.read_published_website_pages(text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION public_content.read_published_website_pages(text,text) TO :"app_role";
REVOKE ALL ON TABLE marketing.website_contact_messages,marketing.website_contact_rate FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION public_content.submit_website_contact(uuid,text,text,text,text,text,text),marketing.read_website_contact_inbox(text,text,integer,integer),marketing.archive_website_contact(text,text,uuid,boolean,boolean) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION public_content.submit_website_contact(uuid,text,text,text,text,text,text) TO :"app_role";
GRANT SELECT (kind,organization_id,id,data_json) ON public_content.edits TO :"app_role";
REVOKE ALL ON FUNCTION identity.lock_admin_club_authority(text,text) FROM PUBLIC, :"app_role";
GRANT SELECT (legacy_subject,identity_id) ON identity.imported_mobile_subjects TO :"app_role";
GRANT SELECT (id,time_zone,is_complete) ON club.calendar_import_state TO :"app_role";
GRANT SELECT (id,organization_id) ON club.teams,club.academy_groups TO :"app_role";
GRANT SELECT ON club.calendar_items,club.calendar_item_scopes,club.calendar_item_guests,club.calendar_responses TO :"app_role";
GRANT EXECUTE ON FUNCTION club.effective_match_status(text,timestamptz) TO :"app_role";
GRANT INSERT (collection,kind,event_id,player_id,organization_id,status,actor_identity_id,updated_at)
ON club.calendar_responses TO :"app_role";
GRANT UPDATE (status,actor_identity_id,updated_at) ON club.calendar_responses TO :"app_role";
ALTER TABLE club.calendar_responses ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS calendar_runtime_select ON club.calendar_responses;
DROP POLICY IF EXISTS calendar_runtime_insert ON club.calendar_responses;
DROP POLICY IF EXISTS calendar_runtime_update ON club.calendar_responses;
DROP POLICY IF EXISTS calendar_runtime_insert_rsvp_only ON club.calendar_responses;
DROP POLICY IF EXISTS calendar_runtime_update_rsvp_only ON club.calendar_responses;
CREATE POLICY calendar_runtime_select ON club.calendar_responses FOR SELECT TO :"app_role" USING (true);
CREATE POLICY calendar_runtime_insert ON club.calendar_responses FOR INSERT TO :"app_role" WITH CHECK (true);
CREATE POLICY calendar_runtime_insert_rsvp_only ON club.calendar_responses AS RESTRICTIVE FOR INSERT TO :"app_role"
  WITH CHECK (collection IN ('availability','event_attendance') AND status IN ('going','not_going','maybe')
    AND actor_identity_id IS NOT NULL AND source_ordinal IS NULL);
CREATE POLICY calendar_runtime_update ON club.calendar_responses FOR UPDATE TO :"app_role" USING (true) WITH CHECK (true);
CREATE POLICY calendar_runtime_update_rsvp_only ON club.calendar_responses AS RESTRICTIVE FOR UPDATE TO :"app_role"
  USING (collection IN ('availability','event_attendance'))
  WITH CHECK (collection IN ('availability','event_attendance') AND status IN ('going','not_going','maybe') AND actor_identity_id IS NOT NULL);
GRANT SELECT, INSERT ON identity.mobile_avatars TO :"app_role";
GRANT UPDATE (file_name, jpeg_bytes, width, height, updated_at)
ON identity.mobile_avatars TO :"app_role";
GRANT UPDATE (display_name, first_name, last_name, birthday, avatar_url,
  favorite_team, email, favourite_player_id, updated_at, notification_preferences, platform, last_login)
ON identity.mobile_identities TO :"app_role";
GRANT SELECT (id, is_active, invite_pending, normalized_phone, active_organization_id)
ON identity.admin_accounts TO :"app_role";
GRANT SELECT ON identity.admin_organization_grants, club.organizations TO :"app_role";
GRANT UPDATE (active_organization_id) ON identity.admin_accounts TO :"app_role";
GRANT SELECT, INSERT, UPDATE, DELETE ON identity.otp_challenges TO :"app_role";
GRANT SELECT, INSERT ON identity.auth_rate_buckets TO :"app_role";
GRANT UPDATE (tokens, updated_at) ON identity.auth_rate_buckets TO :"app_role";
GRANT INSERT ON audit.security_events TO :"app_role";
-- Only active, individually approved First Team descriptions are readable.
REVOKE ALL ON TABLE club.team_description_approvals,club.first_team_profiles FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.first_team_description_publication(text,text,bigint,bigint,boolean,text,text)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_public_first_team_descriptions() FROM PUBLIC, :"app_role";
DO $description_reader_guard$
DECLARE runtime_role text:=current_setting('lefteria.runtime_role');
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_proc WHERE oid='club.read_public_first_team_descriptions()'::regprocedure
      AND prosecdef AND provolatile='s' AND proretset AND prorettype='record'::regtype
      AND proargnames=ARRAY['team_id','description']::text[]
      AND EXISTS (SELECT 1 FROM unnest(proconfig) c WHERE replace(c,' ','')='search_path=pg_catalog,pg_temp'))
    OR EXISTS (SELECT 1 FROM pg_class WHERE oid IN ('club.team_description_approvals'::regclass,
        'club.first_team_profiles'::regclass) AND (NOT relrowsecurity
        OR has_any_column_privilege(runtime_role,oid,'SELECT,INSERT,UPDATE,REFERENCES')
        OR has_table_privilege(runtime_role,oid,'DELETE,TRUNCATE,TRIGGER')))
    OR has_function_privilege(runtime_role,
        'club.first_team_description_publication(text,text,bigint,bigint,boolean,text,text)','EXECUTE')
  THEN RAISE EXCEPTION 'First Team public description boundary invalid'; END IF;
END $description_reader_guard$;
GRANT EXECUTE ON FUNCTION club.read_public_first_team_descriptions() TO :"app_role";

-- Canonical Academy group directory: a manager-controlled, allowlisted
-- public projection. This is the sole runtime path to admin group names
-- and edited public metadata; the underlying profile table stays private.
REVOKE ALL ON TABLE club.academy_group_profiles FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_public_academy_group_directory()
  FROM PUBLIC, :"app_role";
DO $academy_public_reader_guard$
DECLARE
  p record;
BEGIN
  SELECT prosecdef,provolatile,proconfig,prorettype INTO p
  FROM pg_catalog.pg_proc
  WHERE oid='club.read_public_academy_group_directory()'::regprocedure;
  IF NOT FOUND OR p.prosecdef IS DISTINCT FROM true
     OR p.provolatile IS DISTINCT FROM 's'
     OR p.prorettype IS DISTINCT FROM 'pg_catalog.jsonb'::regtype
     OR NOT EXISTS (
       SELECT 1 FROM unnest(coalesce(p.proconfig,ARRAY[]::text[])) AS c(entry)
       WHERE regexp_replace(c.entry,'[[:space:]]','','g') =
         'search_path=pg_catalog,pg_temp'
     ) THEN
    RAISE EXCEPTION 'Unreviewed public Academy group directory; refusing runtime grant';
  END IF;
  IF NOT (SELECT relrowsecurity FROM pg_catalog.pg_class
           WHERE oid='club.academy_group_profiles'::regclass) THEN
    RAISE EXCEPTION 'Academy admin profiles must retain RLS';
  END IF;
  IF has_any_column_privilege(current_setting('lefteria.runtime_role'),
      'club.academy_group_profiles','SELECT,INSERT,UPDATE,REFERENCES')
      OR has_table_privilege(current_setting('lefteria.runtime_role'),
      'club.academy_group_profiles','DELETE,TRUNCATE,TRIGGER') THEN
    RAISE EXCEPTION 'Academy group profile table cannot be directly exposed';
  END IF;
END
$academy_public_reader_guard$;
GRANT EXECUTE ON FUNCTION club.read_public_academy_group_directory()
  TO :"app_role";

-- First-team trial public DISPLAY projection only: no direct access to
-- private admin settings, and no permission to open applications or collect
-- athlete data. Assert the reviewed definer/search-path before granting.
REVOKE ALL ON TABLE club.first_team_trial_settings FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_first_team_trial_display() FROM PUBLIC, :"app_role";
DO $trial_reader_guard$
DECLARE
  p record;
BEGIN
  SELECT prosecdef,provolatile,proconfig INTO p
  FROM pg_catalog.pg_proc
  WHERE oid='club.read_first_team_trial_display()'::regprocedure;
  IF NOT FOUND OR p.prosecdef IS DISTINCT FROM true
      OR p.provolatile IS DISTINCT FROM 's'
      OR NOT EXISTS (
          SELECT 1 FROM unnest(coalesce(p.proconfig,ARRAY[]::text[])) AS config(entry)
          WHERE regexp_replace(config.entry,'[[:space:]]','','g') =
            'search_path=pg_catalog,pg_temp'
      ) THEN
    RAISE EXCEPTION 'Unreviewed first-team trials display function; deny runtime grant';
  END IF;
  IF NOT (SELECT relrowsecurity FROM pg_catalog.pg_class
          WHERE oid='club.first_team_trial_settings'::regclass) THEN
    RAISE EXCEPTION 'Private first-team trial settings must have RLS';
  END IF;
END
$trial_reader_guard$;
GRANT EXECUTE ON FUNCTION club.read_first_team_trial_display() TO :"app_role";
-- Pending family invitations are callable through owner-checked functions ONLY.
-- Never grant direct SELECT/DML on phone-bearing family records.
REVOKE ALL ON FUNCTION identity.issue_family_invitation(uuid,text,text,timestamptz,uuid,text,text,uuid) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.cancel_family_invitation(uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.read_parent_family_outgoing(uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.read_recipient_family_invitations(uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.decline_recipient_family_invitation(uuid,text,text,timestamptz,uuid,uuid)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.issue_family_invitation(uuid,text,text,timestamptz,uuid,text,text,uuid) TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.cancel_family_invitation(uuid,text,text,timestamptz,uuid,uuid) TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.read_parent_family_outgoing(uuid,text,text,timestamptz) TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.read_recipient_family_invitations(uuid,text,text,timestamptz)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.decline_recipient_family_invitation(uuid,text,text,timestamptz,uuid,uuid)
  TO :"app_role";
-- Acceptance stores a revocable grant without changing a fan login role.
REVOKE ALL ON FUNCTION
  identity.accept_recipient_family_invitation(uuid,text,text,timestamptz,uuid,uuid,uuid)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  identity.accept_recipient_family_invitation(uuid,text,text,timestamptz,uuid,uuid,uuid)
  TO :"app_role";
-- Only this scoped function may inspect a current accepted recipient's
-- delegation; no direct SELECT on the grant/phone-bearing invitation tables.
REVOKE ALL ON FUNCTION
  identity.read_current_family_delegation(uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  identity.read_current_family_delegation(uuid,text,text,timestamptz)
  TO :"app_role";
-- Future calendar SQL must inline this exact scope predicate in the same
-- private data SELECT; separate preflight is not an authorization boundary.
REVOKE ALL ON FUNCTION
  identity.current_family_calendar_scope(uuid,text,text,timestamptz,text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  identity.current_family_calendar_scope(uuid,text,text,timestamptz,text,text)
  TO :"app_role";
-- Parent can read only exact current own-child identifiers, no recipient PII.
REVOKE ALL ON FUNCTION
  identity.read_parent_active_family_delegations(uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  identity.read_parent_active_family_delegations(uuid,text,text,timestamptz)
  TO :"app_role";
-- The runtime can request a guardian-verified revoke but cannot directly
-- read, create, or mutate the private delegated grant row.
REVOKE ALL ON FUNCTION
  identity.revoke_family_delegated_player_grant(uuid,text,text,timestamptz,uuid,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  identity.revoke_family_delegated_player_grant(uuid,text,text,timestamptz,uuid,text)
  TO :"app_role";
GRANT SELECT (id, organization_id, name, number, position, image_url, team_type, team_id,
  is_active, is_archived, is_transferred, has_explicit_picker_fields) ON club.players TO :"app_role";
-- Deliberately do NOT grant primary_academy_group_id as a raw roster column.
-- The helper only accepts an existing, member-visible OS-native training and
-- returns a boolean for its current primary-group roster member.
REVOKE ALL ON FUNCTION club.os_native_training_primary_member(
  text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.os_native_training_primary_member(
  text,text,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.os_native_match_primary_member(text,text,text),
  club.native_match_management_allowed(uuid,text,timestamptz,text),
  club.sync_native_match_calendar(uuid),club.backfill_native_match_calendar(),
  club.sync_native_match_calendar_on_publication() FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.os_native_match_primary_member(text,text,text),
  club.native_match_management_allowed(uuid,text,timestamptz,text) TO :"app_role";
GRANT SELECT (id) ON club.roster_import_state TO :"app_role";
-- Audience/channel and own-player entry points; private helper execution stays denied.
REVOKE ALL ON FUNCTION club.mobile_announcement_audience_allowed(text,text),
  club.mobile_chat_channel_allowed(text,text),
  club.direct_mobile_own_player(uuid,text),
  club.mobile_own_player_teams(uuid,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_chat_messages(uuid,text,text,timestamptz,text,text,integer,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_chat_messages(uuid,text,text,timestamptz,text,text,integer,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.send_mobile_chat_message(uuid,text,text,timestamptz,text,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.send_mobile_chat_message(uuid,text,text,timestamptz,text,text,text,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.mutate_mobile_chat_message(uuid,text,text,timestamptz,text,text,uuid,bigint,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.mutate_mobile_chat_message(uuid,text,text,timestamptz,text,text,uuid,bigint,text,text,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.set_mobile_chat_reaction(uuid,text,text,timestamptz,text,text,uuid,text,boolean,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.set_mobile_chat_reaction(uuid,text,text,timestamptz,text,text,uuid,text,boolean,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.ack_mobile_chat_read(uuid,text,text,timestamptz,text,text,uuid,bigint,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.ack_mobile_chat_read(uuid,text,text,timestamptz,text,text,uuid,bigint,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_chat_readers(uuid,text,text,timestamptz,text,text,uuid,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_chat_readers(uuid,text,text,timestamptz,text,text,uuid,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_player_team(uuid,bigint,uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_player_team(uuid,bigint,uuid,text,text,timestamptz,text,text) TO :"app_role";
-- Chat is accessible only through current-role, current-roster functions.
-- Direct reads/writes to the message table remain denied.
REVOKE ALL ON TABLE club.app_chat_messages FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_chat_messages(
  uuid,text,text,timestamptz,text,text,integer) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.send_mobile_chat_message(
  uuid,text,text,timestamptz,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_chat_messages(
  uuid,text,text,timestamptz,text,text,integer) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.send_mobile_chat_message(
  uuid,text,text,timestamptz,text,text,text) TO :"app_role";
REVOKE ALL ON TABLE club.app_chat_message_revisions FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.mutate_mobile_chat_message(
  uuid,text,text,timestamptz,text,text,uuid,bigint,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.mutate_mobile_chat_message(
  uuid,text,text,timestamptz,text,text,uuid,bigint,text,text) TO :"app_role";
-- Reactions are stored in a private table; runtime may only use this
-- canonical membership-checked function, never enumerate participants.
REVOKE ALL ON TABLE club.app_chat_reactions FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.set_mobile_chat_reaction(
  uuid,text,text,timestamptz,text,text,uuid,text,boolean)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.set_mobile_chat_reaction(
  uuid,text,text,timestamptz,text,text,uuid,text,boolean) TO :"app_role";
REVOKE ALL ON TABLE club.app_chat_read_receipts FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_chat_unread_summary(
  uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_chat_unread_summary(
  uuid,text,text,timestamptz) TO :"app_role";
REVOKE ALL ON FUNCTION club.is_current_mobile_chat_reader(
  uuid,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.ack_mobile_chat_read(
  uuid,text,text,timestamptz,text,text,uuid,bigint) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_chat_readers(
  uuid,text,text,timestamptz,text,text,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.ack_mobile_chat_read(
  uuid,text,text,timestamptz,text,text,uuid,bigint) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_chat_readers(
  uuid,text,text,timestamptz,text,text,uuid) TO :"app_role";
-- Consented app-only private messaging. Runtime gets no raw table data,
-- no bypass of member/role checks and no private contact enumeration.
REVOKE ALL ON TABLE club.app_private_conversations,
  club.app_private_messages,club.app_private_message_revisions,
  club.app_private_conversation_views FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.mobile_private_pair_allowed(
  uuid,text,text,timestamptz,uuid,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.private_conversation_json(
  club.app_private_conversations,uuid) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_private_contacts(
  uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_private_conversations(
  uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.request_mobile_private_conversation(
  uuid,text,text,timestamptz,text,text,uuid) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.respond_mobile_private_conversation(
  uuid,text,text,timestamptz,uuid,boolean) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_private_messages(
  uuid,text,text,timestamptz,uuid,integer) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.write_mobile_private_message(
  uuid,text,text,timestamptz,uuid,text,uuid,bigint,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.hide_mobile_private_conversation(
  uuid,text,text,timestamptz,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_private_contacts(
  uuid,text,text,timestamptz,text,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_private_conversations(
  uuid,text,text,timestamptz) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.request_mobile_private_conversation(
  uuid,text,text,timestamptz,text,text,uuid) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.respond_mobile_private_conversation(
  uuid,text,text,timestamptz,uuid,boolean) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_private_messages(
  uuid,text,text,timestamptz,uuid,integer) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.write_mobile_private_message(
  uuid,text,text,timestamptz,uuid,text,uuid,bigint,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.hide_mobile_private_conversation(
  uuid,text,text,timestamptz,uuid) TO :"app_role";

-- Draft media bytes never have raw access. Published content is fetched
-- only by an authenticated, current roster-scoped read procedure.
REVOKE ALL ON TABLE club.app_announcement_media FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_app_announcement_media(
  uuid,text,text,timestamptz,text,text,text,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_app_announcement_media(
  uuid,text,text,timestamptz,text,text,text,uuid) TO :"app_role";
REVOKE ALL ON FUNCTION club.write_admin_app_announcement_media(
  text,text,text,bigint,uuid,text,text,text,bytea) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.remove_admin_app_announcement_media(
  text,text,text,bigint,uuid) FROM PUBLIC, :"app_role";

-- App announcement reactions: one current member per emoji and notice.
-- No client role can read raw reactors or enumerate names.
REVOKE ALL ON TABLE club.app_announcement_reactions FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.set_mobile_app_announcement_reaction(
  uuid,text,text,timestamptz,text,text,text,text,boolean)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.set_mobile_app_announcement_reaction(
  uuid,text,text,timestamptz,text,text,text,text,boolean) TO :"app_role";

-- One explicitly acknowledged view per current member, never on GET.
REVOKE ALL ON TABLE club.app_announcement_read_receipts FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.ack_mobile_app_announcement_read(
  uuid,text,text,timestamptz,text,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.ack_mobile_app_announcement_read(
  uuid,text,text,timestamptz,text,text,text) TO :"app_role";

-- Device subscriptions and leases are private; no application runtime
-- table reads, writes or endpoint enumeration. Only narrow functions return
-- confirmed state or bounded worker claims.
REVOKE ALL ON TABLE club.mobile_push_subscriptions,
  club.app_announcement_push_attempts FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.save_mobile_push_subscription(
  uuid,text,text,timestamptz,text,text,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.remove_mobile_push_subscription(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.mobile_push_subscription_status(
  uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.claim_app_announcement_push_attempts(integer)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.check_app_announcement_push_lease(uuid,uuid)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.finish_app_announcement_push_attempt(
  uuid,uuid,text,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.save_mobile_push_subscription(
  uuid,text,text,timestamptz,text,text,text,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.remove_mobile_push_subscription(
  uuid,text,text,timestamptz,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.mobile_push_subscription_status(
  uuid,text,text,timestamptz) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.claim_app_announcement_push_attempts(integer)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION club.check_app_announcement_push_lease(uuid,uuid)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION club.finish_app_announcement_push_attempt(
  uuid,uuid,text,integer) TO :"app_role";

-- Official notice notification events are queued by the table-owner
-- trigger, never by the member API; members only get a scoped projection.
REVOKE ALL ON TABLE club.app_announcement_notification_events FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.enqueue_app_announcement_notification() FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_app_notification_inbox(
  uuid,text,text,timestamptz,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_app_notification_inbox(
  uuid,text,text,timestamptz,integer) TO :"app_role";

-- Only published and currently member-scoped app notices reach mobile.
REVOKE ALL ON FUNCTION club.read_mobile_announcement_by_id(uuid,bigint,uuid,text,text,timestamptz,text,text,text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION club.read_mobile_announcement_by_id(uuid,bigint,uuid,text,text,timestamptz,text,text,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_announcement_archive(uuid,bigint,uuid,text,text,timestamptz,integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION club.read_mobile_announcement_archive(uuid,bigint,uuid,text,text,timestamptz,integer) TO :"app_role";
REVOKE ALL ON TABLE club.app_announcements FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.app_announcement_admin_actor(text,text)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.publish_admin_app_announcement(text,text,text,bigint)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_admin_app_announcements(text,text)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.remove_admin_app_announcement(text,text,text,bigint)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_app_announcements(
  uuid,text,text,timestamptz,text,text,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_app_announcements(
  uuid,text,text,timestamptz,text,text,integer) TO :"app_role";

-- Canonical auth reads expose only validated ownership/status/assignment facts.
-- Raw contacts, source archives, quarantine and owner import state remain denied.
GRANT SELECT (player_id, organization_id, academy_group_id) ON club.player_academy_groups TO :"app_role";
GRANT SELECT (id, is_active, is_archived) ON club.staff TO :"app_role";
GRANT SELECT (staff_id, team_id) ON club.staff_teams TO :"app_role";
GRANT SELECT (staff_id, academy_group_id, from_plural, from_singular, from_group_coach) ON club.staff_academy_groups TO :"app_role";
GRANT SELECT (academy_group_id, staff_id) ON club.academy_group_coaches TO :"app_role";
GRANT SELECT (collection, source_id, kind, normalized_phone) ON identity.canonical_contact_bindings TO :"app_role";
GRANT SELECT ON identity.mobile_record_links, identity.admin_staff_links TO :"app_role";
GRANT SELECT (id, normalized_phone, first_name, last_name, birthday, is_active, avatar_url, favourite_player_id, notification_preferences_json)
ON identity.fan_registration_evidence TO :"app_role";

-- The private chat directory exposes only canonical group names to the exact authenticated mobile identity.
-- No raw staff/guardian contacts, chat messages or participant identities are granted.
REVOKE ALL ON FUNCTION club.read_mobile_chat_groups(uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_chat_groups(uuid,text,text,timestamptz)
  TO :"app_role";

-- Mobile coaches can read the recorded training totals for their current groups.
GRANT EXECUTE ON FUNCTION club.mobile_management_roster_scope(uuid,text,timestamptz), club.mobile_management_session_current(uuid,bigint,uuid,text,timestamptz), club.mobile_management_territory(uuid,text,timestamptz) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_coach_training_attendance(uuid,bigint,uuid,text,text,timestamptz,date)
  TO :"app_role";

-- Parent invitations keep the native private conversation and both current team memberships.
GRANT EXECUTE ON FUNCTION club.mobile_family_team_parent_message(uuid,bigint,uuid,text,text,timestamptz,text,text,text,text,text) TO :"app_role";
REVOKE ALL ON TABLE club.family_team_conversation_links FROM PUBLIC, :"app_role";

-- Family reports require a current direct guardian or assigned coach in the verified device session.
REVOKE ALL ON FUNCTION club.direct_mobile_family_child(uuid,text,text),
  club.mobile_family_child_teams(uuid,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_family_team(uuid,bigint,uuid,text,text,timestamptz,text,text,text) TO :"app_role";
REVOKE ALL ON TABLE club.family_coach_reports FROM PUBLIC, :"app_role";
REVOKE ALL ON TABLE club.development_goal_family_shares FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_athletic_goals(uuid,bigint,uuid,text,text,timestamptz,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_family_child_progress(uuid,bigint,uuid,text,text,timestamptz,text),
  club.publish_mobile_family_coach_report(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,text) TO :"app_role";

-- Private coach-authored player feedback stays in a separate draft store.
-- The member runtime can invoke only the canonical assignment-checked writer;
-- no one can read a stored draft or deliver it as a coach message.
REVOKE ALL ON TABLE club.coach_feedback_drafts FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.create_mobile_coach_feedback_draft(
  uuid,text,text,timestamptz,uuid,text,text,text,text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.create_mobile_coach_feedback_draft(
  uuid,text,text,timestamptz,uuid,text,text,text,text,text) TO :"app_role";

-- Explicit coach signoff is not a message send or a public publication.
REVOKE ALL ON FUNCTION club.approve_mobile_coach_feedback_draft(
  uuid,text,text,timestamptz,uuid,bigint,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.approve_mobile_coach_feedback_draft(
  uuid,text,text,timestamptz,uuid,bigint,text) TO :"app_role";

-- Read-only player-goal summary for exact-group verified coaches.
-- Never grant direct access to the underlying goal/event tables.
REVOKE ALL ON FUNCTION club.read_mobile_coach_player_goals(
  uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_coach_player_goals(
  uuid,text,text,timestamptz,text,text) TO :"app_role";

-- Coach-specific target list; no direct roster table enumeration rights.
REVOKE ALL ON FUNCTION club.read_mobile_coach_feedback_targets(
  uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_coach_feedback_targets(
  uuid,text,text,timestamptz) TO :"app_role";

-- The canonical assignment helper is internal to the send routine.
REVOKE ALL ON FUNCTION club.current_feedback_coach_assignment(
  uuid,text,timestamptz,text,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.send_mobile_coach_feedback(
  uuid,text,text,timestamptz,uuid,bigint) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_player_coach_feedback(
  uuid,text,text,timestamptz,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.send_mobile_coach_feedback(
  uuid,text,text,timestamptz,uuid,bigint) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_player_coach_feedback(
  uuid,text,text,timestamptz,integer) TO :"app_role";

-- Mobile fan payment checkout only: server-owned plan price, sandbox
-- gateway and ledger-authenticated capture. No raw finance or HUB tables.
REVOKE ALL ON TABLE hub.fan_plan_prices,hub.fan_checkout_links
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.assert_mobile_fan(uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.sync_mobile_fan_payabl(uuid,text)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.reserve_mobile_fan_payabl(
  uuid,text,text,timestamptz,text,text,bigint,uuid,text,text,text,text)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.ready_mobile_fan_payabl(
  uuid,text,text,timestamptz,text,uuid,text,text)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_fan_plans(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_fan_plans(
  uuid,text,text,timestamptz,text) TO :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_fan_subscription(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.reserve_mobile_fan_payabl(
  uuid,text,text,timestamptz,text,text,bigint,uuid,text,text,text,text)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.ready_mobile_fan_payabl(
  uuid,text,text,timestamptz,text,uuid,text,text)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_fan_subscription(
  uuid,text,text,timestamptz,text) TO :"app_role";

-- Paid fan schedules and notification inboxes are private to the subscriber.
-- A separate worker role alone may process the global due queue.
REVOKE ALL ON TABLE hub.fan_lesson_schedules,hub.fan_lesson_delivery_inbox
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.process_due_fan_lesson_schedules(integer)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.start_mobile_fan_lesson_schedule(
  uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_fan_lesson_deliveries(
  uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.start_mobile_fan_lesson_schedule(
  uuid,text,text,timestamptz,text,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_fan_lesson_deliveries(
  uuid,text,text,timestamptz,text,text) TO :"app_role";

-- Verified fan learning: two independent parent/player topic tracks. Each
-- SQL call verifies captured Payabl finance settlement and expiry.
REVOKE ALL ON TABLE hub.fan_learning_completions FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.current_mobile_fan_lesson(
  uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_fan_next_lesson(
  uuid,text,text,timestamptz,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.complete_mobile_fan_next_lesson(
  uuid,text,text,timestamptz,text,text,uuid,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_fan_next_lesson(
  uuid,text,text,timestamptz,text,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.complete_mobile_fan_next_lesson(
  uuid,text,text,timestamptz,text,text,uuid,uuid) TO :"app_role";

-- Published education is role-scoped through one private read routine, not raw HUB tables.
GRANT USAGE ON SCHEMA hub TO :"app_role";
REVOKE ALL ON ALL TABLES IN SCHEMA hub FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_published_education(uuid,text,text,timestamptz,text,integer) FROM PUBLIC, :"app_role";
-- No global education archive grant: the runtime can only request its next lesson.

-- Scheduled personal education: runtime can only enroll its own verified
-- identity and read currently eligible notices. Only the separate worker role
-- can process global due jobs, never the mobile runtime.
REVOKE ALL ON TABLE hub.learning_schedules,hub.learning_delivery_inbox
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.process_due_mobile_lesson_schedules(integer)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.start_mobile_lesson_schedule(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_lesson_deliveries(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.start_mobile_lesson_schedule(
  uuid,text,text,timestamptz,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_lesson_deliveries(
  uuid,text,text,timestamptz,text) TO :"app_role";
REVOKE ALL ON FUNCTION
  hub.start_mobile_lesson_schedule_private(uuid,text,text,timestamptz,text),
  hub.read_mobile_lesson_deliveries_private(uuid,text,text,timestamptz,text),
  hub.start_mobile_academy_lesson_schedule(uuid,bigint,uuid,text,timestamptz),
  hub.read_mobile_academy_lesson_deliveries(uuid,bigint,uuid,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.start_mobile_academy_lesson_schedule(uuid,bigint,uuid,text,timestamptz),
  hub.read_mobile_academy_lesson_deliveries(uuid,bigint,uuid,text,timestamptz) TO :"app_role";

-- Individual learning progress: no raw completion table access, no internal
-- helper call, and no fan delivery until independently verified Payabl access.
REVOKE ALL ON TABLE hub.education_completions FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.current_mobile_education_lesson(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_next_education(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.complete_mobile_next_education(
  uuid,text,text,timestamptz,text,uuid,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_next_education(
  uuid,text,text,timestamptz,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.complete_mobile_next_education(
  uuid,text,text,timestamptz,text,uuid,uuid) TO :"app_role";
REVOKE ALL ON FUNCTION
  hub.complete_mobile_next_education_private(uuid,text,text,timestamptz,text,uuid,uuid),
  hub.read_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz),
  hub.complete_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz,uuid,uuid)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz),
  hub.complete_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz,uuid,uuid) TO :"app_role";



-- Weekly youth football quiz reads and scoring are scoped to an active
-- player identity. The mobile runtime cannot read hidden answer keys,
-- change quiz review status or inspect another player's scores.
REVOKE ALL ON TABLE hub.player_quizzes,hub.player_quiz_questions,
  hub.player_quiz_tracks,hub.player_quiz_attempts FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.assert_current_quiz_player(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.start_mobile_player_quiz_track(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_player_weekly_quiz(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.submit_mobile_player_weekly_quiz(
  uuid,text,text,timestamptz,text,uuid,jsonb) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.start_mobile_player_quiz_track(
  uuid,text,text,timestamptz,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_player_weekly_quiz(
  uuid,text,text,timestamptz,text) TO :"app_role";
-- Only the mobile player role can call the read-only classroom summary;
-- SQL also verifies the active canonical player/phone and exact owner.
REVOKE ALL ON FUNCTION hub.read_mobile_player_classrooms(
  uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_player_classrooms(
  uuid,text,text,timestamptz,text) TO :"app_role";
REVOKE ALL ON FUNCTION hub.read_mobile_player_classrooms_private(uuid,text,text,timestamptz,text),
  hub.read_mobile_academy_player_classrooms(uuid,bigint,uuid,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_mobile_academy_player_classrooms(uuid,bigint,uuid,text,timestamptz) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.submit_mobile_player_weekly_quiz(
  uuid,text,text,timestamptz,text,uuid,jsonb) TO :"app_role";
REVOKE ALL ON FUNCTION
  hub.start_mobile_player_quiz_track_private(uuid,text,text,timestamptz,text),
  hub.read_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text),
  hub.submit_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text,uuid,jsonb),
  hub.start_mobile_academy_player_quiz_track(uuid,bigint,uuid,text,timestamptz),
  hub.read_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz),
  hub.submit_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz,uuid,jsonb)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  hub.start_mobile_academy_player_quiz_track(uuid,bigint,uuid,text,timestamptz),
  hub.read_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz),
  hub.submit_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz,uuid,jsonb) TO :"app_role";

-- The API can create verified fan records, never formal club-role grants.
-- Owner migrations/imports retain the normal table-owner RLS bypass.
ALTER TABLE identity.mobile_identities ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS mobile_runtime_select ON identity.mobile_identities;
DROP POLICY IF EXISTS mobile_runtime_insert ON identity.mobile_identities;
DROP POLICY IF EXISTS mobile_runtime_insert_fan_only ON identity.mobile_identities;
DROP POLICY IF EXISTS mobile_runtime_update ON identity.mobile_identities;
CREATE POLICY mobile_runtime_select ON identity.mobile_identities
  FOR SELECT TO :"app_role" USING (true);
CREATE POLICY mobile_runtime_insert ON identity.mobile_identities
  FOR INSERT TO :"app_role" WITH CHECK (true);
CREATE POLICY mobile_runtime_insert_fan_only ON identity.mobile_identities
  AS RESTRICTIVE FOR INSERT TO :"app_role" WITH CHECK (role = 'fan');
CREATE POLICY mobile_runtime_update ON identity.mobile_identities
  FOR UPDATE TO :"app_role" USING (true) WITH CHECK (true);

-- A dedicated database should have no unrelated schema grants. Refuse rather
-- than silently changing permissions on an unexpected application schema.
DO $ddl_guard$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_namespace n
             WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
               AND has_schema_privilege(current_setting('lefteria.runtime_role'), n.oid, 'CREATE')) THEN
    RAISE EXCEPTION 'Runtime role retains CREATE on an unexpected schema; review its grants';
  END IF;
END
$ddl_guard$;
\ir public-sections-app-grants.sql
\ir public-changelog-grants.sql
\ir public-first-team-live-status-grants.sql
-- Private receipt data is never available through direct runtime reads.
REVOKE ALL ON TABLE club.app_private_read_receipts FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.ack_mobile_private_read(
  uuid,text,text,timestamptz,uuid,uuid,bigint) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_private_unread_summary(
  uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.ack_mobile_private_read(
  uuid,text,text,timestamptz,uuid,uuid,bigint) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_private_unread_summary(
  uuid,text,text,timestamptz) TO :"app_role";

REVOKE ALL ON FUNCTION club.read_mobile_notification_unread_summary(
  uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_notification_unread_summary(
  uuid,text,text,timestamptz) TO :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_notification_activity(
  uuid,text,text,timestamptz,text,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_notification_activity(
  uuid,text,text,timestamptz,text,integer) TO :"app_role";
-- Native Player of the Month ballot functions only. The runtime cannot
-- open/close periods, read raw voter history or edit the legacy cutover gate.
REVOKE ALL ON TABLE club.potm_periods,club.potm_ballots,club.potm_ballot_events
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.lock_potm_fan(uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.potm_open_snapshot(date)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_potm_ballot(uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.write_mobile_potm_ballot(uuid,text,text,timestamptz,text,integer,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_potm_ballot(uuid,text,text,timestamptz)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION club.write_mobile_potm_ballot(uuid,text,text,timestamptz,text,integer,text)
  TO :"app_role";
REVOKE ALL ON club.fan_score_predictions,club.fan_fixture_ballots FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.fan_prediction_board(uuid),club.fan_published_fixtures() FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.fan_match_engagement(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,text) TO :"app_role";
-- Public native POTM aggregates contain no voter rows and are closed-period only.
REVOKE ALL ON FUNCTION public_sections.read_native_potm(text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION public_sections.read_native_potm(text) TO :"app_role";
REVOKE ALL ON FUNCTION public_sections.potm_open_for_month(text),public_content.published_mvp_deadline(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public_sections.potm_open_for_month(text),public_content.published_mvp_deadline(text) TO :"app_role";
-- Match workspaces expose only guarded operations, never raw history tables.
REVOKE ALL ON TABLE club.match_workspaces,club.match_workspace_revisions FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.require_mobile_match_host(uuid,text,text,timestamptz,text),
  club.match_workspace_roster(text,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON club.training_session_clocks,club.training_session_watches FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.require_training_clock_plan(uuid,bigint,uuid,text,text,timestamptz,text),
  club.mobile_training_clock(uuid,bigint,uuid,text,text,timestamptz,text,text,integer),
  club.mobile_pair_training_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
  club.watch_training_clock(bytea,text,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.mobile_training_clock(uuid,bigint,uuid,text,text,timestamptz,text,text,integer),
  club.mobile_pair_training_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
  club.watch_training_clock(bytea,text,integer) TO :"app_role";
REVOKE ALL ON club.match_rotation_watches FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.mobile_pair_rotation_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
  club.watch_rotation_clock(bytea,text,integer,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.mobile_pair_rotation_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
  club.watch_rotation_clock(bytea,text,integer,integer) TO :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_match_workspace(uuid,text,text,timestamptz,text),
  club.write_mobile_match_workspace(uuid,text,text,timestamptz,text,text,integer,jsonb,jsonb,text,text)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_match_workspace(uuid,text,text,timestamptz,text),
  club.write_mobile_match_workspace(uuid,text,text,timestamptz,text,text,integer,jsonb,jsonb,text,text)
  TO :"app_role";
REVOKE ALL ON TABLE club.group_match_timing FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_match_timing(uuid,text,text,timestamptz,text),
  club.confirm_mobile_match_attendance(uuid,text,text,timestamptz,text,integer,jsonb) FROM PUBLIC, :"app_role";
REVOKE ALL ON TABLE club.match_rotation_clocks,club.match_rotation_events FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.build_match_rotation_periods(integer,integer,jsonb),club.lock_started_match_roster(),
  club.match_ranked_roster(text,text,text),club.match_legacy_rotation_order(jsonb,jsonb),
  club.match_attendance_rotation_order(jsonb,jsonb,jsonb) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.mobile_match_rotation_clock(uuid,text,text,timestamptz,text,text,integer,integer) TO :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_match_timing(uuid,text,text,timestamptz,text),
  club.confirm_mobile_match_attendance(uuid,text,text,timestamptz,text,integer,jsonb) TO :"app_role";
-- Polls: runtime calls checked functions only. Tables stay private.
GRANT USAGE ON SCHEMA engagement TO :"app_role";
REVOKE ALL ON TABLE engagement.polls,engagement.poll_options,engagement.poll_votes
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION engagement.read_public_polls(text),
  engagement.read_mobile_polls(uuid,text,text,timestamptz,text),
  engagement.vote_mobile_poll(uuid,text,text,timestamptz,text,uuid,uuid[])
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION engagement.read_public_polls(text),
  engagement.read_mobile_polls(uuid,text,text,timestamptz,text),
  engagement.vote_mobile_poll(uuid,text,text,timestamptz,text,uuid,uuid[])
  TO :"app_role";
REVOKE ALL ON TABLE club.matchday_windows,club.matchday_reports,club.matchday_ballots FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.matchday_member_players(uuid,text,text,timestamptz,text),club.require_member_matchday(uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON club.match_rotation_alert_devices FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.due_rotation_alert_step(club.match_rotation_clocks) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.mobile_rotation_alert(uuid,bigint,uuid,text,timestamptz,text,text,text,text),
  club.claim_rotation_alerts(integer),club.take_rotation_alert(text,uuid),club.finish_rotation_alert(text,uuid,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.open_mobile_matchday_window(uuid,text,text,timestamptz,text,timestamptz),club.read_mobile_matchday(uuid,text,text,timestamptz,text),club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer),club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer,integer,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.open_mobile_matchday_window(uuid,text,text,timestamptz,text,timestamptz),club.read_mobile_matchday(uuid,text,text,timestamptz,text),club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer),club.write_mobile_matchday(uuid,text,text,timestamptz,text,text,text,uuid,integer,integer,integer,integer,integer) TO :"app_role";
REVOKE ALL ON FUNCTION club.read_staff_matchday(uuid,text,text,timestamptz,text),club.review_staff_matchday_report(uuid,text,text,timestamptz,text,uuid,text,text),club.check_matchday_approved_statistics() FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_staff_matchday(uuid,text,text,timestamptz,text),club.review_staff_matchday_report(uuid,text,text,timestamptz,text,uuid,text,text) TO :"app_role";
REVOKE ALL ON FUNCTION club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer) TO :"app_role";
REVOKE ALL ON TABLE club.player_achievement_seen FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.decorate_player_achievement_celebrations(uuid,text,integer,jsonb),club.ack_mobile_achievement_celebrations(uuid,text,text,timestamptz,text[]) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.ack_mobile_achievement_celebrations(uuid,text,text,timestamptz,text[]) TO :"app_role";
-- Minimal Academy age routing; no DOB, source tables or authority helper grants.
REVOKE ALL ON FUNCTION hub.mobile_training_academy_age_pathway(uuid,bigint,uuid,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_age_pathway(uuid,bigint,uuid,text,timestamptz)
  TO :"app_role";

-- Training Hub session integration: only the consumed OTP wrapper and
-- exact selected-session operations are callable by the trusted API role.
-- The internal learner resolvers and session table remain inaccessible.
REVOKE ALL ON FUNCTION hub.training_record_lesson_ready(),hub.training_project_lesson_ready(jsonb),
  hub.training_quiz_notice_gate(),
  hub.training_queue_quiz_notice(),
  hub.prepare_training_quiz_notices(text,integer),
  hub.process_due_training_academy_quiz_notices(integer),
  hub.process_due_training_fan_quiz_notices(integer) FROM PUBLIC, :"app_role";
-- PlayerX exchanges use a digest lookup with no direct access to either table.
REVOKE ALL ON TABLE identity.playerx_handoffs,identity.playerx_sessions,hub.playerx_payment_settings,
  hub.playerx_offers, hub.playerx_offer_events, hub.playerx_requests, hub.playerx_notices,
  hub.playerx_members, hub.playerx_access_events, hub.playerx_agents, hub.playerx_agent_events,
  hub.playerx_reading_topics, hub.playerx_reading_events, hub.playerx_reading_progress, hub.playerx_reading_weeks, hub.playerx_studio, hub.playerx_studio_events, hub.playerx_studio_codes FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.playerx_own_player(uuid,text),hub.admin_playerx_payments(text,integer,boolean),
  hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean),
  identity.approve_playerx_handoff(uuid,bigint,uuid,text,timestamptz,text,text,bytea,bytea,text),
  identity.redeem_playerx_handoff(text,text,bytea,bytea,text,bytea),
  identity.register_playerx_fan(uuid,uuid,text,timestamptz,text,bytea),
  identity.resolve_playerx_session(text,bytea),identity.revoke_playerx_session(text,bytea),
  hub.approved_playerx_reading(text,text),
  hub.playerx_school_monday(),
  hub.playerx_studio_worker(uuid,integer,jsonb,text,text),
  hub.playerx_studio_valid(text,jsonb),
  hub.playerx_studio_signature(jsonb),
  hub.playerx_studio_questions(jsonb),
  hub.playerx_studio_fresh(hub.playerx_studio),
  hub.playerx_week_staff(text,uuid[]),
  hub.playerx_problem(jsonb),
  hub.playerx_normalize(text),
  hub.playerx_distinct_quiz(),
  hub.playerx_distinct_lesson(),
  hub.admin_playerx_studio(text,text,jsonb),
  hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb),
  hub.playerx_current_offer(),
  hub.playerx_reader(text,bytea,boolean),
  hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean),
  hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text),
  hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint),
  identity.playerx_school_code(text,bytea),hub.playerx_checkout_enabled() FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  identity.approve_playerx_handoff(uuid,bigint,uuid,text,timestamptz,text,text,bytea,bytea,text),
  identity.redeem_playerx_handoff(text,text,bytea,bytea,text,bytea),
  identity.register_playerx_fan(uuid,uuid,text,timestamptz,text,bytea),
  identity.resolve_playerx_session(text,bytea),identity.revoke_playerx_session(text,bytea),
  hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean),
  hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text),
  hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint),
  identity.playerx_school_code(text,bytea),hub.playerx_checkout_enabled() TO :"app_role";
REVOKE ALL ON TABLE identity.training_mobile_sessions,hub.training_learners,hub.training_enrollments,
  hub.training_age_policies,hub.training_age_policy_bands,hub.training_fan_age_reviews,hub.training_fan_review_events,
  hub.training_legacy_reviews,hub.training_legacy_links,hub.training_review_release,hub.training_age_policy_events,hub.training_lesson_band_events,hub.training_unit_versions,hub.training_learner_units,hub.training_unit_lesson_completions,hub.training_unit_assessments,hub.training_delivery_release,hub.training_lesson_ready_notices,hub.training_quiz_notice_queue,hub.training_quiz_reminder_preferences,hub.training_quiz_reminders,hub.training_fan_auto_release,hub.training_passing_scenario_versions,hub.training_passing_scenario_decisions,hub.training_passing_unit_mappings,hub.training_passing_runs,hub.training_passing_results FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION identity.register_training_mobile_session(uuid,uuid,text,text,timestamptz),
  hub.resolve_training_learner_candidate(uuid,text,text,timestamptz,text),
  hub.resolve_training_session_candidate(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.resolve_training_academy_scopes(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.resolve_training_academy_classification(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.inspect_training_academy_legacy(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.start_training_academy_enrollment(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.resolve_training_fan_classification(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.start_training_fan_enrollment(uuid,bigint,uuid,text,text,timestamptz,text),
  hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean),
  hub.training_legacy_snapshot(uuid,text),
  hub.admin_review_training_legacy(text,uuid,text,text,text,uuid,boolean),
  hub.reconcile_training_legacy(uuid,bigint,uuid,text,text,timestamptz),
  hub.admin_manage_training_educational_release(text,text,integer,boolean,boolean,uuid,boolean),
  hub.admin_training_review(text,text,uuid,text,integer,text,text,uuid,text,text,boolean),
  hub.admin_select_training_learner(text,text,text,text),
  hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean),
  hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean),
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
  hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text),
  hub.mobile_training_passing_game(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,uuid),
  hub.training_quiz_fingerprint(uuid),
  hub.current_training_unit_version(integer,text,text,text,integer),
  hub.admin_review_training_unit(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean),
  hub.training_unit_clock(timestamptz,timestamptz,timestamptz,timestamptz),
  hub.training_learner_unit(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid),
  hub.training_unit_assessment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,jsonb),
  hub.advance_training_unit(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid),
  hub.admin_training_curriculum(text,text,integer,text,text,text,integer,integer,uuid,integer,uuid,text,text,integer,text,boolean)
  FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_training_enrollment(uuid,bigint,uuid,text,text,timestamptz),
  hub.start_training_enrollment(uuid,bigint,uuid,text,text,timestamptz),
  hub.read_training_workspace(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean),
  hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb),
  hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean),
  hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.read_training_enrollment(uuid,bigint,uuid,text,text,timestamptz),
  hub.start_training_enrollment(uuid,bigint,uuid,text,text,timestamptz),
  hub.read_training_workspace(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_delivery(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_quiz_notice(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb),
  hub.mobile_training_delivery_with_reminders(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,uuid,jsonb,boolean),
  hub.mobile_training_assessment_feedback(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid,jsonb),
  hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean),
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
  hub.mobile_training_educational_share(uuid,bigint,uuid,text,text,timestamptz,text,text) TO :"app_role";
REVOKE ALL ON FUNCTION identity.register_training_otp_session(uuid,bytea,uuid,uuid,text,text,timestamptz),
  identity.assert_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz),
  identity.rotate_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz,uuid,text),
  identity.revoke_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION identity.register_training_otp_session(uuid,bytea,uuid,uuid,text,text,timestamptz),
  identity.assert_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz),
  identity.rotate_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz,uuid,text),
  identity.revoke_training_mobile_session(uuid,bigint,uuid,text,text,timestamptz)
  TO :"app_role";
REVOKE ALL ON FUNCTION hub.training_fan_auto_release_gate(),hub.training_auto_fan_authority(uuid,integer,text),hub.process_due_training_fan_auto_release(integer) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.training_academy_auto_release_gate(), hub.training_auto_academy_authority(text,integer,text,text), hub.training_academy_auto_legacy_clear(uuid,uuid), hub.process_due_training_academy_auto_release(integer) FROM PUBLIC, :"app_role";
REVOKE ALL ON hub.training_academy_auto_release FROM PUBLIC, :"app_role";
-- The exact session-bound command is the only checkpoint capability.
REVOKE ALL ON TABLE hub.training_academy_lesson_starts FROM PUBLIC, :"app_role";
REVOKE ALL (assignment_id,unit_version_id,started_at)
  ON TABLE hub.training_academy_lesson_starts FROM PUBLIC, :"app_role";
REVOKE ALL (academy_lesson_start_enabled)
  ON TABLE hub.training_delivery_release FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.start_training_academy_lesson(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid),
  hub.mobile_training_academy_lesson_start(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid) FROM PUBLIC, :"app_role";
REVOKE ALL (academy_exact_reminders_enabled) ON TABLE hub.training_delivery_release FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION
  hub.mobile_training_academy_lesson_reminders_exact(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,boolean),
  hub.mobile_training_academy_reminder_preference(uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION
  hub.mobile_training_academy_lesson_reminders_exact(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,boolean),
  hub.mobile_training_academy_reminder_preference(uuid,bigint,uuid,text,text,timestamptz,text) TO :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_lesson_start(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)
  TO :"app_role";
REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_state(uuid,bigint,uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_lesson_state(uuid,bigint,uuid,text,text,timestamptz)
  TO :"app_role";
REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_continue_read(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_lesson_continue_read(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)
  TO :"app_role";
REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_continue_read_v2(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_lesson_continue_read_v2(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)
  TO :"app_role";
REVOKE ALL ON FUNCTION hub.mobile_training_academy_lesson_continue_state(uuid,bigint,uuid,text,text,timestamptz)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_lesson_continue_state(uuid,bigint,uuid,text,text,timestamptz)
  TO :"app_role";
REVOKE ALL ON TABLE hub.training_academy_lesson_finish_receipts FROM PUBLIC, :"app_role";
REVOKE ALL (assignment_id,unit_version_id,completed_at)
  ON TABLE hub.training_academy_lesson_finish_receipts FROM PUBLIC, :"app_role";
REVOKE ALL (academy_lesson_continuation_finish_enabled)
  ON TABLE hub.training_delivery_release FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_training_academy_lesson_continuation_private(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid),
  hub.finish_training_academy_lesson_continuation(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid),
  hub.training_academy_dob_key(text),hub.lock_training_academy_dob_read(text),hub.lock_training_academy_dob_insert(),
  hub.mobile_training_academy_lesson_continue_finish(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)
  FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_lesson_continue_finish(uuid,bigint,uuid,text,text,timestamptz,uuid,uuid)
  TO :"app_role";
REVOKE ALL ON TABLE hub.training_academy_adult_learner_release,hub.training_academy_adult_publication_events,
  hub.training_academy_adult_lesson_approvals,hub.training_academy_adult_lesson_revisions FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.assert_training_academy_adult(uuid,bigint,uuid,text,text,timestamptz),
  hub.mobile_training_academy_adult_pathway(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION hub.mobile_training_academy_adult_pathway(uuid,bigint,uuid,text,text,timestamptz) TO :"app_role";
REVOKE ALL ON hub.training_material_push_quiet_hours FROM PUBLIC, :"app_role";
REVOKE ALL ON club.fan_community_profiles FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.fan_community_adult(uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.fan_community_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,text,text,text,text,bytea),
  club.read_fan_owner_cover(uuid,bigint,uuid,text,text,timestamptz) TO :"app_role";
REVOKE ALL ON club.fan_community_posts,club.fan_community_post_images FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.fan_owner_post_view(club.fan_community_posts) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.fan_owner_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,integer,bytea),
  club.fan_owner_post_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer) TO :"app_role";
REVOKE ALL ON club.fan_network_members,club.fan_network_follows,club.fan_network_exclusions,club.fan_network_search_rates,club.fan_network_messages,club.fan_network_policy FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.fan_network_review(text,text,text,uuid,integer,boolean,integer),
  club.fan_message_policy(text,integer,boolean),
  club.fan_network_active(uuid),
  club.fan_network_age(uuid),
  club.fan_network_hidden(uuid,uuid),
  club.fan_network_owner_view(uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.fan_network_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,boolean,boolean,boolean),
  club.fan_network_page(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,integer),
  club.fan_network_relation(uuid,bigint,uuid,text,text,timestamptz,text,uuid),
  club.fan_network_mail(uuid,bigint,uuid,text,text,timestamptz,uuid,bigint,uuid,text) TO :"app_role";
REVOKE ALL ON club.official_fan_reels,club.official_reel_likes,club.official_reel_comments FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.visible_reel_comments(uuid,uuid),club.reel_comment_payload(club.official_reel_comments,uuid),
  club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.fan_reel_action(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer) TO :"app_role";
-- One exact sporting consent facade; no direct access to evidence or gate.
REVOKE ALL ON TABLE club.academy_sporting_control_release,club.academy_sporting_publication_consents,club.academy_sporting_publication_reviews FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid),club.academy_sporting_guardian_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid) FROM PUBLIC, :"app_role";
GRANT EXECUTE ON FUNCTION club.mobile_academy_sporting_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,integer,uuid) TO :"app_role";
-- Staff review is not a Mobile runtime operation.
REVOKE ALL ON FUNCTION club.webadmin_academy_sporting_publication(text,text,text,integer,uuid,uuid),club.admin_academy_sporting_publication(text,text,text,integer,uuid,uuid) FROM PUBLIC, :"app_role";
-- School calendar decisions are not Mobile runtime operations.
REVOKE ALL ON TABLE hub.training_school_calendar,hub.training_school_calendar_events FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid),hub.training_school_release_permitted(text),hub.enforce_training_school_calendar() FROM PUBLIC, :"app_role";
-- School cadence configuration and assignment clocks are private.
REVOKE ALL ON TABLE hub.training_school_cadence,hub.training_school_cadence_events FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid),hub.training_school_assignment_clock(uuid,timestamptz,timestamptz,timestamptz),hub.pin_training_school_cadence() FROM PUBLIC, :"app_role";
-- Assessment configuration and pins remain private to the exact admin facade.
REVOKE ALL ON TABLE hub.training_school_assessment,hub.training_school_assessment_events FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid),hub.training_school_assessment_at(uuid),hub.pin_training_school_assessment() FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_settings_history(text,text,text,integer) FROM PUBLIC, :"app_role";
-- Group scheduling decisions and membership release checks stay private.
REVOKE ALL ON TABLE hub.training_school_group_calendar,hub.training_school_group_calendar_events FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid),hub.training_school_group_release_permitted(uuid,boolean) FROM PUBLIC, :"app_role";
REVOKE ALL ON TABLE hub.training_school_player_calendar,hub.training_school_player_calendar_events FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid),hub.training_school_player_release_permitted(uuid,boolean) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_group_calendar_history(text,text,integer) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.admin_training_school_player_calendar_history(text,text,integer) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_admin_player_training_unit_timing(text,text,text) FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION hub.read_admin_player_training_unit_history(text,text,text,integer,integer) FROM PUBLIC, :"app_role";
-- Academy registration fee publication is independent of billing and intake.
REVOKE ALL ON TABLE academy_pricing.current_revision,academy_pricing.cards FROM PUBLIC, :"app_role";
REVOKE ALL ON FUNCTION academy_pricing.admin_card(text,boolean,uuid,text,text,integer[],integer,integer,integer,boolean) FROM PUBLIC, :"app_role";
GRANT USAGE ON SCHEMA academy_pricing TO :"app_role";
GRANT EXECUTE ON FUNCTION academy_pricing.current_card() TO :"app_role";
COMMIT;
