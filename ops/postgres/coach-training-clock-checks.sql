-- Called within the rolled-back Academy plan lifecycle, after a real publication.
CREATE FUNCTION pg_temp.check_training_clock(plan uuid, group_ text, admin_ uuid, event_ text)
RETURNS void LANGUAGE plpgsql AS $test$
DECLARE
  actor uuid:=gen_random_uuid(); sid uuid:=gen_random_uuid(); expiry timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  phone text:='35799500875'; staff_ text:='ci_clock_'||left(actor::text,12); today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  secret bytea:=sha256(convert_to(sid::text,'UTF8')); fingerprint text:=left(encode(sha256(convert_to('training:','UTF8')||secret),'hex'),24);
  fixture jsonb:='[{"title":"Πάσες","category":"technical","duration_minutes":20},
    {"title":"Χαλάρωση","category":"recovery","duration_minutes":10},{"title":"Παιχνίδι","category":"game","duration_minutes":30}]';
  clock_ jsonb; version_ integer;
BEGIN
  INSERT INTO migration.staff_relationship_import_state(id,digest,roster_digest,source_commit,environment,staff_count,
    team_assignments_count,group_assignments_count,group_coaches_count,contacts_count,applied_at)
    VALUES('initial',repeat('b',64),repeat('a',64),repeat('a',40),'development',1,0,1,0,1,clock_timestamp());
  INSERT INTO migration.account_import_state(id,digest,roster_digest,staff_digest,source_commit,environment,
    exported_at,applied_at,counts_json,manifest_bytes)
    VALUES('initial',repeat('d',64),repeat('a',64),repeat('b',64),repeat('a',40),'development',clock_timestamp(),clock_timestamp(),'{}',decode('00','hex'));
  INSERT INTO club.staff(id,name,job_role,team_type,is_active,is_archived,has_explicit_active,has_explicit_archived)
    VALUES(staff_,'Synthetic training coach','Youth Coach','Academy',true,false,true,true);
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
    VALUES(actor,phone,'coach','Synthetic coach',true,'mobile',clock_timestamp());
  INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,staff_id,import_digest)
    VALUES('staff',staff_,'staff_own',phone,staff_,repeat('d',64));
  INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
    VALUES(actor,staff_,'staff_own','coach',phone,'staff',true);
  INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
    VALUES(staff_,group_,'lefteria_fc_academy',true,false,false,false);
  PERFORM identity.register_training_mobile_session(sid,actor,phone,'coach',expiry);
  BEGIN
    PERFORM club.mobile_training_clock(sid,1,actor,phone,'coach',expiry,event_,'read',NULL);
    RAISE EXCEPTION 'Future event admitted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  plan:=gen_random_uuid();
  PERFORM club.write_admin_academy_training_plan(repeat('d',64),'lefteria_fc_academy',plan,group_,today,'14:00',60,'Synthetic training clock','Test field','',0,false);
  PERFORM club.approve_admin_academy_training_plan(repeat('d',64),'lefteria_fc_academy',plan,1);
  event_:=club.publish_admin_academy_training_plan(repeat('d',64),'lefteria_fc_academy',plan,1,true)->>'event_id';
  BEGIN
    PERFORM club.mobile_training_clock(sid,1,actor,phone,'coach',expiry,event_,'read',NULL);
    RAISE EXCEPTION 'Empty plan admitted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  INSERT INTO club.academy_training_delivery_revisions(plan_id,sequence_version,schedule_version,actor_id,drills)
    VALUES(plan,1,1,admin_,fixture);
  clock_:=club.mobile_training_clock(sid,1,actor,phone,'coach',expiry,event_,'read',NULL);
  IF clock_->>'status'<>'ready' OR clock_->'steps' IS DISTINCT FROM
    '[{"title":"Πάσες","kind":"drill","duration_seconds":1200},{"title":"Χαλάρωση","kind":"recovery","duration_seconds":600},
      {"title":"Παιχνίδι","kind":"drill","duration_seconds":1800}]'::jsonb THEN RAISE EXCEPTION 'Wrong builder projection: %',clock_; END IF;
  version_:=(clock_->>'version')::integer;
  PERFORM club.mobile_pair_training_watch(sid,1,actor,phone,'coach',expiry,event_,'pair',fingerprint);
  IF club.watch_training_clock(secret,'read',NULL) IS DISTINCT FROM clock_ THEN RAISE EXCEPTION 'Watch projection differs'; END IF;
  BEGIN
    PERFORM club.watch_training_clock(decode(rpad(fingerprint,64,'0'),'hex'),'read',NULL);
    RAISE EXCEPTION 'Pairing code is a bearer';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.watch_rotation_clock(secret,'read',NULL,NULL);RAISE EXCEPTION 'Training watch admitted to match clock';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  clock_:=club.watch_training_clock(secret,'start',version_);
  BEGIN
    PERFORM club.watch_training_clock(secret,'skip',version_);RAISE EXCEPTION 'Stale command accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  -- A new builder revision after kickoff must not reorder a running session.
  INSERT INTO club.academy_training_delivery_revisions(plan_id,sequence_version,schedule_version,actor_id,drills)
    VALUES(plan,2,1,admin_,jsonb_set(fixture,'{0,title}','"Edited later"'));
  IF clock_->>'status'<>'running' THEN RAISE EXCEPTION 'Clock did not start'; END IF;
  UPDATE club.training_session_clocks SET since=clock_timestamp()-interval '2 minutes' WHERE plan_id=plan;
  clock_:=club.mobile_training_clock(sid,1,actor,phone,'coach',expiry,event_,'pause',(clock_->>'version')::int);
  IF clock_->>'status'<>'paused' OR (clock_->>'elapsed_seconds')::int NOT BETWEEN 120 AND 122 THEN RAISE EXCEPTION 'Pause drift'; END IF;
  clock_:=club.watch_training_clock(secret,'resume',(clock_->>'version')::int);
  UPDATE club.training_session_clocks SET since=clock_timestamp()-interval '21 minutes' WHERE plan_id=plan;
  clock_:=club.watch_training_clock(secret,'read',NULL);
  IF clock_->>'status'<>'break' OR clock_->>'step'<>'0' OR clock_->>'elapsed_seconds'<>'1200' OR clock_->'steps'->0->>'title'<>'Πάσες'
    THEN RAISE EXCEPTION 'Expected pinned exercise boundary: %',clock_; END IF;
  clock_:=club.watch_training_clock(secret,'next',(clock_->>'version')::int);
  IF clock_->>'status'<>'running' OR clock_->>'step'<>'1' THEN RAISE EXCEPTION 'Recovery not started'; END IF;
  clock_:=club.watch_training_clock(secret,'skip',(clock_->>'version')::int);
  IF clock_->>'step'<>'2' THEN RAISE EXCEPTION 'Unexpected skip'; END IF;
  UPDATE club.calendar_items SET is_cancelled=true WHERE kind='training' AND id=event_;
  BEGIN
    PERFORM club.watch_training_clock(secret,'read',NULL);RAISE EXCEPTION 'Cancelled session disclosed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.calendar_items SET is_cancelled=false WHERE kind='training' AND id=event_;
  DELETE FROM club.staff_academy_groups WHERE staff_id=staff_ AND academy_group_id=group_;
  BEGIN
    PERFORM club.watch_training_clock(secret,'read',NULL);RAISE EXCEPTION 'Removed coach read plan';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
    VALUES(staff_,group_,'lefteria_fc_academy',true,false,false,false);
  clock_:=club.watch_training_clock(secret,'finish',(clock_->>'version')::int);
  IF clock_->>'status'<>'finished' THEN RAISE EXCEPTION 'Watch could not finish'; END IF;
  PERFORM club.mobile_pair_training_watch(sid,1,actor,phone,'coach',expiry,event_,'revoke',NULL);
  BEGIN
    PERFORM club.watch_training_clock(secret,'read',NULL);RAISE EXCEPTION 'Revoked watch read remaining plan';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $test$;
