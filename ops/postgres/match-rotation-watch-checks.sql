-- Invoked in a rollback-only transaction by the disposable calendar integration fixture.
DO $watch_test$
DECLARE
  game text:=current_setting('lefteria.fixture_watch_match');
  unconfirmed_game text:=current_setting('lefteria.fixture_watch_unconfirmed_match');
  phone text:=current_setting('lefteria.fixture_watch_phone');
  session_id uuid:=gen_random_uuid(); actor uuid;
  deadline timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  secret bytea:=uuid_send(gen_random_uuid())||uuid_send(gen_random_uuid());
  code text:=left(encode(sha256(secret),'hex'),24);
  result jsonb; source jsonb; first_id text; version_ integer; events_ integer;
BEGIN
  SELECT i.id INTO STRICT actor FROM identity.mobile_identities i WHERE i.normalized_phone=phone AND i.role='coach' AND i.is_active;
  PERFORM identity.register_training_mobile_session(session_id,actor,phone,'coach',deadline);
  BEGIN
    PERFORM club.watch_rotation_clock(secret,'read',NULL,NULL);
    RAISE EXCEPTION 'Unpaired watch read allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.mobile_pair_rotation_watch(session_id,1,actor,phone,'parent',deadline,game,'pair',code);
    RAISE EXCEPTION 'Parent paired a watch';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    UPDATE club.calendar_items SET staff_day=staff_day+1,staff_end_day=staff_end_day+1 WHERE kind='match' AND id=game;
    PERFORM club.mobile_pair_rotation_watch(session_id,1,actor,phone,'coach',deadline,game,'pair',code);
    RAISE EXCEPTION 'Future fixture allowed watch pairing';
  EXCEPTION WHEN serialization_failure THEN IF SQLERRM<>'watch_match_not_available' THEN RAISE; END IF; END;
  BEGIN
    -- Use the selected fixture whose attendance has never been confirmed.
    UPDATE club.calendar_items target SET staff_day=confirmed.staff_day,staff_end_day=confirmed.staff_end_day
      FROM club.calendar_items confirmed WHERE target.kind='match' AND target.id=unconfirmed_game
        AND confirmed.kind='match' AND confirmed.id=game;
    PERFORM club.mobile_pair_rotation_watch(session_id,1,actor,phone,'coach',deadline,unconfirmed_game,'pair',code);
    RAISE EXCEPTION 'Unconfirmed attendance allowed watch pairing';
  EXCEPTION WHEN serialization_failure THEN IF SQLERRM<>'attendance_required' THEN RAISE; END IF; END;
  result:=club.mobile_pair_rotation_watch(session_id,1,actor,phone,'coach',deadline,game,'pair',code);
  IF (result->>'paired')::boolean IS DISTINCT FROM true OR (result->>'expires_at')::timestamptz>deadline THEN
    RAISE EXCEPTION 'Watch pairing scope or expiry is invalid'; END IF;
  BEGIN
    PERFORM club.watch_rotation_clock(decode(rpad(code,64,'0'),'hex'),'read',NULL,NULL);
    RAISE EXCEPTION 'Displayed pairing code acted as bearer';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.watch_rotation_clock(secret,'finish',1,NULL);
    RAISE EXCEPTION 'Watch could finish match';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=club.watch_rotation_clock(secret,'read',NULL,NULL);
  IF result->>'status' IS DISTINCT FROM 'ready' OR result->>'next_step' IS NOT NULL OR result->>'next_due_seconds' IS NOT NULL
    OR result->'enter' IS DISTINCT FROM '[]'::jsonb OR result->'leave' IS DISTINCT FROM '[]'::jsonb
    OR (result->>'elapsed_seconds')::integer IS DISTINCT FROM 0 THEN RAISE EXCEPTION 'Invalid waiting state before kickoff'; END IF;
  version_:=(result->>'version')::integer;
  BEGIN
    PERFORM club.watch_rotation_clock(secret,'confirm',version_,1);
    RAISE EXCEPTION 'Watch confirmed a substitution before kickoff';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  source:=club.mobile_match_rotation_clock(actor,phone,'coach',deadline,game,'start',version_,NULL);
  version_:=(source->>'version')::integer;
  first_id:=source->'players'->0->>'id';
  IF first_id IS NULL THEN RAISE EXCEPTION 'Missing live fixture attendee'; END IF;
  -- This fixture normally has fewer players than places. Append one synthetic due
  -- rotation to test device acknowledgement independently of schedule generation.
  UPDATE club.match_rotation_clocks SET running_since=clock_timestamp()-interval '2 minutes',
    periods=jsonb_build_array(periods->0,jsonb_build_object('start_seconds',60,'end_seconds',duration_seconds,
      'on_field',jsonb_build_array(first_id),'enter',jsonb_build_array(first_id),'leave','[]'::jsonb))
    WHERE match_id=game;
  result:=club.watch_rotation_clock(secret,'read',NULL,NULL);
  IF result ?| ARRAY['players','periods','match_id','coach','phone'] OR jsonb_array_length(result->'enter')<>1
    OR result->'enter'->0 ? 'id' OR result->'enter'->0->>'name' IS DISTINCT FROM source->'players'->0->>'name'
    OR (result->>'next_step')::integer<>1 THEN RAISE EXCEPTION 'Watch projected the wrong change'; END IF;
  BEGIN
    PERFORM club.watch_rotation_clock(secret,'confirm',version_-1,1);
    RAISE EXCEPTION 'Watch accepted a stale confirmation';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  result:=club.watch_rotation_clock(secret,'confirm',version_,1);
  IF (result->>'confirmed_step')::integer<>1 OR result->>'next_step' IS NOT NULL THEN
    RAISE EXCEPTION 'Watch confirmation missing from canonical clock'; END IF;
  PERFORM club.watch_rotation_clock(secret,'confirm',version_,1);
  SELECT count(*) INTO events_ FROM club.match_rotation_events WHERE match_id=game AND action='confirm' AND step=1;
  IF events_<>1 THEN RAISE EXCEPTION 'Watch retry duplicated match event'; END IF;
  UPDATE identity.training_mobile_sessions SET generation=2 WHERE device_session_id=session_id;
  BEGIN
    PERFORM club.watch_rotation_clock(secret,'read',NULL,NULL);
    RAISE EXCEPTION 'Watch survived a coach role/session change';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.training_mobile_sessions SET generation=1 WHERE device_session_id=session_id;
  PERFORM club.mobile_pair_rotation_watch(session_id,1,actor,phone,'coach',deadline,game,'revoke',NULL);
  BEGIN
    PERFORM club.watch_rotation_clock(secret,'read',NULL,NULL);
    RAISE EXCEPTION 'Revoked watch read allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $watch_test$;
