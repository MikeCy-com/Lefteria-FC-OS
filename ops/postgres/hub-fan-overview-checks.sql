\set ON_ERROR_STOP on
\set ECHO none

-- Disposable PostgreSQL acceptance: every row and role exists inside this
-- transaction only. No Payabl HTTP call, real customer data or production DB.
BEGIN;
DO $hub_fan_verified_overview$
DECLARE
  v_super uuid:=gen_random_uuid();
  v_manager uuid:=gen_random_uuid();
  v_other_super uuid:=gen_random_uuid();
  v_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_manager_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_other_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_good uuid:=gen_random_uuid();
  v_refund uuid:=gen_random_uuid();
  v_fake uuid:=gen_random_uuid();
  v_wrong uuid:=gen_random_uuid();
  v_inactive uuid:=gen_random_uuid();
  v_old uuid:=gen_random_uuid();
  v_pending uuid:=gen_random_uuid();
  v_past uuid:=gen_random_uuid();
  v_cancelled uuid:=gen_random_uuid();
  v_team uuid:=gen_random_uuid();
  v_cross uuid:=gen_random_uuid();
  v_good_payment uuid:=gen_random_uuid();
  v_refund_payment uuid:=gen_random_uuid();
  v_fake_payment uuid:=gen_random_uuid();
  v_wrong_payment uuid:=gen_random_uuid();
  v_inactive_payment uuid:=gen_random_uuid();
  v_old_payment uuid:=gen_random_uuid();
  v_team_payment uuid:=gen_random_uuid();
  v_cross_payment uuid:=gen_random_uuid();
  v_data jsonb;
  v_team_data jsonb;
  v_capture boolean;
  v_probe record;
  v_player_fan uuid:=gen_random_uuid();
  v_player_payment uuid:=gen_random_uuid();
  v_player_subscription uuid:=gen_random_uuid();
  v_training_sid uuid:=gen_random_uuid();
  v_training_exp timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  v_enrolled jsonb;
  v_retry jsonb;
  v_renew_payment uuid:=gen_random_uuid();
  v_renew_subscription uuid:=gen_random_uuid();
  v_review_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_review_case uuid:=gen_random_uuid();
  v_lookup_phone text;
BEGIN
  -- Use only synthetic, non-bcrypt fixture credentials and throwaway accounts.
  INSERT INTO identity.admin_accounts
    (id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
  VALUES
    (v_super,'ci-fan-super-'||left(md5(v_super::text),8),
      'CI Fan Super','super_admin',true,'ci-fixture-hash',false,false),
    (v_manager,'ci-fan-manager-'||left(md5(v_manager::text),8),
      'CI Fan Location Manager','manager',true,'ci-fixture-hash',false,false),
    (v_other_super,'ci-fan-other-'||left(md5(v_other_super::text),8),
      'CI Fan Unassigned Super','super_admin',true,'ci-fixture-hash',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
  VALUES (v_super,'lefteria_fc_academy'),(v_super,'lefteria_fc'),
    (v_manager,'lefteria_fc_academy'),(v_other_super,'lefteria_fc');
  INSERT INTO identity.admin_sessions
    (id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  VALUES
    (gen_random_uuid(),v_token,v_super,repeat('a',64),
      clock_timestamp(),clock_timestamp()+interval '1 day'),
    (gen_random_uuid(),v_manager_token,v_manager,repeat('b',64),
      clock_timestamp(),clock_timestamp()+interval '1 day'),
    (gen_random_uuid(),v_other_token,v_other_super,repeat('c',64),
      clock_timestamp(),clock_timestamp()+interval '1 day');

  INSERT INTO identity.mobile_identities
    (id,normalized_phone,role,display_name,is_active,platform,created_at)
  VALUES
    (v_good,'35799670101','fan','CI paid fan',true,'mobile',clock_timestamp()),
    (v_refund,'35799670102','fan','CI refunded fan',true,'mobile',clock_timestamp()),
    (v_fake,'35799670103','fan','CI unpaid fan',true,'mobile',clock_timestamp()),
    (v_wrong,'35799670104','fan','CI mismatched actor',true,'mobile',clock_timestamp()),
    (v_inactive,'35799670105','fan','CI disabled fan',false,'mobile',clock_timestamp()),
    (v_old,'35799670106','fan','CI expired fan',true,'mobile',clock_timestamp()),
    (v_pending,'35799670107','fan','CI pending fan',true,'mobile',clock_timestamp()),
    (v_past,'35799670108','fan','CI past due fan',true,'mobile',clock_timestamp()),
    (v_cancelled,'35799670109','fan','CI cancelled fan',true,'mobile',clock_timestamp()),
    (v_team,'35799670110','fan','CI first team fan',true,'mobile',clock_timestamp()),
    (v_cross,'35799670111','fan','CI crossed ownership',true,'mobile',clock_timestamp());

  -- Prices are independent and disabled plans are still visible to Super Admin.
  INSERT INTO hub.fan_plan_prices
    (organization_id,track,monthly_price_cents,is_enabled)
  VALUES
    ('lefteria_fc_academy','parent',1200,true),
    ('lefteria_fc_academy','both',1800,false),
    ('lefteria_fc','player',1500,true);

  INSERT INTO finance.payment_requests
    (id,organization_id,actor_id,client_request_id,order_id,purpose,
     amount_cents,currency,payer_email,payer_first_name,payer_last_name,
     callback_digest,status)
  SELECT id,owner,actor,id,'LFC'||left(replace(id::text,'-',''),27),
    purpose,cents,'EUR','ci-fan@example.invalid','CI','Fan',
    md5(id::text)||md5(id::text||'nonce'),'ready'
  FROM (VALUES
    (v_good_payment,'lefteria_fc_academy',v_good,'fan_hub_parent',1200),
    (v_refund_payment,'lefteria_fc_academy',v_refund,'fan_hub_parent',1200),
    (v_fake_payment,'lefteria_fc_academy',v_fake,'fan_hub_parent',1200),
    -- Wrong actor: Payabl request was made by a different identity.
    (v_wrong_payment,'lefteria_fc_academy',v_good,'fan_hub_parent',1200),
    (v_inactive_payment,'lefteria_fc_academy',v_inactive,'fan_hub_parent',1200),
    (v_old_payment,'lefteria_fc_academy',v_old,'fan_hub_parent',1200),
    (v_team_payment,'lefteria_fc',v_team,'fan_hub_player',1500),
    -- Cross-organization payment cannot authorize another organization's fan.
    (v_cross_payment,'lefteria_fc_academy',v_cross,'fan_hub_player',1500)
  ) AS fixture(id,owner,actor,purpose,cents);

  -- Signed callback SQL transition. These calls simulate validated provider
  -- evidence IN THE TEST TRANSACTION; they are not payment initiations.
  v_capture:=finance.apply_payabl_notification(
    v_good_payment,md5(v_good_payment::text)||md5(v_good_payment::text||'nonce'),
    '300101','capture',0,1794260000,
    'LFC'||left(replace(v_good_payment::text,'-',''),27),'',1200,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic good capture failed'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_refund_payment,md5(v_refund_payment::text)||md5(v_refund_payment::text||'nonce'),
    '300102','capture',0,1794260000,
    'LFC'||left(replace(v_refund_payment::text,'-',''),27),'',1200,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic refund capture failed'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_refund_payment,md5(v_refund_payment::text)||md5(v_refund_payment::text||'nonce'),
    '300102','refund',0,1794260001,
    'LFC'||left(replace(v_refund_payment::text,'-',''),27),'refunded',1200,'EUR');
  IF v_capture THEN RAISE EXCEPTION 'refund must not issue another capture'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_wrong_payment,md5(v_wrong_payment::text)||md5(v_wrong_payment::text||'nonce'),
    '300103','capture',0,1794260000,
    'LFC'||left(replace(v_wrong_payment::text,'-',''),27),'',1200,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic wrong-actor capture failed'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_inactive_payment,md5(v_inactive_payment::text)||md5(v_inactive_payment::text||'nonce'),
    '300104','capture',0,1794260000,
    'LFC'||left(replace(v_inactive_payment::text,'-',''),27),'',1200,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic inactive-fan capture failed'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_old_payment,md5(v_old_payment::text)||md5(v_old_payment::text||'nonce'),
    '300105','capture',0,1794260000,
    'LFC'||left(replace(v_old_payment::text,'-',''),27),'',1200,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic expired capture failed'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_team_payment,md5(v_team_payment::text)||md5(v_team_payment::text||'nonce'),
    '300106','capture',0,1794260000,
    'LFC'||left(replace(v_team_payment::text,'-',''),27),'',1500,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic first-team capture failed'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_cross_payment,md5(v_cross_payment::text)||md5(v_cross_payment::text||'nonce'),
    '300107','capture',0,1794260000,
    'LFC'||left(replace(v_cross_payment::text,'-',''),27),'',1500,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic cross-owner capture failed'; END IF;

  INSERT INTO hub.fan_subscriptions
    (id,subscriber_identity_id,organization_id,status,
     audience_parent,audience_player,provider,provider_reference,
     verified_at,expires_at,cancelled_at,consent_at)
  VALUES
    (gen_random_uuid(),v_good,'lefteria_fc_academy','active',
      true,false,'payabl','300101',clock_timestamp()-interval '1 day',
      clock_timestamp()+interval '25 days',NULL,clock_timestamp()-interval '1 day'),
    (gen_random_uuid(),v_refund,'lefteria_fc_academy','active',
      true,false,'payabl','300102',clock_timestamp()-interval '1 day',
      clock_timestamp()+interval '25 days',NULL,clock_timestamp()-interval '1 day'),
    (gen_random_uuid(),v_fake,'lefteria_fc_academy','active',
      true,false,'payabl','not-captured',clock_timestamp()-interval '1 day',
      clock_timestamp()+interval '25 days',NULL,clock_timestamp()-interval '1 day'),
    (gen_random_uuid(),v_wrong,'lefteria_fc_academy','active',
      true,false,'payabl','300103',clock_timestamp()-interval '1 day',
      clock_timestamp()+interval '25 days',NULL,clock_timestamp()-interval '1 day'),
    (gen_random_uuid(),v_inactive,'lefteria_fc_academy','active',
      true,false,'payabl','300104',clock_timestamp()-interval '1 day',
      clock_timestamp()+interval '25 days',NULL,clock_timestamp()-interval '1 day'),
    (gen_random_uuid(),v_old,'lefteria_fc_academy','active',
      true,false,'payabl','300105',clock_timestamp()-interval '45 days',
      clock_timestamp()-interval '10 days',NULL,clock_timestamp()-interval '46 days'),
    (gen_random_uuid(),v_pending,'lefteria_fc_academy','pending',
      true,false,'payabl',NULL,NULL,NULL,NULL,clock_timestamp()),
    (gen_random_uuid(),v_past,'lefteria_fc_academy','past_due',
      true,false,'payabl',NULL,NULL,NULL,NULL,clock_timestamp()),
    (gen_random_uuid(),v_cancelled,'lefteria_fc_academy','cancelled',
      true,false,'payabl',NULL,NULL,NULL,clock_timestamp(),clock_timestamp()),
    (gen_random_uuid(),v_team,'lefteria_fc','active',
      false,true,'payabl','300106',clock_timestamp()-interval '1 day',
      clock_timestamp()+interval '25 days',NULL,clock_timestamp()-interval '1 day'),
    (gen_random_uuid(),v_cross,'lefteria_fc','active',
      false,true,'payabl','300107',clock_timestamp()-interval '1 day',
      clock_timestamp()+interval '25 days',NULL,clock_timestamp()-interval '1 day');

  INSERT INTO hub.fan_checkout_links(subscription_id,payment_request_id,track)
  SELECT s.id,fixture.payment_id,fixture.track
  FROM (VALUES
    (v_good,v_good_payment,'parent'),(v_refund,v_refund_payment,'parent'),
    (v_fake,v_fake_payment,'parent'),(v_wrong,v_wrong_payment,'parent'),
    (v_inactive,v_inactive_payment,'parent'),(v_old,v_old_payment,'parent'),
    (v_team,v_team_payment,'player'),(v_cross,v_cross_payment,'player')
  ) AS fixture(identity_id,payment_id,track)
  JOIN hub.fan_subscriptions s ON s.subscriber_identity_id=fixture.identity_id;

  v_data:=hub.read_admin_fan_subscription_overview(v_token,'lefteria_fc_academy');
  IF v_data->>'organization_id'<>'lefteria_fc_academy'
    OR (v_data->'counts'->>'total_records')::integer<>9
    OR (v_data->'counts'->>'recorded_active')::integer<>6
    OR (v_data->'counts'->>'verified_active')::integer<>1
    OR (v_data->'counts'->>'pending')::integer<>1
    OR (v_data->'counts'->>'past_due')::integer<>1
    OR (v_data->'counts'->>'cancelled')::integer<>1
    OR (v_data->'counts'->>'expired')::integer<>0
    OR jsonb_array_length(v_data->'plans')<>2
    OR (v_data->'plans'->0->>'track')<>'both'
    OR (v_data->'plans'->1->>'track')<>'parent'
    OR (v_data->'plans'->0->>'is_enabled')::boolean
    OR NOT (v_data->'plans'->1->>'is_enabled')::boolean
    OR (SELECT array_agg(k ORDER BY k) FROM jsonb_object_keys(v_data) AS k)
      IS DISTINCT FROM ARRAY['as_of','counts','organization_id','plans']
  THEN RAISE EXCEPTION 'academy overview leaked, overstated or omitted verified scope: %',v_data; END IF;

  v_team_data:=hub.read_admin_fan_subscription_overview(v_token,'lefteria_fc');
  IF v_team_data->>'organization_id'<>'lefteria_fc'
    OR (v_team_data->'counts'->>'total_records')::integer<>2
    OR (v_team_data->'counts'->>'recorded_active')::integer<>2
    OR (v_team_data->'counts'->>'verified_active')::integer<>1
    OR jsonb_array_length(v_team_data->'plans')<>1
    OR v_team_data->'plans'->0->>'track'<>'player'
  THEN RAISE EXCEPTION 'first team overview leaked Academy ledger: %',v_team_data; END IF;

  -- Account and session policy is rechecked by the SQL function itself,
  -- not trusted from the browser's displayed role or selected organization.
  BEGIN
    PERFORM hub.read_admin_fan_subscription_overview(v_manager_token,'lefteria_fc_academy');
    RAISE EXCEPTION 'delegated manager accessed organization-wide fan financial totals';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.read_admin_fan_subscription_overview(v_other_token,'lefteria_fc_academy');
    RAISE EXCEPTION 'ungranted Super Admin accessed Academy fan financial totals';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.read_admin_fan_subscription_overview(repeat('0',64),'lefteria_fc_academy');
    RAISE EXCEPTION 'unknown admin session granted fan totals';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp()
    WHERE token_digest=v_token;
  BEGIN
    PERFORM hub.read_admin_fan_subscription_overview(v_token,'lefteria_fc_academy');
    RAISE EXCEPTION 'revoked Super Admin session granted fan totals';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Training Hub P1a: no access from parent education, uncaptured payments,
  -- disabled identities, expired subscriptions or First Team purchases.
  FOR v_probe IN SELECT i.id,i.normalized_phone FROM identity.mobile_identities i
    WHERE i.id IN (v_good,v_refund,v_fake,v_wrong,v_inactive,v_old,v_pending,v_past,v_cancelled,v_team,v_cross)
  LOOP
    BEGIN
      PERFORM hub.resolve_training_learner_candidate(v_probe.id,v_probe.normalized_phone,
        'fan',clock_timestamp()+interval '1 hour','lefteria_fc_academy');
      RAISE EXCEPTION 'training_ineligible_fan_candidate_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;

  -- Isolated new player-track capture; use the existing finance authority.
  INSERT INTO identity.mobile_identities
    (id,normalized_phone,role,display_name,is_active,platform,created_at,birthday)
  VALUES(v_player_fan,'35799670112','fan','CI player track fan',true,'mobile',clock_timestamp(),
    ((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date);
  INSERT INTO finance.payment_requests
    (id,organization_id,actor_id,client_request_id,order_id,purpose,
     amount_cents,currency,payer_email,payer_first_name,payer_last_name,
     callback_digest,status)
  VALUES(v_player_payment,'lefteria_fc_academy',v_player_fan,v_player_payment,
    'LFC'||left(replace(v_player_payment::text,'-',''),27),'fan_hub_both',
    1800,'EUR','ci-fan@example.invalid','CI','Fan',
    md5(v_player_payment::text)||md5(v_player_payment::text||'nonce'),'ready');
  INSERT INTO hub.fan_subscriptions
    (id,subscriber_identity_id,organization_id,status,
     audience_parent,audience_player,provider,consent_at)
  VALUES(v_player_subscription,v_player_fan,'lefteria_fc_academy','pending',
    true,true,'payabl',clock_timestamp());
  INSERT INTO hub.fan_checkout_links(subscription_id,payment_request_id,track)
  VALUES(v_player_subscription,v_player_payment,'both');
  BEGIN
    PERFORM hub.resolve_training_learner_candidate(v_player_fan,'35799670112',
      'fan',clock_timestamp()+interval '1 hour','lefteria_fc_academy');
    RAISE EXCEPTION 'training_uncaptured_player_track_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  v_capture:=finance.apply_payabl_notification(
    v_player_payment,md5(v_player_payment::text)||md5(v_player_payment::text||'nonce'),
    '300112','capture',0,1794260000,
    'LFC'||left(replace(v_player_payment::text,'-',''),27),'',1800,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic player track capture failed'; END IF;
  PERFORM hub.sync_mobile_fan_payabl(v_player_fan,'lefteria_fc_academy');
  IF (SELECT status FROM hub.fan_subscriptions WHERE id=v_player_subscription) IS DISTINCT FROM 'pending'
    THEN RAISE EXCEPTION 'capture_activated_fan_without_age_review'; END IF;
  -- Model an already-active combined subscription imported from before age checks.
  -- Its captured payment remains discoverable to the reviewer before enrollment.
  UPDATE hub.fan_subscriptions s SET status='active',provider_reference=p.captured_transaction_id,
    verified_at=p.updated_at,expires_at=p.updated_at+interval '30 days'
    FROM finance.payment_requests p
    WHERE s.id=v_player_subscription AND p.id=v_player_payment AND p.status='paid';
  IF NOT EXISTS (
    SELECT 1 FROM hub.resolve_training_learner_candidate(v_player_fan,'35799670112',
      'fan',clock_timestamp()+interval '1 hour','lefteria_fc_academy') c
    WHERE c.kind='fan_player' AND c.academy_player_id IS NULL AND c.fan_identity_id=v_player_fan
  ) THEN RAISE EXCEPTION 'training_verified_player_fan_candidate_missing'; END IF;
  BEGIN
    PERFORM hub.resolve_training_learner_candidate(v_player_fan,'35799670112',
      'player',clock_timestamp()+interval '1 hour','lefteria_fc_academy');
    RAISE EXCEPTION 'training_fan_as_roster_player_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_learners WHERE fan_identity_id=v_player_fan)
    THEN RAISE EXCEPTION 'training_candidate_enrolled_fan'; END IF;
  -- Paid entitlement does not prove age or guardian authorization.
  PERFORM identity.register_training_mobile_session(v_training_sid,v_player_fan,
    '35799670112','fan',v_training_exp);
  BEGIN
    PERFORM hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
      'fan',v_training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_fan_without_reviewed_policy_enrolled';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled)
    VALUES(1,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-30,
      (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date+300,
      (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date,v_super,true);
  INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band)
    SELECT 1,y,CASE WHEN y=6 THEN 'U6' WHEN y<=8 THEN 'U8' WHEN y<=10 THEN 'U10'
      WHEN y<=12 THEN 'U12' WHEN y<=14 THEN 'U14' WHEN y<=16 THEN 'U16' ELSE 'U18' END
      FROM generate_series(6,18) y;
  -- Fresh authenticated Super Admin session after the earlier revocation test.
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_review_token,v_super,repeat('d',64),clock_timestamp(),clock_timestamp()+interval '1 day');
  BEGIN
    PERFORM hub.admin_training_fan_age_review(v_review_token,'verify',v_player_fan,1,'U10',
      'reviewed_guardian','in_person_document',v_review_case,true);
    RAISE EXCEPTION 'training_disabled_fan_policy_reviewed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE hub.training_age_policies SET fan_enrollment_enabled=true WHERE version=1;
  BEGIN
    PERFORM hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
      'fan',v_training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_missing_guardian_review_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.admin_training_fan_age_review(v_manager_token,'verify',v_player_fan,1,'U10',
      'reviewed_guardian','in_person_document',v_review_case,true);
    RAISE EXCEPTION 'training_manager_guardian_attestation_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.admin_training_fan_age_review(v_other_token,'verify',v_player_fan,1,'U10',
      'reviewed_guardian','in_person_document',v_review_case,true);
    RAISE EXCEPTION 'training_foreign_super_guardian_attestation_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  v_retry:=hub.admin_training_review(v_review_token,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
  IF v_retry->>'status' IS DISTINCT FROM 'disabled'
    THEN RAISE EXCEPTION 'training_admin_review_default_on'; END IF;
  BEGIN
    PERFORM hub.admin_training_review(v_review_token,'fan_verify',v_player_fan,'fan',1,'U10',
      'in_person_document',v_review_case,NULL,NULL,true);
    RAISE EXCEPTION 'training_admin_review_disabled_write_accepted';
  EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
  INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,v_super,true);
  v_retry:=hub.admin_training_review(v_review_token,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
  IF v_retry->>'status' IS DISTINCT FROM 'available'
    THEN RAISE EXCEPTION 'training_admin_review_release_unavailable'; END IF;
  BEGIN
    PERFORM hub.admin_training_review(v_manager_token,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'training_admin_review_manager_availability_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  v_retry:=hub.admin_select_training_learner(v_review_token,'fan','phone','35799670112');
  IF v_retry->>'status' IS DISTINCT FROM 'selected'
    OR v_retry->>'identity_id' IS DISTINCT FROM v_player_fan::text
    OR v_retry->>'role' IS DISTINCT FROM 'fan'
    OR v_retry->>'academy_player_id' IS NOT NULL
    OR v_retry->>'current_policy_version' IS DISTINCT FROM '1'
    OR v_retry ? 'normalized_phone' OR v_retry ? 'payment_request_id'
  THEN RAISE EXCEPTION 'training_fan_selection_wrong_subject'; END IF;
  FOREACH v_lookup_phone IN ARRAY ARRAY['35799670102','35799670103','35799670105','35799670110'] LOOP
    IF hub.admin_select_training_learner(v_review_token,'fan','phone',v_lookup_phone)->>'status'
      IS DISTINCT FROM 'not_found'
    THEN RAISE EXCEPTION 'training_ineligible_fan_disclosed'; END IF;
  END LOOP;
  BEGIN
    PERFORM hub.admin_select_training_learner(v_review_token,'fan','phone','3579967');
    RAISE EXCEPTION 'training_phone_prefix_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  v_retry:=hub.admin_training_review(v_review_token,'fan_read',v_player_fan,'fan',1,NULL,NULL,NULL,NULL,NULL,NULL);
  IF v_retry->>'status' IS DISTINCT FROM 'not_reviewed'
    THEN RAISE EXCEPTION 'training_admin_review_initial_read_wrong'; END IF;
  BEGIN
    PERFORM hub.admin_training_fan_age_review(v_review_token,'verify',v_player_fan,1,'U10',
      'reviewed_guardian','in_person_document',v_review_case,false);
    RAISE EXCEPTION 'training_unattested_guardian_review_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  -- Adult verification has a separate default-off sharing release and
  -- cannot silently convert a guardian review. Roll back this synthetic
  -- branch before running the existing minor workflow.
  BEGIN
    PERFORM hub.admin_training_review(v_review_token,'fan_verify_adult',v_player_fan,'fan',1,'U18',
      'in_person_document',v_review_case,NULL,NULL,true);
    RAISE EXCEPTION 'adult_review_without_sharing_release_accepted';
  EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
  BEGIN
    UPDATE identity.mobile_identities
      SET birthday=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date
      WHERE id=v_player_fan;
    INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled)
      VALUES(true,v_super,true);
    PERFORM hub.admin_manage_training_educational_release(v_review_token,'update',0,true,false,gen_random_uuid(),true);
    BEGIN
      PERFORM hub.admin_training_review(v_manager_token,'fan_verify_adult',v_player_fan,'fan',1,'U18',
        'in_person_document',v_review_case,NULL,NULL,true);
      RAISE EXCEPTION 'manager_adult_review_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM hub.admin_training_review(v_review_token,'fan_verify_adult',v_player_fan,'fan',1,'U16',
        'in_person_document',v_review_case,NULL,NULL,true);
      RAISE EXCEPTION 'underage_adult_review_accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    BEGIN
      PERFORM hub.admin_training_review(v_review_token,'fan_verify_adult',v_player_fan,'fan',1,'U18',
        'court_guardianship_order',v_review_case,NULL,NULL,true);
      RAISE EXCEPTION 'guardian_document_adult_review_accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    BEGIN
      PERFORM hub.admin_training_review(v_review_token,'fan_verify_adult',v_player_fan,'fan',1,'U18',
        'in_person_document',v_review_case,NULL,NULL,false);
      RAISE EXCEPTION 'unattested_adult_review_accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    v_retry:=hub.admin_training_review(v_review_token,'fan_verify_adult',v_player_fan,'fan',1,'U18',
      'in_person_document',v_review_case,NULL,NULL,true);
    IF v_retry->>'status' IS DISTINCT FROM 'reviewed'
       OR v_retry->>'authorization_kind' IS DISTINCT FROM 'reviewed_adult'
       OR v_retry ? 'evidence_reference'
    THEN RAISE EXCEPTION 'adult_review_projection_invalid'; END IF;
    BEGIN
      PERFORM hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
        'fan',v_training_exp,'lefteria_fc_academy');
      RAISE EXCEPTION 'adult_sharing_review_granted_player_subscription';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    PERFORM hub.admin_fan_subscription_age(v_review_token,'verify_player','35799670112',v_player_fan,
      ((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date,gen_random_uuid(),true);
    v_retry:=hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
      'fan',v_training_exp,'lefteria_fc_academy');
    IF v_retry->>'status' IS DISTINCT FROM 'enrolled' OR v_retry->>'age_band' IS DISTINCT FROM 'U18'
    THEN RAISE EXCEPTION 'reviewed_adult_enrollment_failed'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback synthetic adult review';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
  v_retry:=hub.admin_training_review(v_review_token,'fan_verify',v_player_fan,'fan',1,'U10',
    'in_person_document',v_review_case,NULL,NULL,true);
  IF v_retry->>'status' IS DISTINCT FROM 'reviewed'
    OR v_retry ? 'evidence_reference'
    OR (SELECT count(*) FROM hub.training_fan_review_events
      WHERE fan_identity_id=v_player_fan AND event_type='verified')<>1
  THEN RAISE EXCEPTION 'training_human_review_failed_or_leaked_reference'; END IF;
  PERFORM hub.admin_training_fan_age_review(v_review_token,'verify',v_player_fan,1,'U10',
    'reviewed_guardian','in_person_document',v_review_case,true);
  IF (SELECT count(*) FROM hub.training_fan_review_events WHERE fan_identity_id=v_player_fan)<>1
    THEN RAISE EXCEPTION 'training_review_retry_duplicated_event'; END IF;
  INSERT INTO hub.fan_lesson_schedules(identity_id,organization_id,audience,started_at,next_due_at)
    VALUES(v_player_fan,'lefteria_fc_academy','player',transaction_timestamp()-interval '10 days',
      transaction_timestamp()+interval '4 days');
  v_enrolled:=hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
    'fan',v_training_exp,'lefteria_fc_academy');
  IF v_enrolled->>'status' IS DISTINCT FROM 'legacy_review_required'
    OR EXISTS(SELECT 1 FROM hub.training_learners WHERE fan_identity_id=v_player_fan)
    OR NOT EXISTS(SELECT 1 FROM hub.fan_lesson_schedules WHERE identity_id=v_player_fan
      AND audience='player' AND started_at=transaction_timestamp()-interval '10 days'
      AND next_due_at=transaction_timestamp()+interval '4 days')
  THEN RAISE EXCEPTION 'training_fan_legacy_clock_reset'; END IF;
  -- Verify independent Fan source attribution and clock before rolling
  -- back only this synthetic branch to continue the fresh-start test.
  BEGIN
    v_retry:=hub.training_legacy_snapshot(v_player_fan,'fan');
    IF (v_retry->>'has_history')::boolean IS DISTINCT FROM true
      OR v_retry->>'quiz_started_at' IS NOT NULL
    THEN RAISE EXCEPTION 'training_fan_legacy_snapshot_invalid'; END IF;
    PERFORM hub.admin_review_training_legacy(v_review_token,v_player_fan,'fan',NULL,
      v_retry->>'fingerprint',gen_random_uuid(),true);
    v_retry:=hub.start_training_enrollment(v_training_sid,1,v_player_fan,'35799670112','fan',v_training_exp);
    IF v_retry->>'status' IS DISTINCT FROM 'enrolled'
      OR NOT EXISTS(SELECT 1 FROM hub.training_legacy_links l JOIN hub.training_learners s ON s.id=l.learner_id
        WHERE l.learner_id=(v_retry->>'learner_id')::uuid AND s.kind='fan_player'
          AND s.fan_identity_id=v_player_fan AND s.academy_player_id IS NULL
          AND l.source_identity_id=v_player_fan AND l.quiz_started_at IS NULL
          AND l.legacy_quiz_id IS NULL AND l.next_unit_not_before=transaction_timestamp()+interval '4 days')
    THEN RAISE EXCEPTION 'training_fan_legacy_reconciliation_failed'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback synthetic Fan reconciliation';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
  DELETE FROM hub.fan_lesson_schedules WHERE identity_id=v_player_fan AND organization_id='lefteria_fc_academy' AND audience='player';
  INSERT INTO hub.fan_lesson_schedules(identity_id,organization_id,audience)
    VALUES(v_player_fan,'lefteria_fc_academy','parent');
  v_enrolled:=hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
    'fan',v_training_exp,'lefteria_fc_academy');
  IF v_enrolled->>'status' IS DISTINCT FROM 'enrolled'
    OR (v_enrolled->>'created')::boolean IS DISTINCT FROM true
    OR v_enrolled->>'age_band' IS DISTINCT FROM 'U10'
    OR v_enrolled->>'verified_position' IS DISTINCT FROM 'all'
    OR NOT EXISTS(SELECT 1 FROM hub.training_learners
      WHERE fan_identity_id=v_player_fan AND kind='fan_player' AND academy_player_id IS NULL)
  THEN RAISE EXCEPTION 'training_fan_start_or_track_isolation_failed'; END IF;
  v_retry:=hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
    'fan',v_training_exp,'lefteria_fc_academy');
  IF (v_retry->>'created')::boolean IS DISTINCT FROM false
    OR v_retry->>'learner_id' IS DISTINCT FROM v_enrolled->>'learner_id'
    OR v_retry->>'started_at' IS DISTINCT FROM v_enrolled->>'started_at'
  THEN RAISE EXCEPTION 'training_fan_repeat_start_reset'; END IF;
  UPDATE hub.fan_subscriptions SET verified_at=clock_timestamp()-interval '31 days',
    expires_at=clock_timestamp()-interval '1 second'
    WHERE id=v_player_subscription;
  BEGIN
    PERFORM hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
      'fan',v_training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_expired_fan_enrollment_reopened';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM hub.sync_mobile_fan_payabl(v_player_fan,'lefteria_fc_academy');
  IF NOT EXISTS(SELECT 1 FROM hub.training_enrollments WHERE learner_id=(v_enrolled->>'learner_id')::uuid)
    THEN RAISE EXCEPTION 'training_expiration_destroyed_history'; END IF;
  v_capture:=finance.apply_payabl_notification(
    v_player_payment,md5(v_player_payment::text)||md5(v_player_payment::text||'nonce'),
    '300112','refund',0,1794260001,
    'LFC'||left(replace(v_player_payment::text,'-',''),27),'refunded',1800,'EUR');
  IF v_capture THEN RAISE EXCEPTION 'refund created another capture'; END IF;
  BEGIN
    PERFORM hub.resolve_training_learner_candidate(v_player_fan,'35799670112',
      'fan',clock_timestamp()+interval '1 hour','lefteria_fc_academy');
    RAISE EXCEPTION 'training_refunded_player_track_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
      'fan',v_training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_refunded_fan_enrollment_reopened';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  -- A new signed-callback fixture capture restores entitlement for the
  -- same fan identity, not a new learner or a new educational clock.
  INSERT INTO finance.payment_requests
    (id,organization_id,actor_id,client_request_id,order_id,purpose,
     amount_cents,currency,payer_email,payer_first_name,payer_last_name,callback_digest,status)
  VALUES(v_renew_payment,'lefteria_fc_academy',v_player_fan,v_renew_payment,
    'LFC'||left(replace(v_renew_payment::text,'-',''),27),'fan_hub_both',
    1800,'EUR','ci-fan@example.invalid','CI','Fan',
    md5(v_renew_payment::text)||md5(v_renew_payment::text||'nonce'),'ready');
  INSERT INTO hub.fan_subscriptions(id,subscriber_identity_id,organization_id,status,
    audience_parent,audience_player,provider,consent_at)
    VALUES(v_renew_subscription,v_player_fan,'lefteria_fc_academy','pending',true,true,'payabl',clock_timestamp());
  INSERT INTO hub.fan_checkout_links(subscription_id,payment_request_id,track)
    VALUES(v_renew_subscription,v_renew_payment,'both');
  v_capture:=finance.apply_payabl_notification(
    v_renew_payment,md5(v_renew_payment::text)||md5(v_renew_payment::text||'nonce'),
    '300113','capture',0,1794260002,
    'LFC'||left(replace(v_renew_payment::text,'-',''),27),'',1800,'EUR');
  IF NOT v_capture THEN RAISE EXCEPTION 'synthetic renewal capture failed'; END IF;
  v_retry:=hub.read_training_enrollment(v_training_sid,1,v_player_fan,'35799670112','fan',v_training_exp);
  IF v_retry->>'status' IS DISTINCT FROM 'enrolled'
    OR v_retry->>'learner_id' IS DISTINCT FROM v_enrolled->>'learner_id'
  THEN RAISE EXCEPTION 'training_renewed_fan_status_missing'; END IF;
  v_retry:=hub.start_training_enrollment(v_training_sid,1,v_player_fan,'35799670112','fan',v_training_exp);
  IF (v_retry->>'created')::boolean IS DISTINCT FROM false
    OR v_retry->>'learner_id' IS DISTINCT FROM v_enrolled->>'learner_id'
    OR v_retry->>'started_at' IS DISTINCT FROM v_enrolled->>'started_at'
    OR (SELECT count(*) FROM hub.training_learners WHERE fan_identity_id=v_player_fan)<>1
  THEN RAISE EXCEPTION 'training_renewal_reset_history'; END IF;
  BEGIN
    PERFORM hub.admin_training_fan_age_review(v_review_token,'revoke',v_player_fan,1,NULL,NULL,NULL,gen_random_uuid(),NULL);
    RAISE EXCEPTION 'training_wrong_case_withdrawal_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  v_retry:=hub.admin_training_review(v_review_token,'fan_revoke',v_player_fan,'fan',1,NULL,NULL,v_review_case,NULL,NULL,NULL);
  IF v_retry->>'status' IS DISTINCT FROM 'revoked'
    OR (SELECT count(*) FROM hub.training_fan_review_events WHERE fan_identity_id=v_player_fan)<>2
  THEN RAISE EXCEPTION 'training_guardian_withdrawal_not_recorded'; END IF;
  BEGIN
    PERFORM hub.read_training_enrollment(v_training_sid,1,v_player_fan,'35799670112','fan',v_training_exp);
    RAISE EXCEPTION 'training_withdrawn_guardian_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.admin_training_fan_age_review(v_review_token,'verify',v_player_fan,1,'U10',
      'reviewed_guardian','in_person_document',v_review_case,true);
    RAISE EXCEPTION 'training_withdrawn_guardian_review_revived';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    DELETE FROM hub.training_fan_review_events WHERE fan_identity_id=v_player_fan;
    RAISE EXCEPTION 'training_review_event_deleted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF NOT EXISTS(SELECT 1 FROM hub.training_enrollments WHERE learner_id=(v_enrolled->>'learner_id')::uuid)
    THEN RAISE EXCEPTION 'training_guardian_withdrawal_destroyed_history'; END IF;
  PERFORM identity.revoke_training_mobile_session(v_training_sid,1,v_player_fan,'35799670112','fan',v_training_exp);
  BEGIN
    PERFORM hub.start_training_fan_enrollment(v_training_sid,1,v_player_fan,'35799670112',
      'fan',v_training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_revoked_fan_session_reopened';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $hub_fan_verified_overview$;
ROLLBACK;

\ir fan-subscription-age-checks.sql
