\set ON_ERROR_STOP on
\set ECHO none
-- Disposable integration DB only. Exercises production functions with
-- synthetic records. No delivery, payment or SMS provider is contacted.
BEGIN;
DO $checks$
DECLARE
  owner_id uuid:=gen_random_uuid(); staff_id uuid:=gen_random_uuid();
  academy text:='lefteria_fc_academy';
  owner_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  staff_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  lesson uuid:=gen_random_uuid(); quiz uuid:=gen_random_uuid();
  questions jsonb; result jsonb; now_utc timestamptz:=clock_timestamp();
BEGIN
  IF current_database()<>'lefteria_rewrite_identity_tests' THEN
    RAISE EXCEPTION 'playerx_requires_disposable_identity_fixture'; END IF;
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(owner_id,'px-owner-'||owner_id,'Test school owner','super_admin',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(owner_id,academy);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),owner_token,owner_id,repeat('a',64),now_utc,now_utc+interval '1 hour');
  PERFORM identity.create_managed_admin(owner_token,staff_id,'px-staff-'||staff_id,
      'Test school manager','school_manager','$2b$12$'||repeat('a',53),ARRAY[academy]);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),staff_token,staff_id,repeat('b',64),now_utc,now_utc+interval '1 hour');

  -- Exercise the production boundary with synthetic identities, no external traffic.
  DECLARE
    fan uuid:=gen_random_uuid(); device uuid:=gen_random_uuid(); offer uuid; ticket uuid:=gen_random_uuid();
    phone text:='35799272161'; today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
    expiry timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
    audience text:='https://playerx.example.invalid'; digest bytea:=sha256(convert_to(fan::text,'UTF8'));
    marker bigint; birth date:=(today-interval '12 years')::date; other_id uuid; other_marker bigint;
    pay uuid:=gen_random_uuid(); nonce text:=md5(pay::text)||md5(pay::text||'test');
  BEGIN
    BEGIN
      PERFORM hub.admin_playerx_membership(staff_token,'read',NULL,NULL,NULL,NULL,true);
      RAISE EXCEPTION 'school_manager_read_billing';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,owner_id,true);
    INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,owner_id,true);
    INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled,fan_enrollment_enabled)
      VALUES(1,today-1,today+300,today,owner_id,true,true);
    INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band)
      SELECT 1,y,CASE WHEN y=6 THEN 'U6' WHEN y<=8 THEN 'U8' WHEN y<=10 THEN 'U10'
        WHEN y<=12 THEN 'U12' WHEN y<=14 THEN 'U14' WHEN y<=16 THEN 'U16' ELSE 'U18' END FROM generate_series(6,18) y;
    INSERT INTO hub.fan_plan_prices(organization_id,track,monthly_price_cents,is_enabled) VALUES(academy,'parent',2100,true);
    result:=hub.admin_playerx_membership(owner_token,'create',0,NULL,'Academy',1200,false);
    offer:=(result#>>'{offers,0,id}')::uuid;
    IF offer IS NULL OR EXISTS(SELECT 1 FROM hub.playerx_current_offer()) THEN RAISE EXCEPTION 'draft_published'; END IF;
    BEGIN
      PERFORM hub.admin_playerx_membership(owner_token,'publish',0,offer,NULL,NULL,true);
      RAISE EXCEPTION 'stale_price_write';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    PERFORM hub.admin_playerx_membership(owner_token,'publish',1,offer,NULL,NULL,true);
    INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at,birthday)
      VALUES(fan,phone,'fan','Test member',true,'mobile',clock_timestamp(),birth);
    PERFORM identity.register_training_mobile_session(device,fan,phone,'fan',expiry);
    UPDATE identity.training_mobile_sessions SET otp_challenge_id=gen_random_uuid() WHERE device_session_id=device;
    PERFORM identity.register_playerx_fan(device,fan,phone,expiry,audience,digest);
    result:=hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
    IF result->>'offer' IS NOT NULL OR result->>'needs_review' IS DISTINCT FROM 'true'
      THEN RAISE EXCEPTION 'unverified_offer'; END IF;
    BEGIN
      PERFORM hub.playerx_membership(audience,digest,true,'request',ticket,offer,2,1200,NULL);
      RAISE EXCEPTION 'age_gate_ignored';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    PERFORM hub.admin_fan_subscription_age(owner_token,'verify_player',phone,fan,birth,gen_random_uuid(),true);
    result:=hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
    IF result#>>'{offer,price_cents}' IS DISTINCT FROM '1200' THEN RAISE EXCEPTION 'offer_missing'; END IF;
    marker:=(result#>>'{notices,0,id}')::bigint;
    BEGIN
      PERFORM hub.playerx_membership(audience,digest,false,'request',ticket,offer,2,1200,NULL);
      RAISE EXCEPTION 'delivery_held';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    BEGIN
      PERFORM hub.playerx_membership(audience,digest,true,'request',ticket,offer,2,999,NULL);
      RAISE EXCEPTION 'tampered_price';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    PERFORM hub.playerx_membership(audience,digest,true,'request',ticket,offer,2,1200,NULL);
    PERFORM hub.playerx_membership(audience,digest,true,'request',ticket,offer,2,1200,NULL);
    BEGIN
      PERFORM hub.playerx_membership(audience,digest,true,'request',gen_random_uuid(),offer,2,1200,NULL);
      RAISE EXCEPTION 'duplicate_open';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    result:=hub.admin_playerx_membership(owner_token,'review',1,ticket,NULL,NULL,true);
    IF result->>'queue_size' IS DISTINCT FROM '1' OR result#>>'{requests,0,state}' IS DISTINCT FROM 'reviewing'
       OR result::text LIKE '%'||phone||'%' OR result::text LIKE '%'||fan::text||'%'
       THEN RAISE EXCEPTION 'unexpected_queue'; END IF;
    BEGIN
      PERFORM hub.playerx_membership(audience,digest,true,'withdraw',ticket,NULL,1,NULL,NULL);
      RAISE EXCEPTION 'stale_withdrawal';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    result:=hub.playerx_membership(audience,digest,true,'seen',NULL,NULL,NULL,NULL,marker);
    IF result#>>'{notices,0,seen}' IS DISTINCT FROM 'false' OR result#>>'{notices,2,seen}' IS DISTINCT FROM 'true'
       THEN RAISE EXCEPTION 'notice_race'; END IF;
    INSERT INTO hub.playerx_members(organization_id,kind,subject_key)
      VALUES(academy,'fan_player',hub.playerx_subject(academy,'fan_player',gen_random_uuid()::text)) RETURNING id INTO other_id;
    INSERT INTO hub.playerx_notices(member_id,kind) VALUES(other_id,'welcome') RETURNING id INTO other_marker;
    BEGIN
      PERFORM hub.playerx_membership(audience,digest,true,'seen',NULL,NULL,NULL,NULL,other_marker);
      RAISE EXCEPTION 'foreign_marker';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    PERFORM hub.admin_playerx_membership(owner_token,'close',2,ticket,NULL,NULL,true);
    IF EXISTS(SELECT 1 FROM hub.fan_subscriptions WHERE subscriber_identity_id=fan)
       OR EXISTS(SELECT 1 FROM finance.payment_requests WHERE id=ticket)
       THEN RAISE EXCEPTION 'ticket_granted_access'; END IF;
    ticket:=gen_random_uuid();
    PERFORM hub.playerx_membership(audience,digest,true,'request',ticket,offer,2,1200,NULL);
    PERFORM hub.playerx_membership(audience,digest,true,'withdraw',ticket,NULL,1,NULL,NULL);
    ticket:=gen_random_uuid();
    PERFORM hub.playerx_membership(audience,digest,true,'request',ticket,offer,2,1200,NULL);
    PERFORM hub.admin_playerx_membership(owner_token,'pause',2,offer,NULL,NULL,true);
    PERFORM hub.admin_playerx_membership(owner_token,'publish',3,offer,NULL,NULL,true);
    BEGIN
      PERFORM hub.admin_playerx_membership(owner_token,'review',1,ticket,NULL,NULL,true);
      RAISE EXCEPTION 'superseded_offer_accepted';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    PERFORM hub.admin_playerx_membership(owner_token,'decline',1,ticket,NULL,NULL,true);
    IF NOT EXISTS(SELECT 1 FROM hub.fan_plan_prices WHERE organization_id=academy AND track='parent'
      AND monthly_price_cents=2100 AND is_enabled) THEN RAISE EXCEPTION 'parent_price_changed'; END IF;

    -- The existing provider ledger, never a queue decision, supplies the receipt.
    PERFORM hub.reserve_mobile_fan_payabl(fan,phone,'fan',expiry,academy,'player',1200,pay,nonce,'ci@example.invalid','Test','Fan');
    PERFORM hub.ready_mobile_fan_payabl(fan,phone,'fan',expiry,academy,pay,'https://sandbox.payabl.com/test','991221');
    result:=hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
    IF result->>'offer' IS NOT NULL OR result#>>'{notices,0,kind}' IS DISTINCT FROM 'pending'
      THEN RAISE EXCEPTION 'missing_pending'; END IF;
    PERFORM finance.apply_payabl_notification(pay,nonce,'991221','capture',0,1794260000,
      'LFC'||left(replace(pay::text,'-',''),27),'',1200,'EUR');
    result:=hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
    PERFORM hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
    IF result#>>'{notices,0,kind}' IS DISTINCT FROM 'active'
      OR (SELECT count(*) FROM hub.playerx_notices WHERE kind='active')<>1
      THEN RAISE EXCEPTION 'capture_notice'; END IF;
    -- Two adjacent editions and a missing week. Only the test transaction
    -- advances the calendar by moving the fixture dates, never a learner input.
    DECLARE
      monday date:=hub.playerx_school_monday(); slot text:='shoulder_check';
      first_id integer; second_id integer; page jsonb; board jsonb;
      sample jsonb:='{"scene":{"topic":"shoulder_check","category":"scan","title":"Scan","position":"Midfield",
        "objective":"Check pressure","term":"Scan","definition":"Look behind","scene":"Pass from the left",
        "question":"Πού παίζεις;","ball":4,"markers":[
          {"number":8,"kind":"self","x":40,"y":50,"label":"You","cue":"Look"},
          {"number":4,"kind":"teammate","x":20,"y":40,"label":"Back","cue":"Pass"},
          {"number":9,"kind":"opponent","x":45,"y":60,"label":"Press","cue":"Near"},
          {"number":6,"kind":"teammate","x":55,"y":30,"label":"Option","cue":"Wide"},
          {"number":7,"kind":"space","x":75,"y":40,"label":"Gap","cue":"Open"}],
        "choices":[
          {"id":"a","label":"Pass","correct":true,"explanation":"Free","reminder":"Scan","reflection":"When?","target":6},
          {"id":"b","label":"Turn","correct":false,"explanation":"Blocked","reminder":"Scan","reflection":"How?","target":9},
          {"id":"c","label":"Wait","correct":false,"explanation":"Late","reminder":"Run","reflection":"Why?","target":4}]},
        "hints":{"goalkeeper":"Call","defender":"See","midfielder":"Check","forward":"Move",
          "question":"Who?","challenge":"Find space","video":"Watch"}}';
    BEGIN
      BEGIN
        PERFORM hub.admin_playerx_reading_week(staff_token,'lefteria_fc','read',monday,NULL,NULL,NULL);
        RAISE EXCEPTION 'cross_school_read';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      board:=hub.admin_playerx_reading_week(staff_token,academy,'submit',monday,slot,0,sample);
      first_id:=(board#>>'{items,0,version}')::integer;
      IF first_id IS NULL OR first_id<=1 OR board#>>'{items,0,can_approve}' IS DISTINCT FROM 'false'
        THEN RAISE EXCEPTION 'invalid_submission'; END IF;
      BEGIN
        PERFORM hub.admin_playerx_reading_week(staff_token,academy,'approve',monday,slot,first_id,NULL);
        RAISE EXCEPTION 'self_approval';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      PERFORM hub.admin_playerx_reading_week(owner_token,academy,'approve',monday,slot,first_id,NULL);
      IF hub.playerx_reading(audience,digest,true,NULL,1,NULL,NULL,NULL)<>'[]'::jsonb
        THEN RAISE EXCEPTION 'unpublished_reading'; END IF;
      PERFORM hub.admin_playerx_reading_week(staff_token,academy,'publish',monday,slot,first_id,NULL);
      IF hub.playerx_reading(audience,digest,true,NULL,1,NULL,NULL,NULL)<>'[]'::jsonb
        THEN RAISE EXCEPTION 'disabled_reading'; END IF;
      PERFORM hub.configure_playerx_reading(staff_token,academy,slot,1,0,true);
      page:=hub.playerx_reading(audience,digest,true,NULL,1,NULL,NULL,NULL);
      IF page#>>'{0,version}' IS DISTINCT FROM first_id::text OR page::text LIKE '%"correct"%'
        OR page::text LIKE '%explanation%' OR page::text LIKE '%Blocked%' OR page#>>'{0,attempts}' IS DISTINCT FROM '0'
        THEN RAISE EXCEPTION 'answer_bank_or_progress_exposed'; END IF;
      page:=hub.playerx_reading(audience,digest,true,slot,first_id,1,0,'a');
      IF page#>>'{0,feedback,explanation}' IS DISTINCT FROM 'Free' OR page::text LIKE '%Blocked%'
        THEN RAISE EXCEPTION 'wrong_feedback'; END IF;
      BEGIN
        PERFORM hub.playerx_reading(audience,digest,true,slot,first_id,1,0,'b');
        RAISE EXCEPTION 'replay';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      BEGIN
        PERFORM hub.admin_playerx_reading_week(staff_token,academy,'submit',monday+7,slot,0,
          jsonb_set(jsonb_set(sample,'{scene,title}','"New title"'),'{scene,question}',
            to_jsonb(normalize(sample#>>'{scene,question}',NFD))));
        RAISE EXCEPTION 'repeat_accepted';
      EXCEPTION WHEN SQLSTATE 'PX001' THEN NULL; END;
      sample:=jsonb_set(sample,'{scene,scene}','"Pass from the right"');
      board:=hub.admin_playerx_reading_week(staff_token,academy,'submit',monday+7,slot,0,sample);
      second_id:=(board#>>'{items,0,version}')::integer;
      PERFORM hub.admin_playerx_reading_week(owner_token,academy,'approve',monday+7,slot,second_id,NULL);
      PERFORM hub.admin_playerx_reading_week(staff_token,academy,'publish',monday+7,slot,second_id,NULL);
      UPDATE hub.playerx_reading_weeks SET week_start=monday-7 WHERE version=first_id;
      IF hub.playerx_reading(audience,digest,true,NULL,1,NULL,NULL,NULL)<>'[]'::jsonb
        THEN RAISE EXCEPTION 'silent_replay_in_gap'; END IF;
      UPDATE hub.playerx_reading_weeks SET week_start=monday WHERE version=second_id;
      page:=hub.playerx_reading(audience,digest,true,NULL,1,NULL,NULL,NULL);
      IF page#>>'{0,version}' IS DISTINCT FROM second_id::text OR page#>>'{0,attempts}' IS DISTINCT FROM '0'
        OR page#>>'{0,feedback}' IS NOT NULL OR page#>>'{0,face,scene}' IS DISTINCT FROM 'Pass from the right'
        THEN RAISE EXCEPTION 'old_attempt_carried_forward'; END IF;
      BEGIN
        PERFORM hub.playerx_reading(audience,digest,true,slot,first_id,1,1,'b');
        RAISE EXCEPTION 'old_version_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      BEGIN
        PERFORM hub.admin_playerx_reading_week(owner_token,academy,'withdraw',monday,slot,first_id,NULL);
        RAISE EXCEPTION 'stale_editor';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      -- A revoked publisher immediately loses delivery even while the reviewer is active.
      PERFORM hub.configure_playerx_reading(owner_token,academy,slot,1,1,true);
      BEGIN
        UPDATE identity.admin_accounts SET is_active=false WHERE id=staff_id;
        IF hub.playerx_reading(audience,digest,true,NULL,1,NULL,NULL,NULL)<>'[]'::jsonb
          THEN RAISE EXCEPTION 'inactive_publisher'; END IF;
        RAISE EXCEPTION 'undo_test' USING ERRCODE='PT001';
      EXCEPTION WHEN SQLSTATE 'PT001' THEN NULL; END;
      PERFORM hub.admin_playerx_reading_week(owner_token,academy,'withdraw',monday,slot,second_id,NULL);
      IF hub.playerx_reading(audience,digest,true,NULL,1,NULL,NULL,NULL)<>'[]'::jsonb
        THEN RAISE EXCEPTION 'withdrawn_reading'; END IF;
    END;


    -- The Unity week is independent of the curriculum clock. Exercise both handoffs with an isolated paid learner.
    DECLARE
      monday date:=hub.playerx_school_monday(); rev integer; row_state jsonb; out_scene jsonb; next_slot jsonb;
      transfer bytea:=sha256(convert_to(gen_random_uuid()::text,'UTF8')); lease uuid:=gen_random_uuid(); job jsonb;
      source jsonb:='{"title":"Το κενό στον άξονα","objective":"Κοίτα πίσω και παίξε στον ελεύθερο συμπαίκτη.","size":5,"controlled":2,"owner":1,"players":[{"x":4,"y":50},{"x":23,"y":58},{"x":46,"y":38},{"x":42,"y":78},{"x":71,"y":57},{"x":96,"y":50},{"x":79,"y":52},{"x":54,"y":41},{"x":60,"y":68},{"x":30,"y":37}],"pack":{"unit":23,"topic":"passing","age_min":6,"age_max":12,"lesson":"Έλεγξε πρώτα τον χώρο πίσω σου. Δες ποιος συμπαίκτης έχει χώρο και μείνε σε γωνία που ανοίγει τη γραμμή πάσας.","questions":[{"prompt":"Πώς βρίσκεις τον ελεύθερο συμπαίκτη;","choices":["Ελέγχω τον χώρο","Την πίεση","Μετακινούμαι πλάγια","Κλείνω τα μάτια"],"correct_index":0,"explanation":"Βλέπω όλο το γήπεδο πριν αποφασίσω."},{"prompt":"Τι κοιτάς πριν από την υποδοχή;","choices":["Ελέγχω τον χώρο","Την πίεση","Μετακινούμαι πλάγια","Κλείνω τα μάτια"],"correct_index":1,"explanation":"Βλέπω όλο το γήπεδο πριν αποφασίσω."},{"prompt":"Πώς αλλάζεις γωνία για την πάσα;","choices":["Ελέγχω τον χώρο","Την πίεση","Μετακινούμαι πλάγια","Κλείνω τα μάτια"],"correct_index":2,"explanation":"Βλέπω όλο το γήπεδο πριν αποφασίσω."}]}}';
      slot jsonb:=jsonb_build_object('week_start',monday,'position','midfielder');
      request jsonb:=jsonb_build_object('action','queue','week_start',monday+14,'position','all',
         'batch',jsonb_build_object('size',5,'topic','passing','weeks',2,'unit',23));
    BEGIN
      BEGIN
        PERFORM hub.admin_playerx_studio(staff_token,'lefteria_fc',slot||'{"action":"read"}');
        RAISE EXCEPTION 'studio_cross_school';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_playerx_studio(staff_token,academy,request);
        RAISE EXCEPTION 'studio_disabled';
      EXCEPTION WHEN SQLSTATE 'PX005' THEN NULL; END;
      BEGIN
        PERFORM hub.admin_playerx_studio(staff_token,academy,slot||jsonb_build_object('action','save','version',0,
          'material',jsonb_set(source,'{players,0,x}','75')));
        RAISE EXCEPTION 'studio_invalid_keeper';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      row_state:=hub.admin_playerx_studio(staff_token,academy,slot||jsonb_build_object('action','save','version',0,'material',source));
      rev:=(row_state#>>'{items,0,version}')::integer;
      row_state:=hub.admin_playerx_studio(staff_token,academy,slot||jsonb_build_object('action','submit','version',rev));
      IF row_state#>>'{items,0,lesson_id}' IS NULL OR NOT EXISTS(
        SELECT FROM hub.player_quizzes WHERE id=(row_state#>>'{items,0,quiz_id}')::uuid AND position='midfielder'
        AND week_number=23 AND status='review_required') THEN RAISE EXCEPTION 'missing_private_drafts'; END IF;
      IF NOT EXISTS(SELECT FROM hub.content c JOIN hub.review_events e ON c.id=e.content_id
        WHERE c.id=(row_state#>>'{items,0,lesson_id}')::uuid AND c.provenance='human' AND e.action='generated'
        AND e.metadata->>'source'='human_admin_draft') THEN RAISE EXCEPTION 'studio_human_source'; END IF;
      BEGIN
        PERFORM hub.admin_playerx_studio(owner_token,academy,slot||jsonb_build_object('action','approve','version',rev));
        RAISE EXCEPTION 'studio_stale_approve';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      rev:=(row_state#>>'{items,0,version}')::integer;
      BEGIN
        PERFORM hub.admin_playerx_studio(staff_token,academy,slot||jsonb_build_object('action','approve','version',rev));
        RAISE EXCEPTION 'studio_self_approval';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      row_state:=hub.admin_playerx_studio(owner_token,academy,slot||jsonb_build_object('action','approve','version',rev));
      IF hub.playerx_studio_access(audience,digest,true,'midfielder',NULL,NULL,true,true)->>'version' IS NOT NULL
         THEN RAISE EXCEPTION 'studio_early'; END IF;
      row_state:=hub.admin_playerx_studio(staff_token,academy,slot||jsonb_build_object('action','publish','version',row_state#>'{items,0,version}'));
      rev:=(row_state#>>'{items,0,version}')::integer;
      IF hub.playerx_studio_access(audience,digest,true,'winger',NULL,NULL,true,true)->>'version' IS NOT NULL
         THEN RAISE EXCEPTION 'studio_position_leak'; END IF;
      PERFORM hub.playerx_studio_access(audience,digest,true,'midfielder',rev,transfer,true,true);
      -- Simulate permission loss at the very last write without timing-sensitive sleeps.
      CREATE FUNCTION pg_temp.simulate_studio_pause() RETURNS trigger LANGUAGE plpgsql AS $pause$
      BEGIN
        UPDATE hub.playerx_members SET paused=true WHERE id=CASE WHEN TG_OP='DELETE' THEN OLD.member_id ELSE NEW.member_id END;
        RETURN NULL;
      END $pause$;
      CREATE TRIGGER studio_pause AFTER INSERT OR UPDATE OR DELETE ON hub.playerx_studio_codes
        FOR EACH ROW EXECUTE FUNCTION pg_temp.simulate_studio_pause();
      BEGIN
        PERFORM hub.playerx_studio_access(audience,digest,true,'midfielder',rev,transfer,true,true);
        RAISE EXCEPTION 'studio_permission_lost_at_issue';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.playerx_studio_access(audience,NULL,true,NULL,NULL,transfer,true,true);
        RAISE EXCEPTION 'studio_permission_lost_at_redemption';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      DROP TRIGGER studio_pause ON hub.playerx_studio_codes;
      out_scene:=hub.playerx_studio_access(audience,NULL,true,NULL,NULL,transfer,true,true);
      IF out_scene IS DISTINCT FROM (source-'pack')||slot||jsonb_build_object('schema',1,'version',rev)
        THEN RAISE EXCEPTION 'studio_payload'; END IF;
      BEGIN
        PERFORM hub.playerx_studio_access(audience,NULL,true,NULL,NULL,transfer,true,true);
        RAISE EXCEPTION 'studio_replay';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      PERFORM hub.playerx_studio_access(audience,digest,true,'midfielder',rev,transfer,true,true);
      UPDATE hub.playerx_studio_codes SET expires_at=clock_timestamp()-interval '1 second' WHERE code_hash=transfer;
      BEGIN
        PERFORM hub.playerx_studio_access(audience,NULL,true,NULL,NULL,transfer,true,true);
        RAISE EXCEPTION 'studio_expired';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      next_slot:=slot||jsonb_build_object('week_start',monday+7);
      row_state:=hub.admin_playerx_studio(staff_token,academy,next_slot||jsonb_build_object('action','save','version',0,
        'material',jsonb_set(source,'{title}','"Another name"')));
      BEGIN
        PERFORM hub.admin_playerx_studio(staff_token,academy,next_slot||jsonb_build_object('action','submit','version',row_state#>'{items,0,version}'));
        RAISE EXCEPTION 'studio_duplicate';
      EXCEPTION WHEN SQLSTATE 'PX004' THEN NULL; END;
      PERFORM hub.playerx_studio_access(audience,digest,true,'midfielder',rev,transfer,true,true);
      PERFORM hub.admin_playerx_studio(owner_token,academy,slot||jsonb_build_object('action','withdraw','version',rev));
      BEGIN
        PERFORM hub.playerx_studio_access(audience,NULL,true,NULL,NULL,transfer,true,true);
        RAISE EXCEPTION 'studio_withdrawn';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;

      PERFORM hub.configure_playerx_agent(staff_token,academy,'learning',0,true,6::smallint,12::smallint,'el');
      row_state:=hub.admin_playerx_studio(staff_token,academy,request);
      IF (row_state->>'added')::int<>12 OR hub.admin_playerx_studio(staff_token,academy,request)->>'added'<>'0'
        THEN RAISE EXCEPTION 'non_idempotent_batch'; END IF;
      job:=hub.playerx_studio_worker(lease,NULL,NULL,NULL,NULL);
      IF job#>>'{brief,position}'<>'goalkeeper' OR job::text LIKE '%digest%' THEN RAISE EXCEPTION 'studio_claim'; END IF;
      BEGIN
        PERFORM hub.playerx_studio_worker(gen_random_uuid(),(job->>'version')::int,source,'test-model',NULL);
        RAISE EXCEPTION 'studio_wrong_lease';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      PERFORM hub.playerx_studio_worker(lease,(job->>'version')::int,source,'test-model',NULL);
      IF NOT EXISTS(SELECT FROM hub.playerx_studio WHERE status='failed' AND error='invalid_output')
        THEN RAISE EXCEPTION 'studio_bad_role'; END IF;
      job:=hub.playerx_studio_worker(lease,NULL,NULL,NULL,NULL);
      PERFORM hub.playerx_studio_worker(lease,(job->>'version')::int,jsonb_set(source,'{controlled}','1'),'test-model',NULL);
      IF NOT EXISTS(SELECT FROM hub.playerx_studio WHERE status='draft' AND position='defender' AND origin='ai'
        AND lesson_id IS NULL AND quiz_id IS NULL AND publisher IS NULL) THEN RAISE EXCEPTION 'studio_worker_draft'; END IF;
      SELECT version INTO STRICT rev FROM hub.playerx_studio WHERE status='draft' AND position='defender' AND origin='ai';
      row_state:=hub.admin_playerx_studio(staff_token,academy,jsonb_build_object('action','save','position','defender',
        'week_start',monday+14,'version',rev,'material',source||'{"controlled":1,"title":"Edited AI course"}'));
      SELECT version INTO STRICT rev FROM hub.playerx_studio WHERE status='draft' AND position='defender' AND origin='ai';
      PERFORM hub.admin_playerx_studio(staff_token,academy,jsonb_build_object('action','submit','position','defender',
        'week_start',monday+14,'version',rev));
      IF NOT EXISTS(SELECT FROM hub.playerx_studio s JOIN hub.content c ON c.id=s.lesson_id
        JOIN hub.revisions r ON r.content_id=c.id JOIN hub.review_events e ON e.revision_id=r.id
        WHERE s.position='defender' AND s.status='submitted' AND c.provenance='ai' AND c.status='ai_draft'
        AND c.title='Edited AI course' AND r.source_provenance LIKE '%model=test-model;%'
        AND r.text_review='pending' AND e.action='generated' AND e.metadata->>'source'='ai_worker'
        AND e.metadata->>'studio_id'=s.id::text) THEN RAISE EXCEPTION 'studio_lost_ai_provenance'; END IF;
    END;

    PERFORM finance.apply_payabl_notification(pay,nonce,'991221','refund',0,1794260001,
      'LFC'||left(replace(pay::text,'-',''),27),'refunded',1200,'EUR');
    result:=hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
    IF result#>>'{notices,0,kind}' IS DISTINCT FROM 'inactive' THEN RAISE EXCEPTION 'refund_notice'; END IF;
    BEGIN
      PERFORM hub.playerx_studio_access(audience,digest,true,'midfielder',NULL,NULL,true,true);
      RAISE EXCEPTION 'refunded_studio_access';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    PERFORM identity.revoke_playerx_session(audience,digest);
    BEGIN
      PERFORM hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
      RAISE EXCEPTION 'revoked_member_read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END;

  -- Draft access and review operate in the assigned school only.
  result:=hub.create_admin_draft(staff_token,academy,lesson,gen_random_uuid(),'course',
    'School lesson','Test lesson for passing technique.',false,true,6::smallint,18::smallint);
  IF result->>'status' IS DISTINCT FROM 'ai_draft' THEN RAISE EXCEPTION 'playerx_draft_failed'; END IF;
  PERFORM hub.read_admin_editorial_detail(staff_token,academy,lesson);
  PERFORM hub.read_admin_classroom_curriculum(staff_token,academy,0,20);
  PERFORM * FROM hub.read_playerx_progress(staff_token,academy);
  SELECT jsonb_agg(jsonb_build_object('prompt','Which option is correct? '||n,
      'choices',ARRAY['one','two','three','four'],'correct_index',0)) INTO questions
    FROM generate_series(1,3) n;
  PERFORM hub.create_admin_player_quiz(staff_token,academy,quiz,17,'passing','all','School quiz',questions);
  BEGIN
    PERFORM hub.approve_admin_player_quiz(staff_token,academy,quiz);
    RAISE EXCEPTION 'playerx_quiz_self_approved';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM hub.approve_admin_player_quiz(owner_token,academy,quiz);
  PERFORM hub.publish_admin_player_quiz(staff_token,academy,quiz);

  DECLARE adjacent uuid:=gen_random_uuid(); shuffled jsonb;
  BEGIN
    SELECT jsonb_agg(jsonb_set(q,'{prompt}',to_jsonb(upper(q->>'prompt'))) ORDER BY i DESC)
      INTO shuffled FROM jsonb_array_elements(questions) WITH ORDINALITY AS x(q,i);
    PERFORM hub.create_admin_player_quiz(staff_token,academy,adjacent,16,'passing','defender','Different title',shuffled);
    PERFORM hub.approve_admin_player_quiz(owner_token,academy,adjacent);
    BEGIN
      PERFORM hub.publish_admin_player_quiz(staff_token,academy,adjacent);
      RAISE EXCEPTION 'reordered_neighbor_published';
    EXCEPTION WHEN SQLSTATE 'PX002' THEN NULL; END;
    PERFORM hub.withdraw_admin_player_quiz(staff_token,academy,adjacent);
    adjacent:=gen_random_uuid();
    PERFORM hub.create_admin_player_quiz(staff_token,academy,adjacent,18,'passing','all','New quiz',
      jsonb_set(questions,'{0,prompt}','"Which pass opens up the far side?"'));
    PERFORM hub.approve_admin_player_quiz(owner_token,academy,adjacent);
    PERFORM hub.publish_admin_player_quiz(staff_token,academy,adjacent);
    DECLARE
      original uuid:=gen_random_uuid(); copy uuid:=gen_random_uuid(); revision uuid;
      item uuid; reason text:='Reviewed synthetic passing exercise';
    BEGIN
      FOREACH item IN ARRAY ARRAY[original,copy] LOOP
        revision:=gen_random_uuid();
        INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
          provenance,approved_by,approved_at,published_at)
          VALUES(item,academy,'article','published','Exercise '||item,true,9,10,'human',
            owner_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
        INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
          VALUES(revision,item,1,CASE WHEN item=original THEN 'Look for the open player before your first touch.'
            ELSE 'LOOK for the open   player before your first touch.' END,'passed','passed');
        PERFORM hub.admin_manage_training_lesson_band(owner_token,'approve',item,1,'U10','el',
          revision,1,0,'passing',reason,true);
      END LOOP;
      PERFORM hub.admin_review_training_unit(owner_token,'approve',1,'U10','el','all',18,0,original,1,
        adjacent,hub.training_quiz_fingerprint(adjacent),'Find an open player',10,reason,true);
      BEGIN
        PERFORM hub.admin_review_training_unit(owner_token,'approve',1,'U10','el','all',17,0,copy,1,
          quiz,hub.training_quiz_fingerprint(quiz),'Practice scanning',10,reason,true);
        RAISE EXCEPTION 'retitled_neighbor_approved';
      EXCEPTION WHEN SQLSTATE 'PX003' THEN NULL; END;
      PERFORM hub.admin_review_training_unit(owner_token,'withdraw',1,'U10','el','all',18,1,
        NULL,NULL,NULL,NULL,NULL,NULL,reason,true);
      PERFORM hub.admin_review_training_unit(owner_token,'approve',1,'U10','el','all',17,0,copy,1,
        quiz,hub.training_quiz_fingerprint(quiz),'Practice scanning',10,reason,true);
    END;
  END;


  result:=hub.admin_training_school_calendar(staff_token,'read',NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->>'can_edit' IS DISTINCT FROM 'true' THEN RAISE EXCEPTION 'playerx_calendar_denied'; END IF;
  PERFORM hub.admin_training_school_calendar(staff_token,'save','all',0,'paused',NULL,
    'Test term break',gen_random_uuid());
  PERFORM hub.admin_training_school_cadence(staff_token,'save','U8',0,10,72,
    'Test weekly cadence',gen_random_uuid());
  PERFORM hub.admin_training_school_assessment(staff_token,'save','U8',0,120,
    'Test assessment delay',gen_random_uuid());
  result:=hub.admin_training_school_settings_history(staff_token,'assessment','U8',NULL);
  IF result->>'latest_revision' IS DISTINCT FROM '1' THEN RAISE EXCEPTION 'playerx_history_not_updated'; END IF;
  BEGIN
    PERFORM hub.admin_training_school_assessment(staff_token,'save','U8',1,95,
      'Invalid test assessment delay',gen_random_uuid());
    RAISE EXCEPTION 'playerx_exam_minimum_ignored';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  BEGIN
    PERFORM hub.read_admin_editorial(staff_token,'lefteria_fc');
    RAISE EXCEPTION 'playerx_cross_owner_read';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.assert_playerx_editor(staff_token,'lefteria_fc');
    RAISE EXCEPTION 'playerx_cross_owner_classroom';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM * FROM club.authorize_admin_football(staff_token,academy);
    RAISE EXCEPTION 'playerx_inherited_club_authority';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.assert_admin_learning_position_authority(staff_token,academy);
    RAISE EXCEPTION 'playerx_inherited_roster_authority';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.read_admin_fan_subscription_overview(staff_token,academy);
    RAISE EXCEPTION 'playerx_billing_read';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.create_managed_admin(staff_token,gen_random_uuid(),'px-extra-'||staff_id,
      'Test editor','editor','$2b$12$'||repeat('a',53),ARRAY[academy]);
    RAISE EXCEPTION 'playerx_account_control';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- The OS owner alone controls checkout. Require current revisions, keep
  -- repeated saves idempotent and preserve both decisions in the audit trail.
  result:=hub.admin_playerx_payments(owner_token,NULL,NULL);
  IF result IS DISTINCT FROM '{"revision":0,"payabl_enabled":false}'::jsonb
     OR hub.playerx_checkout_enabled() IS DISTINCT FROM false
    THEN RAISE EXCEPTION 'playerx_checkout_initially_enabled'; END IF;
  BEGIN
    PERFORM hub.admin_playerx_payments(staff_token,NULL,NULL);
    RAISE EXCEPTION 'playerx_payment_read';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.admin_playerx_payments(staff_token,0,true);
    RAISE EXCEPTION 'playerx_payment_control';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=hub.admin_playerx_payments(owner_token,0,true);
  IF result IS DISTINCT FROM '{"revision":1,"payabl_enabled":true}'::jsonb
     OR hub.playerx_checkout_enabled() IS DISTINCT FROM true
    THEN RAISE EXCEPTION 'playerx_checkout_enable_failed'; END IF;
  BEGIN
    PERFORM hub.admin_playerx_payments(owner_token,0,false);
    RAISE EXCEPTION 'playerx_stale_payment_revision_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  IF hub.admin_playerx_payments(owner_token,1,true) IS DISTINCT FROM result
     OR hub.playerx_checkout_enabled() IS DISTINCT FROM true
    THEN RAISE EXCEPTION 'playerx_duplicate_or_stale_payment_change'; END IF;
  result:=hub.admin_playerx_payments(owner_token,1,false);
  IF result IS DISTINCT FROM '{"revision":2,"payabl_enabled":false}'::jsonb
     OR hub.playerx_checkout_enabled() IS DISTINCT FROM false
     OR (SELECT count(*) FROM hub.playerx_payment_settings WHERE actor_id=owner_id)<>2
     OR (SELECT count(DISTINCT reason_code) FROM audit.security_events
         WHERE actor_identity_id=owner_id AND action='admin.playerx.payabl'
           AND outcome='succeeded' AND organization_id=academy AND reason_code IN ('enabled','disabled'))<>2
    THEN RAISE EXCEPTION 'playerx_checkout_disable_or_audit_failed'; END IF;

  PERFORM identity.set_managed_admin_status(owner_token,staff_id,'school_manager',true,false);
  BEGIN
    PERFORM * FROM hub.read_playerx_progress(staff_token,academy);
    RAISE EXCEPTION 'playerx_disabled_grant';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM identity.set_managed_admin_status(owner_token,staff_id,'school_manager',false,true);
  BEGIN
    PERFORM hub.read_admin_editorial(staff_token,academy);
    RAISE EXCEPTION 'playerx_revoked_session_recovered';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM identity.change_managed_admin_role(owner_token,staff_id,'school_manager',true,'editor');
  PERFORM identity.change_managed_admin_role(owner_token,staff_id,'editor',true,'school_manager');
END $checks$;
ROLLBACK;
DO $rollback$
BEGIN
  IF EXISTS(SELECT 1 FROM hub.playerx_payment_settings)
     OR hub.playerx_checkout_enabled() IS DISTINCT FROM false
    THEN RAISE EXCEPTION 'playerx_checkout_rollback_failed'; END IF;
END $rollback$;
