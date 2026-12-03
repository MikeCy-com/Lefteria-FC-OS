using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203162000_TrainingHubAiPassingBriefTopics")]
public sealed class TrainingHubAiPassingBriefTopics : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
            ALTER TABLE hub.ai_education_briefs DROP CONSTRAINT ck_ai_brief_topic;
            ALTER TABLE hub.ai_education_briefs ADD CONSTRAINT ck_ai_brief_topic CHECK (
              (audience='parent' AND topic IN ('support','communication','development','wellbeing'))
              OR (audience='player' AND topic IN ('confidence','teamwork','resilience','learning','wellbeing'))
              OR (audience='player' AND topic IN ('passing_decisions','passing_execution') AND organization_id='lefteria_fc_academy'));
            CREATE OR REPLACE FUNCTION hub.request_admin_ai_education(
              _digest text,_owner text,_id uuid,_audience text,
              _age_min smallint,_age_max smallint,_topic text,_language text
            ) RETURNS jsonb
            LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp
            AS $ai_brief$
            DECLARE v_actor uuid; v_session uuid; v_role text;
            BEGIN
              IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
                OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
                OR _id IS NULL OR _audience NOT IN ('parent','player')
                OR _age_min IS NULL OR _age_max IS NULL
                OR _age_min < 6 OR _age_max > 18 OR _age_min > _age_max
                OR _language NOT IN ('el','en')
                OR NOT (
                  (_audience='parent' AND _topic IN ('support','communication','development','wellbeing'))
                  OR (_audience='player' AND _topic IN ('confidence','teamwork','resilience','learning','wellbeing'))
                  OR (_owner='lefteria_fc_academy' AND _audience='player' AND _topic IN ('passing_decisions','passing_execution'))
                )
              THEN RAISE EXCEPTION 'invalid_ai_education_brief' USING ERRCODE='22023';
              END IF;

              PERFORM identity.lock_admin_club_authority(_digest,_owner);
              SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
                FROM identity.admin_sessions s
                JOIN identity.admin_accounts a ON a.id=s.admin_account_id
                JOIN identity.admin_organization_grants g
                  ON g.admin_account_id=a.id AND g.organization_id=_owner
                WHERE s.token_digest=_digest AND s.revoked_at IS NULL
                  AND s.expires_at>clock_timestamp() AND a.is_active
                  AND NOT a.invite_pending AND NOT a.otp2fa_enabled
                  AND a.password_hash IS NOT NULL;
              IF v_actor IS NULL OR v_role NOT IN ('manager','super_admin','editor') THEN
                RAISE EXCEPTION 'ai_education_permission_denied' USING ERRCODE='42501';
              END IF;

              INSERT INTO hub.ai_education_briefs
                (id,organization_id,requested_by,audience,age_min,age_max,topic,language)
              VALUES (_id,_owner,v_actor,_audience,_age_min,_age_max,_topic,_language);
              INSERT INTO audit.security_events
                (id,actor_realm,occurred_at,actor_identity_id,device_session_id,
                 action,outcome,organization_id,reason_code)
              VALUES (gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
                'admin.hub.ai.education.request','succeeded',_owner,_audience);

              RETURN jsonb_build_object('id',_id,'organization_id',_owner,
                'audience',_audience,'age_min',_age_min,'age_max',_age_max,
                'topic',_topic,'language',_language,'status','pending');
            END $ai_brief$;
            """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
            DO $protect$ BEGIN
              IF EXISTS(SELECT 1 FROM hub.ai_education_briefs WHERE topic IN ('passing_decisions','passing_execution'))
                THEN RAISE EXCEPTION 'training_passing_briefs_require_forward_recovery'; END IF;
            END $protect$;
            ALTER TABLE hub.ai_education_briefs DROP CONSTRAINT ck_ai_brief_topic;
            ALTER TABLE hub.ai_education_briefs ADD CONSTRAINT ck_ai_brief_topic CHECK (
              (audience='parent' AND topic IN ('support','communication','development','wellbeing'))
              OR (audience='player' AND topic IN ('confidence','teamwork','resilience','learning','wellbeing')));
            CREATE OR REPLACE FUNCTION hub.request_admin_ai_education(
              _digest text,_owner text,_id uuid,_audience text,
              _age_min smallint,_age_max smallint,_topic text,_language text
            ) RETURNS jsonb
            LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp
            AS $ai_brief$
            DECLARE v_actor uuid; v_session uuid; v_role text;
            BEGIN
              IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
                OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
                OR _id IS NULL OR _audience NOT IN ('parent','player')
                OR _age_min IS NULL OR _age_max IS NULL
                OR _age_min < 6 OR _age_max > 18 OR _age_min > _age_max
                OR _language NOT IN ('el','en')
                OR NOT (
                  (_audience='parent' AND _topic IN ('support','communication','development','wellbeing'))
                  OR (_audience='player' AND _topic IN ('confidence','teamwork','resilience','learning','wellbeing'))
                )
              THEN RAISE EXCEPTION 'invalid_ai_education_brief' USING ERRCODE='22023';
              END IF;

              PERFORM identity.lock_admin_club_authority(_digest,_owner);
              SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
                FROM identity.admin_sessions s
                JOIN identity.admin_accounts a ON a.id=s.admin_account_id
                JOIN identity.admin_organization_grants g
                  ON g.admin_account_id=a.id AND g.organization_id=_owner
                WHERE s.token_digest=_digest AND s.revoked_at IS NULL
                  AND s.expires_at>clock_timestamp() AND a.is_active
                  AND NOT a.invite_pending AND NOT a.otp2fa_enabled
                  AND a.password_hash IS NOT NULL;
              IF v_actor IS NULL OR v_role NOT IN ('manager','super_admin','editor') THEN
                RAISE EXCEPTION 'ai_education_permission_denied' USING ERRCODE='42501';
              END IF;

              INSERT INTO hub.ai_education_briefs
                (id,organization_id,requested_by,audience,age_min,age_max,topic,language)
              VALUES (_id,_owner,v_actor,_audience,_age_min,_age_max,_topic,_language);
              INSERT INTO audit.security_events
                (id,actor_realm,occurred_at,actor_identity_id,device_session_id,
                 action,outcome,organization_id,reason_code)
              VALUES (gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
                'admin.hub.ai.education.request','succeeded',_owner,_audience);

              RETURN jsonb_build_object('id',_id,'organization_id',_owner,
                'audience',_audience,'age_min',_age_min,'age_max',_age_max,
                'topic',_topic,'language',_language,'status','pending');
            END $ai_brief$;
            """);
}
