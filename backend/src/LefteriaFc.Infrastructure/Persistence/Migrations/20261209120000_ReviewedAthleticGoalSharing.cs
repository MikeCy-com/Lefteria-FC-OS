using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120000_ReviewedAthleticGoalSharing")]
public sealed class ReviewedAthleticGoalSharing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.development_goal_family_shares(
        goal_id uuid NOT NULL,
        organization_id text NOT NULL CHECK (organization_id='lefteria_fc_academy'),
        goal_version integer NOT NULL CHECK (goal_version BETWEEN 1 AND 10000),
        sharing_version integer NOT NULL CHECK (sharing_version>0),
        request_id uuid NOT NULL,
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        shared boolean NOT NULL,
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(goal_id,sharing_version),
        FOREIGN KEY(organization_id,goal_id) REFERENCES club.player_development_goals(organization_id,id) ON DELETE RESTRICT,
        UNIQUE(organization_id,request_id)
      );
      ALTER TABLE club.development_goal_family_shares ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.development_goal_family_shares FROM PUBLIC;

      CREATE FUNCTION club.read_admin_goal_family_shares(_digest text,_owner text,_player text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      BEGIN
        IF _owner IS DISTINCT FROM 'lefteria_fc_academy' THEN
          RAISE EXCEPTION 'goal_sharing_denied' USING ERRCODE='42501';
        END IF;
        PERFORM club.require_development_goal_manager(_digest,_owner,_player);
        RETURN jsonb_build_object('organization_id',_owner,'player_id',_player,'shares',
          (SELECT coalesce(jsonb_agg(jsonb_build_object('goal_id',g.id,'goal_version',g.version,
            'sharing_version',s.sharing_version,'shared',s.shared AND s.goal_version=g.version AND g.status IN ('active','completed'))
            ORDER BY g.id),'[]'::jsonb)
           FROM club.player_development_goals g
           CROSS JOIN LATERAL (SELECT h.sharing_version,h.goal_version,h.shared FROM club.development_goal_family_shares h
             WHERE h.goal_id=g.id ORDER BY h.sharing_version DESC LIMIT 1) s
           WHERE g.organization_id=_owner AND g.player_id=_player));
      END $read$;

      CREATE FUNCTION club.set_admin_goal_family_share(_digest text,_owner text,_player text,_goal uuid,
        _request uuid,_goal_version integer,_share_version integer,_shared boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $set$
      DECLARE v_actor uuid; v_goal club.player_development_goals%ROWTYPE;
        v_previous club.development_goal_family_shares%ROWTYPE;
        v_request club.development_goal_family_shares%ROWTYPE;
        v_version integer;
      BEGIN
        IF _owner IS DISTINCT FROM 'lefteria_fc_academy' THEN
          RAISE EXCEPTION 'goal_sharing_denied' USING ERRCODE='42501';
        END IF;
        IF _goal IS NULL OR _request IS NULL OR _shared IS NULL OR _goal_version IS NULL
          OR _goal_version NOT BETWEEN 1 AND 10000 OR _share_version IS NULL OR _share_version NOT BETWEEN 0 AND 2147483646
        THEN RAISE EXCEPTION 'goal_sharing_invalid' USING ERRCODE='22023'; END IF;
        v_actor:=club.require_development_goal_manager(_digest,_owner,_player);
        SELECT * INTO v_goal FROM club.player_development_goals WHERE id=_goal
          AND organization_id=_owner AND player_id=_player FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'goal_sharing_denied' USING ERRCODE='42501'; END IF;
        IF v_goal.version<>_goal_version OR (_shared AND v_goal.status NOT IN ('active','completed'))
          THEN RAISE EXCEPTION 'goal_sharing_conflict' USING ERRCODE='23505'; END IF;
        SELECT * INTO v_previous FROM club.development_goal_family_shares WHERE goal_id=_goal
          ORDER BY sharing_version DESC LIMIT 1;
        SELECT * INTO v_request FROM club.development_goal_family_shares WHERE organization_id=_owner AND request_id=_request;
        IF FOUND THEN
          IF v_request.goal_id<>_goal OR v_request.actor_id<>v_actor OR v_request.shared<>_shared
            OR v_request.goal_version<>_goal_version OR v_request.sharing_version<>_share_version+1
            OR v_request.sharing_version IS DISTINCT FROM v_previous.sharing_version
          THEN RAISE EXCEPTION 'goal_sharing_request_conflict' USING ERRCODE='23505'; END IF;
          v_version:=v_request.sharing_version;
        ELSE
          IF coalesce(v_previous.sharing_version,0)<>_share_version THEN
            RAISE EXCEPTION 'goal_sharing_conflict' USING ERRCODE='23505';
          END IF;
          v_version:=_share_version+1;
          INSERT INTO club.development_goal_family_shares(goal_id,organization_id,goal_version,sharing_version,request_id,actor_id,shared)
            VALUES(_goal,_owner,_goal_version,v_version,_request,v_actor,_shared);
        END IF;
        RETURN jsonb_build_object('organization_id',_owner,'player_id',_player,'goal_id',_goal,
          'goal_version',_goal_version,'sharing_version',v_version,'shared',_shared);
      END $set$;

      CREATE FUNCTION club.read_mobile_athletic_goals(_sid uuid,_generation bigint,_identity uuid,_phone text,
        _role text,_expires timestamptz,_player text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $member$
      DECLARE v_result jsonb;
      BEGIN
        IF NOT ((_role IS NOT DISTINCT FROM 'parent' AND _player IS NOT NULL)
             OR (_role IS NOT DISTINCT FROM 'player' AND _player IS NULL)) THEN
          RAISE EXCEPTION 'athletic_goals_denied' USING ERRCODE='42501';
        END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        -- Resolve the recipient, sole self identity, current share and reviewed revision in one snapshot.
        WITH recipient AS MATERIALIZED (
          SELECT c.player_id,c.organization_id,c.team_type FROM club.direct_mobile_family_child(_identity,_phone,_player) c
            WHERE _role='parent'
          UNION ALL
          SELECT p.id,p.organization_id,p.team_type FROM identity.mobile_identities i
            JOIN identity.mobile_record_links l ON l.identity_id=i.id AND l.normalized_phone=i.normalized_phone
              AND l.role='player' AND l.kind='player_own' AND l.collection='players'
            JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
              AND b.source_id=l.record_id AND b.player_id=l.record_id AND b.normalized_phone=i.normalized_phone
            JOIN club.players p ON p.id=l.record_id AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            WHERE _role='player' AND i.id=_identity AND i.normalized_phone=_phone AND i.role='player' AND i.is_active
        )
        SELECT jsonb_build_object('identity_id',_identity,'organization_id',r.organization_id,'player_id',r.player_id,
          'goals',(SELECT coalesce(jsonb_agg(jsonb_build_object('id',g.id,'title',g.title,'progress',g.progress,
            'status',g.status,'target_date',g.target_date)
            ORDER BY (g.status='active') DESC,g.target_date NULLS LAST,g.created_at DESC,g.id),'[]'::jsonb)
          FROM club.player_development_goals g
          CROSS JOIN LATERAL (SELECT h.shared,h.goal_version FROM club.development_goal_family_shares h
            WHERE h.goal_id=g.id ORDER BY h.sharing_version DESC LIMIT 1) s
          WHERE g.organization_id=r.organization_id AND g.player_id=r.player_id AND g.status IN ('active','completed')
            AND s.shared AND s.goal_version=g.version))
        INTO STRICT v_result FROM recipient r WHERE r.organization_id='lefteria_fc_academy'
          AND r.team_type='Academy' AND (SELECT count(*) FROM recipient)=1;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);
        RETURN v_result;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'athletic_goals_denied' USING ERRCODE='42501';
      END $member$;
      REVOKE ALL ON FUNCTION club.read_admin_goal_family_shares(text,text,text),
        club.set_admin_goal_family_share(text,text,text,uuid,uuid,integer,integer,boolean),
        club.read_mobile_athletic_goals(uuid,bigint,uuid,text,text,timestamptz,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE club.development_goal_family_shares IN ACCESS EXCLUSIVE MODE;
      DO $guard$ BEGIN
        IF EXISTS (SELECT 1 FROM club.development_goal_family_shares) THEN
          RAISE EXCEPTION 'Preserve athletic goal sharing decisions and withdrawals; use forward recovery.';
        END IF;
      END $guard$;
      DROP FUNCTION club.read_mobile_athletic_goals(uuid,bigint,uuid,text,text,timestamptz,text),
        club.set_admin_goal_family_share(text,text,text,uuid,uuid,integer,integer,boolean),
        club.read_admin_goal_family_shares(text,text,text);
      DROP TABLE club.development_goal_family_shares;
      """);
}
