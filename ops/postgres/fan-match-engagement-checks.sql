\set ON_ERROR_STOP on
BEGIN;
DO $test$
DECLARE
  a uuid:=gen_random_uuid(); b uuid:=gen_random_uuid(); coach uuid:=gen_random_uuid();
  sid uuid:=gen_random_uuid(); sid2 uuid:=gen_random_uuid();
  ends timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  ph text:='35799985301'; ph2 text:='35799985302';
  day date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  base jsonb; out jsonb; item text; owner text:='lefteria_fc'; academy text:='lefteria_fc_academy';
  v integer:=99234; game text:='qa-match-one'; other text:='qa-match-two';
BEGIN
  IF EXISTS(SELECT 1 FROM public_content.documents) OR EXISTS(SELECT 1 FROM club.calendar_import_state)
    OR EXISTS(SELECT 1 FROM public_sections.current) THEN RAISE EXCEPTION 'requires empty disposable fixture'; END IF;
  IF club.fan_prediction_kickoff('2026-03-29','03:30') IS NOT NULL
    OR club.fan_prediction_kickoff('2026-10-25','03:30') IS NOT NULL
    OR club.fan_prediction_kickoff('2026-06-30','18:30') IS DISTINCT FROM '2026-06-30T15:30:00Z'::timestamptz
    OR club.fan_prediction_kickoff('2026-02-31','15:00') IS NOT NULL THEN RAISE EXCEPTION 'Cyprus kickoff conversion'; END IF;
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at) VALUES
    (a,ph,'fan','Private Name A',true,'mobile',now()),(b,ph2,'fan','Private Name B',true,'mobile',now()),
    (coach,'35799985303','coach','Test Coach',true,'mobile',now());
  PERFORM identity.register_training_mobile_session(sid,a,ph,'fan',ends);
  PERFORM identity.register_training_mobile_session(sid2,b,ph2,'fan',ends);
  base:=jsonb_build_object('organization_id',owner,'home_team','Home','away_team','Away',
    'status','Scheduled','match_date',day+1,'team_type','First Team','match_time','16:00');
  INSERT INTO public_content.documents(kind,organization_id,id,data_json,display_order)
    SELECT 'fixture',owner,id,base||jsonb_build_object('id',id)||extra,0 FROM (VALUES
    (game,'{}'::jsonb),(other,'{}'::jsonb),('qa-live','{"status":"Live"}'::jsonb),
    ('qa-no-time','{"match_time":null}'::jsonb),('qa-group','{"academy_group_id":"kids"}'::jsonb),
    ('qa-cancelled','{"status":"Cancelled"}'::jsonb),('qa-reserve','{"team_type":"Reserves"}'::jsonb),
    ('qa-past',jsonb_build_object('match_date',day-1))) f(id,extra);
  INSERT INTO public_content.documents VALUES('fixture',academy,'qa-academy',
    base||jsonb_build_object('id','qa-academy','organization_id',academy),0);
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'upcoming',NULL,NULL,NULL,NULL);
  IF jsonb_array_length(out)<>4 OR NOT out @> '[{"fixture_id":"qa-live","locked":true},{"fixture_id":"qa-no-time","locked":true}]'
    THEN RAISE EXCEPTION 'incorrect fixture isolation or lock: %',out; END IF;
  INSERT INTO public_content.documents SELECT 'fixture',owner,'qa-future-'||n,
    base||jsonb_build_object('id','qa-future-'||n,'match_date',day+2+n),n FROM generate_series(1,12) n;
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'upcoming',NULL,NULL,NULL,NULL);
  IF jsonb_array_length(out)<>10 OR out @> '[{"fixture_id":"qa-future-12"}]' THEN RAISE EXCEPTION 'unbounded feed'; END IF;
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'upcoming','qa-future-12',NULL,NULL,NULL);
  IF jsonb_array_length(out)<>1 OR NOT out @> '[{"fixture_id":"qa-future-12","locked":false}]' THEN RAISE EXCEPTION 'fixture outside first page hidden'; END IF;
  PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'predict',game,0,0,NULL);
  PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'predict',game,2,0,NULL);
  PERFORM club.fan_match_engagement(sid2,1,b,ph2,'fan',ends,'predict',game,3,1,NULL);
  PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'predict',other,1,1,NULL);
  IF (SELECT count(*) FROM club.fan_score_predictions WHERE identity_id=a)<>2 THEN RAISE EXCEPTION 'duplicate score'; END IF;
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'upcoming',NULL,NULL,NULL,NULL);
  IF NOT out @> '[{"fixture_id":"qa-match-one","my_prediction":{"home_score":2,"away_score":0}}]' THEN RAISE EXCEPTION 'own guess missing'; END IF;
  FOREACH item IN ARRAY ARRAY['qa-live','qa-no-time','qa-cancelled','qa-past'] LOOP
    BEGIN PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'predict',item,0,0,NULL);
      RAISE EXCEPTION 'closed prediction allowed'; EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
  END LOOP;
  FOREACH item IN ARRAY ARRAY['qa-group','qa-academy','qa-reserve','unknown'] LOOP
    BEGIN PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'predict',item,0,0,NULL);
      RAISE EXCEPTION 'outside scope'; EXCEPTION WHEN no_data_found THEN NULL; END;
  END LOOP;
  BEGIN PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'predict',game,21,0,NULL);
    RAISE EXCEPTION 'out-of-range score'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN PERFORM club.fan_match_engagement(sid,1,b,ph2,'fan',ends,'upcoming',NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'wrong session'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE public_content.documents SET data_json=data_json||jsonb_build_object('status','Completed','home_score',2,'away_score',0)
    WHERE kind='fixture' AND id IN(game,other);
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'upcoming',game,NULL,NULL,NULL);
  IF NOT out @> '[{"fixture_id":"qa-match-one","locked":true,"my_prediction":{"home_score":2,"away_score":0}}]' THEN RAISE EXCEPTION 'closed selection lost guess'; END IF;
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'leaderboard',NULL,NULL,NULL,NULL);
  IF out#>>'{leaderboard,0,points}'<>'5' OR out#>>'{leaderboard,1,points}'<>'2' OR out->>'my_rank'<>'1'
    OR out#>>'{leaderboard,0,predictions}'<>'2' OR out::text LIKE '%Private Name%' THEN RAISE EXCEPTION 'bad ranks %',out; END IF;
  UPDATE public_content.documents SET data_json=data_json||'{"home_score":3,"away_score":1}' WHERE kind='fixture' AND id=game;
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'leaderboard',NULL,NULL,NULL,NULL);
  IF out->>'my_rank'<>'2' OR out#>>'{leaderboard,0,exacts}'<>'1' THEN RAISE EXCEPTION 'correction %',out; END IF;

  INSERT INTO club.teams(id,organization_id,name) VALUES('qa-team',owner,'First Team');
  INSERT INTO club.players(id,organization_id,name,number,position,team_type,is_active,is_archived,is_transferred,has_explicit_picker_fields)
    VALUES ('qa-p1',owner,'Player One',1,'Goalkeeper','First Team',true,false,false,true),
      ('qa-p2',owner,'Player Two',2,'Defender','First Team',true,false,false,true),
      ('qa-hidden',owner,'Private Squad Name',3,'Defender','First Team',true,false,false,true);
  INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
    VALUES('initial',repeat('d',64),'MikeCy-com/Lefteria-FC',repeat('a',40),'development',0,0,now());
  INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,source_commit,environment,
    exported_at,applied_at,documents_count,sources_count,issues_count)
    VALUES(v,repeat('e',64),repeat('d',64),'MikeCy-com/Lefteria-FC',repeat('a',40),'development',now(),now(),2,0,0);
  INSERT INTO public_sections.documents SELECT v,'player',owner,id,jsonb_build_object('organization_id',owner,'id',id,'name',name),number
    FROM club.players WHERE id IN ('qa-p1','qa-p2');
  INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',v);
  INSERT INTO club.calendar_import_state(id,digest,roster_digest,source_commit,environment,time_zone,is_complete,
    exported_at,applied_at,counts_json,manifest_bytes) VALUES('initial',repeat('a',64),repeat('b',64),repeat('c',40),
    'development','Asia/Nicosia',true,now(),now(),'{"quarantined_rows":0}',decode('7b7d','hex'));
  INSERT INTO migration.calendar_source_documents(collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
    VALUES('fixtures',0,repeat('a',64),'item','match',game,jsonb_build_object('id',game,
      'completed_at',now()-interval '2 hours','squad_player_ids',jsonb_build_array('qa-p1','qa-p2','qa-hidden'))::text);
  INSERT INTO club.calendar_items(kind,id,organization_id,source_collection,source_ordinal,event_type,status,is_cancelled,is_archived,
    staff_day,staff_end_day,staff_projection_json) VALUES('match',game,owner,'fixtures',0,'match','completed',false,false,day,day,'{}');
  INSERT INTO club.calendar_item_scopes(kind,event_id,organization_id,scope_kind,record_id,team_id)
    VALUES('match',game,owner,'team','qa-team','qa-team');
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'ballot',game,NULL,NULL,NULL);
  IF out->>'voting_open'<>'true' OR jsonb_array_length(out->'players')<>2 OR out::text LIKE '%Private Squad%'
    THEN RAISE EXCEPTION 'imported squad %',out; END IF;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
    VALUES(coach,'qa-match-admin','Fixture Timing','super_admin',true,'fixture-hash',false,false);
  INSERT INTO club.group_match_timing(organization_id,host_id,duration_minutes,players_on_field,version,updated_by)
    VALUES(owner,'qa-team',90,11,1,coach);
  INSERT INTO club.match_workspaces(organization_id,match_id,host_id,version,state,squad,updated_by,timing_frozen,attendance_ids)
    VALUES(owner,game,'qa-team',1,'selected','[]',coach,true,'["qa-p1","qa-p2","qa-hidden"]');
  INSERT INTO club.matchday_windows(match_id,finished_at,opened_by) VALUES(game,clock_timestamp()-interval '1 hour',coach);
  PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'vote',game,NULL,NULL,'qa-p1');
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'vote',game,NULL,NULL,'qa-p2');
  IF out->>'my_vote_player_id'<>'qa-p2' OR out->>'total_votes'<>'1' OR out->>'winner' IS NOT NULL THEN RAISE EXCEPTION 'recast %',out; END IF;
  out:=club.fan_match_engagement(sid2,1,b,ph2,'fan',ends,'ballot',game,NULL,NULL,NULL);
  IF out->>'my_vote_player_id' IS NOT NULL THEN RAISE EXCEPTION 'leaked personal vote'; END IF;
  BEGIN PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'vote',game,NULL,NULL,'qa-hidden');
    RAISE EXCEPTION 'private participant accepted'; EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  UPDATE club.matchday_windows SET finished_at=clock_timestamp()-interval '49 hours',recorded_at=clock_timestamp()-interval '48 hours' WHERE match_id=game;
  out:=club.fan_match_engagement(sid,1,a,ph,'fan',ends,'ballot',game,NULL,NULL,NULL);
  IF out->>'voting_open'<>'false' OR out#>>'{winner,id}'<>'qa-p2' THEN RAISE EXCEPTION 'closed ballot %',out; END IF;
  BEGIN PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'vote',game,NULL,NULL,'qa-p1');
    RAISE EXCEPTION 'late vote'; EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
  PERFORM club.fan_match_engagement(gen_random_uuid(),0,a,ph,'fan',ends,'leaderboard',NULL,NULL,NULL,NULL);
  BEGIN PERFORM club.fan_match_engagement(sid,0,a,ph,'fan',ends,'leaderboard',NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'tracked session downgrade'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=sid;
  BEGIN PERFORM club.fan_match_engagement(sid,1,a,ph,'fan',ends,'leaderboard',NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'revoked session'; EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $test$;
ROLLBACK;
