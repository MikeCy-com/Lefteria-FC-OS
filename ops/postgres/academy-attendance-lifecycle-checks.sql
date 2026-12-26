\set ON_ERROR_STOP on
-- Synthetic, isolated, rollback-only database lifecycle probe. No source data
-- or live user is modified; never run against the production DB.
BEGIN;
\ir mobile-coach-training-attendance-checks.sql
DO $attendance_lifecycle$
DECLARE
  v_owner constant text:='lefteria_fc_academy';
  v_actor uuid:=gen_random_uuid();
  v_digest text:=repeat('d',64);
  v_roster_digest text:=repeat('a',64);
  v_calendar_digest text:=repeat('c',64);
  v_group text:='ci_group_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_event text:='ci_training_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_player text:='ci_player_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_outsider text:='ci_outsider_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_result jsonb;
  v_row jsonb;
  v_coach uuid:=gen_random_uuid();v_coach_digest text:=repeat('9',64);
  v_staff text:='ci_attcoach_'||left(replace(gen_random_uuid()::text,'-',''),12);
  v_city uuid:=gen_random_uuid();v_site uuid:=gen_random_uuid();v_other_site uuid:=gen_random_uuid();v_scope uuid:=gen_random_uuid();
  v_foreign uuid:=gen_random_uuid();v_foreign_digest text:=repeat('e',64);
  v_other_group text:='ci_other_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_super uuid:=gen_random_uuid();v_super_digest text:=repeat('7',64);
  v_rsvp_event text:='ci_history_rsvp_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_cancel_event text:='ci_history_cancel_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_unknown_event text:='ci_history_unknown_'||left(replace(gen_random_uuid()::text,'-',''),16);
  v_history jsonb;v_old jsonb;v_rsvp jsonb;v_today date;
BEGIN
  INSERT INTO club.roster_import_state(
    id,digest,source_repository,source_commit,environment,
    teams_count,academy_groups_count,players_count,memberships_count,applied_at)
  VALUES('initial',v_roster_digest,'MikeCy-com/Lefteria-FC',
    repeat('a',40),'development',0,1,2,0,clock_timestamp());
  INSERT INTO club.academy_groups(id,organization_id,name)
    VALUES(v_group,v_owner,'Disposable U10');
  INSERT INTO club.players(
    id,organization_id,name,number,position,team_type,team_id,
    primary_academy_group_id,image_url,is_active,is_archived,
    is_transferred,has_explicit_picker_fields)
  VALUES
    (v_player,v_owner,'Test Academy Player',11,'Forward','Academy',NULL,
      v_group,NULL,true,false,false,true),
    (v_outsider,v_owner,'Unassigned Test Player',12,'Forward','Academy',NULL,
      NULL,NULL,true,false,false,true);

  INSERT INTO club.calendar_import_state(
    id,digest,roster_digest,source_commit,environment,time_zone,is_complete,
    exported_at,applied_at,counts_json,manifest_bytes)
  VALUES('initial',v_calendar_digest,v_roster_digest,
    repeat('b',40),'development','Asia/Nicosia',true,
    clock_timestamp(),clock_timestamp(),
    '{"quarantined_rows":0}'::jsonb,decode('7b7d','hex'));
  INSERT INTO migration.calendar_source_documents(
    collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
  VALUES
    ('training_sessions',0,v_calendar_digest,'item','training',
      v_event,'{"title":"CI training"}'),
    ('attendance',0,v_calendar_digest,'response','training',
      v_event,'{"status":"present"}'),
    ('availability',0,v_calendar_digest,'response','training',
      v_event,'{"status":"going"}');
  INSERT INTO club.calendar_items(
    kind,id,organization_id,source_collection,source_ordinal,
    event_type,status,is_cancelled,is_archived,cancel_reason,
    content_status,staff_day,staff_end_day,
    member_day,member_end_day,staff_projection_json,member_projection_json)
  VALUES('training',v_event,v_owner,'training_sessions',0,
    'training',NULL,false,false,NULL,NULL,
    DATE '2026-11-08',DATE '2026-11-08',
    NULL,NULL,'{"title":"Disposable Academy training"}'::jsonb,NULL);
  INSERT INTO club.calendar_item_scopes(
    kind,event_id,scope_kind,record_id,organization_id,team_id,academy_group_id)
  VALUES('training',v_event,'group',v_group,v_owner,NULL,v_group);
  INSERT INTO club.calendar_responses(
    collection,kind,event_id,player_id,organization_id,status,updated_at,
    actor_identity_id,source_ordinal)
  VALUES
    ('attendance','training',v_event,v_player,v_owner,
      'present',clock_timestamp(),NULL,0),
    ('availability','training',v_event,v_player,v_owner,
      'going',clock_timestamp(),NULL,0);
  INSERT INTO identity.admin_accounts(
    id,username,display_name,role,is_active,password_hash)
  VALUES(v_actor,'ci_attendance_'||left(replace(v_actor::text,'-',''),15),
    'CI Academy manager','manager',true,'ci_not_a_real_password_hash');
  INSERT INTO identity.admin_organization_grants(
    admin_account_id,organization_id) VALUES(v_actor,v_owner);
  INSERT INTO identity.admin_sessions(
    id,token_digest,admin_account_id,credential_digest,
    created_at,expires_at,revoked_at)
  VALUES(gen_random_uuid(),v_digest,v_actor,repeat('b',64),
    clock_timestamp(),clock_timestamp()+interval '1 hour',NULL);

  INSERT INTO club.football_cities(id,name,slug)
    VALUES(v_city,'CI Attendance City','ci-att-city-'||left(v_city::text,8));
  INSERT INTO club.football_locations(id,city_id,name,slug) VALUES
    (v_site,v_city,'CI Attendance Site','ci-att-site-'||left(v_site::text,8)),
    (v_other_site,v_city,'CI Attendance Sibling','ci-att-sibling-'||left(v_other_site::text,8));
  INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id)
    VALUES(v_scope,v_owner,v_city);
  INSERT INTO club.academy_groups(id,organization_id,name) VALUES(v_other_group,v_owner,'CI Other Group');
  INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
    VALUES(v_owner,v_group,v_city,v_site,v_scope),(v_owner,v_other_group,v_city,v_other_site,v_scope);
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(v_foreign,'ci_att_foreign_'||left(v_foreign::text,8),'CI Sibling Manager','manager',true,'ci_not_real');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(v_foreign,v_owner);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_foreign_digest,v_foreign,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role)
    VALUES(v_actor,v_site,'location_manager'),(v_foreign,v_other_site,'location_manager');
  v_result:=club.read_admin_calendar_month(v_digest,v_owner,DATE '2026-11-01');
  IF v_result->>'month'<>'2026-11' OR v_result->>'organization_id'<>v_owner
    OR jsonb_array_length(v_result->'events')<>1
    OR v_result->'events'->0->>'id'<>v_event
    OR v_result->'events'->0->'groups'->0->>'id'<>v_group OR strpos(v_result::text,v_player)>0
    OR jsonb_array_length(club.read_admin_calendar_month(v_foreign_digest,v_owner,DATE '2026-11-01')->'events')<>0
    OR jsonb_array_length(club.read_admin_calendar_month(v_digest,v_owner,DATE '2026-12-01')->'events')<>0 THEN
    RAISE EXCEPTION 'Dashboard calendar owner, site, month or projection mismatch';
  END IF;
  BEGIN
    PERFORM club.read_admin_academy_training_sessions(v_foreign_digest,v_owner,v_group,DATE '2026-11-01',DATE '2026-11-09');
    RAISE EXCEPTION 'foreign_attendance_list_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_admin_academy_training_attendance(v_foreign_digest,v_owner,v_event);
    RAISE EXCEPTION 'foreign_attendance_roster_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.record_admin_academy_training_attendance(v_foreign_digest,v_owner,v_event,v_player,'absent',0);
    RAISE EXCEPTION 'foreign_attendance_write_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  -- Shared multi-site events cannot expose all children to one site manager.
  INSERT INTO club.calendar_item_scopes(kind,event_id,scope_kind,record_id,organization_id,team_id,academy_group_id)
    VALUES('training',v_event,'group',v_other_group,v_owner,NULL,v_other_group);
  IF (club.read_admin_academy_training_sessions(v_digest,v_owner,v_group,DATE '2026-11-01',DATE '2026-11-09')->>'total')::integer<>0
    THEN RAISE EXCEPTION 'multi_site_event_list_exposed'; END IF;
  BEGIN
    PERFORM club.read_admin_academy_training_attendance(v_digest,v_owner,v_event);
    RAISE EXCEPTION 'multi_site_event_roster_exposed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  DELETE FROM club.calendar_item_scopes WHERE kind='training' AND event_id=v_event AND record_id=v_other_group;

  v_result:=club.read_admin_academy_training_sessions(
    v_digest,v_owner,v_group,DATE '2026-11-01',DATE '2026-11-09');
  IF (v_result->>'total')::integer<>1
    OR v_result->'sessions'->0->>'id'<>v_event THEN
    RAISE EXCEPTION 'Training session calendar did not match the Academy group';
  END IF;
  v_result:=club.read_admin_academy_training_attendance(
    v_digest,v_owner,v_event);
  v_row:=v_result->'players'->0;
  IF (v_result->>'total')::integer<>1
    OR v_row->>'player_id'<>v_player
    OR v_row->>'rsvp'<>'going'
    OR v_row->>'historical_attendance'<>'present'
    OR v_row->>'attendance_source'<>'legacy_import'
    OR (v_row->>'version')::integer<>0 THEN
    RAISE EXCEPTION 'Parent RSVP and actual historical attendance were conflated';
  END IF;
  BEGIN
    PERFORM club.record_admin_academy_training_attendance(
      v_digest,v_owner,v_event,v_outsider,'present',0);
    RAISE EXCEPTION 'Unassigned athlete was incorrectly marked present'
      USING ERRCODE='ZX001';
  EXCEPTION WHEN insufficient_privilege THEN NULL;
  END;
  v_result:=club.record_admin_academy_training_attendance(
    v_digest,v_owner,v_event,v_player,'absent',0);
  IF (v_result->>'changed')::boolean IS DISTINCT FROM true
     OR (v_result->>'version')::integer<>1 THEN
    RAISE EXCEPTION 'First actual attendance override not recorded';
  END IF;
  v_result:=club.record_admin_academy_training_attendance(
    v_digest,v_owner,v_event,v_player,'absent',0);
  IF (v_result->>'replay')::boolean IS DISTINCT FROM true THEN
    RAISE EXCEPTION 'Repeated physical absence incorrectly created an event';
  END IF;
  BEGIN
    PERFORM club.record_admin_academy_training_attendance(
      v_digest,v_owner,v_event,v_player,'present',0);
    RAISE EXCEPTION 'Stale attendance version silently overwrote another manager'
      USING ERRCODE='ZX002';
  EXCEPTION WHEN unique_violation THEN NULL;
  END;
  v_result:=club.record_admin_academy_training_attendance(
    v_digest,v_owner,v_event,v_player,'present',1);
  IF (v_result->>'changed')::boolean IS DISTINCT FROM true
     OR (v_result->>'version')::integer<>2 THEN
    RAISE EXCEPTION 'Versioned attendance correction did not commit';
  END IF;
  v_result:=club.read_admin_academy_training_attendance(
    v_digest,v_owner,v_event);
  v_row:=v_result->'players'->0;
  IF v_row->>'historical_attendance'<>'present'
    OR v_row->>'rsvp'<>'going'
    OR v_row->>'attendance'<>'present'
    OR v_row->>'attendance_source'<>'os_manager'
    OR (v_row->>'version')::integer<>2
    OR (SELECT count(*) FROM club.academy_training_attendance_events
        WHERE event_id=v_event AND player_id=v_player)<>2
    OR (SELECT status FROM club.calendar_responses
        WHERE collection='attendance' AND event_id=v_event
          AND player_id=v_player)<>'present' THEN
    RAISE EXCEPTION 'Corrected presence did not preserve source data and audit';
  END IF;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(v_coach,'ci_attcoach_'||left(v_coach::text,8),'CI Assigned Coach','coach',true,'ci_not_real');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(v_coach,v_owner);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_coach_digest,v_coach,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO club.staff(id,name,job_role,team_type,is_active,is_archived,has_explicit_active,has_explicit_archived)
    VALUES(v_staff,'CI Assigned Coach','Youth Coach','Academy',true,false,true,true);
  INSERT INTO identity.admin_staff_links(admin_account_id,staff_id) VALUES(v_coach,v_staff);
  INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
    VALUES(v_staff,v_group,v_owner,false,false,false,true);
  -- The web coach can read assigned training and fixtures, but no generic
  -- private events even when the host happens to be the coach's own group.
  INSERT INTO migration.calendar_source_documents(
    collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
    VALUES('events',0,v_calendar_digest,'item','event',v_event||'_private','{"title":"CI event"}'),
          ('fixtures',0,v_calendar_digest,'item','match',v_event||'_match','{"title":"CI match"}');
  INSERT INTO club.calendar_items(kind,id,organization_id,source_collection,source_ordinal,
    event_type,is_cancelled,is_archived,staff_day,staff_end_day,staff_projection_json)
    VALUES('event',v_event||'_private',v_owner,'events',0,'event',false,false,
      DATE '2026-12-01',DATE '2026-12-02','{"title":"Private calendar event"}'),
      ('match',v_event||'_match',v_owner,'fixtures',0,'match',false,false,
      DATE '2026-12-02',DATE '2026-12-02','{"title":"Assigned match"}');
  INSERT INTO club.calendar_item_scopes(kind,event_id,scope_kind,record_id,organization_id,team_id,academy_group_id)
    VALUES('event',v_event||'_private','group',v_group,v_owner,NULL,v_group),
          ('match',v_event||'_match','group',v_group,v_owner,NULL,v_group);
  v_result:=club.read_admin_calendar_month(v_coach_digest,v_owner,DATE '2026-12-01');
  IF jsonb_array_length(v_result->'events')<>1 OR v_result->'events'->0->>'kind'<>'match'
    OR jsonb_array_length(club.read_admin_calendar_month(v_digest,v_owner,DATE '2026-12-01')->'events')<>2 THEN
    RAISE EXCEPTION 'Dashboard calendar event kind permission mismatch';
  END IF;
  v_result:=club.read_admin_calendar_month(v_coach_digest,v_owner,DATE '2026-11-01');
  IF jsonb_array_length(v_result->'events')<>1 OR v_result->'events'->0->>'id'<>v_event THEN
    RAISE EXCEPTION 'Assigned coach calendar missing';
  END IF;
  INSERT INTO club.calendar_item_scopes(kind,event_id,scope_kind,record_id,organization_id,team_id,academy_group_id)
    VALUES('training',v_event,'group',v_other_group,v_owner,NULL,v_other_group);
  IF jsonb_array_length(club.read_admin_calendar_month(v_coach_digest,v_owner,DATE '2026-11-01')->'events')<>0
    OR jsonb_array_length(club.read_admin_calendar_month(v_digest,v_owner,DATE '2026-11-01')->'events')<>0 THEN
    RAISE EXCEPTION 'Shared calendar event crossed unassigned group';
  END IF;
  DELETE FROM club.calendar_item_scopes WHERE kind='training' AND event_id=v_event AND record_id=v_other_group;
  v_result:=club.read_admin_academy_training_attendance(v_coach_digest,v_owner,v_event);
  IF (v_result->>'total')::int<>1 OR v_result->'players'->0->>'player_id'<>v_player
    THEN RAISE EXCEPTION 'coach_attendance_roster_missing'; END IF;
  BEGIN
    PERFORM club.record_admin_academy_training_attendance(v_coach_digest,v_owner,v_event,v_outsider,'present',0);
    RAISE EXCEPTION 'coach_outsider_attendance_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  v_result:=club.record_admin_academy_training_attendance(v_coach_digest,v_owner,v_event,v_player,'absent',2);
  IF (v_result->>'version')::int<>3 OR (v_result->>'changed')::boolean IS DISTINCT FROM true
    THEN RAISE EXCEPTION 'coach_attendance_write_failed'; END IF;
  DELETE FROM club.staff_academy_groups WHERE staff_id=v_staff AND academy_group_id=v_group;
  IF jsonb_array_length(club.read_admin_calendar_month(v_coach_digest,v_owner,DATE '2026-11-01')->'events')<>0 THEN
    RAISE EXCEPTION 'Revoked coach calendar assignment retained';
  END IF;
  BEGIN
    PERFORM club.read_admin_academy_training_attendance(v_coach_digest,v_owner,v_event);
    RAISE EXCEPTION 'coach_removed_attendance_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.record_admin_academy_training_attendance(v_coach_digest,v_owner,v_event,v_player,'present',3);
    RAISE EXCEPTION 'coach_removed_attendance_write_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.football_locations SET is_active=false WHERE id=v_site;
  BEGIN
    PERFORM club.read_admin_academy_training_attendance(v_digest,v_owner,v_event);
    RAISE EXCEPTION 'inactive_attendance_site_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.football_locations SET is_active=true WHERE id=v_site;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp()
    WHERE token_digest=v_digest;
  BEGIN
    PERFORM club.read_admin_academy_training_attendance(v_digest,v_owner,v_event);
    RAISE EXCEPTION 'Revoked manager could still view Academy attendance'
      USING ERRCODE='ZX003';
  EXCEPTION WHEN insufficient_privilege THEN NULL;
  END;
  -- Exact-child history preserves corrected evidence across a group move.
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(v_super,'ci_history_'||left(v_super::text,8),'CI History Admin','super_admin',true,'ci_not_real');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(v_super,v_owner);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_super_digest,v_super,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO migration.calendar_source_documents(collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
    VALUES ('training_sessions',1,v_calendar_digest,'item','training',v_rsvp_event,'{}'),
           ('training_sessions',2,v_calendar_digest,'item','training',v_cancel_event,'{}'),
           ('training_sessions',3,v_calendar_digest,'item','training',v_unknown_event,'{}');
  INSERT INTO club.calendar_items(kind,id,organization_id,source_collection,source_ordinal,
    event_type,status,is_cancelled,is_archived,cancel_reason,content_status,staff_day,staff_end_day,
    member_day,member_end_day,staff_projection_json,member_projection_json)
    VALUES ('training',v_rsvp_event,v_owner,'training_sessions',1,'training',NULL,false,false,NULL,NULL,
      DATE '2026-11-09',DATE '2026-11-09',NULL,NULL,'{"title":"CI RSVP only"}',NULL),
      ('training',v_cancel_event,v_owner,'training_sessions',2,'training',NULL,true,false,NULL,NULL,
      DATE '2026-11-09',DATE '2026-11-09',NULL,NULL,'{"title":"CI cancelled"}',NULL),
      ('training',v_unknown_event,v_owner,'training_sessions',3,'training',NULL,false,false,NULL,NULL,
      DATE '2026-11-09',DATE '2026-11-09',NULL,NULL,'{"title":"CI no evidence"}',NULL);
  INSERT INTO club.calendar_item_scopes(kind,event_id,scope_kind,record_id,organization_id,team_id,academy_group_id)
    VALUES ('training',v_rsvp_event,'group',v_other_group,v_owner,NULL,v_other_group),
      ('training',v_cancel_event,'group',v_other_group,v_owner,NULL,v_other_group),
      ('training',v_unknown_event,'group',v_other_group,v_owner,NULL,v_other_group),
      ('training',v_event,'group',v_other_group,v_owner,NULL,v_other_group);
  INSERT INTO club.calendar_responses(collection,kind,event_id,player_id,organization_id,status,updated_at)
    VALUES ('availability','training',v_rsvp_event,v_player,v_owner,'going',clock_timestamp()),
           ('attendance','training',v_cancel_event,v_player,v_owner,'present',clock_timestamp());
  UPDATE club.players SET primary_academy_group_id=v_other_group WHERE organization_id=v_owner AND id=v_player;
  v_history:=club.read_admin_academy_player_attendance_history(v_super_digest,v_owner,v_player,DATE '2026-11-01',DATE '2026-11-30');
  SELECT row INTO v_old FROM jsonb_array_elements(v_history->'rows') row WHERE row->>'event_id'=v_event;
  SELECT row INTO v_rsvp FROM jsonb_array_elements(v_history->'rows') row WHERE row->>'event_id'=v_rsvp_event;
  IF v_history->>'player_id' IS DISTINCT FROM v_player OR jsonb_array_length(v_history->'rows')<>2
    OR v_old->>'attendance' IS DISTINCT FROM 'absent' OR v_old->>'attendance_source' IS DISTINCT FROM 'os_manager'
    OR v_old->>'rsvp' IS DISTINCT FROM 'going'
    OR v_rsvp->'attendance' IS DISTINCT FROM 'null'::jsonb
    OR v_rsvp->>'attendance_source' IS DISTINCT FROM 'not_recorded' OR v_rsvp->>'rsvp' IS DISTINCT FROM 'going'
    OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_history->'rows') row
      WHERE row ? 'player_id' OR row ? 'recorded_by' OR row ? 'actor_id')
  THEN RAISE EXCEPTION 'Recorded history lost corrected evidence, conflated RSVP, or duplicated an event'; END IF;
  IF jsonb_array_length(club.read_admin_academy_player_attendance_history(
      v_super_digest,v_owner,v_outsider,DATE '2026-11-01',DATE '2026-11-30')->'rows')<>0
  THEN RAISE EXCEPTION 'History leaked another player'; END IF;
  BEGIN
    PERFORM club.read_admin_academy_player_attendance_history(v_foreign_digest,v_owner,v_player,DATE '2026-11-01',DATE '2026-11-30');
    RAISE EXCEPTION 'Location manager received cross-group historical records';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_admin_academy_player_attendance_history(v_super_digest,'lefteria_fc',v_player,DATE '2026-11-01',DATE '2026-11-30');
    RAISE EXCEPTION 'Wrong organization was accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM club.read_admin_academy_player_attendance_history(v_super_digest,v_owner,v_player,DATE '2024-01-01',DATE '2026-11-30');
    RAISE EXCEPTION 'Oversized historical range accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  -- Exact Cyprus civil-day boundary. Reuse only the two disposable events
  -- already populated above. This does not infer a completion timestamp.
  v_today:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  UPDATE club.calendar_items SET staff_day=v_today,staff_end_day=v_today
    WHERE organization_id=v_owner AND kind='training' AND id IN(v_event,v_rsvp_event);
  v_history:=club.read_admin_academy_player_attendance_history(
    v_super_digest,v_owner,v_player,v_today-1,v_today+1);
  SELECT row INTO v_old FROM jsonb_array_elements(v_history->'rows') row WHERE row->>'event_id'=v_event;
  IF jsonb_array_length(v_history->'rows')<>1
    OR v_old->>'attendance' IS DISTINCT FROM 'absent'
    OR v_old->>'attendance_source' IS DISTINCT FROM 'os_manager'
    OR v_old->>'day' IS DISTINCT FROM v_today::text
    OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_history->'rows') row WHERE row->>'event_id'=v_rsvp_event)
  THEN RAISE EXCEPTION 'Same-day RSVP-only was included or actual mark was lost'; END IF;
  UPDATE club.calendar_items SET staff_day=v_today-1,staff_end_day=v_today-1
    WHERE organization_id=v_owner AND kind='training' AND id=v_rsvp_event;
  v_history:=club.read_admin_academy_player_attendance_history(
    v_super_digest,v_owner,v_player,v_today-1,v_today+1);
  SELECT row INTO v_rsvp FROM jsonb_array_elements(v_history->'rows') row WHERE row->>'event_id'=v_rsvp_event;
  IF jsonb_array_length(v_history->'rows')<>2
    OR v_rsvp->'attendance' IS DISTINCT FROM 'null'::jsonb
    OR v_rsvp->>'attendance_source' IS DISTINCT FROM 'not_recorded'
    OR v_rsvp->>'rsvp' IS DISTINCT FROM 'going'
  THEN RAISE EXCEPTION 'Past RSVP was lost or counted as actual attendance'; END IF;
  UPDATE club.calendar_items SET staff_end_day=v_today
    WHERE organization_id=v_owner AND kind='training' AND id=v_rsvp_event;
  UPDATE club.calendar_items SET staff_day=v_today+1,staff_end_day=v_today+1
    WHERE organization_id=v_owner AND kind='training' AND id=v_event;
  v_history:=club.read_admin_academy_player_attendance_history(
    v_super_digest,v_owner,v_player,v_today-1,v_today+1);
  IF jsonb_array_length(v_history->'rows')<>0
  THEN RAISE EXCEPTION 'Current-day-ending RSVP or future attendance reached history'; END IF;
  -- Restore the exact dates required by the existing mobile fixture.
  UPDATE club.calendar_items SET staff_day=DATE '2026-11-08',staff_end_day=DATE '2026-11-08'
    WHERE organization_id=v_owner AND kind='training' AND id=v_event;
  UPDATE club.calendar_items SET staff_day=DATE '2026-11-09',staff_end_day=DATE '2026-11-09'
    WHERE organization_id=v_owner AND kind='training' AND id=v_rsvp_event;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=v_super_digest;
  BEGIN
    PERFORM club.read_admin_academy_player_attendance_history(v_super_digest,v_owner,v_player,DATE '2026-11-01',DATE '2026-11-30');
    RAISE EXCEPTION 'Revoked session read history';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  -- Restore the original fixture for the existing mobile acceptance.
  UPDATE club.players SET primary_academy_group_id=v_group WHERE organization_id=v_owner AND id=v_player;
  DELETE FROM club.calendar_item_scopes WHERE kind='training' AND event_id=v_event AND record_id=v_other_group;
  PERFORM pg_temp.check_mobile_coach_training_attendance(
    v_staff,v_group,v_other_group,v_event,v_player,v_outsider,v_site);
END $attendance_lifecycle$;
ROLLBACK;
