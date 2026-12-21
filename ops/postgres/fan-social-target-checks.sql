-- Included by fan-social-checks.sql in its rollback transaction.
DO $targets$
DECLARE
  fan uuid:=gen_random_uuid(); player_actor uuid:=gen_random_uuid(); sid uuid:=gen_random_uuid(); member uuid:=gen_random_uuid();
  ph text:='35799075121'; expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  public_player text:='ci-social-public-player'; other_player text:='ci-social-other-player';
  private_player text:='ci-social-private-player'; young_player text:='ci-social-young-player'; academy_player text:='ci-social-academy-player';
  mismatched_player text:='ci-social-mismatched-player';
  snapshot integer:=99541; result jsonb; birth text;
BEGIN
  IF EXISTS(SELECT 1 FROM public_sections.current) OR EXISTS(SELECT 1 FROM club.roster_import_state)
    OR EXISTS(SELECT 1 FROM migration.account_import_state) THEN RAISE EXCEPTION 'empty disposable roster required'; END IF;
  INSERT INTO club.roster_import_state(id,digest,source_repository,source_commit,environment,teams_count,academy_groups_count,players_count,memberships_count,applied_at)
    VALUES('initial',repeat('c',64),'MikeCy-com/Lefteria-FC',repeat('c',40),'development',0,0,6,0,now());
  INSERT INTO migration.staff_relationship_import_state(id,digest,roster_digest,source_commit,environment,staff_count,
    team_assignments_count,group_assignments_count,group_coaches_count,contacts_count,applied_at)
    VALUES('initial',repeat('d',64),repeat('c',64),repeat('c',40),'development',0,0,0,0,0,now());
  INSERT INTO migration.account_import_state(id,digest,roster_digest,staff_digest,source_commit,environment,exported_at,applied_at,counts_json,manifest_bytes)
    VALUES('initial',repeat('e',64),repeat('c',64),repeat('d',64),repeat('c',40),'development',now(),now(),'{}',decode('7b7d','hex'));
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,is_active,is_archived,is_transferred,has_explicit_picker_fields) VALUES
    (public_player,'lefteria_fc','Public Player',1,'Forward','First Team',true,false,false,true),
    (other_player,'lefteria_fc','Another Player',2,'Forward','First Team',true,false,false,true),
    (private_player,'lefteria_fc','Private Player',3,'Forward','First Team',true,false,false,true),
    (young_player,'lefteria_fc','Young Player',4,'Forward','First Team',true,false,false,true),
    (academy_player,'lefteria_fc_academy','Academy Player',5,'Forward','Academy',true,false,false,true),
    (mismatched_player,'lefteria_fc','Wrong Team Type',6,'Forward','Academy',true,false,false,true);
  INSERT INTO migration.roster_source_documents(collection,source_id,import_digest,source_json)
    SELECT 'players',p.id,repeat('c',64),jsonb_build_object('id',p.id,'date_of_birth',CASE WHEN p.id=young_player
      THEN (CURRENT_DATE-interval '12 years')::date::text ELSE '1984-05-01' END)::text
    FROM club.players p WHERE p.id IN(public_player,other_player,private_player,young_player,academy_player,mismatched_player);
  INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
    VALUES('initial',repeat('f',64),'MikeCy-com/Lefteria-FC',repeat('c',40),'development',0,0,now());
  INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,source_commit,environment,
    exported_at,applied_at,documents_count,sources_count,issues_count)
    VALUES(snapshot,repeat('a',64),repeat('f',64),'MikeCy-com/Lefteria-FC',repeat('c',40),'development',now(),now(),5,0,0);
  INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
    SELECT snapshot,'player',p.organization_id,p.id,jsonb_build_object('id',p.id,'organization_id',p.organization_id,'name',p.name,'position',p.position,'team_type',p.team_type),p.number
    FROM club.players p WHERE p.id IN(public_player,other_player,young_player,academy_player,mismatched_player);
  INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',snapshot);
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,birthday,is_active,platform,created_at) VALUES
    (fan,ph,'fan','Private Fan Name',DATE '1984-05-01',true,'mobile',now()),
    (player_actor,ph,'player','Private Player Login',NULL,true,'mobile',now());
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
    VALUES('players',public_player,'player_own',ph,public_player,repeat('e',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(player_actor,public_player,'player_own','player',ph,'players',true);
  INSERT INTO club.fan_community_profiles(identity_id,handle,display_name,revision) VALUES(fan,'community-player','Player alias',1);
  INSERT INTO club.fan_network_members(identity_id,member_id,state,submitted_profile_revision,submitted_handle,submitted_name,submitted_bio,
    reviewed_adult,discoverable,allow_follows,revision) VALUES(fan,member,'listed',1,'community-player','Player alias','',true,true,true,1);
  PERFORM identity.register_training_mobile_session(sid,fan,ph,'fan',expires);

  -- A canonical own link plus a self-reported adult fan DOB must not resolve unknown/invalid imported player age.
  FOREACH birth IN ARRAY ARRAY[NULL::text,'invalid','2000-02-31'] LOOP
    UPDATE migration.roster_source_documents SET source_json=jsonb_build_object('id',public_player,'date_of_birth',birth)::text
      WHERE collection='players' AND source_id=public_player;
    IF club.fan_social_player_eligible(public_player) IS DISTINCT FROM false
      OR club.fan_social_owns_player(fan,public_player) IS DISTINCT FROM false THEN RAISE EXCEPTION 'unknown player age not false'; END IF;
    IF club.fan_social_targets(sid,1,fan,ph,'fan',expires,'follow','player',public_player,NULL,NULL,NULL,NULL) IS NOT NULL
      THEN RAISE EXCEPTION 'unknown-age public player follow accepted'; END IF;
    BEGIN PERFORM club.fan_social_targets(sid,1,fan,ph,'fan',expires,'link_player','player',public_player,NULL,NULL,NULL,true);
      RAISE EXCEPTION 'unknown-age canonical link published'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  UPDATE migration.roster_source_documents SET source_json=jsonb_build_object('id',public_player,'date_of_birth','1984-05-01')::text
    WHERE collection='players' AND source_id=public_player;
  IF club.fan_social_player_eligible(public_player) IS NOT TRUE OR club.fan_social_owns_player(fan,public_player) IS NOT TRUE
    THEN RAISE EXCEPTION 'eligible canonical adult lost'; END IF;
  result:=club.fan_social_targets(sid,1,fan,ph,'fan',expires,'list','player',NULL,'','discover',0,NULL);
  IF jsonb_array_length(result->'items')<>2 OR result::text ~ '(Private Player|Young Player|Academy Player|Wrong Team Type|Private Fan Name|birthday|normalized_phone)'
    OR result#>>'{items,0,member_id}' IS NOT NULL OR result#>>'{items,1,member_id}' IS NOT NULL
    THEN RAISE EXCEPTION 'player discovery exposed protected or implicit linked identity'; END IF;
  IF club.fan_social_targets(sid,1,fan,ph,'fan',expires,'follow','player',mismatched_player,NULL,NULL,NULL,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'FC organization bypassed first-team type'; END IF;
  UPDATE public_sections.documents SET data_json=data_json||'{"team_type":"Academy"}'::jsonb WHERE snapshot_version=snapshot AND id=public_player AND kind='player';
  IF club.fan_social_player_eligible(public_player) IS DISTINCT FROM false THEN RAISE EXCEPTION 'published team type ignored'; END IF;
  UPDATE public_sections.documents SET data_json=data_json||'{"team_type":"First Team"}'::jsonb WHERE snapshot_version=snapshot AND id=public_player AND kind='player';
  result:=club.fan_social_targets(sid,1,fan,ph,'fan',expires,'player_links',NULL,NULL,NULL,NULL,NULL,NULL);
  IF jsonb_array_length(result->'items')<>1 OR result#>>'{items,0,linked}'<>'false' THEN RAISE EXCEPTION 'canonical opt-in picker incorrect'; END IF;
  BEGIN PERFORM club.fan_social_targets(sid,1,fan,ph,'fan',expires,'link_player','player',other_player,NULL,NULL,NULL,true);
    RAISE EXCEPTION 'fan claimed another public player'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM club.fan_social_targets(sid,1,fan,ph,'fan',expires,'link_player','player',public_player,NULL,NULL,NULL,true);
  result:=club.fan_social_targets(sid,1,fan,ph,'fan',expires,'list','player',NULL,'Public Player','discover',0,NULL);
  IF result#>>'{items,0,member_id}' IS DISTINCT FROM member::text THEN RAISE EXCEPTION 'explicit own public player link missing'; END IF;
  PERFORM club.fan_social_targets(sid,1,fan,ph,'fan',expires,'follow','player',public_player,NULL,NULL,NULL,NULL);
  result:=club.fan_social_targets(sid,1,fan,ph,'fan',expires,'list','player',NULL,'','following',0,NULL);
  IF jsonb_array_length(result->'items')<>1 THEN RAISE EXCEPTION 'eligible public player follow missing'; END IF;
  UPDATE club.fan_community_profiles SET revision=2 WHERE identity_id=fan;
  result:=club.fan_social_targets(sid,1,fan,ph,'fan',expires,'list','player',NULL,'Public Player','discover',0,NULL);
  IF result#>>'{items,0,member_id}' IS NOT NULL THEN RAISE EXCEPTION 'unreviewed player alias retained public link'; END IF;
  UPDATE club.fan_community_profiles SET revision=1 WHERE identity_id=fan;
  UPDATE migration.roster_source_documents SET source_json=jsonb_build_object('id',public_player,'date_of_birth',(CURRENT_DATE-interval '12 years')::date)::text
    WHERE collection='players' AND source_id=public_player;
  result:=club.fan_social_targets(sid,1,fan,ph,'fan',expires,'list','player',NULL,'','following',0,NULL);
  IF jsonb_array_length(result->'items')<>0 THEN RAISE EXCEPTION 'changed age retained followable player'; END IF;
  PERFORM club.fan_social_targets(sid,1,fan,ph,'fan',expires,'unfollow','player',public_player,NULL,NULL,NULL,NULL);
  PERFORM club.fan_social_targets(sid,1,fan,ph,'fan',expires,'link_player','player',public_player,NULL,NULL,NULL,false);
  IF EXISTS(SELECT 1 FROM club.fan_social_player_links WHERE player_id=public_player)
    THEN RAISE EXCEPTION 'ineligible owner cannot withdraw old identity link'; END IF;
END $targets$;
