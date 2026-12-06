\set ON_ERROR_STOP on
\set ECHO none
-- Owner-only integration on the disposable migrated DB. Roll back every synthetic row.
BEGIN;
SELECT set_config('lefteria_test.runtime_role', :'app_role', true),
       set_config('lefteria_test.admin_role', :'admin_auth_role', true);
DO $verify$
DECLARE
  v_actor uuid:=gen_random_uuid(); v_reader uuid:=gen_random_uuid();
  v_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_reader_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_scope uuid:=gen_random_uuid(); v_team text:='ci_live_'||md5(gen_random_uuid()::text);
  v_opp uuid:=gen_random_uuid(); v_field uuid:=gen_random_uuid();
  v_match uuid:=gen_random_uuid(); v_second uuid:=gen_random_uuid(); v_other_match uuid:=gen_random_uuid();
  v_other_team text:='ci_other_'||md5(gen_random_uuid()::text);
  v_other_scope uuid:=gen_random_uuid(); v_other_opp uuid:=gen_random_uuid(); v_other_field uuid:=gen_random_uuid();
  v_day date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  v_until timestamptz:=least(clock_timestamp()+interval '10 minutes',
    ((v_day+1)::timestamp AT TIME ZONE 'Asia/Nicosia'));
  v_role text; v_result jsonb;
BEGIN
  FOREACH v_role IN ARRAY ARRAY[current_setting('lefteria_test.runtime_role'),current_setting('lefteria_test.admin_role')] LOOP
    IF has_function_privilege(v_role,'club.write_first_team_live_match(text,uuid,integer,bigint,text,integer,integer,timestamptz,boolean)','EXECUTE')
      OR has_function_privilege(v_role,'club.read_first_team_live_match()','EXECUTE')
      OR has_function_privilege(v_role,'club.is_unique_published_live_first_team(text)','EXECUTE')
      OR has_table_privilege(v_role,'club.first_team_live_match_revisions','SELECT,INSERT,UPDATE,DELETE')
      OR has_table_privilege(v_role,'club.first_team_live_match_current','SELECT,INSERT,UPDATE,DELETE')
    THEN RAISE EXCEPTION 'runtime may not access live match authority'; END IF;
  END LOOP;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
    VALUES (v_actor,'ci-live-'||substr(md5(v_actor::text),1,12),'CI Live Manager','manager',true,'$2b$12$'||repeat('A',53),false,false),
           (v_reader,'ci-read-'||substr(md5(v_reader::text),1,12),'CI Other Manager','manager',true,'$2b$12$'||repeat('A',53),false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_actor,'lefteria_fc'),(v_reader,'lefteria_fc');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_digest,v_actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
          (gen_random_uuid(),v_reader_digest,v_reader,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO club.teams(id,organization_id,name)
    VALUES(v_team,'lefteria_fc','CI Native First Team'),(v_other_team,'lefteria_fc','CI Other Club Team');
  INSERT INTO club.football_operational_scopes(id,organization_id,team_id)
    VALUES(v_scope,'lefteria_fc',v_team),(v_other_scope,'lefteria_fc',v_other_team);
  INSERT INTO club.football_team_admin_grants(admin_account_id,scope_id,role)
    VALUES(v_actor,v_scope,'team_manager'),(v_actor,v_other_scope,'team_manager');
  INSERT INTO club.football_opponents(id,organization_id,scope_id,name)
    VALUES(v_opp,'lefteria_fc',v_scope,'Synthetic Opponent'),(v_other_opp,'lefteria_fc',v_other_scope,'Synthetic Other Opponent');
  INSERT INTO club.football_playing_fields(id,organization_id,scope_id,name,google_maps_url)
    VALUES(v_field,'lefteria_fc',v_scope,'Synthetic Ground','https://www.google.com/maps/place/synthetic'),
      (v_other_field,'lefteria_fc',v_other_scope,'Synthetic Other Ground','https://www.google.com/maps/place/synthetic-other');
  INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
    VALUES('team','lefteria_fc',v_team,jsonb_build_object('id',v_team,'organization_id','lefteria_fc','name','CI Native Team','level','First Team'),0),
      ('team','lefteria_fc',v_other_team,jsonb_build_object('id',v_other_team,'organization_id','lefteria_fc','name','CI Other Team','level','Women'),0),
      ('fixture','lefteria_fc','ci-old-'||v_team,jsonb_build_object('id','ci-old-'||v_team,
        'organization_id','lefteria_fc','home_team','Synthetic Historical Club','away_team','Synthetic Historical Opponent',
        'status','Live','match_date','2020-03-01','match_time','10:00','home_score',5,'away_score',3),0);
  INSERT INTO club.football_match_drafts(id,organization_id,scope_id,club_team_id,opponent_id,playing_field_id,match_date,kickoff_local)
    VALUES(v_match,'lefteria_fc',v_scope,v_team,v_opp,v_field,v_day,time '00:00'),
          (v_second,'lefteria_fc',v_scope,v_team,v_opp,v_field,v_day,time '00:00:00.001'),
          (v_other_match,'lefteria_fc',v_other_scope,v_other_team,v_other_opp,v_other_field,v_day,time '00:00');

  IF club.read_first_team_live_match()<>jsonb_build_object('status','unavailable')
  THEN RAISE EXCEPTION 'uninitialized authority or old import unexpectedly reported current'; END IF;
  PERFORM club.write_admin_match_publication(v_digest,'lefteria_fc',v_match,0,'publish',NULL,NULL,true);
  PERFORM club.write_admin_match_publication(v_digest,'lefteria_fc',v_second,0,'publish',NULL,NULL,true);
  PERFORM club.write_admin_match_publication(v_digest,'lefteria_fc',v_other_match,0,'publish',NULL,NULL,true);
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_other_match,1,0,'start',0,0,v_until,true);
    RAISE EXCEPTION 'native alternate Club team accepted from organization alone';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE public_content.documents SET data_json=data_json-'level'
    WHERE kind='team' AND organization_id='lefteria_fc' AND id=v_team;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,1,0,'start',0,0,v_until,true);
    RAISE EXCEPTION 'missing explicit First Team level accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE public_content.documents SET data_json=data_json||jsonb_build_object('level','First Team')
    WHERE kind='team' AND organization_id='lefteria_fc' AND id=v_team;
  BEGIN
    PERFORM club.write_first_team_live_match(v_reader_digest,v_match,1,0,'start',0,0,v_until,true);
    RAISE EXCEPTION 'unscoped manager started match';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,2,0,'start',0,0,v_until,true);
    RAISE EXCEPTION 'wrong published version accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,1,0,'start',0,0,clock_timestamp()+interval '2 days',true);
    RAISE EXCEPTION 'unbounded live confirmation accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  IF club.write_first_team_live_match(v_digest,v_match,1,0,'start',0,0,v_until,true)<>1
  THEN RAISE EXCEPTION 'start did not create first revision'; END IF;
  v_result:=club.read_first_team_live_match();
  IF v_result->>'status' IS DISTINCT FROM 'live' OR v_result#>>'{fixture,id}' IS DISTINCT FROM 'os-match-'||v_match
    OR v_result#>>'{fixture,home_score}' IS DISTINCT FROM '0'
    OR (SELECT count(*) FROM jsonb_object_keys(v_result->'fixture'))<>6
  THEN RAISE EXCEPTION 'live status did not project exact native public card'; END IF;
  UPDATE public_content.documents SET data_json=data_json||jsonb_build_object('level','First Team')
    WHERE kind='team' AND organization_id='lefteria_fc' AND id=v_other_team;
  IF club.read_first_team_live_match()<>jsonb_build_object('status','unavailable')
  THEN RAISE EXCEPTION 'ambiguous First Team designation leaked live detail'; END IF;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,1,1,'update',1,0,v_until,true);
    RAISE EXCEPTION 'ambiguous designation accepted on live update';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE public_content.documents SET data_json=data_json||jsonb_build_object('level','Women')
    WHERE kind='team' AND organization_id='lefteria_fc' AND id=v_other_team;
  INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
    VALUES('team','lefteria_fc','ci-unmapped-'||v_team,
      jsonb_build_object('id','ci-unmapped-'||v_team,'organization_id','lefteria_fc','name','CI Legacy Team','level','First Team'),0);
  IF club.read_first_team_live_match()<>jsonb_build_object('status','unavailable')
  THEN RAISE EXCEPTION 'unmapped published legacy team incorrectly resolved ambiguous live detail'; END IF;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,1,1,'update',1,0,v_until,true);
    RAISE EXCEPTION 'unmapped published legacy team incorrectly resolved ambiguous live update';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  DELETE FROM public_content.documents
    WHERE kind='team' AND organization_id='lefteria_fc' AND id='ci-unmapped-'||v_team;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_second,1,1,'start',0,0,v_until,true);
    RAISE EXCEPTION 'second active match accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,1,0,'update',1,0,v_until,true);
    RAISE EXCEPTION 'stale expected revision accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  PERFORM club.write_first_team_live_match(v_digest,v_match,1,1,'update',1,0,v_until,true);
  IF club.read_first_team_live_match()#>>'{fixture,home_score}' IS DISTINCT FROM '1'
  THEN RAISE EXCEPTION 'live score not updated'; END IF;
  PERFORM club.write_first_team_live_match(v_digest,v_match,1,2,'half_time',NULL,NULL,v_until,true);
  IF club.read_first_team_live_match()<>jsonb_build_object('status','idle')
  THEN RAISE EXCEPTION 'Half Time diverges from original Live-only contract'; END IF;
  PERFORM club.write_first_team_live_match(v_digest,v_match,1,3,'resume',NULL,NULL,v_until,true);
  -- Revoke a current actor before mutating again; reads keep existing confirmed result until end/expiry.
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=v_digest;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,1,4,'update',3,0,v_until,true);
    RAISE EXCEPTION 'revoked session changed live match';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=NULL WHERE token_digest=v_digest;
  PERFORM club.write_first_team_live_match(v_digest,v_match,1,4,'finish',NULL,NULL,NULL,true);
  IF club.read_first_team_live_match()<>jsonb_build_object('status','idle')
    OR NOT EXISTS(SELECT 1 FROM club.football_match_publications WHERE draft_id=v_match AND status='Scheduled'
      AND version=1 AND home_score IS NULL AND away_score IS NULL)
    OR (SELECT count(*) FROM club.first_team_live_match_revisions WHERE draft_id=v_match AND actor_id=v_actor)<>5
  THEN RAISE EXCEPTION 'finish did not clear live card, retain audit, or preserve official results'; END IF;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_match,1,5,'start',0,0,v_until,true);
    RAISE EXCEPTION 'finished fixture revision accepted replay start';
  EXCEPTION WHEN unique_violation THEN NULL; END;

  PERFORM club.write_first_team_live_match(v_digest,v_second,1,5,'start',0,0,v_until,true);
  -- Move the synthetic recorded deadline into the past without changing wall time.
  UPDATE club.first_team_live_match_revisions SET recorded_at=clock_timestamp()-interval '2 hours',
    valid_until=clock_timestamp()-interval '1 hour' WHERE revision=6;
  IF club.read_first_team_live_match()<>jsonb_build_object('status','unavailable')
  THEN RAISE EXCEPTION 'expired confirmation returned a live card or false idle'; END IF;
  BEGIN
    PERFORM club.write_first_team_live_match(v_digest,v_second,1,6,'update',4,0,v_until,true);
    RAISE EXCEPTION 'expired live match revived through ordinary update';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  PERFORM club.write_admin_match_publication(v_digest,'lefteria_fc',v_second,1,'cancel',NULL,NULL,true);
  IF club.read_first_team_live_match()<>jsonb_build_object('status','idle')
  THEN RAISE EXCEPTION 'canonical cancellation did not confirm no live match'; END IF;
END $verify$;
ROLLBACK;
