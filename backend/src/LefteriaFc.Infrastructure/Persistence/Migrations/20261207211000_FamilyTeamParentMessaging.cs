using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207211000_FamilyTeamParentMessaging")]
public sealed class FamilyTeamParentMessaging : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.family_team_conversation_links (
              guardian_a uuid NOT NULL REFERENCES identity.mobile_identities(id),
              guardian_b uuid NOT NULL REFERENCES identity.mobile_identities(id),
              organization_id varchar(32) NOT NULL,team_id varchar(128) NOT NULL,
              player_a varchar(128) NOT NULL,player_b varchar(128) NOT NULL,
              CHECK (guardian_a<guardian_b AND player_a<>player_b),
              FOREIGN KEY(organization_id,player_a) REFERENCES club.players(organization_id,id),
              FOREIGN KEY(organization_id,player_b) REFERENCES club.players(organization_id,id),
              PRIMARY KEY(guardian_a,guardian_b,organization_id,team_id,player_a,player_b)
            );
            REVOKE ALL ON TABLE club.family_team_conversation_links FROM PUBLIC;
            CREATE FUNCTION club.family_team_parent_choices(_actor uuid,_phone text,_child text,_owner text,_team text,_player text)
            RETURNS TABLE(peer uuid,choice_key text,peer_name text)
            LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $choices$
              SELECT DISTINCT i.id,encode(sha256(convert_to(jsonb_build_array(_actor,_child,_owner,_team,_player,i.id)::text,'UTF8')),'hex'),i.display_name::text
              FROM (
                SELECT b.normalized_phone FROM identity.canonical_contact_bindings b
                  WHERE b.collection='players' AND b.kind='guardian' AND b.source_id=_player AND b.player_id=_player
                UNION
                SELECT c.normalized_phone FROM academy_intake.registration_placements r
                  JOIN identity.academy_guardian_otp_claims c ON c.registration_id=r.registration_id
                  WHERE r.player_id=_player AND r.organization_id=_owner
              ) candidate
              JOIN identity.mobile_identities i ON i.normalized_phone=candidate.normalized_phone
              WHERE i.is_active AND i.role='parent' AND i.id<>_actor AND i.normalized_phone<>_phone AND _player<>_child
                AND EXISTS (SELECT 1 FROM club.mobile_family_child_teams(_actor,_phone,_child) t
                  WHERE t.id=_team AND t.organization_id=_owner)
                AND NOT EXISTS (SELECT 1 FROM club.direct_mobile_family_child(_actor,_phone,_player))
                AND EXISTS (SELECT 1 FROM club.mobile_family_child_teams(i.id,i.normalized_phone,_player) t
                  WHERE t.id=_team AND t.organization_id=_owner)
            $choices$;
            REVOKE ALL ON FUNCTION club.family_team_parent_choices(uuid,text,text,text,text,text) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION club.mobile_private_pair_allowed(
                _actor uuid,_phone text,_role text,_expires timestamptz,
                _other uuid,_organization text,_group text)
              RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
              SET search_path=pg_catalog,pg_temp AS $private_pair$
              DECLARE v_other identity.mobile_identities%ROWTYPE;
              BEGIN
                -- Exclude every player and fan identity, including First Team
                -- players without independently verified adult eligibility.
                IF _actor IS NULL OR _other IS NULL OR _actor=_other
                   OR _role NOT IN ('parent','coach','management')
                   OR _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
                   OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128 THEN
                  RETURN false;
                END IF;
                SELECT * INTO v_other FROM identity.mobile_identities
                  WHERE id=_other AND is_active AND role IN ('parent','coach','management');
                IF NOT FOUND THEN
                  RETURN false;
                END IF;
                IF _role='parent' AND v_other.role='parent' THEN
                  RETURN EXISTS (
                    SELECT 1 FROM club.family_team_conversation_links link
                    JOIN identity.mobile_identities self ON self.id=_actor AND self.normalized_phone=_phone AND self.is_active AND self.role='parent'
                    WHERE link.organization_id=_organization AND link.team_id=_group AND _expires>statement_timestamp()
                      AND ((link.guardian_a=_actor AND link.guardian_b=_other) OR (link.guardian_b=_actor AND link.guardian_a=_other))
                      AND EXISTS (SELECT 1 FROM club.mobile_family_child_teams(_actor,_phone,
                          CASE WHEN link.guardian_a=_actor THEN link.player_a ELSE link.player_b END) t
                        WHERE t.organization_id=_organization AND t.id=_group)
                      AND EXISTS (SELECT 1 FROM club.mobile_family_child_teams(_other,v_other.normalized_phone,
                          CASE WHEN link.guardian_b=_other THEN link.player_b ELSE link.player_a END) t
                        WHERE t.organization_id=_organization AND t.id=_group));
                END IF;
                -- The inviter AND recipient must still belong to exactly this
                -- canonical FC/Academy group. A displayed contact/role is NOT
                -- a grant; the actual write repeats this guard.
                RETURN EXISTS(SELECT 1 FROM jsonb_array_elements(
                  club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
                ) AS g(value)
                  WHERE g.value->>'organization_id'=_organization
                    AND g.value->>'id'=_group)
                AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                  club.read_mobile_chat_groups(v_other.id,v_other.normalized_phone,
                    v_other.role,statement_timestamp()+interval '1 minute')->'groups'
                ) AS g(value)
                  WHERE g.value->>'organization_id'=_organization
                    AND g.value->>'id'=_group);
              EXCEPTION WHEN SQLSTATE '42501' OR SQLSTATE '55000' OR SQLSTATE '54000'
                THEN RETURN false;
              END $private_pair$;

      CREATE OR REPLACE FUNCTION club.read_mobile_private_contacts(
                _actor uuid,_phone text,_role text,_expires timestamptz,
                _organization text,_group text)
              RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
              SET search_path=pg_catalog,pg_temp AS $private_contacts$
              DECLARE v_items jsonb;
              BEGIN
                IF _role NOT IN ('parent','coach','management') OR NOT EXISTS(
                  SELECT 1 FROM jsonb_array_elements(
                    club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
                  ) AS g(value) WHERE g.value->>'organization_id'=_organization
                    AND g.value->>'id'=_group) THEN
                  RAISE EXCEPTION 'private_contact_denied' USING ERRCODE='42501';
                END IF;
                SELECT coalesce(jsonb_agg(jsonb_build_object(
                  'id',contact.id,'name',contact.display_name,'role',contact.role)
                  ORDER BY contact.display_name COLLATE "C",contact.id),'[]'::jsonb)
                  INTO v_items
                FROM (SELECT i.id,i.display_name,i.role
                  FROM identity.mobile_identities i
                  WHERE i.id<>_actor AND i.is_active
                    AND i.role IN ('parent','coach','management') AND NOT (_role='parent' AND i.role='parent')
                    AND club.mobile_private_pair_allowed(
                      _actor,_phone,_role,_expires,i.id,_organization,_group)
                  ORDER BY i.display_name COLLATE "C",i.id LIMIT 101
                ) contact;
                IF jsonb_array_length(v_items)>100 THEN
                  RAISE EXCEPTION 'private_directory_too_large' USING ERRCODE='54000';
                END IF;
                RETURN jsonb_build_object('contacts',v_items);
              END $private_contacts$;

      CREATE FUNCTION club.mobile_family_team_parent_message(_sid uuid,_generation bigint,_actor uuid,_phone text,_role text,
              _expires timestamptz,_child text,_owner text,_team text,_player text,_key text)
            RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $message$
            DECLARE v_peer uuid; v_reply jsonb; v_conversation club.app_private_conversations%ROWTYPE;
            BEGIN
              PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
              IF _role<>'parent' OR _child=_player OR NOT EXISTS(
                SELECT 1 FROM club.mobile_family_child_teams(_actor,_phone,_child) t WHERE t.id=_team AND t.organization_id=_owner
              ) THEN RAISE EXCEPTION 'family_team_denied' USING ERRCODE='42501'; END IF;
              IF _key IS NULL THEN
                SELECT jsonb_build_object('parents',coalesce(jsonb_agg(jsonb_build_object('key',c.choice_key,'name',c.peer_name)
                  ORDER BY c.peer_name,c.choice_key),'[]'::jsonb)) INTO v_reply
                  FROM club.family_team_parent_choices(_actor,_phone,_child,_owner,_team,_player) c;
              ELSE
                SELECT c.peer INTO STRICT v_peer FROM club.family_team_parent_choices(_actor,_phone,_child,_owner,_team,_player) c
                  WHERE c.choice_key=_key;
                PERFORM pg_advisory_xact_lock(hashtextextended('family-team-invite:'||least(_actor,v_peer)::text||greatest(_actor,v_peer)::text||_owner||_team,0));
                INSERT INTO club.family_team_conversation_links(guardian_a,guardian_b,organization_id,team_id,player_a,player_b)
                  VALUES(least(_actor,v_peer),greatest(_actor,v_peer),_owner,_team,CASE WHEN _actor<v_peer THEN _child ELSE _player END,
                    CASE WHEN _actor<v_peer THEN _player ELSE _child END) ON CONFLICT DO NOTHING;
                IF NOT club.mobile_private_pair_allowed(_actor,_phone,'parent',_expires,v_peer,_owner,_team) THEN
                  RAISE EXCEPTION 'family_team_denied' USING ERRCODE='42501'; END IF;
                SELECT c.* INTO v_conversation FROM club.app_private_conversations c WHERE c.organization_id=_owner AND c.context_group_id=_team
                  AND least(c.requested_by,c.invited_identity_id)=least(_actor,v_peer) AND greatest(c.requested_by,c.invited_identity_id)=greatest(_actor,v_peer)
                  AND c.status IN ('accepted','pending') FOR SHARE;
                IF FOUND THEN v_reply:=club.private_conversation_json(v_conversation,_actor);
                ELSE v_reply:=club.request_mobile_private_conversation(_actor,_phone,'parent',_expires,_owner,_team,v_peer); END IF;
              END IF;
              PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
              RETURN v_reply;
            EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'family_team_denied' USING ERRCODE='42501';
            END $message$;
            REVOKE ALL ON FUNCTION club.mobile_family_team_parent_message(uuid,bigint,uuid,text,text,timestamptz,text,text,text,text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Use a reviewed forward migration to preserve family conversation history and consent.");
}
