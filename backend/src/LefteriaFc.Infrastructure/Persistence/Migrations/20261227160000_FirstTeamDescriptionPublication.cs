using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227160000_FirstTeamDescriptionPublication")]
public sealed class FirstTeamDescriptionPublication : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- No backfill. Approve an exact private revision and public destination.
        -- No second content store and no publication of private banner URLs.
        CREATE TABLE club.team_description_approvals (
          organization_id varchar(32) NOT NULL CHECK(organization_id='lefteria_fc'),
          team_id varchar(128) COLLATE "C" NOT NULL,
          revision bigint NOT NULL CHECK(revision>0),
          profile_revision bigint CHECK(profile_revision>0),
          scope_id uuid,
          public_slug text COLLATE "C",
          public_name text COLLATE "C",
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id),
          actor_role text NOT NULL CHECK(actor_role IN ('manager','super_admin')),
          updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          PRIMARY KEY(organization_id,team_id),
          FOREIGN KEY(organization_id,team_id) REFERENCES club.first_team_profiles(organization_id,team_id) ON DELETE CASCADE,
          CHECK ((profile_revision IS NULL AND scope_id IS NULL AND public_slug IS NULL AND public_name IS NULL)
            OR (profile_revision IS NOT NULL AND scope_id IS NOT NULL AND public_slug IS NOT NULL AND public_name IS NOT NULL
              AND length(public_slug) BETWEEN 1 AND 200 AND length(public_name) BETWEEN 1 AND 500))
        );
        ALTER TABLE club.team_description_approvals ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON TABLE club.team_description_approvals FROM PUBLIC;

        -- The app role can read only these two values. Use the same current
        -- team-manager mapping as admin_football_allowed without taking write
        -- locks or requiring an admin session on anonymous requests.
        CREATE FUNCTION club.read_public_first_team_descriptions()
        RETURNS TABLE(team_id text,description text) LANGUAGE sql STABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $public$
          SELECT p.team_id::text,p.description::text
          FROM club.team_description_approvals x
          JOIN club.first_team_profiles p ON p.team_id=x.team_id AND p.organization_id=x.organization_id
            AND p.revision=x.profile_revision
          JOIN club.football_operational_scopes s ON s.id=x.scope_id AND s.organization_id=x.organization_id
            AND s.team_id=x.team_id
          JOIN public_content.documents d ON d.kind='team' AND d.organization_id=x.organization_id AND d.id=x.team_id
            AND d.data_json->>'id'=x.team_id AND d.data_json->>'organization_id'=x.organization_id
            AND d.data_json->>'name'=x.public_name
          JOIN public_content.published_team_routes r ON r.organization_id=d.organization_id AND r.id=d.id
            AND r.slug=x.public_slug
          JOIN identity.admin_accounts a ON a.id=x.actor_id AND a.role=x.actor_role
            AND a.is_active AND NOT a.invite_pending AND a.password_hash IS NOT NULL
          WHERE x.organization_id='lefteria_fc' AND btrim(p.description)<>''
            AND EXISTS (SELECT 1 FROM identity.admin_organization_grants g
              WHERE g.admin_account_id=x.actor_id AND g.organization_id=x.organization_id)
            AND (a.role='super_admin' OR (a.role='manager' AND EXISTS (
              SELECT 1 FROM club.football_team_admin_grants g
              WHERE g.admin_account_id=x.actor_id AND g.scope_id=s.id AND g.role='team_manager')))
        $public$;
        REVOKE ALL ON FUNCTION club.read_public_first_team_descriptions() FROM PUBLIC;

        CREATE FUNCTION club.first_team_description_publication(
          _digest text,_team text,_source bigint,_approval bigint,_publish boolean,_slug text,_name text
        ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $decision$
        DECLARE
          actor uuid; actor_role_name text; session_id uuid; scope uuid; source_version bigint;
          saved_description text; active_description text; original_description text;
          route_slug text; route_name text; mapped boolean;
          previous club.team_description_approvals%ROWTYPE;
        BEGIN
          actor:=club.authorize_admin_first_team_profile(_digest);
          IF actor IS NULL OR actor IS DISTINCT FROM
             club.require_admin_group_profile_scope(_digest,'lefteria_fc',_team,true)
          THEN RAISE EXCEPTION 'team_publication_denied' USING ERRCODE='42501'; END IF;
          SELECT s.id,a.role INTO session_id,actor_role_name
          FROM identity.admin_sessions s JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          WHERE s.token_digest=_digest AND a.id=actor AND a.role IN ('manager','super_admin')
            AND a.is_active AND NOT a.invite_pending AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp();
          IF NOT FOUND THEN RAISE EXCEPTION 'team_publication_denied' USING ERRCODE='42501'; END IF;

          -- Serialize approval and withdrawal with profile saves. Existing
          -- profile writes increment revision and thus invalidate the overlay.
          SELECT p.revision,p.description INTO source_version,saved_description
            FROM club.first_team_profiles p WHERE p.organization_id='lefteria_fc' AND p.team_id=_team FOR UPDATE;
          SELECT x.* INTO previous FROM club.team_description_approvals x
            WHERE x.organization_id='lefteria_fc' AND x.team_id=_team FOR UPDATE;
          SELECT s.id INTO scope FROM club.football_operational_scopes s
            WHERE s.organization_id='lefteria_fc' AND s.team_id=_team;
          SELECT r.slug,d.data_json->>'name',d.data_json->>'description'
            INTO route_slug,route_name,original_description
          FROM public_content.documents d JOIN public_content.published_team_routes r
            ON r.organization_id=d.organization_id AND r.id=d.id
          WHERE d.kind='team' AND d.organization_id='lefteria_fc' AND d.id=_team
            AND d.data_json->>'id'=_team AND d.data_json->>'organization_id'='lefteria_fc'
            AND length(btrim(r.slug)) BETWEEN 1 AND 200
            AND length(btrim(d.data_json->>'name')) BETWEEN 1 AND 500;
          mapped:=FOUND AND scope IS NOT NULL;

          IF _publish IS NOT NULL THEN
            IF source_version IS NULL OR _source IS DISTINCT FROM source_version
              OR _approval IS DISTINCT FROM coalesce(previous.revision,0)
              OR (_publish AND (NOT mapped OR _slug IS DISTINCT FROM route_slug OR _name IS DISTINCT FROM route_name))
              OR (NOT _publish AND previous.profile_revision IS NULL)
            THEN RAISE EXCEPTION 'team_publication_changed' USING ERRCODE='23505'; END IF;
            IF _publish AND btrim(saved_description)='' THEN
              RAISE EXCEPTION 'team_description_empty' USING ERRCODE='22023'; END IF;

            INSERT INTO club.team_description_approvals(organization_id,team_id,revision,profile_revision,
              scope_id,public_slug,public_name,actor_id,actor_role)
            VALUES('lefteria_fc',_team,_approval+1,CASE WHEN _publish THEN source_version END,
              CASE WHEN _publish THEN scope END,CASE WHEN _publish THEN route_slug END,
              CASE WHEN _publish THEN route_name END,actor,actor_role_name)
            ON CONFLICT(organization_id,team_id) DO UPDATE SET revision=excluded.revision,
              profile_revision=excluded.profile_revision,scope_id=excluded.scope_id,public_slug=excluded.public_slug,
              public_name=excluded.public_name,actor_id=excluded.actor_id,actor_role=excluded.actor_role,
              updated_at=clock_timestamp()
            RETURNING * INTO previous;

            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,
              device_session_id,action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,session_id,
              CASE WHEN _publish THEN 'admin.team.description.publish' ELSE 'admin.team.description.withdraw' END,
              'succeeded','lefteria_fc','team_description');
          END IF;

          SELECT v.description INTO active_description FROM club.read_public_first_team_descriptions() v
            WHERE v.team_id=_team;
          IF _publish IS TRUE AND active_description IS DISTINCT FROM saved_description THEN
            RAISE EXCEPTION 'team_publication_changed' USING ERRCODE='23505'; END IF;
          RETURN jsonb_build_object('organization_id','lefteria_fc','team_id',_team,
            'profile_revision',coalesce(source_version,0),'approval_revision',coalesce(previous.revision,0),
            'approved',previous.profile_revision IS NOT NULL,'visible',active_description IS NOT NULL,
            'mapped',mapped,'public_slug',route_slug,'public_name',route_name,
            'public_description',coalesce(active_description,original_description));
        END $decision$;
        REVOKE ALL ON FUNCTION club.first_team_description_publication(text,text,bigint,bigint,boolean,text,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE club.team_description_approvals IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM club.team_description_approvals) THEN
            RAISE EXCEPTION 'Keep approval history and recover forward';
          END IF;
        END $guard$;
        DROP FUNCTION club.first_team_description_publication(text,text,bigint,bigint,boolean,text,text);
        DROP FUNCTION club.read_public_first_team_descriptions();
        DROP TABLE club.team_description_approvals;
        """);
}
