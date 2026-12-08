\set ON_ERROR_STOP on
BEGIN;
DO $family_reports$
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
  result jsonb;receipt jsonb;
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

  INSERT INTO club.academy_player_private_profiles(player_id,organization_id,birth_date_override,updated_by)
    VALUES(child,owner_id,(today-interval '15 years'+interval '1 day')::date,admin_id);
  -- A previously created private coach observation must never appear in the family projection.
  INSERT INTO club.coach_feedback_drafts(id,organization_id,coach_identity_id,staff_id,player_id,observation,focus_point,language)
    VALUES(gen_random_uuid(),owner_id,coach,staff,child,'Private conversation','Private assessment','el');
  result:=club.read_mobile_family_child_progress(guardian_sid,1,guardian,parent_phone,'parent',expires,child);
  IF result<>jsonb_build_object('organization_id',owner_id,'player_id',child,
    'training_hub_eligible',true,'coach_reports','[]'::jsonb) THEN RAISE EXCEPTION 'Age 14 or private visibility failed: %',result; END IF;
  receipt:=club.publish_mobile_family_coach_report(coach_sid,1,coach,coach_phone,'coach',expires,owner_id,child,request_id,'For the family');
  IF club.publish_mobile_family_coach_report(coach_sid,1,coach,coach_phone,'coach',expires,owner_id,child,request_id,'For the family')<>receipt
    THEN RAISE EXCEPTION 'Duplicate retry'; END IF;
  BEGIN
    PERFORM club.publish_mobile_family_coach_report(coach_sid,1,coach,coach_phone,'coach',expires,owner_id,sibling,request_id,'Changed');
    RAISE EXCEPTION 'Request replayed against another child';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  result:=club.read_mobile_family_child_progress(guardian_sid,1,guardian,parent_phone,'parent',expires,child);
  IF jsonb_array_length(result->'coach_reports')<>1 OR result->'coach_reports'->0->>'text'<>'For the family'
    OR result->'coach_reports'->0->>'id'<>receipt->>'id' THEN RAISE EXCEPTION 'Published report missing'; END IF;
  result:=club.read_mobile_family_child_progress(guardian_sid,1,guardian,parent_phone,'parent',expires,sibling);
  IF result->'coach_reports'<>'[]'::jsonb OR (result->>'training_hub_eligible')::boolean
    THEN RAISE EXCEPTION 'Sibling disclosure or unknown birthday accepted'; END IF;
  UPDATE club.academy_player_private_profiles SET birth_date_override=(today-interval '15 years')::date WHERE player_id=child;
  result:=club.read_mobile_family_child_progress(guardian_sid,1,guardian,parent_phone,'parent',expires,child);
  IF (result->>'training_hub_eligible')::boolean OR jsonb_array_length(result->'coach_reports')<>1
    THEN RAISE EXCEPTION '15th birthday or family report eligibility wrong'; END IF;
  BEGIN
    PERFORM club.read_mobile_family_child_progress(unrelated_sid,1,unrelated,other_phone,'parent',expires,child);
    RAISE EXCEPTION 'Another parent read the report';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  DELETE FROM identity.mobile_record_links WHERE identity_id=guardian AND record_id=child;
  BEGIN
    PERFORM club.read_mobile_family_child_progress(guardian_sid,1,guardian,parent_phone,'parent',expires,child);
    RAISE EXCEPTION 'Removed guardian link still read the report';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  DELETE FROM club.staff_academy_groups WHERE staff_id=staff;
  BEGIN
    PERFORM club.publish_mobile_family_coach_report(coach_sid,1,coach,coach_phone,'coach',expires,owner_id,child,gen_random_uuid(),'No assignment');
    RAISE EXCEPTION 'Removed coach still published';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=guardian_sid;
  BEGIN
    PERFORM club.read_mobile_family_child_progress(guardian_sid,1,guardian,parent_phone,'parent',expires,sibling);
    RAISE EXCEPTION 'Revoked session read family data';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $family_reports$;
\ir athletic-goal-family-sharing-lifecycle.sql
ROLLBACK;
