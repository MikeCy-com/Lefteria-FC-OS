using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate online school authority. No expansion of club, news,
/// finance, roster or safeguarding permissions, and no existing role changes.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228170000_PlayerXManager")]
public sealed class PlayerXManager : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Accounts);
        migrationBuilder.Sql(Authority);
        migrationBuilder.Sql(Content);
        migrationBuilder.Sql(Timing);
    }

    // Retain already-installed role constraints (including other dedicated
    // products) and the existing audited administrator assignment procedures.
    private const string Accounts = """
        DO $accounts$
        DECLARE definition text; signature regprocedure; anchor text; hits integer;
        BEGIN
          SELECT pg_get_expr(conbin,conrelid) INTO STRICT definition FROM pg_constraint
            WHERE conrelid='identity.admin_accounts'::regclass
              AND conname='ck_admin_account_role' AND contype='c';
          IF strpos(definition,'school_manager')<>0 THEN RAISE EXCEPTION 'playerx_role_already_defined'; END IF;
          ALTER TABLE identity.admin_accounts DROP CONSTRAINT ck_admin_account_role;
          EXECUTE format('ALTER TABLE identity.admin_accounts ADD CONSTRAINT ck_admin_account_role
            CHECK ((%s) OR role=%L)',definition,'school_manager');

          FOREACH signature IN ARRAY ARRAY[
            'identity.create_managed_admin(text,uuid,text,text,text,text,text[])'::regprocedure,
            'identity.set_managed_admin_status(text,uuid,text,boolean,boolean)'::regprocedure,
            'identity.reset_managed_admin_password(text,text,uuid,text,boolean,text)'::regprocedure,
            'identity.change_managed_admin_role(text,uuid,text,boolean,text)'::regprocedure]
          LOOP
            definition := pg_get_functiondef(signature);
            IF signature='identity.change_managed_admin_role(text,uuid,text,boolean,text)'::regprocedure THEN
              anchor := $a$NOT IN ('manager','coach','editor','marketing','matchday_editor','accountant'$a$;
              hits := 3;
              -- Existing city, staff, team and register assignments also
              -- remain blockers. Never carry a mobile management link over.
              IF strpos(definition,'UPDATE identity.admin_accounts SET role=_next_role WHERE id=_subject;')=0
                THEN RAISE EXCEPTION 'playerx_role_assignment_anchor_changed'; END IF;
              definition:=replace(definition,'UPDATE identity.admin_accounts SET role=_next_role WHERE id=_subject;',
                $b$IF _next_role='school_manager' AND EXISTS(
                     SELECT 1 FROM identity.mobile_identities WHERE management_admin_id=_subject)
                   THEN RAISE EXCEPTION 'playerx_mobile_management_link' USING ERRCODE='23514'; END IF;
                   UPDATE identity.admin_accounts SET role=_next_role WHERE id=_subject;$b$);
            ELSE
              anchor := $a$NOT IN ('manager','editor','marketing','coach','matchday_editor','accountant','cashier'$a$;
              hits := CASE WHEN signature='identity.create_managed_admin(text,uuid,text,text,text,text,text[])'::regprocedure
                THEN 1 ELSE 2 END;
            END IF;
            IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>hits
              THEN RAISE EXCEPTION 'playerx_delegated_role_anchor_changed: %',signature; END IF;
            EXECUTE replace(definition,anchor,anchor||$b$,'school_manager'$b$);
          END LOOP;
        END $accounts$;
        """;

    private const string Authority = """
        -- Private to the exact school functions below. club.authorize_admin_football
        -- and the shared learning-position authority deliberately remain unchanged.
        CREATE FUNCTION hub.authorize_playerx_staff(_digest text,_owner text)
          RETURNS TABLE(actor_id uuid,account_role text)
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $staff$
        BEGIN
          IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _digest IS NULL OR _digest !~ '^[a-f0-9]{64}$'
            THEN RAISE EXCEPTION 'playerx_staff_denied' USING ERRCODE='42501'; END IF;
          BEGIN
            PERFORM identity.lock_admin_club_authority(_digest,_owner);
          EXCEPTION WHEN raise_exception THEN
            RAISE EXCEPTION 'playerx_staff_denied' USING ERRCODE='42501';
          END;
          RETURN QUERY
            SELECT a.id,a.role::text FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL
              AND a.role IN ('school_manager','super_admin','manager');
          IF NOT FOUND THEN RAISE EXCEPTION 'playerx_staff_denied' USING ERRCODE='42501'; END IF;
        END $staff$;
        REVOKE ALL ON FUNCTION hub.authorize_playerx_staff(text,text) FROM PUBLIC;

        CREATE FUNCTION hub.assert_playerx_editor(_digest text,_owner text) RETURNS uuid
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $editor$
        DECLARE actor uuid;
        BEGIN
          SELECT actor_id INTO actor FROM hub.authorize_playerx_staff(_digest,_owner)
            WHERE account_role IN ('super_admin','school_manager');
          IF actor IS NULL THEN RAISE EXCEPTION 'playerx_editor_denied' USING ERRCODE='42501'; END IF;
          RETURN actor;
        END $editor$;
        REVOKE ALL ON FUNCTION hub.assert_playerx_editor(text,text) FROM PUBLIC;

        CREATE FUNCTION hub.read_playerx_progress(_digest text,_owner text)
          RETURNS TABLE(learners bigint,assigned_units bigint,completed_lessons bigint,assessments bigint)
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $progress$
        BEGIN
          IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
            THEN RAISE EXCEPTION 'playerx_progress_denied' USING ERRCODE='42501'; END IF;
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          -- Only cumulative counters. No learner selectors, names, dates, scores
          -- or choices, even for an administrator with two organization grants.
          RETURN QUERY
            SELECT count(DISTINCT e.learner_id),count(u.id),count(c.assignment_id),count(a.assignment_id)
            FROM hub.training_learners l
            JOIN hub.training_enrollments e ON e.learner_id=l.id
            LEFT JOIN hub.training_learner_units u ON u.learner_id=e.learner_id
            LEFT JOIN hub.training_unit_lesson_completions c ON c.assignment_id=u.id
            LEFT JOIN hub.training_unit_assessments a ON a.assignment_id=u.id
            WHERE l.organization_id=_owner;
        END $progress$;
        REVOKE ALL ON FUNCTION hub.read_playerx_progress(text,text) FROM PUBLIC;
        """;

    // Update only the role lists of these named SECURITY DEFINER routines.
    // Keep every session/owner filter, review, version, audit and two-person rule.
    private const string Content = """
        DO $content$
        DECLARE definition text; signature regprocedure; anchor text; hits integer;
        BEGIN
          FOREACH signature IN ARRAY ARRAY[
            'hub.read_admin_editorial(text,text)'::regprocedure,
            'hub.create_admin_draft(text,text,uuid,uuid,text,text,text,boolean,boolean,smallint,smallint)'::regprocedure,
            'hub.submit_admin_draft_review(text,text,uuid,bigint)'::regprocedure,
            'hub.read_admin_editorial_detail(text,text,uuid)'::regprocedure,
            'hub.request_admin_ai_education(text,text,uuid,text,smallint,smallint,text,text)'::regprocedure,
            'hub.reject_admin_hub_image(text,text,uuid,bigint,uuid)'::regprocedure,
            'hub.read_admin_quarantined_image(text,text,uuid,uuid)'::regprocedure,
            'hub.quarantine_admin_image(text,text,uuid,bigint,uuid,text,bytea)'::regprocedure,
            'hub.return_rejected_admin_draft(text,text,uuid,bigint)'::regprocedure,
            'hub.revise_admin_draft(text,text,uuid,bigint,text,text)'::regprocedure,
            'hub.publish_admin_hub_content(text,text,uuid,bigint)'::regprocedure,
            'hub.approve_admin_hub_content(text,text,uuid,bigint)'::regprocedure,
            'hub.approve_admin_hub_visual(text,text,uuid,bigint)'::regprocedure,
            'hub.review_admin_text(text,text,uuid,bigint,text)'::regprocedure,
            'hub.authorize_admin_player_quiz(text,text,boolean)'::regprocedure]
          LOOP
            definition:=pg_get_functiondef(signature);
            anchor:=$a$v_role NOT IN ('manager','super_admin'$a$;
            hits:=CASE WHEN signature='hub.authorize_admin_player_quiz(text,text,boolean)'::regprocedure
              THEN 2 ELSE 1 END;
            IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>hits
              OR strpos(definition,'g.organization_id=_owner')=0
              THEN RAISE EXCEPTION 'playerx_editorial_anchor_changed: %',signature; END IF;
            EXECUTE replace(definition,anchor,anchor||$b$,'school_manager'$b$);
          END LOOP;

          FOREACH signature IN ARRAY ARRAY[
            'hub.read_admin_classroom_curriculum(text,text,integer,integer)'::regprocedure,
            'hub.set_admin_classroom_lesson_subject(text,text,uuid,uuid,bigint,text,text)'::regprocedure]
          LOOP
            definition:=pg_get_functiondef(signature);
            anchor:='hub.assert_admin_learning_position_authority(_digest,_owner)';
            IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
              THEN RAISE EXCEPTION 'playerx_curriculum_anchor_changed: %',signature; END IF;
            EXECUTE replace(definition,anchor,'hub.assert_playerx_editor(_digest,_owner)');
          END LOOP;
        END $content$;
        """;

    private const string Timing = """
        DO $timing$
        DECLARE definition text; signature regprocedure; anchor text;
        BEGIN
          FOREACH signature IN ARRAY ARRAY[
            'hub.admin_training_school_calendar(text,text,text,integer,text,timestamptz,text,uuid)'::regprocedure,
            'hub.admin_training_school_cadence(text,text,text,integer,integer,integer,text,uuid)'::regprocedure,
            'hub.admin_training_school_assessment(text,text,text,integer,integer,text,uuid)'::regprocedure,
            'hub.admin_training_school_settings_history(text,text,text,integer)'::regprocedure]
          LOOP
            definition:=pg_get_functiondef(signature);
            anchor:=$a$club.authorize_admin_football(_digest,'lefteria_fc_academy')$a$;
            IF (length(definition)-length(replace(definition,anchor,'')))/length(anchor)<>1
              OR strpos(definition,$a$v_role NOT IN ('super_admin','manager')$a$)=0
              OR strpos(definition,$a$v_role='super_admin'$a$)=0
              THEN RAISE EXCEPTION 'playerx_school_timing_anchor_changed: %',signature; END IF;
            definition:=replace(definition,anchor,$b$hub.authorize_playerx_staff(_digest,'lefteria_fc_academy')$b$);
            definition:=replace(definition,$a$v_role NOT IN ('super_admin','manager')$a$,
                $b$v_role NOT IN ('super_admin','manager','school_manager')$b$);
            definition:=replace(definition,$a$v_role<>'super_admin'$a$,
                $b$v_role NOT IN ('super_admin','school_manager')$b$);
            EXECUTE replace(definition,$a$v_role='super_admin'$a$,$b$v_role IN ('super_admin','school_manager')$b$);
          END LOOP;
        END $timing$;
        """;

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Deactivate school accounts to revoke sessions. Preserve school decisions and recover forward.");
}
