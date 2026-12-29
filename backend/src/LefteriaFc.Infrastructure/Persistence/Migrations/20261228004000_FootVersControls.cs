using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>One dedicated web role, audited feature controls and club-scoped fan moderation.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228004000_FootVersControls")]
public sealed class FootVersControls : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Staff);
        migrationBuilder.Sql(Authority);
        migrationBuilder.Sql(Controls);
        migrationBuilder.Sql(Moderation);
    }

    // Extend only the delegated role allowlists. Preserve existing super-admin
    // authentication, reauthentication, row locks, assignments and audit rules.
    private const string Staff = """
      ALTER TABLE identity.admin_accounts DROP CONSTRAINT ck_admin_account_role;
      ALTER TABLE identity.admin_accounts ADD CONSTRAINT ck_admin_account_role
        CHECK (role IN ('super_admin','manager','editor','marketing','coach','matchday_editor','accountant','cashier','footvers_manager'));

      DO $staff$
      DECLARE signature regprocedure; def text; anchor text;
      BEGIN
        FOREACH signature IN ARRAY ARRAY[
          'identity.create_managed_admin(text,uuid,text,text,text,text,text[])'::regprocedure,
          'identity.set_managed_admin_status(text,uuid,text,boolean,boolean)'::regprocedure,
          'identity.reset_managed_admin_password(text,text,uuid,text,boolean,text)'::regprocedure]
        LOOP
          def:=pg_get_functiondef(signature);
          anchor:=$a$('manager','editor','marketing','coach','matchday_editor','accountant','cashier')$a$;
          IF strpos(def,anchor)=0 THEN RAISE EXCEPTION 'footvers_staff_boundary_changed'; END IF;
          def:=replace(def,anchor,$b$('manager','editor','marketing','coach','matchday_editor','accountant','cashier','footvers_manager')$b$);
          IF signature='identity.create_managed_admin(text,uuid,text,text,text,text,text[])'::regprocedure THEN
            anchor:=$a$OR (_role='cashier' AND cardinality(_owners)<>1)$a$;
            IF strpos(def,anchor)=0 THEN RAISE EXCEPTION 'footvers_staff_owner_boundary_changed'; END IF;
            def:=replace(def,anchor,anchor||$b$ OR (_role='footvers_manager' AND _owners IS DISTINCT FROM ARRAY['lefteria_fc']::text[])$b$);
          END IF;
          EXECUTE def;
        END LOOP;
        def:=pg_get_functiondef('identity.change_managed_admin_role(text,uuid,text,boolean,text)'::regprocedure);
        anchor:=$a$('manager','coach','editor','marketing','matchday_editor','accountant')$a$;
        IF strpos(def,anchor)=0 THEN RAISE EXCEPTION 'footvers_staff_assignment_changed'; END IF;
        def:=replace(def,anchor,$b$('manager','coach','editor','marketing','matchday_editor','accountant','footvers_manager')$b$);
        anchor:='UPDATE identity.admin_accounts SET role=_next_role WHERE id=_subject;';
        IF strpos(def,anchor)=0 THEN RAISE EXCEPTION 'footvers_staff_assignment_boundary_changed'; END IF;
        def:=replace(def,anchor,$b$
          IF _next_role='footvers_manager' AND (v_owner_count<>1
            OR NOT EXISTS(SELECT 1 FROM identity.admin_organization_grants
              WHERE admin_account_id=_subject AND organization_id='lefteria_fc')
            OR EXISTS(SELECT 1 FROM identity.mobile_identities WHERE management_admin_id=_subject))
          THEN RAISE EXCEPTION 'footvers_staff_assignment_invalid' USING ERRCODE='23514'; END IF;
        $b$||anchor);
        EXECUTE def;
      END $staff$;
      """;

    private const string Authority = """
      CREATE FUNCTION club.footvers_moderator_session(_digest text,_club text) RETURNS uuid
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $guard$
      DECLARE sid uuid;
      BEGIN
        IF _club IS DISTINCT FROM 'lefteria_fc' OR _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
        THEN RAISE EXCEPTION 'footvers_access_denied' USING ERRCODE='42501'; END IF;
        BEGIN
          PERFORM identity.lock_admin_club_authority(_digest,_club);
        EXCEPTION WHEN raise_exception THEN
          RAISE EXCEPTION 'footvers_access_denied' USING ERRCODE='42501';
        END;
        SELECT s.id INTO sid FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_club
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
            AND a.is_active AND a.role IN ('super_admin','footvers_manager') AND NOT a.invite_pending
            AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL;
        IF sid IS NULL THEN RAISE EXCEPTION 'footvers_access_denied' USING ERRCODE='42501'; END IF;
        RETURN sid;
      END $guard$;

      CREATE FUNCTION club.footvers_operator(_digest text,_club text) RETURNS uuid
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $operator$
      DECLARE actor uuid; sid uuid;
      BEGIN
        sid:=club.footvers_moderator_session(_digest,_club);
        SELECT admin_account_id INTO STRICT actor FROM identity.admin_sessions WHERE id=sid;
        RETURN actor;
      END $operator$;

      REVOKE ALL ON FUNCTION club.footvers_moderator_session(text,text),
        club.footvers_operator(text,text) FROM PUBLIC;
      """;

    private const string Controls = """
      CREATE TABLE club.footvers_controls(
        club_id text PRIMARY KEY CHECK(club_id='lefteria_fc'),
        revision integer NOT NULL CHECK(revision>0),
        settings jsonb NOT NULL CHECK(jsonb_typeof(settings)='object')
      );
      CREATE TABLE club.footvers_control_history(
        club_id text NOT NULL REFERENCES club.footvers_controls(club_id),
        revision integer NOT NULL CHECK(revision>0),
        settings jsonb NOT NULL CHECK(jsonb_typeof(settings)='object'),
        changed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        changed_by uuid,
        PRIMARY KEY(club_id,revision),
        CHECK (revision=1 OR changed_by IS NOT NULL)
      );
      ALTER TABLE club.footvers_controls ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_control_history ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE club.footvers_controls,club.footvers_control_history FROM PUBLIC;
      -- Existing independent message and ad policies continue to apply. New
      -- paid, proximity and notification surfaces require a separate opt-in.
      INSERT INTO club.footvers_controls VALUES('lefteria_fc',1,
        '{"registration":true,"posts":true,"stories":true,"messages":true,"paid_listings":false,"ads":true,"meetups":false,"presence":false,"alerts":false}');
      INSERT INTO club.footvers_control_history(club_id,revision,settings)
        SELECT club_id,revision,settings FROM club.footvers_controls;

      CREATE FUNCTION club.footvers_public_settings(_club text) RETURNS jsonb
      LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        SELECT settings||jsonb_build_object('revision',revision) FROM club.footvers_controls
          WHERE club_id=_club FOR SHARE;
      $read$;

      CREATE FUNCTION club.footvers_enabled(_club text,_feature text) RETURNS boolean
      LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $flag$
        SELECT coalesce((club.footvers_public_settings(_club)->_feature)='true'::jsonb,false);
      $flag$;

      CREATE FUNCTION club.footvers_require_feature(_sid uuid,_generation bigint,_actor uuid,_phone text,
        _role text,_expires timestamptz,_feature text,_post uuid,_number bigint) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $check$
      DECLARE gate text:=_feature;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'footvers_access_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
        IF _feature='media' THEN
          -- A paused story cannot still be loaded with a previously saved URL.
          -- Ordinary posts and the author's own media retain existing read policy.
          IF NOT EXISTS(SELECT 1 FROM club.fan_community_posts p WHERE p.id=_post
            AND p.author_id<>_actor AND p.is_story AND club.fan_social_story_live(_actor,p))
          THEN RETURN true; END IF;
          gate:='stories';
        ELSIF _feature='source' THEN
          IF EXISTS (SELECT 1 FROM club.fan_network_messages m
            JOIN club.fan_social_message_sources r ON r.message_no=m.sequence
            WHERE m.sequence=_number AND _actor IN (m.sender,m.recipient) AND r.kind='story')
            AND NOT club.footvers_enabled('lefteria_fc','stories')
          THEN RAISE EXCEPTION 'footvers_feature_closed' USING ERRCODE='42501'; END IF;
          gate:='messages';
        ELSIF _feature='content' THEN
          gate:=CASE WHEN EXISTS(SELECT 1 FROM club.fan_community_posts
            WHERE id=_post AND author_id=_actor AND is_story) THEN 'stories' ELSE 'posts' END;
        ELSIF _feature IN ('story_reply','share') THEN
          IF NOT club.footvers_enabled('lefteria_fc','messages')
          THEN RAISE EXCEPTION 'footvers_feature_closed' USING ERRCODE='42501'; END IF;
          gate:=CASE WHEN _feature='story_reply' THEN 'stories' ELSE 'posts' END;
        END IF;
        IF NOT club.footvers_enabled('lefteria_fc',gate)
        THEN RAISE EXCEPTION 'footvers_feature_closed' USING ERRCODE='42501'; END IF;
        RETURN true;
      END $check$;

      CREATE FUNCTION club.footvers_manage_settings(_digest text,_club text,_update jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $settings$
      DECLARE sid uuid; actor uuid; current_row club.footvers_controls%ROWTYPE;
        fields text[]:=ARRAY['registration','posts','stories','messages','paid_listings','ads','meetups','presence','alerts','revision'];
      BEGIN
        sid:=club.footvers_moderator_session(_digest,_club);
        IF _update IS NULL THEN RETURN club.footvers_public_settings(_club); END IF;
        IF jsonb_typeof(_update)<>'object' OR NOT (_update ?& fields) OR (_update-fields)<>'{}'::jsonb
          OR jsonb_typeof(_update->'revision')<>'number' OR (_update->>'revision') !~ '^[1-9][0-9]{0,9}$'
          OR EXISTS(SELECT 1 FROM jsonb_each(_update-'revision') j WHERE jsonb_typeof(j.value)<>'boolean')
        THEN RAISE EXCEPTION 'footvers_invalid_settings' USING ERRCODE='23514'; END IF;
        UPDATE club.footvers_controls SET revision=revision+1,settings=_update-'revision'
          WHERE club_id=_club AND revision=(_update->>'revision')::integer RETURNING * INTO current_row;
        IF NOT FOUND THEN RAISE EXCEPTION 'footvers_revision_stale' USING ERRCODE='40001'; END IF;
        SELECT admin_account_id INTO STRICT actor FROM identity.admin_sessions WHERE id=sid;
        INSERT INTO club.footvers_control_history(club_id,revision,settings,changed_by)
          VALUES(_club,current_row.revision,current_row.settings,actor);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
          organization_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,sid,_club,'admin.footvers.settings',
            'succeeded','revision_'||current_row.revision::text);
        RETURN current_row.settings||jsonb_build_object('revision',current_row.revision);
      END $settings$;
      REVOKE ALL ON FUNCTION club.footvers_public_settings(text),club.footvers_enabled(text,text),
        club.footvers_require_feature(uuid,bigint,uuid,text,text,timestamptz,text,uuid,bigint),club.footvers_manage_settings(text,text,jsonb) FROM PUBLIC;
      """;

    // Update only the five fan routines. Publishing, ad billing and all other
    // marketing operations retain their original super-admin-only authority.
    private const string Moderation = """
      DO $fan$
      DECLARE signature regprocedure; def text;
        anchor text:=$a$marketing.require_social_settings(_digest,'lefteria_fc')$a$;
      BEGIN
        FOREACH signature IN ARRAY ARRAY[
          'club.fan_social_moderate(text,text,uuid,integer,uuid,boolean,text,integer)'::regprocedure,
          'club.fan_social_moderator_media(text,uuid,integer,uuid,text)'::regprocedure,
          'club.fan_network_review(text,text,text,uuid,integer,boolean,integer)'::regprocedure,
          'club.fan_message_policy(text,integer,boolean)'::regprocedure,
          'club.fan_content_policy(text,text,integer,text[],text[])'::regprocedure]
        LOOP
          def:=pg_get_functiondef(signature);
          IF strpos(def,anchor)=0 THEN RAISE EXCEPTION 'footvers_fan_moderation_guard_changed'; END IF;
          EXECUTE replace(def,anchor,$b$club.footvers_moderator_session(_digest,'lefteria_fc')$b$);
        END LOOP;
      END $fan$;
      """;

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $retain$ BEGIN RAISE EXCEPTION 'footvers_staff_and_history_require_forward_recovery'; END $retain$;
      """);
}
