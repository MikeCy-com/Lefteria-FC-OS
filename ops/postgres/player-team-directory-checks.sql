-- Called only by the disposable family/team lifecycle fixture inside its rollback transaction.
CREATE FUNCTION pg_temp.verify_player_team_directory(_identity uuid,_phone text,_self text,_owner text,
  _team text,_kind text,_unrelated text,_peer text)
RETURNS void LANGUAGE plpgsql AS $check$
DECLARE
  sid uuid:=gen_random_uuid(); expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  result jsonb; primary_group text; primary_team text; memberships jsonb;
BEGIN
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
    VALUES('players',_self,'player_own',_phone,_self,repeat('c',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(_identity,_self,'player_own','player',_phone,'players',true);
  PERFORM identity.register_training_mobile_session(sid,_identity,_phone,'player',expires);
  result:=club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,NULL,NULL);
  IF result->>'identity_id'<>_identity::text OR result->>'player_id'<>_self OR result->>'organization_id'<>_owner
    OR NOT result->'teams' @> jsonb_build_array(jsonb_build_object('id',_team,'kind',_kind))
    THEN RAISE EXCEPTION 'Self team directory lost actor, player, owner or membership: %',result; END IF;
  result:=club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,_kind,_team);
  IF result->>'identity_id'<>_identity::text OR result->>'player_id'<>_self OR result->>'organization_id'<>_owner
    OR NOT result->'roster' @> jsonb_build_array(jsonb_build_object('id',_self))
    OR result ? 'today_rsvps' OR result::text ~* '(phone|guardian|private-guardian|Hidden staff title|Staff-only match)'
    OR (SELECT count(*) FROM jsonb_object_keys(result))<>9
    THEN RAISE EXCEPTION 'Unsafe or unbound own team projection: %',result; END IF;
  IF result->>'today'<>(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date::text
    THEN RAISE EXCEPTION 'Wrong club day'; END IF;
  IF EXISTS(SELECT 1 FROM jsonb_array_elements(result->'roster') r
    WHERE (SELECT array_agg(k ORDER BY k) FROM jsonb_object_keys(r) k)<>ARRAY['id','name','number','position'])
    THEN RAISE EXCEPTION 'Excess roster data'; END IF;
  BEGIN
    PERFORM club.read_mobile_player_team(sid,1,_identity,_phone,'parent',expires,_kind,_team);
    RAISE EXCEPTION 'Parent role entered player directory';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,_kind,_unrelated);
    RAISE EXCEPTION 'Other group or organization entered self team directory';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,'invalid',_team);
    RAISE EXCEPTION 'Invalid team kind accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  IF _peer IS NOT NULL THEN
    UPDATE club.players SET is_archived=true WHERE id=_peer;
    result:=club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,_kind,_team);
    IF result->'roster' @> jsonb_build_array(jsonb_build_object('id',_peer)) THEN RAISE EXCEPTION 'Archived teammate visible'; END IF;
    UPDATE club.players SET is_archived=false,is_transferred=true WHERE id=_peer;
    result:=club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,_kind,_team);
    IF result->'roster' @> jsonb_build_array(jsonb_build_object('id',_peer)) THEN RAISE EXCEPTION 'Transferred teammate visible'; END IF;
    UPDATE club.players SET is_transferred=false WHERE id=_peer;
    INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
      VALUES('players',_peer,'player_own',_phone,_peer,repeat('c',64));
    BEGIN
      INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
        VALUES(_identity,_peer,'player_own','player',_phone,'players',false);
      RAISE EXCEPTION 'Database allowed an ambiguous player self binding';
    EXCEPTION WHEN unique_violation THEN NULL; END;
    result:=club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,NULL,NULL);
    IF result->>'player_id'<>_self THEN RAISE EXCEPTION 'Rejected duplicate self binding changed player'; END IF;
    DELETE FROM identity.canonical_contact_bindings WHERE normalized_phone=_phone AND source_id=_peer AND kind='player_own';
  END IF;
  SELECT primary_academy_group_id,team_id INTO primary_group,primary_team FROM club.players WHERE id=_self;
  SELECT coalesce(jsonb_agg(to_jsonb(m)),'[]') INTO memberships FROM club.player_academy_groups m WHERE player_id=_self;
  UPDATE club.players SET primary_academy_group_id=NULL,team_id=NULL WHERE id=_self;
  DELETE FROM club.player_academy_groups WHERE player_id=_self;
  result:=club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,NULL,NULL);
  IF result->'teams'<>'[]'::jsonb THEN RAISE EXCEPTION 'Valid empty self-team state lost'; END IF;
  BEGIN
    PERFORM club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,_kind,_team);
    RAISE EXCEPTION 'Removed membership still visible';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.players SET primary_academy_group_id=primary_group,team_id=primary_team WHERE id=_self;
  INSERT INTO club.player_academy_groups SELECT * FROM jsonb_populate_recordset(NULL::club.player_academy_groups,memberships);
  UPDATE club.calendar_import_state SET is_complete=false,counts_json=jsonb_set(counts_json,'{quarantined_rows}','1') WHERE id='initial';
  BEGIN
    PERFORM club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,_kind,_team);
    RAISE EXCEPTION 'Incomplete calendar projection disclosed';
  EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
  UPDATE club.calendar_import_state SET is_complete=true,counts_json=jsonb_set(counts_json,'{quarantined_rows}','0') WHERE id='initial';
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=sid;
  BEGIN
    PERFORM club.read_mobile_player_team(sid,1,_identity,_phone,'player',expires,NULL,NULL);
    RAISE EXCEPTION 'Revoked session listed self teams';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  DELETE FROM identity.mobile_record_links WHERE identity_id=_identity AND record_id=_self AND kind='player_own';
  DELETE FROM identity.canonical_contact_bindings WHERE normalized_phone=_phone AND source_id=_self AND kind='player_own';
END $check$;
