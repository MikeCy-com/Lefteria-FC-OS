-- Included inside the disposable team lifecycle transaction.
CREATE FUNCTION pg_temp.verify_family_team_messaging(actor uuid,actor_sid uuid,actor_phone text,
  peer uuid,peer_sid uuid,peer_phone text,expires timestamptz,child text,owner_id text,team_group text)
RETURNS void LANGUAGE plpgsql AS $check$
DECLARE
  teammate CONSTANT text:='ci-team-child-peer'; v_key text; reply jsonb; invitation uuid;
BEGIN
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
    is_active,is_archived,is_transferred,has_explicit_picker_fields)
    VALUES(teammate,owner_id,'Teammate',10,'Forward','Academy',team_group,true,false,false,true);
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
    VALUES('players',teammate,'guardian',peer_phone,teammate,repeat('c',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(peer,teammate,'guardian','parent',peer_phone,'players',true);
  -- The general directory does not enable parent-to-parent invitations.
  IF club.mobile_private_pair_allowed(actor,actor_phone,'parent',expires,peer,owner_id,team_group)
    THEN RAISE EXCEPTION 'Parent conversation existed without an explicit action'; END IF;
  reply:=club.mobile_family_team_parent_message(actor_sid,1,actor,actor_phone,'parent',expires,child,owner_id,team_group,teammate,NULL);
  IF jsonb_array_length(reply->'parents')<>1 OR (reply->'parents'->0)-'key'-'name'<>'{}'::jsonb
    THEN RAISE EXCEPTION 'Guardian chooser shape wrong'; END IF;
  v_key:=reply->'parents'->0->>'key';
  IF v_key !~ '^[a-f0-9]{64}$' OR EXISTS(SELECT 1 FROM club.family_team_conversation_links)
    THEN RAISE EXCEPTION 'Lookup wrote state or exposed a raw recipient identifier'; END IF;
  BEGIN
    PERFORM club.mobile_family_team_parent_message(actor_sid,1,actor,actor_phone,'parent',expires,child,owner_id,'unrelated-group',teammate,v_key);
    RAISE EXCEPTION 'Scope replay was accepted'; EXCEPTION WHEN insufficient_privilege THEN NULL;
  END;
  reply:=club.mobile_family_team_parent_message(actor_sid,1,actor,actor_phone,'parent',expires,child,owner_id,team_group,teammate,v_key);
  invitation:=(reply->>'id')::uuid;
  IF reply->>'status'<>'pending' OR reply->>'partner_role'<>'parent' THEN RAISE EXCEPTION 'Invite skipped consent'; END IF;
  IF (club.mobile_family_team_parent_message(actor_sid,1,actor,actor_phone,'parent',expires,child,owner_id,team_group,teammate,v_key)->>'id')::uuid<>invitation
    THEN RAISE EXCEPTION 'Retry did not reuse invitation'; END IF;
  PERFORM club.respond_mobile_private_conversation(peer,peer_phone,'parent',expires,invitation,true);
  reply:=club.mobile_family_team_parent_message(actor_sid,1,actor,actor_phone,'parent',expires,child,owner_id,team_group,teammate,v_key);
  IF reply->>'status'<>'accepted' OR (reply->>'id')::uuid<>invitation THEN RAISE EXCEPTION 'Existing consented chat was lost'; END IF;
  UPDATE club.players SET is_transferred=true WHERE id=teammate;
  IF club.mobile_private_pair_allowed(actor,actor_phone,'parent',expires,peer,owner_id,team_group)
    THEN RAISE EXCEPTION 'Parent messaging survived the teammate transfer'; END IF;
END $check$;
