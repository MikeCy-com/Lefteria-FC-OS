-- Runs before rollback in family-coach-report-lifecycle.sql, using its synthetic
-- Academy roster and verified identities. Create fresh sessions for this flow.
DO $goal_sharing$
DECLARE
  owner_id constant text:='lefteria_fc_academy';
  child constant text:='ci-family-child';
  sibling constant text:='ci-family-sibling';
  admin_digest constant text:=repeat('d',64);
  parent_phone constant text:='35799500892';
  player_phone constant text:='35799500894';
  manager_id uuid:=gen_random_uuid();
  admin_id uuid; parent_id uuid; player_identity uuid:=gen_random_uuid();
  parent_sid uuid:=gen_random_uuid(); player_sid uuid:=gen_random_uuid();
  expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  goal uuid; receipt jsonb; result jsonb; expected jsonb;
  release_id uuid:=gen_random_uuid(); withdraw_id uuid:=gen_random_uuid();
BEGIN
  SELECT id INTO STRICT admin_id FROM identity.admin_accounts WHERE username='ci-family-report';
  SELECT id INTO STRICT parent_id FROM identity.mobile_identities WHERE normalized_phone=parent_phone;
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(admin_id,owner_id);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),admin_digest,admin_id,repeat('8',64),clock_timestamp(),expires);
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(parent_id,child,'guardian','parent',parent_phone,'players',true);
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
    VALUES(player_identity,player_phone,'player','Synthetic athlete',true,'mobile',clock_timestamp());
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
    VALUES('players',child,'player_own',player_phone,child,repeat('c',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(player_identity,child,'player_own','player',player_phone,'players',true);
  PERFORM identity.register_training_mobile_session(parent_sid,parent_id,parent_phone,'parent',expires);
  PERFORM identity.register_training_mobile_session(player_sid,player_identity,player_phone,'player',expires);

  result:=club.create_admin_player_development_goal(admin_digest,owner_id,child,gen_random_uuid(),
    'First touch','Internal description','technical','2027-03-01',NULL);
  goal:=(result->>'id')::uuid;
  result:=club.read_mobile_athletic_goals(parent_sid,1,parent_id,parent_phone,'parent',expires,child);
  IF result->'goals' IS DISTINCT FROM '[]'::jsonb THEN RAISE EXCEPTION 'New goal visible before explicit release'; END IF;

  receipt:=club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,release_id,1,0,true);
  IF receipt->'shared' IS DISTINCT FROM 'true'::jsonb OR receipt->'sharing_version' IS DISTINCT FROM '1'::jsonb
    OR club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,release_id,1,0,true) IS DISTINCT FROM receipt
    THEN RAISE EXCEPTION 'Unexpected goal release or exact retry'; END IF;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(manager_id,'ci-goal-visibility-manager','Test manager','manager',true,'ci-not-a-login');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(manager_id,owner_id);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),repeat('e',64),manager_id,repeat('7',64),clock_timestamp(),expires);
  BEGIN
    PERFORM club.set_admin_goal_family_share(repeat('e',64),owner_id,child,goal,gen_random_uuid(),1,1,false);
    RAISE EXCEPTION 'Read-only manager changed publication';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.set_admin_goal_family_share(admin_digest,'lefteria_fc',child,goal,gen_random_uuid(),1,1,false);
    RAISE EXCEPTION 'Other organization changed publication';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  expected:=jsonb_build_array(jsonb_build_object('id',goal,'title','First touch','target_date','2027-03-01',
    'progress',0,'status','active'));
  result:=club.read_mobile_athletic_goals(parent_sid,1,parent_id,parent_phone,'parent',expires,child);
  IF result IS DISTINCT FROM jsonb_build_object('identity_id',parent_id,'organization_id',owner_id,'player_id',child,'goals',expected)
    THEN RAISE EXCEPTION 'Parent did not receive the exact released fields'; END IF;
  result:=club.read_mobile_athletic_goals(player_sid,1,player_identity,player_phone,'player',expires,NULL);
  IF result IS DISTINCT FROM jsonb_build_object('identity_id',player_identity,'organization_id',owner_id,'player_id',child,'goals',expected)
    THEN RAISE EXCEPTION 'Self athlete did not receive the exact released fields'; END IF;
  result:=club.read_mobile_athletic_goals(parent_sid,1,parent_id,parent_phone,'parent',expires,sibling);
  IF result->'goals' IS DISTINCT FROM '[]'::jsonb THEN RAISE EXCEPTION 'Sibling saw a different child goal'; END IF;
  BEGIN
    PERFORM club.read_mobile_athletic_goals(player_sid,1,player_identity,player_phone,'player',expires,sibling);
    RAISE EXCEPTION 'Player supplied an arbitrary target';
  EXCEPTION WHEN insufficient_privilege OR invalid_parameter_value THEN NULL; END;

  PERFORM club.update_admin_player_development_goal(admin_digest,owner_id,child,goal,gen_random_uuid(),1,30,false,'Staff-only change');
  result:=club.read_mobile_athletic_goals(player_sid,1,player_identity,player_phone,'player',expires,NULL);
  IF result->'goals' IS DISTINCT FROM '[]'::jsonb THEN RAISE EXCEPTION 'Private revision inherited release'; END IF;
  PERFORM club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,gen_random_uuid(),2,1,true);
  result:=club.read_mobile_athletic_goals(parent_sid,1,parent_id,parent_phone,'parent',expires,child);
  IF result->'goals' IS DISTINCT FROM jsonb_set(expected,'{0,progress}','30'::jsonb)
    THEN RAISE EXCEPTION 'Re-release included stale or private goal details'; END IF;
  PERFORM club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,withdraw_id,2,2,false);
  BEGIN
    PERFORM club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,gen_random_uuid(),2,2,true);
    RAISE EXCEPTION 'Stale release overwrote withdrawal';
  EXCEPTION WHEN serialization_failure OR unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,release_id,1,0,true);
    RAISE EXCEPTION 'Replaying an old release undid a later decision';
  EXCEPTION WHEN serialization_failure OR unique_violation THEN NULL; END;
  result:=club.read_mobile_athletic_goals(parent_sid,1,parent_id,parent_phone,'parent',expires,child);
  IF result->'goals' IS DISTINCT FROM '[]'::jsonb THEN RAISE EXCEPTION 'Withdrawn goal still visible'; END IF;
  PERFORM club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,gen_random_uuid(),2,3,true);
  DELETE FROM identity.mobile_record_links WHERE identity_id=parent_id AND record_id=child;
  BEGIN
    PERFORM club.read_mobile_athletic_goals(parent_sid,1,parent_id,parent_phone,'parent',expires,child);
    RAISE EXCEPTION 'Former guardian retained access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM club.update_admin_player_development_goal(admin_digest,owner_id,child,goal,gen_random_uuid(),2,30,true,'Archive');
  result:=club.read_mobile_athletic_goals(player_sid,1,player_identity,player_phone,'player',expires,NULL);
  IF result->'goals' IS DISTINCT FROM '[]'::jsonb THEN RAISE EXCEPTION 'Archived goal remained visible'; END IF;
  BEGIN
    PERFORM club.set_admin_goal_family_share(admin_digest,owner_id,child,goal,gen_random_uuid(),3,4,true);
    RAISE EXCEPTION 'Archived goal could be released';
  EXCEPTION WHEN serialization_failure OR unique_violation THEN NULL; END;
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=player_sid;
  BEGIN
    PERFORM club.read_mobile_athletic_goals(player_sid,1,player_identity,player_phone,'player',expires,NULL);
    RAISE EXCEPTION 'Revoked player session retained access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $goal_sharing$;
