\set ON_ERROR_STOP on
\set ECHO none
-- Rollback-only PostgreSQL acceptance. Covers session-bound manager grants,
-- city-shared opposition/pitches, location-only groups/bases and team isolation.
BEGIN;
DO $verify$
DECLARE
  v_super uuid:=gen_random_uuid();
  v_city_manager uuid:=gen_random_uuid();
  v_location_manager uuid:=gen_random_uuid();
  v_team_manager uuid:=gen_random_uuid();
  v_city_a uuid:=gen_random_uuid();
  v_city_b uuid:=gen_random_uuid();
  v_loc_a1 uuid:=gen_random_uuid();
  v_loc_a2 uuid:=gen_random_uuid();
  v_loc_b1 uuid:=gen_random_uuid();
  v_scope_a uuid:=gen_random_uuid();
  v_scope_b uuid:=gen_random_uuid();
  v_scope_team uuid:=gen_random_uuid();
  v_team text:='grp_'||md5(gen_random_uuid()::text);
  v_group_a1 text:='grp_'||md5(gen_random_uuid()::text);
  v_group_a2 text:='grp_'||md5(gen_random_uuid()::text);
  v_opp uuid:=gen_random_uuid();
  v_field uuid:=gen_random_uuid();
  v_token_super text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_token_city text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_token_loc text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_token_team text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_result jsonb;
  v_draft_data jsonb; v_invalid_season text; v_base text;
  v_match uuid;v_past_match uuid;v_sibling_match uuid;v_fixture text;v_staged_match uuid;
  v_native_source integer;v_member text:='ci_native_'||md5(gen_random_uuid()::text);
BEGIN
  INSERT INTO identity.admin_accounts(
    id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
  VALUES
    (v_super,'ci-super-'||substr(md5(v_super::text),1,12),'CI Super','super_admin',
      true,'$2b$12$'||repeat('A',53),false,false),
    (v_city_manager,'ci-city-'||substr(md5(v_city_manager::text),1,12),'CI City','manager',
      true,'$2b$12$'||repeat('A',53),false,false),
    (v_location_manager,'ci-loc-'||substr(md5(v_location_manager::text),1,12),'CI Location','manager',
      true,'$2b$12$'||repeat('A',53),false,false),
    (v_team_manager,'ci-team-'||substr(md5(v_team_manager::text),1,12),'CI Team','manager',
      true,'$2b$12$'||repeat('A',53),false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
  VALUES(v_super,'lefteria_fc_academy'),(v_super,'lefteria_fc'),
    (v_city_manager,'lefteria_fc_academy'),
    (v_location_manager,'lefteria_fc_academy'),
    (v_team_manager,'lefteria_fc');
  INSERT INTO identity.admin_sessions(
    id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  VALUES
    (gen_random_uuid(),v_token_super,v_super,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 day'),
    (gen_random_uuid(),v_token_city,v_city_manager,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 day'),
    (gen_random_uuid(),v_token_loc,v_location_manager,repeat('c',64),clock_timestamp(),clock_timestamp()+interval '1 day'),
    (gen_random_uuid(),v_token_team,v_team_manager,repeat('d',64),clock_timestamp(),clock_timestamp()+interval '1 day');
  INSERT INTO club.football_cities(id,name,slug)
  VALUES(v_city_a,'CI Alpha','ci-alpha-'||substr(md5(v_city_a::text),1,8)),
    (v_city_b,'CI Beta','ci-beta-'||substr(md5(v_city_b::text),1,8));
  INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id)
  VALUES(v_scope_a,'lefteria_fc_academy',v_city_a),
    (v_scope_b,'lefteria_fc_academy',v_city_b);
  INSERT INTO club.football_locations(id,city_id,name,slug)
  VALUES(v_loc_a1,v_city_a,'North','north'),
    (v_loc_a2,v_city_a,'South','south'),
    (v_loc_b1,v_city_b,'East','east');
  INSERT INTO club.teams(id,organization_id,name)
  VALUES(v_team,'lefteria_fc','CI First Team');
  INSERT INTO club.football_operational_scopes(id,organization_id,team_id)
  VALUES(v_scope_team,'lefteria_fc',v_team);
  INSERT INTO club.academy_groups(id,organization_id,name)
  VALUES(v_group_a1,'lefteria_fc_academy','CI U10 North'),
    (v_group_a2,'lefteria_fc_academy','CI U12 South');
  INSERT INTO club.academy_group_location_assignments(
    organization_id,group_id,city_id,location_id,scope_id)
  VALUES('lefteria_fc_academy',v_group_a1,v_city_a,v_loc_a1,v_scope_a),
    ('lefteria_fc_academy',v_group_a2,v_city_a,v_loc_a2,v_scope_a);
  INSERT INTO club.football_opponents(id,organization_id,scope_id,name)
  VALUES(v_opp,'lefteria_fc_academy',v_scope_a,'City Alpha Shared Opponent');
  INSERT INTO club.football_playing_fields(id,organization_id,scope_id,name,google_maps_url)
  VALUES(v_field,'lefteria_fc_academy',v_scope_a,'City Alpha Ground',
    'https://www.google.com/maps/place/alpha');

  INSERT INTO club.football_city_admin_grants(admin_account_id,city_id,role)
  VALUES(v_city_manager,v_city_a,'city_manager');
  INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role)
  VALUES(v_location_manager,v_loc_a1,'location_manager');
  INSERT INTO club.football_team_admin_grants(admin_account_id,scope_id,role)
  VALUES(v_team_manager,v_scope_team,'team_manager');

  v_result:=club.read_admin_football_directory(v_token_city,'lefteria_fc_academy');
  IF jsonb_array_length(v_result->'cities')<>1
    OR jsonb_array_length(v_result->'locations')<>2
    OR jsonb_array_length(v_result->'groups')<>2
    OR jsonb_array_length(v_result->'opponents')<>1
    OR jsonb_array_length(v_result->'playing_fields')<>1
    OR jsonb_array_length(v_result->'unassigned_groups')<>0
  THEN RAISE EXCEPTION 'city_manager_read_scope_exceeded_or_missing'; END IF;
  v_result:=club.read_admin_football_directory(v_token_loc,'lefteria_fc_academy');
  IF jsonb_array_length(v_result->'cities')<>1
    OR jsonb_array_length(v_result->'locations')<>1
    OR (v_result->'locations'->0->>'id')::uuid<>v_loc_a1
    OR jsonb_array_length(v_result->'groups')<>1
    OR jsonb_array_length(v_result->'opponents')<>1
    OR jsonb_array_length(v_result->'playing_fields')<>1
  THEN RAISE EXCEPTION 'location_manager_read_scope_exceeded_or_missing'; END IF;
  v_result:=club.read_admin_football_directory(v_token_team,'lefteria_fc');
  IF jsonb_array_length(v_result->'cities')<>0
    OR jsonb_array_length(v_result->'locations')<>0
    OR jsonb_array_length(v_result->'scopes')<>1
    OR jsonb_array_length(v_result->'opponents')<>0
  THEN RAISE EXCEPTION 'first_team_cross_organization_read'; END IF;
  BEGIN
    PERFORM club.read_admin_football_directory(v_token_team,'lefteria_fc_academy');
    RAISE EXCEPTION 'first_team_token_read_academy';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','opponent',
      jsonb_build_object('scope_id',v_scope_a,'name','Unauthorized shared opponent'));
    RAISE EXCEPTION 'location_manager_modified_shared_city_opponents';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','training_base',
      jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a2,'name','Unauthorized sibling base'));
    RAISE EXCEPTION 'location_manager_modified_sibling_location_base';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_city,'lefteria_fc_academy','opponent',
      jsonb_build_object('scope_id',v_scope_b,'name','Unauthorized city B opponent'));
    RAISE EXCEPTION 'city_manager_modified_other_city_opponent';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc','training_base',
      jsonb_build_object('scope_id',v_scope_team,'name','Unauthorized first team base'));
    RAISE EXCEPTION 'academy_session_modified_first_team_catalog';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  v_result:=club.create_admin_football_resource(v_token_city,'lefteria_fc_academy','opponent',
    jsonb_build_object('scope_id',v_scope_a,'name','Shared City New Opponent',
      'crest_url','https://example.invalid/ci-crest.png'));
  IF NOT EXISTS(SELECT 1 FROM club.football_opponents
      WHERE id=(v_result->>'id')::uuid AND scope_id=v_scope_a
        AND crest_url='https://example.invalid/ci-crest.png')
  THEN RAISE EXCEPTION 'city_manager_opponent_write_missing'; END IF;
  v_result:=club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','training_base',
    jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a1,
      'name','North-only Base','playing_field_id',v_field,
      'google_maps_url','https://maps.app.goo.gl/ci-north'));
  IF NOT EXISTS(SELECT 1 FROM club.football_training_bases
      WHERE id=(v_result->>'id')::uuid AND academy_location_id=v_loc_a1)
  THEN RAISE EXCEPTION 'location_manager_base_write_missing'; END IF;
  v_result:=club.read_admin_football_directory(v_token_loc,'lefteria_fc_academy');
  IF jsonb_array_length(v_result->'opponents')<>2
     OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_result->'opponents') o
       WHERE o->>'name'='Shared City New Opponent' AND o->>'crest_url'='https://example.invalid/ci-crest.png')
     OR jsonb_array_length(v_result->'training_bases')<>1
  THEN RAISE EXCEPTION 'shared_catalogue_or_local_base_read_mismatch'; END IF;

  v_result:=club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
    jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a1,
      'group_id',v_group_a1,'opponent_id',v_opp,'playing_field_id',v_field,
      'match_date','2027-04-10','kickoff_local','17:00',
      'arrival_local','16:30','match_type','friendly','google_maps_url','https://maps.app.goo.gl/ci-match'));
  IF NOT EXISTS(SELECT 1 FROM club.football_match_drafts
      WHERE id=(v_result->>'id')::uuid AND academy_location_id=v_loc_a1
        AND academy_group_id=v_group_a1 AND arrival_local=TIME '16:30'
        AND match_type='friendly' AND google_maps_url='https://maps.app.goo.gl/ci-match')
  THEN RAISE EXCEPTION 'authorized_location_match_not_saved'; END IF;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
      jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a1,'group_id',v_group_a1,
        'opponent_id',v_opp,'playing_field_id',v_field,'match_date','2027-04-11','kickoff_local','17:00','arrival_local','18:00'));
    RAISE EXCEPTION 'late_arrival_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
      jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a2,
        'group_id',v_group_a2,'opponent_id',v_opp,'playing_field_id',v_field,
        'match_date','2027-04-10','kickoff_local','18:00'));
    RAISE EXCEPTION 'unauthorized_sibling_match_saved';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- An authorized request cannot double-book a shared city field.
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_city,'lefteria_fc_academy','match_draft',
      jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a2,
        'group_id',v_group_a2,'opponent_id',v_opp,'playing_field_id',v_field,
        'match_date','2027-04-10','kickoff_local','17:00'));
    RAISE EXCEPTION 'authorized_city_manager_double_booked_field';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  -- Location restrictions must not be bypassed by a collision.
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
      jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a2,
        'group_id',v_group_a2,'opponent_id',v_opp,'playing_field_id',v_field,
        'match_date','2027-04-10','kickoff_local','17:00'));
    RAISE EXCEPTION 'location_manager_collision_bypassed_authority';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  SELECT id INTO STRICT v_match FROM club.football_match_drafts WHERE academy_group_id=v_group_a1
    AND match_date=DATE '2027-04-10' AND kickoff_local=TIME '17:00';
  -- A private group cannot be made public by publishing a match.
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_match,0,'publish',NULL,NULL,true);
    RAISE EXCEPTION 'private_group_match_publication_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO club.academy_group_profiles(organization_id,group_id,is_public,updated_by,season)
    VALUES('lefteria_fc_academy',v_group_a1,true,v_super,'2026/27');
  v_result:=club.create_admin_football_resource(v_token_city,'lefteria_fc_academy','match_draft',
    jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a2,'group_id',v_group_a2,
      'opponent_id',v_opp,'playing_field_id',v_field,'match_date','2027-04-11','kickoff_local','18:00'));
  v_sibling_match:=(v_result->>'id')::uuid;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_sibling_match,0,'publish',NULL,NULL,true);
    RAISE EXCEPTION 'sibling_match_publication_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_match,0,'publish',NULL,NULL,false);
    RAISE EXCEPTION 'unconfirmed_publication_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  v_result:=club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_match,0,'publish',NULL,NULL,true);
  IF v_result->>'status' IS DISTINCT FROM 'Scheduled' OR (v_result->>'version')::integer<>1
    OR v_result->>'fixture_id' IS DISTINCT FROM 'os-match-'||v_match::text
    OR v_result->>'notifications_sent' IS DISTINCT FROM 'false'
  THEN RAISE EXCEPTION 'native_match_publication_result_invalid'; END IF;
  IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
    WHERE f->>'id'='os-match-'||v_match::text AND f->>'academy_group_id'=v_group_a1
      AND f->>'status'='Scheduled' AND f->'home_score'='null'::jsonb
      AND NOT (f ?| ARRAY['updated_by','version','actor_id','draft_id','arrival_local','google_maps_url']))
    OR EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc')) f
      WHERE f->>'id'='os-match-'||v_match::text)
  THEN RAISE EXCEPTION 'native_match_public_projection_invalid'; END IF;
  -- Public publishing can precede the initial owner calendar import. After
  -- readiness the import backfill must reuse the exact fixture identity.
  IF EXISTS(SELECT 1 FROM club.calendar_items WHERE id='os-match-'||v_match::text)
    THEN RAISE EXCEPTION 'native_calendar_published_before_import'; END IF;
  INSERT INTO club.calendar_import_state(id,digest,roster_digest,source_commit,environment,time_zone,is_complete,
    exported_at,applied_at,counts_json,manifest_bytes)
    VALUES('initial',repeat('c',64),repeat('a',64),repeat('b',40),'development','Asia/Nicosia',true,
      clock_timestamp(),clock_timestamp(),'{"quarantined_rows":0}'::jsonb,decode('7b7d','hex'));
  IF club.backfill_native_match_calendar()<>1 THEN RAISE EXCEPTION 'native_calendar_backfill_missing'; END IF;
  SELECT source_ordinal INTO STRICT v_native_source FROM club.calendar_items WHERE kind='match' AND id='os-match-'||v_match::text;
  IF NOT EXISTS(SELECT 1 FROM club.calendar_items c JOIN club.calendar_item_scopes s
      ON s.kind=c.kind AND s.event_id=c.id AND s.organization_id=c.organization_id
      WHERE c.id='os-match-'||v_match::text AND c.kind='match' AND c.source_collection='os_match'
        AND c.status='scheduled' AND NOT c.is_cancelled AND c.member_day=DATE '2027-04-10'
        AND c.member_projection_json->>'local_time'='17:00' AND s.scope_kind='group' AND s.record_id=v_group_a1
        AND NOT (c.member_projection_json ?| ARRAY['draft_id','updated_by','private_score','statistics']))
    THEN RAISE EXCEPTION 'native_calendar_projection_invalid'; END IF;
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
    is_active,is_archived,is_transferred,has_explicit_picker_fields)
    VALUES(v_member,'lefteria_fc_academy','CI native roster member',12,'Forward','Academy',v_group_a1,true,false,false,true);
  IF NOT club.os_native_match_primary_member('lefteria_fc_academy','os-match-'||v_match::text,v_member)
    OR club.os_native_match_primary_member('lefteria_fc','os-match-'||v_match::text,v_member)
    THEN RAISE EXCEPTION 'native_calendar_primary_scope_invalid'; END IF;
  UPDATE club.players SET primary_academy_group_id=v_group_a2 WHERE id=v_member;
  IF club.os_native_match_primary_member('lefteria_fc_academy','os-match-'||v_match::text,v_member)
    THEN RAISE EXCEPTION 'native_calendar_transferred_member_visible'; END IF;
  UPDATE club.players SET primary_academy_group_id=v_group_a1 WHERE id=v_member;
  PERFORM club.backfill_native_match_calendar();
  IF (SELECT count(*) FROM migration.calendar_source_documents WHERE collection='os_match' AND target_id='os-match-'||v_match::text)<>1
    THEN RAISE EXCEPTION 'native_calendar_duplicate_backfill'; END IF;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_match,0,'publish',NULL,NULL,true);
    RAISE EXCEPTION 'duplicate_native_match_publication_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  -- Correcting visibility immediately removes the public projection without
  -- destroying the private draft or its publication history.
  UPDATE club.academy_group_profiles SET is_public=false WHERE group_id=v_group_a1;
  IF EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
    WHERE f->>'id'='os-match-'||v_match::text) THEN RAISE EXCEPTION 'hidden_group_match_still_visible'; END IF;
  UPDATE club.academy_group_profiles SET is_public=true WHERE group_id=v_group_a1;
  PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_match,1,'cancel',NULL,NULL,true);
  IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
    WHERE f->>'id'='os-match-'||v_match::text AND f->>'status'='Cancelled')
  THEN RAISE EXCEPTION 'cancelled_native_match_not_projected'; END IF;
  IF NOT EXISTS(SELECT 1 FROM club.calendar_items WHERE kind='match' AND id='os-match-'||v_match::text
    AND source_ordinal=v_native_source AND status='cancelled' AND is_cancelled)
    THEN RAISE EXCEPTION 'native_calendar_cancel_not_synchronized'; END IF;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_match,2,'score',0,0,true);
    RAISE EXCEPTION 'cancelled_match_score_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  -- The season belongs to the match at creation. Exercise the existing
  -- scoped writer with all twelve optional/required details plus the selector.
  IF EXISTS(SELECT FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
      WHERE f->>'id'='os-match-'||v_match::text AND f ?| ARRAY['recorded_season_id','recorded_season','club_is_home'])
    THEN RAISE EXCEPTION 'unassigned_draft_backfilled'; END IF;
  SELECT digest INTO v_base FROM public_content.import_state WHERE id='initial';
  IF v_base IS NULL THEN
    v_base:=repeat('7',64);
    INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
      VALUES('initial',v_base,'MikeCy-com/Lefteria-FC',repeat('a',40),'development',0,0,clock_timestamp());
  END IF;
  INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,source_commit,
      environment,exported_at,applied_at,documents_count,sources_count,issues_count)
    VALUES(99551,repeat('8',64),v_base,'MikeCy-com/Lefteria-FC',repeat('a',40),'development',
      clock_timestamp(),clock_timestamp(),3,0,0);
  INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
    SELECT 99551,'season',owner,sid,jsonb_build_object('id',sid,'organization_id',owner,'name',season_name,
        'is_current',NOT archived,'is_archived',archived,'competitions','[]'::jsonb),0
    FROM (VALUES('lefteria_fc_academy','chosen','2026/27',false),
        ('lefteria_fc_academy','archived','Previously archived',true),('lefteria_fc','club-only','2026/27',false)
    ) s(owner,sid,season_name,archived);
  INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',99551)
    ON CONFLICT(id) DO UPDATE SET snapshot_version=excluded.snapshot_version;

  v_result:=club.read_admin_football_directory(v_token_loc,'lefteria_fc_academy');
  IF v_result->'match_seasons' IS DISTINCT FROM '[{"id":"chosen","name":"2026/27"}]'::jsonb
    OR club.read_admin_football_directory(v_token_team,'lefteria_fc')->'match_seasons' IS DISTINCT FROM '[]'::jsonb
    THEN RAISE EXCEPTION 'native_match_season_directory_scope'; END IF;
  v_draft_data:=jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a1,'group_id',v_group_a1,
      'opponent_id',v_opp,'playing_field_id',v_field,'match_date',current_date-4,'kickoff_local','12:00','home_game',false,
      'competition','League','arrival_local','11:30','match_type','official','google_maps_url','https://maps.app.goo.gl/ci-match');
  FOREACH v_invalid_season IN ARRAY ARRAY['archived','club-only','missing'] LOOP
    BEGIN
      PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
        v_draft_data||jsonb_build_object('season_id',v_invalid_season));
      RAISE EXCEPTION 'invalid_native_match_season_accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_super,'lefteria_fc','match_draft',v_draft_data||'{"season_id":"chosen"}');
    RAISE EXCEPTION 'academy_season_on_club_draft';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
      (v_draft_data - 'home_game')||'{"season_id":"chosen"}');
    RAISE EXCEPTION 'missing_native_home_side_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
      (v_draft_data - 'arrival_local')||'{"season_id":"chosen","season_name":"Unverified title"}');
    RAISE EXCEPTION 'client_native_season_name_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  v_result:=club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
    v_draft_data||'{"season_id":"chosen"}');
  v_past_match:=(v_result->>'id')::uuid;
  BEGIN
    UPDATE club.football_match_drafts SET record_season_name='Replacement' WHERE id=v_past_match;
    RAISE EXCEPTION 'mutable_native_match_season';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM<>'football_match_season_is_immutable' THEN RAISE; END IF;
  END;
  IF EXISTS(SELECT FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
      WHERE f->>'id'='os-match-'||v_past_match::text) THEN RAISE EXCEPTION 'season_draft_became_public'; END IF;
  UPDATE public_sections.documents SET data_json=data_json||'{"name":"Later label","is_archived":true}'
    WHERE snapshot_version=99551 AND organization_id='lefteria_fc_academy' AND id='chosen';
  UPDATE club.academy_group_profiles SET season='2027/28' WHERE group_id=v_group_a1;

  PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_past_match,0,'publish',NULL,NULL,true);
  v_result:=club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_past_match,1,'score',0,0,true);
  IF v_result->>'status' IS DISTINCT FROM 'Completed' OR v_result->>'home_score' IS DISTINCT FROM '0'
    OR v_result->>'away_score' IS DISTINCT FROM '0' THEN RAISE EXCEPTION 'zero_score_lost'; END IF;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_past_match,1,'score',2,1,true);
    RAISE EXCEPTION 'stale_match_score_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  v_result:=club.write_admin_match_publication(v_token_city,'lefteria_fc_academy',v_past_match,2,'score',2,3,true);
  IF (v_result->>'version')::integer<>3
    OR (SELECT count(*) FROM club.football_match_publication_revisions WHERE draft_id=v_past_match)<>3
    OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
      WHERE f->>'id'='os-match-'||v_past_match::text AND f->>'home_score'='2' AND f->>'away_score'='3'
        AND f->>'home_team'='City Alpha Shared Opponent' AND f->>'away_team' LIKE '%CI U10 North'
        AND f @> '{"recorded_season_id":"chosen","recorded_season":"2026/27","season":"2026/27","club_is_home":false,"recorded_match_category":"competitive"}')
  THEN RAISE EXCEPTION 'native_match_score_correction_not_projected'; END IF;
  IF NOT EXISTS(SELECT 1 FROM club.calendar_items WHERE kind='match' AND id='os-match-'||v_past_match::text
    AND source_collection='os_match' AND status='completed' AND NOT is_cancelled)
    OR (SELECT count(*) FROM migration.calendar_source_documents WHERE collection='os_match' AND target_id='os-match-'||v_past_match::text)<>1
    THEN RAISE EXCEPTION 'native_calendar_completion_not_synchronized'; END IF;
  v_result:=club.read_admin_football_directory(v_token_loc,'lefteria_fc_academy');
  IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_result->'match_drafts') d
    WHERE d->>'id'=v_past_match::text AND d->'publication'->>'version'='3'
      AND d @> '{"season_id":"chosen","season_name":"2026/27"}')
  THEN RAISE EXCEPTION 'native_match_missing_from_scoped_directory'; END IF;

  -- One canonical revision stream for private preparation and public results.
  v_result:=club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
    jsonb_build_object('scope_id',v_scope_a,'location_id',v_loc_a1,'group_id',v_group_a1,
      'opponent_id',v_opp,'playing_field_id',v_field,'match_date',current_date-2,'kickoff_local','12:00'));
  v_staged_match:=(v_result->>'id')::uuid;
  UPDATE club.academy_group_profiles SET is_public=false WHERE group_id=v_group_a1;
  v_result:=club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,0,'stage_score',0,2,true);
  IF v_result->>'status' IS DISTINCT FROM 'PrivateResult' OR v_result->>'version' IS DISTINCT FROM '1'
    THEN RAISE EXCEPTION 'private_match_score_not_staged'; END IF;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,1,'publish_result',NULL,NULL,true);
    RAISE EXCEPTION 'private_group_result_published';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.academy_group_profiles SET is_public=true WHERE group_id=v_group_a1;
  IF EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
    WHERE f->>'id'='os-match-'||v_staged_match::text) THEN RAISE EXCEPTION 'staged_result_leaked'; END IF;
  IF EXISTS(SELECT 1 FROM club.calendar_items WHERE id='os-match-'||v_staged_match::text)
    THEN RAISE EXCEPTION 'private_native_match_calendar_leak'; END IF;
  IF EXISTS(SELECT 1 FROM public_content.lookup_published_match_routes(
      'os-match-'||v_staged_match::text,ARRAY['os-match-'||v_staged_match::text]))
    OR EXISTS(SELECT 1 FROM public_content.route_slug_aliases WHERE route_kind='match' AND entity_id='os-match-'||v_staged_match::text)
    THEN RAISE EXCEPTION 'private_native_match_reserved_or_resolved_address'; END IF;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,0,'stage_score',1,2,true);
    RAISE EXCEPTION 'stale_private_score_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,1,'publish',NULL,NULL,true);
    RAISE EXCEPTION 'private_score_silently_discarded';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,1,'clear_private',NULL,NULL,true);
  IF EXISTS(SELECT 1 FROM public_content.lookup_published_match_routes(
      'os-match-'||v_staged_match::text,ARRAY['os-match-'||v_staged_match::text]))
    THEN RAISE EXCEPTION 'private_pending_match_resolved_address'; END IF;
  PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,2,'stage_score',3,2,true);
  v_result:=club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,3,'publish_result',NULL,NULL,true);
  IF v_result->>'version' IS DISTINCT FROM '4' OR v_result->>'status' IS DISTINCT FROM 'Completed'
    OR v_result->>'home_score' IS DISTINCT FROM '3' OR v_result->>'away_score' IS DISTINCT FROM '2'
    OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(public_content.read_native_match_fixtures('lefteria_fc_academy')) f
      WHERE f->>'id'='os-match-'||v_staged_match::text AND f->>'status'='Completed' AND f->>'home_score'='3' AND f->>'away_score'='2')
    OR (SELECT count(*) FROM club.football_match_publication_revisions WHERE draft_id=v_staged_match)<>4
  THEN RAISE EXCEPTION 'staged_match_result_publication_failed'; END IF;
  IF NOT EXISTS(SELECT 1 FROM public_content.lookup_published_match_routes(
      'os-match-'||v_staged_match::text,ARRAY['os-match-'||v_staged_match::text]) r
    WHERE r.organization_id='lefteria_fc_academy' AND r.id='os-match-'||v_staged_match::text
      AND r.fixture::jsonb->>'home_score'='3' AND r.fixture::jsonb->>'away_score'='2')
    THEN RAISE EXCEPTION 'published_native_match_missing_exact_address'; END IF;
  UPDATE club.academy_group_profiles SET is_public=false WHERE group_id=v_group_a1;
  IF EXISTS(SELECT 1 FROM public_content.lookup_published_match_routes(
      'os-match-'||v_staged_match::text,ARRAY['os-match-'||v_staged_match::text]))
    THEN RAISE EXCEPTION 'withdrawn_native_match_resolved_address'; END IF;
  UPDATE club.academy_group_profiles SET is_public=true WHERE group_id=v_group_a1;
  IF NOT EXISTS(SELECT 1 FROM club.calendar_items WHERE kind='match' AND id='os-match-'||v_staged_match::text AND status='completed')
    THEN RAISE EXCEPTION 'native_calendar_published_result_missing'; END IF;
  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_staged_match,4,'stage_score',2,2,true);
    RAISE EXCEPTION 'parallel_private_score_after_publication_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;

  -- Match format belongs to each exact group/team, not the shared city.
  v_result:=club.read_admin_group_match_timing(v_token_loc,'lefteria_fc_academy',v_group_a1);
  IF (v_result->>'version')::integer<>0 OR v_result->'duration_minutes'<>'null'::jsonb
    THEN RAISE EXCEPTION 'missing_settings_fabricated'; END IF;
  v_result:=club.write_admin_group_match_timing(v_token_loc,'lefteria_fc_academy',v_group_a1,0,45,7);
  IF (v_result->>'duration_minutes')::integer<>45 OR (v_result->>'players_on_field')::integer<>7
    THEN RAISE EXCEPTION 'match_settings_not_saved'; END IF;
  BEGIN
    PERFORM club.write_admin_group_match_timing(v_token_loc,'lefteria_fc_academy',v_group_a1,0,40,5);
    RAISE EXCEPTION 'stale_match_settings_write_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.read_admin_group_match_timing(v_token_loc,'lefteria_fc_academy',v_group_a2);
    RAISE EXCEPTION 'sibling_group_settings_exposed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_group_match_timing(v_token_loc,'lefteria_fc_academy',v_group_a2,0,60,9);
    RAISE EXCEPTION 'sibling_group_settings_modified';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  v_result:=club.write_admin_group_match_timing(v_token_city,'lefteria_fc_academy',v_group_a2,0,60,9);
  IF (v_result->>'players_on_field')::integer<>9 THEN RAISE EXCEPTION 'city_manager_group_settings_not_saved'; END IF;
  v_result:=club.read_admin_group_match_timing(v_token_loc,'lefteria_fc_academy',v_group_a1);
  IF (v_result->>'players_on_field')::integer<>7 THEN RAISE EXCEPTION 'group_settings_crossed_location'; END IF;
  BEGIN
    PERFORM club.write_admin_group_match_timing(v_token_team,'lefteria_fc',v_team,0,90,7);
    RAISE EXCEPTION 'invalid_first_team_format_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  v_result:=club.write_admin_group_match_timing(v_token_team,'lefteria_fc',v_team,0,90,11);
  IF (v_result->>'players_on_field')::integer<>11 THEN RAISE EXCEPTION 'first_team_settings_not_saved'; END IF;

  -- Verify the internal Academy official-record aggregate on the actual
  -- native published fixture, using disposable owner-only synthetic evidence.
  DECLARE
    stats_actor uuid:=gen_random_uuid();stats_voter uuid:=gen_random_uuid();stats_peer_voter uuid:=gen_random_uuid();
    stats_peer text:='ci_peer_'||md5(gen_random_uuid()::text);
    stats_match text:='os-match-'||v_past_match::text;
    other_match uuid;other_event text;report uuid:=gen_random_uuid();
    finish_at timestamptz;other_finish timestamptz;summary jsonb;
  BEGIN
    INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
      VALUES(stats_actor,'35799588231','coach','Synthetic statistics coach',true,'mobile',clock_timestamp()),
        (stats_voter,'35799588232','parent','Synthetic voter one',true,'mobile',clock_timestamp()),
        (stats_peer_voter,'35799588233','player','Synthetic voter two',true,'mobile',clock_timestamp());
    INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,
      is_active,is_archived,is_transferred,has_explicit_picker_fields)
      VALUES(stats_peer,'lefteria_fc_academy','CI native roster peer',13,'Forward','Academy',v_group_a1,true,false,false,true);

    summary:=club.academy_verified_official_statistics(v_member,NULL);
    IF summary IS NULL OR (summary @> '{"observed_matches":0,"verified_matches":0,"appearances":null,"goals":null,"player_of_the_game":null,"statistics_incomplete":true}') IS DISTINCT FROM true
      OR club.academy_verified_official_statistics('missing-player',NULL) IS NOT NULL
      THEN RAISE EXCEPTION 'academy_official_stats_missing_is_not_zero'; END IF;
    INSERT INTO club.match_workspaces(organization_id,match_id,host_id,version,state,squad,updated_by,attendance_ids)
      VALUES('lefteria_fc_academy',stats_match,v_group_a1,1,'selected','[]',stats_actor,jsonb_build_array(v_member,stats_peer));
    IF NOT EXISTS(SELECT 1 FROM club.match_workspaces WHERE match_id=stats_match AND timing_frozen AND duration_minutes=45)
      THEN RAISE EXCEPTION 'academy_official_stats_fixture_timing'; END IF;
    IF (club.academy_verified_official_statistics(v_member,'chosen') @>
      '{"observed_matches":1,"verified_matches":0,"appearances":null,"minutes_played":null,"statistics_incomplete":true}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_attendance_is_not_appearance'; END IF;

    SELECT (match_date+TIME '14:00') AT TIME ZONE 'Asia/Nicosia' INTO STRICT finish_at
      FROM club.football_match_drafts WHERE id=v_past_match;
    INSERT INTO club.matchday_windows(match_id,finished_at,recorded_at,opened_by)
      VALUES(stats_match,finish_at,finish_at+interval '1 hour',stats_actor);
    INSERT INTO club.matchday_reports(id,match_id,player_id,submitter_id,request_id,minutes_played,goals,assists,submitted_at)
      VALUES(report,stats_match,v_member,stats_voter,gen_random_uuid(),25,2,1,finish_at+interval '1 hour');
    IF (club.academy_verified_official_statistics(v_member,NULL) @> '{"verified_matches":0,"goals":null}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_pending_report_visible'; END IF;
    UPDATE club.matchday_reports SET status='approved',reviewed_by=stats_actor,reviewed_at=clock_timestamp() WHERE id=report;
    IF (club.academy_verified_official_statistics(v_member,'chosen') @>
      '{"verified_matches":1,"appearances":1,"minutes_played":25,"goals":2,"assists":1,"average_minutes":25,"hat_tricks":0,"statistics_incomplete":false}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_approved_report'; END IF;

    -- Existing approved reports cannot be contradicted by a later workspace.
    -- Assert the real guard, then promote only matching approved evidence.
    BEGIN
      UPDATE club.match_workspaces SET state='approved',version=2,
        statistics=jsonb_build_array(jsonb_build_object('player_id',v_member,'minutes_played',30,'goals',3,'assists',0))
        WHERE match_id=stats_match;
      RAISE EXCEPTION 'academy_official_stats_conflicting_report_accepted';
    EXCEPTION WHEN serialization_failure THEN
      IF SQLERRM<>'matchday_approved_statistics_conflict' THEN RAISE; END IF;
    END;
    UPDATE club.match_workspaces SET state='approved',version=2,
      statistics=jsonb_build_array(jsonb_build_object('player_id',v_member,'minutes_played',25,'goals',2,'assists',1))
      WHERE match_id=stats_match;
    INSERT INTO club.matchday_ballots(match_id,voter_id,player_id,updated_at)
      VALUES(stats_match,stats_voter,v_member,finish_at+interval '2 hours'),
        (stats_match,stats_peer_voter,stats_peer,finish_at+interval '2 hours');
    summary:=club.academy_verified_official_statistics(v_member,'chosen');
    IF (summary @> '{"coverage":"verified_native_official_only","season_id":"chosen","observed_matches":1,"verified_matches":1,"appearances":1,"minutes_played":25,"goals":2,"assists":1,"hat_tricks":0,"closed_award_matches":1,"player_of_the_game":1}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_workspace_precedence_or_shared_mvp'; END IF;
    IF summary ?| ARRAY['voter_id','votes','player_name','player_id','match_id','reports','ballots']
      THEN RAISE EXCEPTION 'academy_official_stats_raw_private_output'; END IF;

    BEGIN
      UPDATE club.match_workspaces SET statistics='[]'::jsonb,version=3 WHERE match_id=stats_match;
      RAISE EXCEPTION 'academy_official_stats_approved_report_removed';
    EXCEPTION WHEN serialization_failure THEN
      IF SQLERRM<>'matchday_approved_statistics_conflict' THEN RAISE; END IF;
    END;
    IF (club.academy_verified_official_statistics(v_member,'chosen') @>
      '{"verified_matches":1,"appearances":1,"minutes_played":25,"goals":2,"assists":1,"hat_tricks":0,"player_of_the_game":1}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_conflict_changed_approved_record'; END IF;

    -- Native unclassified fixtures already exist in this rollback fixture.
    -- Their approved data must not contribute, even with exact attendance.
    INSERT INTO club.match_workspaces(organization_id,match_id,host_id,version,state,squad,updated_by,attendance_ids)
      VALUES('lefteria_fc_academy','os-match-'||v_staged_match::text,v_group_a1,1,'selected','[]',stats_actor,jsonb_build_array(v_member));
    UPDATE club.match_workspaces SET state='approved',version=2,
      statistics=jsonb_build_array(jsonb_build_object('player_id',v_member,'minutes_played',40,'goals',5,'assists',0))
      WHERE match_id='os-match-'||v_staged_match::text;
    IF (club.academy_verified_official_statistics(v_member,NULL) @> '{"verified_matches":1,"minutes_played":25,"goals":2}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_unclassified_fixture_counted'; END IF;

    -- Another official match without a recorded season stays in the native
    -- career aggregate, never a guessed season. Its zero minutes are verified
    -- but do not add an appearance; an open ballot cannot add a trophy.
    v_result:=club.create_admin_football_resource(v_token_loc,'lefteria_fc_academy','match_draft',
      v_draft_data||jsonb_build_object('match_date',current_date-1));
    other_match:=(v_result->>'id')::uuid;other_event:='os-match-'||other_match::text;
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',other_match,0,'publish',NULL,NULL,true);
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',other_match,1,'score',2,4,true);
    INSERT INTO club.match_workspaces(organization_id,match_id,host_id,version,state,squad,updated_by,attendance_ids)
      VALUES('lefteria_fc_academy',other_event,v_group_a1,1,'selected','[]',stats_actor,jsonb_build_array(v_member));
    -- Corrections are exercised on a match with no conflicting approved
    -- member report. Use the existing workspace guard, never disable it.
    UPDATE club.match_workspaces SET state='approved',version=2,
      statistics=jsonb_build_array(jsonb_build_object('player_id',v_member,'minutes_played',35,'goals',3,'assists',1))
      WHERE match_id=other_event;
    IF (club.academy_verified_official_statistics(v_member,NULL) @>
      '{"verified_matches":2,"appearances":2,"minutes_played":60,"goals":5,"assists":2,"hat_tricks":1,"average_minutes":30}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_hat_trick_or_aggregate'; END IF;
    UPDATE club.match_workspaces SET statistics='[]'::jsonb,version=3 WHERE match_id=other_event;
    IF (club.academy_verified_official_statistics(v_member,NULL) @>
      '{"observed_matches":2,"verified_matches":1,"minutes_played":25,"statistics_incomplete":true}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_missing_correction_not_unknown'; END IF;
    UPDATE club.match_workspaces SET version=4,
      statistics=jsonb_build_array(jsonb_build_object('player_id',v_member,'minutes_played',0,'goals',0,'assists',0))
      WHERE match_id=other_event;
    other_finish:=((current_date-1)+TIME '23:00') AT TIME ZONE 'Asia/Nicosia';
    INSERT INTO club.matchday_windows(match_id,finished_at,recorded_at,opened_by)
      VALUES(other_event,other_finish,other_finish+interval '15 minutes',stats_actor);
    INSERT INTO club.matchday_ballots(match_id,voter_id,player_id,updated_at)
      VALUES(other_event,stats_voter,v_member,other_finish+interval '15 minutes');
    IF (club.academy_verified_official_statistics(v_member,NULL) @>
      '{"observed_matches":2,"verified_matches":2,"appearances":1,"minutes_played":25,"closed_award_matches":1,"player_of_the_game":1}') IS DISTINCT FROM true
      OR (club.academy_verified_official_statistics(v_member,'chosen') @> '{"observed_matches":1,"verified_matches":1}') IS DISTINCT FROM true
      OR (club.academy_verified_official_statistics(v_member,'missing-season') @> '{"observed_matches":0,"appearances":null}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_season_zero_or_open_ballot'; END IF;

    -- A later imported fixture in the same canonical host/slot is ambiguous.
    -- Do not count the native result until the overlap is reconciled.
    INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
      SELECT 99551,'fixture','lefteria_fc_academy','ci-official-overlap',
        jsonb_build_object('id','ci-official-overlap','organization_id','lefteria_fc_academy',
          'match_date',d.match_date,'match_time',to_char(d.kickoff_local,'HH24:MI'),
          'academy_group_id',d.academy_group_id),0 FROM club.football_match_drafts d WHERE id=v_past_match;
    IF (club.academy_verified_official_statistics(v_member,'chosen') @> '{"observed_matches":0,"appearances":null}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_import_overlap_counted'; END IF;
    DELETE FROM public_sections.documents WHERE snapshot_version=99551 AND kind='fixture'
      AND organization_id='lefteria_fc_academy' AND id='ci-official-overlap';

    UPDATE club.players SET primary_academy_group_id=v_group_a2 WHERE id=v_member;
    IF (club.academy_verified_official_statistics(v_member,NULL) @> '{"verified_matches":2,"minutes_played":25}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_group_change_lost_history'; END IF;
    UPDATE club.players SET primary_academy_group_id=v_group_a1 WHERE id=v_member;
    UPDATE club.football_match_drafts SET match_type='friendly' WHERE id=other_match;
    IF (club.academy_verified_official_statistics(v_member,NULL) @> '{"verified_matches":1,"minutes_played":25}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_friendly_counted'; END IF;
    UPDATE club.academy_group_profiles SET is_public=false WHERE group_id=v_group_a1;
    IF (club.academy_verified_official_statistics(v_member,NULL) @> '{"observed_matches":0,"appearances":null}') IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'academy_official_stats_hidden_match_counted'; END IF;
    UPDATE club.academy_group_profiles SET is_public=true WHERE group_id=v_group_a1;
    UPDATE club.players SET is_active=false WHERE id=v_member;
    IF club.academy_verified_official_statistics(v_member,NULL) IS NOT NULL
      THEN RAISE EXCEPTION 'academy_official_stats_inactive_subject'; END IF;
    UPDATE club.players SET is_active=true WHERE id=v_member;
  END;

  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp()
  WHERE token_digest=v_token_loc;
  BEGIN
    PERFORM club.read_admin_football_directory(v_token_loc,'lefteria_fc_academy');
    RAISE EXCEPTION 'revoked_session_read_catalog';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM club.write_admin_match_publication(v_token_loc,'lefteria_fc_academy',v_past_match,3,'score',1,1,true);
    RAISE EXCEPTION 'revoked_session_score_write_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  DELETE FROM club.football_city_admin_grants
    WHERE admin_account_id=v_city_manager AND city_id=v_city_a;
  v_result:=club.read_admin_football_directory(v_token_city,'lefteria_fc_academy');
  IF jsonb_array_length(v_result->'cities')<>0 OR
    jsonb_array_length(v_result->'opponents')<>0 OR
    jsonb_array_length(v_result->'locations')<>0
  THEN RAISE EXCEPTION 'revoked_city_grant_still_allowed_read'; END IF;
END $verify$;
ROLLBACK;
