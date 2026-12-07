-- Called inside the existing disposable Academy attendance lifecycle transaction.
-- The fixture already has a scoped session, an imported present mark, a later
-- OS absent correction, a positive RSVP, and a player outside its roster.
CREATE FUNCTION pg_temp.check_mobile_coach_training_attendance(
  _staff text, _group text, _other_group text, _event text, _player text,
  _guest text, _site uuid
) RETURNS void LANGUAGE plpgsql AS $test$
DECLARE
  owner_id CONSTANT text := 'lefteria_fc_academy';
  phone CONSTANT text := '35799500874';
  actor uuid := gen_random_uuid();
  sid uuid := gen_random_uuid();
  expires timestamptz := date_trunc('second',clock_timestamp())+interval '1 hour';
  month_start date := (date_trunc('month',statement_timestamp() AT TIME ZONE 'Asia/Nicosia')-interval '1 month')::date;
  expected jsonb := jsonb_build_object('organization_id',owner_id,'month',to_char(month_start,'YYYY-MM'),
    'present',0,'absent',1,'sessions_with_marks',1);
  empty_report jsonb := expected || '{"absent":0,"sessions_with_marks":0}';
  result jsonb;
BEGIN
  INSERT INTO migration.staff_relationship_import_state(id,digest,roster_digest,source_commit,environment,staff_count,
    team_assignments_count,group_assignments_count,group_coaches_count,contacts_count,applied_at)
    VALUES('initial',repeat('b',64),repeat('a',64),repeat('a',40),'development',1,0,1,0,1,clock_timestamp());
  INSERT INTO migration.account_import_state(id,digest,roster_digest,staff_digest,source_commit,environment,
    exported_at,applied_at,counts_json,manifest_bytes)
    VALUES('initial',repeat('d',64),repeat('a',64),repeat('b',64),repeat('a',40),
      'development',clock_timestamp(),clock_timestamp(),'{}',decode('00','hex'));
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
    VALUES(actor,phone,'coach','CI Coach Attendance',true,'mobile',clock_timestamp());
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,staff_id,import_digest)
    VALUES('staff',_staff,'staff_own',phone,_staff,repeat('d',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(actor,_staff,'staff_own','coach',phone,'staff',true);
  INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
    VALUES(_staff,_group,owner_id,true,false,false,false);
  PERFORM identity.register_training_mobile_session(sid,actor,phone,'coach',expires);
  UPDATE club.calendar_items SET staff_day=month_start+2,staff_end_day=month_start+2 WHERE kind='training' AND id=_event;
  result:=club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start);
  IF result IS DISTINCT FROM expected THEN RAISE EXCEPTION 'Mobile override precedence or response shape: %',result; END IF;

  INSERT INTO club.calendar_item_guests(kind,event_id,player_id,organization_id) VALUES('training',_event,_guest,owner_id);
  INSERT INTO club.calendar_responses(collection,kind,event_id,player_id,organization_id,status,updated_at)
    VALUES('attendance','training',_event,_guest,owner_id,'present',clock_timestamp());
  IF club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start) IS DISTINCT FROM expected
    THEN RAISE EXCEPTION 'Out-of-group guest counted'; END IF;
  INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id) VALUES(owner_id,_guest,_group);
  expected:=expected||'{"present":1}';
  IF club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start) IS DISTINCT FROM expected
    THEN RAISE EXCEPTION 'Imported attendance for an eligible secondary-group player was lost or session double-counted'; END IF;

  UPDATE club.players SET is_transferred=true WHERE id=_guest;
  IF club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start) IS DISTINCT FROM
      (expected||'{"present":0}') THEN RAISE EXCEPTION 'Transferred player counted'; END IF;
  UPDATE club.players SET is_transferred=false WHERE id=_guest;
  INSERT INTO club.calendar_item_scopes(kind,event_id,scope_kind,record_id,organization_id,academy_group_id)
    VALUES('training',_event,'group',_other_group,owner_id,_other_group);
  IF club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start) IS DISTINCT FROM empty_report
    THEN RAISE EXCEPTION 'Partially assigned event counted'; END IF;
  DELETE FROM club.calendar_item_scopes WHERE kind='training' AND event_id=_event AND record_id=_other_group;
  UPDATE club.calendar_items SET is_cancelled=true WHERE kind='training' AND id=_event;
  IF club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start) IS DISTINCT FROM empty_report
    THEN RAISE EXCEPTION 'Cancelled event counted'; END IF;
  UPDATE club.calendar_items SET is_cancelled=false,staff_day=month_start-1,staff_end_day=month_start-1
    WHERE kind='training' AND id=_event;
  IF club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start) IS DISTINCT FROM empty_report
    THEN RAISE EXCEPTION 'Prior-month session counted'; END IF;
  UPDATE club.calendar_items SET staff_day=month_start+2,staff_end_day=month_start+2 WHERE kind='training' AND id=_event;

  -- The existing positive RSVP alone does not create a present or absent mark.
  UPDATE club.players SET is_transferred=true WHERE id IN (_guest,_player);
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
    is_active,is_archived,is_transferred,has_explicit_picker_fields)
    VALUES('ci_att_unmarked',owner_id,'CI unmarked',17,'Forward','Academy',_group,true,false,false,true);
  INSERT INTO club.calendar_responses(collection,kind,event_id,player_id,organization_id,status,updated_at)
    VALUES('availability','training',_event,'ci_att_unmarked',owner_id,'going',clock_timestamp());
  IF club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start) IS DISTINCT FROM empty_report
    THEN RAISE EXCEPTION 'Unmarked or RSVP-only attendance counted'; END IF;
  BEGIN
    PERFORM club.read_mobile_coach_training_attendance(sid,1,actor,phone,'parent',expires,month_start);
    RAISE EXCEPTION 'Non-coach role accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_mobile_coach_training_attendance(sid,2,actor,phone,'coach',expires,month_start);
    RAISE EXCEPTION 'Wrong mobile session generation accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start+1);
    RAISE EXCEPTION 'Non-month accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  UPDATE club.football_locations SET is_active=false WHERE id=_site;
  BEGIN
    PERFORM club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start);
    RAISE EXCEPTION 'Inactive territory accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.football_locations SET is_active=true WHERE id=_site;
  DELETE FROM club.staff_academy_groups WHERE staff_id=_staff AND academy_group_id=_group;
  BEGIN
    PERFORM club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start);
    RAISE EXCEPTION 'Removed assignment accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
    VALUES(_staff,_group,owner_id,true,false,false,false);
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=sid;
  BEGIN
    PERFORM club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,month_start);
    RAISE EXCEPTION 'Revoked session accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $test$;

-- This runs before the parent fixture seeds the calendar import.
DO $unavailable$
DECLARE
  actor uuid:=gen_random_uuid(); sid uuid:=gen_random_uuid();
  phone CONSTANT text:='35799500875';
  expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
BEGIN
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
    VALUES(actor,phone,'coach','CI Coach Before Import',true,'mobile',clock_timestamp());
  PERFORM identity.register_training_mobile_session(sid,actor,phone,'coach',expires);
  BEGIN
    PERFORM club.read_mobile_coach_training_attendance(sid,1,actor,phone,'coach',expires,DATE '2020-01-01');
    RAISE EXCEPTION 'An unavailable import returned totals';
  EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
END $unavailable$;
