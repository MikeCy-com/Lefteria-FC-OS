using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private Academy coach portraits, separate from public gallery assets.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227170000_AdminAcademyStaffPrivatePortraits")]
public sealed class AdminAcademyStaffPrivatePortraits : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.academy_staff_private_profiles (
        staff_id varchar(128) COLLATE "C" PRIMARY KEY
          REFERENCES club.staff(id) ON DELETE RESTRICT,
        organization_id varchar(32) NOT NULL DEFAULT 'lefteria_fc_academy'
          CHECK(organization_id='lefteria_fc_academy'),
        portrait_jpeg bytea,
        revision integer NOT NULL DEFAULT 1 CHECK(revision BETWEEN 1 AND 2000000000),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        updated_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        CONSTRAINT academy_staff_portrait_sanitized_jpeg CHECK (
          portrait_jpeg IS NULL OR (
            octet_length(portrait_jpeg) BETWEEN 4 AND 1048576 AND
            get_byte(portrait_jpeg,0)=255 AND get_byte(portrait_jpeg,1)=216 AND
            get_byte(portrait_jpeg,2)=255 AND
            get_byte(portrait_jpeg,octet_length(portrait_jpeg)-2)=255 AND
            get_byte(portrait_jpeg,octet_length(portrait_jpeg)-1)=217
          ))
      );
      ALTER TABLE club.academy_staff_private_profiles ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.academy_staff_private_profiles FROM PUBLIC;

      CREATE FUNCTION club.authorize_admin_academy_staff_portrait(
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

      CREATE FUNCTION club.read_admin_academy_staff_portrait(_digest text,_staff text)
      RETURNS TABLE(revision integer,portrait_jpeg bytea)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read_staff_portrait$
      BEGIN
        PERFORM 1 FROM club.authorize_admin_academy_staff_portrait(_digest,_staff,false);
        RETURN QUERY SELECT coalesce(p.revision,0),p.portrait_jpeg
          FROM (SELECT 1) AS one_row
          LEFT JOIN club.academy_staff_private_profiles p
            ON p.staff_id=_staff AND p.organization_id='lefteria_fc_academy';
      END $read_staff_portrait$;
      REVOKE ALL ON FUNCTION club.read_admin_academy_staff_portrait(text,text) FROM PUBLIC;

      CREATE FUNCTION club.write_admin_academy_staff_portrait(
        _digest text,_staff text,_expected_revision integer,_jpeg bytea
      ) RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $write_staff_portrait$
      DECLARE v_actor uuid;v_session uuid;v_name text;v_next integer;
      BEGIN
        IF _expected_revision IS NULL OR _expected_revision NOT BETWEEN 0 AND 1999999999
          OR (_jpeg IS NULL AND _expected_revision=0)
          OR (_jpeg IS NOT NULL AND (
            octet_length(_jpeg) NOT BETWEEN 4 AND 1048576
            OR get_byte(_jpeg,0)<>255 OR get_byte(_jpeg,1)<>216 OR get_byte(_jpeg,2)<>255
            OR get_byte(_jpeg,octet_length(_jpeg)-2)<>255
            OR get_byte(_jpeg,octet_length(_jpeg)-1)<>217))
        THEN RAISE EXCEPTION 'academy_staff_portrait_invalid' USING ERRCODE='22023'; END IF;
        SELECT actor_id,session_id,staff_name INTO STRICT v_actor,v_session,v_name
          FROM club.authorize_admin_academy_staff_portrait(_digest,_staff,true);
        IF _expected_revision=0 THEN
          INSERT INTO club.academy_staff_private_profiles(
            staff_id,organization_id,portrait_jpeg,revision,updated_by)
          VALUES(_staff,'lefteria_fc_academy',_jpeg,1,v_actor)
          ON CONFLICT(staff_id) DO NOTHING RETURNING revision INTO v_next;
        ELSE
          UPDATE club.academy_staff_private_profiles
            SET portrait_jpeg=_jpeg,revision=revision+1,updated_at=clock_timestamp(),updated_by=v_actor
          WHERE staff_id=_staff AND organization_id='lefteria_fc_academy'
            AND revision=_expected_revision
          RETURNING revision INTO v_next;
        END IF;
        IF v_next IS NULL THEN
          RAISE EXCEPTION 'academy_staff_portrait_revision_conflict' USING ERRCODE='23505'; END IF;
        INSERT INTO audit.security_events(
          id,actor_realm,occurred_at,actor_identity_id,device_session_id,
          action,outcome,organization_id,reason_code)
        VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
          CASE WHEN _jpeg IS NULL THEN 'admin.academy.staff.portrait.remove'
            ELSE 'admin.academy.staff.portrait.update' END,
          'succeeded','lefteria_fc_academy','scoped_private_photo');
        RETURN v_next;
      END $write_staff_portrait$;
      REVOKE ALL ON FUNCTION club.write_admin_academy_staff_portrait(text,text,integer,bytea) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE club.academy_staff_private_profiles IN ACCESS EXCLUSIVE MODE;
      DO $guard$
      BEGIN
        -- A removed portrait still carries its revision and editor history.
        IF EXISTS(SELECT 1 FROM club.academy_staff_private_profiles)
        THEN RAISE EXCEPTION 'academy_staff_portrait_downgrade_would_lose_data'; END IF;
      END $guard$;
      DROP FUNCTION club.write_admin_academy_staff_portrait(text,text,integer,bytea);
      DROP FUNCTION club.read_admin_academy_staff_portrait(text,text);
      DROP FUNCTION club.authorize_admin_academy_staff_portrait(text,text,boolean);
      DROP TABLE club.academy_staff_private_profiles;
      """);
}
