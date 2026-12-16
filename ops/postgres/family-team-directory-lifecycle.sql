\set ON_ERROR_STOP on
BEGIN;
\ir family-team-messaging-checks.sql
\ir player-team-directory-checks.sql
\ir web-coach-family-report-checks.sql
DO $family_teams$
DECLARE
  coach uuid:=gen_random_uuid();guardian uuid:=gen_random_uuid();unrelated uuid:=gen_random_uuid();
  coach_sid uuid:=gen_random_uuid();guardian_sid uuid:=gen_random_uuid();unrelated_sid uuid:=gen_random_uuid();
  admin_id uuid:=gen_random_uuid(); request_id uuid:=gen_random_uuid();
  expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  owner_id CONSTANT text:='lefteria_fc_academy';
  coach_phone CONSTANT text:='35799500891';parent_phone CONSTANT text:='35799500892';other_phone CONSTANT text:='35799500893';
  child CONSTANT text:='ci-family-child';sibling CONSTANT text:='ci-family-sibling';
  team_group CONSTANT text:='ci-family-group';staff CONSTANT text:='ci-family-coach';
  result jsonb; remote_group CONSTANT text:='ci-family-other-group';
  player_actor uuid:=gen_random_uuid();
BEGIN
  INSERT INTO club.roster_import_state(id,digest,source_repository,source_commit,environment,
    teams_count,academy_groups_count,players_count,memberships_count,applied_at)
    VALUES('initial',repeat('a',64),'MikeCy-com/Lefteria-FC',repeat('a',40),'development',0,1,2,0,clock_timestamp());
  INSERT INTO migration.staff_relationship_import_state(id,digest,roster_digest,source_commit,environment,staff_count,
    team_assignments_count,group_assignments_count,group_coaches_count,contacts_count,applied_at)
    VALUES('initial',repeat('b',64),repeat('a',64),repeat('a',40),'development',1,0,1,0,1,clock_timestamp());
  INSERT INTO migration.account_import_state(id,digest,roster_digest,staff_digest,source_commit,environment,
    exported_at,applied_at,counts_json,manifest_bytes)
    VALUES('initial',repeat('c',64),repeat('a',64),repeat('b',64),repeat('a',40),'development',
      clock_timestamp(),clock_timestamp(),'{}',decode('00','hex'));
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(admin_id,'ci-family-report','Test data author','super_admin',true,'ci-not-a-real-login');
  INSERT INTO club.academy_groups(id,organization_id,name) VALUES(team_group,owner_id,'Test Group');
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
    is_active,is_archived,is_transferred,has_explicit_picker_fields)
    VALUES(child,owner_id,'Child One',4,'Defender','Academy',team_group,true,false,false,true),
          (sibling,owner_id,'Child Two',6,'Defender','Academy',team_group,true,false,false,true);
  INSERT INTO club.staff(id,name,job_role,team_type,is_active,is_archived,has_explicit_active,has_explicit_archived)
    VALUES(staff,'Assigned Coach','Youth Coach','Academy',true,false,true,true);
  INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
    VALUES(staff,team_group,owner_id,true,false,false,false);
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
    VALUES(coach,coach_phone,'coach','Coach',true,'mobile',clock_timestamp()),
          (guardian,parent_phone,'parent','Guardian',true,'mobile',clock_timestamp()),
          (unrelated,other_phone,'parent','Another parent',true,'mobile',clock_timestamp());
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,staff_id,import_digest)
    VALUES('staff',staff,'staff_own',coach_phone,NULL,staff,repeat('c',64)),
          ('players',child,'guardian',parent_phone,child,NULL,repeat('c',64)),
          ('players',sibling,'guardian',parent_phone,sibling,NULL,repeat('c',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(coach,staff,'staff_own','coach',coach_phone,'staff',true),
          (guardian,child,'guardian','parent',parent_phone,'players',true),
          (guardian,sibling,'guardian','parent',parent_phone,'players',false);
  PERFORM identity.register_training_mobile_session(coach_sid,coach,coach_phone,'coach',expires);
  PERFORM identity.register_training_mobile_session(guardian_sid,guardian,parent_phone,'parent',expires);
  PERFORM identity.register_training_mobile_session(unrelated_sid,unrelated,other_phone,'parent',expires);

  INSERT INTO club.academy_groups(id,organization_id,name) VALUES(remote_group,owner_id,'Other Group');
  INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id)
    VALUES(owner_id,child,team_group),(owner_id,sibling,remote_group);
  INSERT INTO club.academy_group_profiles(group_id,organization_id,banner_url,training_schedule,updated_by)
    VALUES(team_group,owner_id,'https://example.test/team-cover.png','Τετάρτη 16:00',admin_id);
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
    is_active,is_archived,is_transferred,has_explicit_picker_fields)
    VALUES('ci-team-outsider',owner_id,'Other squad',5,'Forward','Academy',remote_group,true,false,false,true);
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
    VALUES(player_actor,'35799500894','player','Team player',true,'mobile',clock_timestamp());
  INSERT INTO club.calendar_import_state(id,digest,roster_digest,source_commit,environment,time_zone,is_complete,
    exported_at,applied_at,counts_json,manifest_bytes)
    VALUES('initial',repeat('d',64),repeat('a',64),repeat('a',40),'development','Asia/Nicosia',true,
      clock_timestamp(),clock_timestamp(),'{"quarantined_rows":0}',decode('7b7d','hex'));
  INSERT INTO migration.calendar_source_documents(collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
    SELECT 'training_sessions',idx,repeat('d',64),'item','training','ci-team-training-'||idx,'{}'
      FROM generate_series(0,5) idx;
  INSERT INTO club.calendar_items(kind,id,organization_id,source_collection,source_ordinal,event_type,is_cancelled,
    is_archived,staff_day,staff_end_day,member_day,member_end_day,staff_projection_json,member_projection_json)
    SELECT 'training','ci-team-training-'||idx,owner_id,'training_sessions',idx,'training',idx=5,false,
      today,today,CASE WHEN idx=4 THEN NULL ELSE today+CASE WHEN idx=2 THEN 30 ELSE 0 END END,
      CASE WHEN idx=4 THEN NULL ELSE today+CASE WHEN idx=2 THEN 30 ELSE 0 END END,'{"title":"Hidden staff title"}',
      CASE WHEN idx=4 THEN NULL ELSE '{"title":"Member training","local_time":"16:30","location":"Team pitch"}'::jsonb END
      FROM generate_series(0,5) idx;
  INSERT INTO club.calendar_item_scopes(kind,event_id,organization_id,scope_kind,record_id,academy_group_id)
    SELECT 'training','ci-team-training-'||idx,owner_id,'group',team_group,team_group FROM generate_series(0,5) idx WHERE idx<>3;
  INSERT INTO club.calendar_item_scopes(kind,event_id,organization_id,scope_kind,record_id,academy_group_id)
    VALUES('training','ci-team-training-1',owner_id,'group',remote_group,remote_group),
          ('training','ci-team-training-3',owner_id,'group',remote_group,remote_group);
  INSERT INTO club.calendar_item_guests(kind,event_id,organization_id,player_id)
    VALUES('training','ci-team-training-3',owner_id,child);
  INSERT INTO club.calendar_responses(collection,kind,event_id,player_id,organization_id,status,actor_identity_id,updated_at)
    VALUES('availability','training','ci-team-training-0',child,owner_id,'going',guardian,clock_timestamp()),
          ('availability','training','ci-team-training-0',sibling,owner_id,'maybe',player_actor,clock_timestamp()),
          ('availability','training','ci-team-training-0','ci-team-outsider',owner_id,'going',unrelated,clock_timestamp()),
          ('attendance','training','ci-team-training-0',child,owner_id,'absent',NULL,clock_timestamp()),
          ('availability','training','ci-team-training-5',child,owner_id,'going',guardian,clock_timestamp());
  result:=club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,child,NULL,NULL);
  IF jsonb_array_length(result->'teams')<>1 OR result->'teams'->0<>jsonb_build_object(
    'id',team_group,'kind','academy_group','name','Test Group','banner_url','https://example.test/team-cover.png')
    THEN RAISE EXCEPTION 'Unexpected membership list %',result; END IF;
  result:=club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,child,'academy_group',team_group);
  IF result->>'training_schedule'<>'Τετάρτη 16:00' OR result->>'today'<>today::text OR
    jsonb_array_length(result->'roster')<>2 OR jsonb_array_length(result->'staff')<>1 OR
    jsonb_array_length(result->'activities')<>2 OR jsonb_array_length(result->'today_rsvps')<>2 OR
    result::text LIKE '%Other squad%' OR result::text LIKE '%Hidden staff title%' OR result::text LIKE '%ci-team-training-3%' OR
    NOT result->'today_rsvps' @> jsonb_build_array(jsonb_build_object('player_id',child,'status','going'))
    THEN RAISE EXCEPTION 'Wrong scoped projection %',result; END IF;
  PERFORM pg_temp.verify_player_team_directory(player_actor,'35799500894',child,owner_id,team_group,'academy_group',remote_group,sibling);
  UPDATE club.calendar_responses SET actor_identity_id=NULL WHERE collection='availability' AND player_id=child;
  UPDATE club.calendar_responses SET actor_identity_id=coach WHERE collection='availability' AND player_id=sibling;
  result:=club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,child,'academy_group',team_group);
  IF result->'today_rsvps'<>'[]'::jsonb THEN RAISE EXCEPTION 'Unproven actor or staff response disclosed'; END IF;
  BEGIN
    PERFORM club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,child,'academy_group',remote_group);
    RAISE EXCEPTION 'Used sibling membership to read another team';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_mobile_family_team(unrelated_sid,1,unrelated,other_phone,'parent',expires,child,NULL,NULL);
    RAISE EXCEPTION 'Unrelated guardian listed teams';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM pg_temp.verify_family_team_messaging(guardian,guardian_sid,parent_phone,unrelated,unrelated_sid,other_phone,expires,child,owner_id,team_group);
  UPDATE club.players SET primary_academy_group_id=NULL WHERE id=child;
  DELETE FROM club.player_academy_groups WHERE player_id=child;
  BEGIN
    PERFORM club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,child,'academy_group',team_group);
    RAISE EXCEPTION 'Removed membership remained available';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,child,NULL,NULL);
  IF result->'teams'<>'[]'::jsonb THEN RAISE EXCEPTION 'Missing empty membership state'; END IF;
  -- A direct guardian of a First Team player sees only that club team even when an Academy group has the same ID.
  INSERT INTO club.teams(id,organization_id,name) VALUES(team_group,'lefteria_fc','Senior Team');
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,team_id,
    is_active,is_archived,is_transferred,has_explicit_picker_fields)
    VALUES('ci-team-first-player','lefteria_fc','First player',10,'Forward','First Team',team_group,true,false,false,true);
  INSERT INTO club.staff_teams(staff_id,organization_id,team_id,from_plural,from_singular,from_admin)
    VALUES(staff,'lefteria_fc',team_group,false,false,true);
  INSERT INTO club.first_team_profiles(organization_id,team_id,banner_url,updated_by)
    VALUES('lefteria_fc',team_group,'https://example.test/first.png',admin_id);
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
    VALUES('players','ci-team-first-player','guardian',parent_phone,'ci-team-first-player',repeat('c',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(guardian,'ci-team-first-player','guardian','parent',parent_phone,'players',false);
  INSERT INTO migration.calendar_source_documents(collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
    VALUES('fixtures',0,repeat('d',64),'item','match','ci-first-team-match','{}');
  INSERT INTO club.calendar_items(kind,id,organization_id,source_collection,source_ordinal,event_type,is_cancelled,
    is_archived,staff_day,staff_end_day,member_day,member_end_day,staff_projection_json,member_projection_json)
    VALUES('match','ci-first-team-match','lefteria_fc','fixtures',0,'match',false,false,today+1,today+1,today+1,today+1,
      '{"title":"Staff-only match"}','{"title":"First Team v Guests","local_time":"12:00"}');
  INSERT INTO club.calendar_item_scopes(kind,event_id,organization_id,scope_kind,record_id,team_id)
    VALUES('match','ci-first-team-match','lefteria_fc','team',team_group,team_group);
  result:=club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,'ci-team-first-player','team',team_group);
  IF result->'team'<>jsonb_build_object('id',team_group,'kind','team','name','Senior Team','banner_url','https://example.test/first.png')
    OR jsonb_array_length(result->'roster')<>1 OR result->'roster'->0->>'id'<>'ci-team-first-player'
    OR jsonb_array_length(result->'activities')<>1 OR result->'activities'->0->>'title'<>'First Team v Guests'
    OR result->'training_schedule'<>'null'::jsonb OR jsonb_array_length(result->'staff')<>1
    THEN RAISE EXCEPTION 'First-team organization, technical staff or member schedule mismatch %',result; END IF;
  BEGIN
    PERFORM club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,'ci-team-first-player','academy_group',team_group);
    RAISE EXCEPTION 'First Team player matched Academy group via shared ID';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM pg_temp.verify_player_team_directory(player_actor,'35799500894','ci-team-first-player','lefteria_fc',team_group,'team',remote_group,NULL);
  PERFORM pg_temp.verify_web_family_reports(guardian,guardian_sid,parent_phone,expires,sibling,child,team_group,staff);
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=guardian_sid;
  BEGIN
    PERFORM club.read_mobile_family_team(guardian_sid,1,guardian,parent_phone,'parent',expires,child,NULL,NULL);
    RAISE EXCEPTION 'Revoked device read membership';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $family_teams$;
ROLLBACK;
