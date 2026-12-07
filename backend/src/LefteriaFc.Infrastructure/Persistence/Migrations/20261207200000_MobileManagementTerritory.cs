using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207200000_MobileManagementTerritory")]
public sealed class MobileManagementTerritory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.mobile_management_session_current(_sid uuid,_generation bigint,_actor uuid,_phone text,_expires timestamptz)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $session$
      BEGIN
        IF _generation=0 THEN
          -- Older management JWTs have no tracked device. A tracked or revoked device may never downgrade.
          RETURN NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions s WHERE s.device_session_id=_sid);
        END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,'management',_expires);
        RETURN true;
      EXCEPTION WHEN insufficient_privilege THEN RETURN false;
      END $session$;
      REVOKE ALL ON FUNCTION club.mobile_management_session_current(uuid,bigint,uuid,text,timestamptz) FROM PUBLIC;

      CREATE FUNCTION club.mobile_management_territory(_identity uuid,_phone text,_expires timestamptz)
            RETURNS TABLE(scope_mode text,organization_id text,location_id uuid,location_name text,group_id text)
            LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $scope$
              WITH actor AS (
                SELECT a.id,a.role,g.organization_id FROM identity.mobile_identities i
                JOIN identity.admin_accounts a ON a.id=i.management_admin_id
                JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
                LEFT JOIN identity.admin_staff_links k ON k.admin_account_id=a.id
                LEFT JOIN club.staff s ON s.id=k.staff_id
                WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role='management' AND i.is_active
                  AND _expires>statement_timestamp() AND a.is_active AND NOT a.invite_pending
                  AND ((a.normalized_phone IS NULL AND i.legacy_id IS NULL) OR a.normalized_phone=i.normalized_phone)
                  AND (k.admin_account_id IS NULL OR (s.is_active AND NOT s.is_archived))
              )
              SELECT 'super_admin'::text,a.organization_id::text,NULL::uuid,NULL::text,NULL::text
                FROM actor a WHERE a.role='super_admin' AND a.organization_id IN ('lefteria_fc','lefteria_fc_academy')
              UNION ALL
              SELECT DISTINCT 'location_manager',a.organization_id::text,l.id,l.name::text,assigned.group_id::text
                FROM actor a JOIN club.football_location_admin_grants grant_site
                  ON grant_site.admin_account_id=a.id AND grant_site.role='location_manager'
                JOIN club.football_locations l ON l.id=grant_site.location_id AND l.is_active
                JOIN club.football_cities c ON c.id=l.city_id AND c.is_active
                LEFT JOIN (
                  SELECT ga.* FROM club.academy_group_location_assignments ga
                  JOIN club.football_operational_scopes sc ON sc.id=ga.scope_id AND sc.organization_id=ga.organization_id
                    AND sc.academy_city_id=ga.city_id
                ) assigned ON assigned.location_id=l.id AND assigned.city_id=c.id AND assigned.organization_id=a.organization_id
                WHERE a.role='manager' AND a.organization_id='lefteria_fc_academy'
            $scope$;
            REVOKE ALL ON FUNCTION club.mobile_management_territory(uuid,text,timestamptz) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION club.read_mobile_chat_groups(
                _identity uuid,_phone text,_role text,_expires timestamptz
              ) RETURNS jsonb LANGUAGE plpgsql STABLE SECURITY DEFINER
              SET search_path=pg_catalog,pg_temp
              AS $chat_groups$
              DECLARE
                v_available boolean;
                v_ready boolean;
                v_count integer;
                v_groups jsonb;
              BEGIN
                -- Only a JWT-confirmed identity is passed by ASP.NET. Repeat its
                -- full phone/role/status check and current canonical roster checks
                -- in the same SQL statement as group selection. No fan access.
                IF _identity IS NULL OR _phone IS NULL OR length(_phone)>32
                   OR _role NOT IN ('parent','player','coach','management')
                   OR _expires IS NULL THEN
                  RAISE EXCEPTION 'chat_scope_denied' USING ERRCODE='42501';
                END IF;
                WITH actor AS (
                  SELECT i.id,i.normalized_phone,i.role,i.legacy_id,
                    i.management_admin_id
                  FROM identity.mobile_identities i
                  WHERE i.id=_identity AND i.normalized_phone=_phone
                    AND i.role=_role AND i.is_active
                    AND _expires>statement_timestamp()
                ), linked_players AS (
                  SELECT DISTINCT p.id,p.organization_id,p.team_id,p.team_type,
                    p.primary_academy_group_id
                  FROM actor i JOIN identity.mobile_record_links l
                    ON l.identity_id=i.id AND l.role=i.role
                    AND l.normalized_phone=i.normalized_phone
                  JOIN identity.canonical_contact_bindings b
                    ON b.collection=l.collection AND b.kind=l.kind
                    AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
                  JOIN club.players p ON p.id=l.record_id
                  WHERE i.role IN ('parent','player') AND l.collection='players'
                    AND ((i.role='parent' AND l.kind='guardian')
                      OR (i.role='player' AND l.kind='player_own'))
                    AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
                  UNION
                  SELECT DISTINCT p.id,p.organization_id,p.team_id,p.team_type,
                    p.primary_academy_group_id
                  FROM actor i
                  JOIN LATERAL identity.current_phone_granted_children(
                    i.id,i.normalized_phone,i.role,_expires) guardian ON true
                  JOIN club.players p ON p.id=guardian.player_id
                    AND p.organization_id=guardian.organization_id
                  WHERE i.role='parent'
                    AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
                ), linked_coach AS (
                  SELECT DISTINCT s.id
                  FROM actor i JOIN identity.mobile_record_links l
                    ON l.identity_id=i.id AND l.role=i.role
                    AND l.normalized_phone=i.normalized_phone
                  JOIN identity.canonical_contact_bindings b
                    ON b.collection=l.collection AND b.kind=l.kind
                    AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
                  JOIN club.staff s ON s.id=l.record_id
                  WHERE i.role='coach' AND l.collection='staff'
                    AND l.kind='staff_own' AND s.is_active AND NOT s.is_archived
                ), selected_management AS (
                  SELECT t.* FROM club.mobile_management_territory(_identity,_phone,_expires) t
                  WHERE _role='management'
                ), valid_actor AS (
                  SELECT true AS valid FROM actor i
                  WHERE (i.role='parent' AND EXISTS(SELECT 1 FROM linked_players))
                    OR (i.role='player' AND (SELECT count(*) FROM linked_players)=1)
                    OR (i.role='coach' AND EXISTS(SELECT 1 FROM linked_coach))
                    OR (i.role='management' AND EXISTS(SELECT 1 FROM selected_management))
                ), ready AS (
                  SELECT 1 FROM club.roster_import_state WHERE id='initial'
                ), eligible AS (
                  SELECT t.id,t.name,t.organization_id,'team'::text AS kind
                  FROM club.teams t
                  WHERE t.organization_id='lefteria_fc' AND (
                    EXISTS(SELECT 1 FROM linked_players p
                      WHERE p.organization_id=t.organization_id
                        AND p.team_type='First Team' AND p.team_id=t.id)
                    OR EXISTS(SELECT 1 FROM linked_coach c
                      JOIN club.staff_teams st ON st.staff_id=c.id
                      WHERE st.team_id=t.id)
                    OR EXISTS(SELECT 1 FROM selected_management m
                      WHERE m.organization_id=t.organization_id)
                  )
                  UNION ALL
                  SELECT g.id,g.name,g.organization_id,'academy_group'::text AS kind
                  FROM club.academy_groups g
                  WHERE g.organization_id='lefteria_fc_academy' AND (
                    EXISTS(SELECT 1 FROM linked_players p
                      WHERE p.organization_id=g.organization_id
                        AND p.team_type='Academy'
                        AND (p.primary_academy_group_id=g.id OR EXISTS(
                          SELECT 1 FROM club.player_academy_groups membership
                          WHERE membership.player_id=p.id
                            AND membership.organization_id=p.organization_id
                            AND membership.academy_group_id=g.id)))
                    OR EXISTS(SELECT 1 FROM linked_coach c
                      JOIN club.staff_academy_groups sg ON sg.staff_id=c.id
                      WHERE sg.academy_group_id=g.id
                        AND (sg.from_plural OR sg.from_singular OR
                          (sg.from_group_coach AND EXISTS(
                            SELECT 1 FROM club.academy_group_coaches actual
                            WHERE actual.academy_group_id=g.id AND actual.staff_id=c.id))))
                    OR EXISTS(SELECT 1 FROM selected_management m
                      WHERE m.organization_id=g.organization_id AND (m.scope_mode='super_admin' OR m.group_id=g.id))
                  )
                ), limited AS (
                  SELECT * FROM eligible ORDER BY kind COLLATE "C",
                    name COLLATE "C",id COLLATE "C" LIMIT 151
                )
                SELECT EXISTS(SELECT 1 FROM valid_actor),
                  EXISTS(SELECT 1 FROM ready),
                  (SELECT count(*)::integer FROM limited),
                  coalesce((SELECT jsonb_agg(jsonb_build_object(
                    'id',item.id,'name',item.name,'kind',item.kind,
                    'organization_id',item.organization_id)
                    ORDER BY item.kind COLLATE "C",item.name COLLATE "C",item.id COLLATE "C")
                    FROM limited item),'[]'::jsonb)
                INTO v_available,v_ready,v_count,v_groups;
                IF NOT v_available THEN
                  RAISE EXCEPTION 'chat_scope_denied' USING ERRCODE='42501';
                END IF;
                IF NOT v_ready THEN
                  RAISE EXCEPTION 'chat_roster_unavailable' USING ERRCODE='55000';
                END IF;
                IF v_count>150 THEN
                  RAISE EXCEPTION 'chat_group_limit' USING ERRCODE='54000';
                END IF;
                RETURN jsonb_build_object('identity_available',true,
                  'roster_ready',true,'groups',v_groups);
              END;
              $chat_groups$;

      CREATE OR REPLACE FUNCTION club.require_mobile_match_host(_actor uuid,_phone text,_role text,
              _expires timestamptz,_match text)
            RETURNS TABLE(owner text,host text,day date,completed boolean)
            LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $host$
            DECLARE v_groups jsonb;v_admin uuid;v_admin_role text;v_scope uuid;
            BEGIN
              IF _role NOT IN ('coach','management') OR _match IS NULL
                OR length(_match) NOT BETWEEN 1 AND 128 THEN
                RAISE EXCEPTION 'match_scope_denied' USING ERRCODE='42501'; END IF;
              v_groups:=club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups';
              SELECT c.organization_id,s.record_id,c.staff_day,
                lower(coalesce(c.status,'')) IN ('completed','finished','ft','final')
              INTO owner,host,day,completed
              FROM club.calendar_items c JOIN club.calendar_item_scopes s
                ON s.kind=c.kind AND s.event_id=c.id AND s.organization_id=c.organization_id
              WHERE c.kind='match' AND c.id=_match AND NOT c.is_archived AND NOT c.is_cancelled
                AND ((c.organization_id='lefteria_fc' AND s.scope_kind='team')
                  OR (c.organization_id='lefteria_fc_academy' AND s.scope_kind='group'))
                AND (SELECT count(*) FROM club.calendar_item_scopes x WHERE x.kind=c.kind AND x.event_id=c.id)=1
                AND EXISTS(SELECT 1 FROM jsonb_array_elements(v_groups) g(value)
                  WHERE g.value->>'organization_id'=c.organization_id AND g.value->>'id'=s.record_id
                    AND g.value->>'kind'=CASE WHEN s.scope_kind='team' THEN 'team' ELSE 'academy_group' END)
                AND EXISTS(SELECT 1 FROM club.calendar_import_state WHERE id='initial' AND is_complete);
              IF NOT FOUND THEN RAISE EXCEPTION 'match_scope_denied' USING ERRCODE='42501'; END IF;
              IF _role='management' THEN
                SELECT a.id,a.role INTO v_admin,v_admin_role FROM identity.mobile_identities i
                JOIN identity.admin_accounts a ON a.id=i.management_admin_id
                JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=owner
                WHERE i.id=_actor AND i.is_active AND a.is_active AND NOT a.invite_pending
                  AND a.role IN ('manager','super_admin') FOR SHARE OF a,g;
                IF NOT FOUND THEN RAISE EXCEPTION 'match_review_denied' USING ERRCODE='42501'; END IF;
                IF owner='lefteria_fc_academy' THEN
                  PERFORM club.require_training_drill_group(v_admin,host);
                ELSE
                  SELECT id INTO v_scope FROM club.football_operational_scopes
                  WHERE organization_id=owner AND team_id=host;
                  IF NOT coalesce(club.admin_football_allowed(v_admin,v_admin_role,owner,v_scope,NULL,true),false)
                    THEN RAISE EXCEPTION 'match_review_denied' USING ERRCODE='42501'; END IF;
                END IF;
              END IF;
              RETURN NEXT;
            END $host$;

      CREATE OR REPLACE FUNCTION club.native_match_management_allowed(_actor uuid,_phone text,_expires timestamptz,_event text)
            RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $manager$
            DECLARE v_admin uuid;v_role text;d club.football_match_drafts%ROWTYPE;
            BEGIN
              IF _expires IS NULL OR _expires<=clock_timestamp() THEN RETURN false; END IF;
              SELECT f.* INTO d FROM club.football_match_drafts f
                JOIN club.football_match_publications p ON p.draft_id=f.id
                JOIN club.calendar_items c ON c.kind='match' AND c.id=p.fixture->>'id' AND c.organization_id=f.organization_id
                WHERE c.id=_event AND c.source_collection='os_match' AND NOT c.is_archived;
              IF NOT FOUND THEN RETURN false; END IF;
              SELECT a.id,a.role INTO v_admin,v_role FROM identity.mobile_identities i
                JOIN identity.admin_accounts a ON a.id=i.management_admin_id
                JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=d.organization_id
                WHERE i.id=_actor AND i.normalized_phone=_phone AND i.role='management' AND i.is_active
                  AND a.is_active AND NOT a.invite_pending
                  AND ((a.normalized_phone IS NULL AND i.legacy_id IS NULL) OR a.normalized_phone=i.normalized_phone)
                  FOR SHARE OF a,g;
              IF NOT FOUND THEN RETURN false; END IF;
              IF d.organization_id='lefteria_fc_academy' AND NOT EXISTS(
                SELECT 1 FROM club.academy_group_location_assignments m
                JOIN club.football_cities c ON c.id=m.city_id AND c.is_active
                JOIN club.football_locations l ON l.id=m.location_id AND l.city_id=m.city_id AND l.is_active
                WHERE m.organization_id=d.organization_id AND m.group_id=d.academy_group_id
                  AND m.scope_id=d.scope_id AND m.location_id=d.academy_location_id)
                THEN RETURN false; END IF;
              RETURN coalesce(club.admin_football_allowed(v_admin,v_role,d.organization_id,d.scope_id,d.academy_location_id,false),false);
            END $manager$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Use a reviewed forward migration to preserve location-scoped management access.");
}
