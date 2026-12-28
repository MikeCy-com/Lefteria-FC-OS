using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Require the active, exact territory of every group sharing a private coach portrait.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227180000_AcademyCoachPortraitTerritory")]
public sealed class AcademyCoachPortraitTerritory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE OR REPLACE FUNCTION club.authorize_admin_academy_staff_portrait(
        _digest text,_staff text,_write boolean
      ) RETURNS TABLE(actor_id uuid,session_id uuid,staff_name text)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $authorize_staff_portrait$
      DECLARE
        v_actor uuid;v_role text;v_session uuid;v_name text;v_team_type text;
        v_group text;v_assigned boolean:=false;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[a-f0-9]{64}$'
          OR _staff IS NULL OR length(_staff) NOT BETWEEN 1 AND 128
          OR _staff<>btrim(_staff) OR _staff IN ('.','..')
          OR _staff ~ '[[:cntrl:]]' OR position('/' in _staff)>0
          OR position(chr(92) in _staff)>0 OR _write IS NULL
        THEN RAISE EXCEPTION 'academy_staff_portrait_invalid_scope' USING ERRCODE='22023'; END IF;
        SELECT a.actor_id,a.account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy') a;
        SELECT s.id INTO v_session FROM identity.admin_sessions s
          WHERE s.token_digest=_digest AND s.admin_account_id=v_actor
            AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp();
        -- Both membership tables reference staff. This lock conflicts with the FK
        -- key-share check for new memberships until the portrait transaction ends.
        SELECT st.name,st.team_type INTO v_name,v_team_type
          FROM club.staff st WHERE st.id=_staff AND st.is_active AND NOT st.is_archived
            AND st.job_role IN ('Head Coach','Assistant Coach','Goalkeeper Coach','Fitness Coach','Youth Coach')
          FOR UPDATE;
        IF v_session IS NULL OR v_name IS NULL THEN
          RAISE EXCEPTION 'academy_staff_portrait_denied' USING ERRCODE='42501'; END IF;
        -- Lock both sources before deduplication. Never drop an unassigned
        -- group by joining to its optional location here.
        FOR v_group IN
          WITH assigned AS (
            SELECT sg.academy_group_id AS group_id FROM club.staff_academy_groups sg
            WHERE sg.staff_id=_staff AND sg.organization_id='lefteria_fc_academy'
            FOR SHARE
          ), designated AS (
            SELECT gc.academy_group_id AS group_id FROM club.academy_group_coaches gc
            WHERE gc.staff_id=_staff AND gc.organization_id='lefteria_fc_academy'
            FOR SHARE
          )
          SELECT group_id FROM assigned UNION SELECT group_id FROM designated ORDER BY group_id
        LOOP
          v_assigned:=true;
          IF v_role IS DISTINCT FROM 'super_admin' THEN
            IF v_role IS DISTINCT FROM 'manager' OR
              club.require_admin_group_profile_scope(
                _digest,'lefteria_fc_academy',v_group,_write) IS DISTINCT FROM v_actor THEN
              RAISE EXCEPTION 'academy_staff_portrait_scope_denied' USING ERRCODE='42501';
            END IF;
          END IF;
        END LOOP;
        -- Preserve the existing Super Admin recovery path for unassigned Academy staff.
        IF NOT v_assigned AND (v_role IS DISTINCT FROM 'super_admin' OR v_team_type IS DISTINCT FROM 'Academy') THEN
          RAISE EXCEPTION 'academy_staff_portrait_owner_denied' USING ERRCODE='42501';
        END IF;
        RETURN QUERY SELECT v_actor,v_session,v_name;
      END $authorize_staff_portrait$;
      REVOKE ALL ON FUNCTION club.authorize_admin_academy_staff_portrait(text,text,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- The preceding version now has the same scope checks. Keep the
      -- corrected function and its ACL even on previously upgraded databases.
      LOCK TABLE club.academy_staff_private_profiles IN ACCESS EXCLUSIVE MODE;
      DO $guard$
      BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_staff_private_profiles) THEN
          RAISE EXCEPTION 'academy_staff_portrait_territory_requires_forward_recovery';
        END IF;
      END $guard$;
      """);
}
