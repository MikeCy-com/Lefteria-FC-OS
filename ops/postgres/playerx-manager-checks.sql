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
    PERFORM finance.apply_payabl_notification(pay,nonce,'991221','refund',0,1794260001,
      'LFC'||left(replace(pay::text,'-',''),27),'refunded',1200,'EUR');
    result:=hub.playerx_membership(audience,digest,true,'read',NULL,NULL,NULL,NULL,NULL);
    IF result#>>'{notices,0,kind}' IS DISTINCT FROM 'inactive' THEN RAISE EXCEPTION 'refund_notice'; END IF;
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
