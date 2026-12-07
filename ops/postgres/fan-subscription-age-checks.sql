\set ON_ERROR_STOP on
-- Exercise the mobile checkout and read functions with only synthetic server-side
-- payment evidence. All identities, approvals, plans and payments roll back.
BEGIN;
DO $age_checks$
DECLARE
  owner_id constant text := 'lefteria_fc_academy';
  today date := (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  super_id uuid := gen_random_uuid();
  session_digest text := md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  expires timestamptz := date_trunc('second',clock_timestamp()) + interval '1 hour';
  fan uuid; phone text; birth date; proof uuid; pay uuid; device uuid;
  audience text; other_audience text; nonce text; reply jsonb; filtered jsonb;
  age_years integer; transaction_id text; checkout_id uuid;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
    VALUES(super_id,'ci-age-'||left(md5(super_id::text),8),'Synthetic reviewer','super_admin',true,'ci-fixture-hash',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(super_id,owner_id),(super_id,'lefteria_fc');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),session_digest,super_id,repeat('a',64),clock_timestamp(),expires);
  INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,super_id,true);
  INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,super_id,true);
  INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled,fan_enrollment_enabled)
    VALUES(1,today-1,today+300,today,super_id,true,true);
  INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band)
    SELECT 1,y,CASE WHEN y=6 THEN 'U6' WHEN y<=8 THEN 'U8' WHEN y<=10 THEN 'U10'
      WHEN y<=12 THEN 'U12' WHEN y<=14 THEN 'U14' WHEN y<=16 THEN 'U16' ELSE 'U18' END
    FROM generate_series(6,18) y;
  INSERT INTO hub.fan_plan_prices(organization_id,track,monthly_price_cents,is_enabled)
    VALUES(owner_id,'parent',1200,true),(owner_id,'player',1200,true),(owner_id,'both',1200,true);

  FOREACH age_years IN ARRAY ARRAY[5,6,18,19] LOOP
    fan:=gen_random_uuid(); proof:=gen_random_uuid(); pay:=gen_random_uuid(); device:=gen_random_uuid();
    nonce:=md5(pay::text)||md5(pay::text||'test');
    phone:='357992733'||lpad(age_years::text,2,'0');
    birth:=(today-make_interval(years=>age_years))::date;
    audience:=CASE WHEN age_years>=19 THEN 'parent' ELSE 'player' END;
    other_audience:=CASE WHEN audience='player' THEN 'parent' ELSE 'player' END;
    INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at,birthday)
      VALUES(fan,phone,'fan','Synthetic subscriber',true,'mobile',clock_timestamp(),birth);
    reply:=hub.read_mobile_fan_plans(fan,phone,'fan',expires,owner_id);
    IF jsonb_array_length(reply->'plans') IS DISTINCT FROM 0 THEN
      RAISE EXCEPTION 'Unverified profile birthday exposed a checkout plan at age %',age_years;
    END IF;
    BEGIN
      PERFORM hub.reserve_mobile_fan_payabl(fan,phone,'fan',expires,owner_id,audience,1200,pay,nonce,'ci@example.invalid','Test','Fan');
      RAISE EXCEPTION 'Unverified fan could start checkout at age %',age_years;
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    IF EXISTS(SELECT 1 FROM finance.payment_requests WHERE id=pay) THEN
      RAISE EXCEPTION 'Rejected checkout wrote a payment request';
    END IF;
    -- The subscriber who turns 19 today was still 18 at yesterday's season
    -- cutoff. Their current age must still disqualify them from player checkout.
    IF age_years=19 THEN
      UPDATE hub.training_age_policies SET age_reference_date=today-1 WHERE version=1;
    END IF;
    BEGIN
      PERFORM hub.admin_fan_subscription_age(session_digest,'verify_'||other_audience,phone,fan,birth,proof,true);
      RAISE EXCEPTION 'Wrong subscription age was approved: % / %',age_years,other_audience;
    EXCEPTION WHEN insufficient_privilege OR invalid_parameter_value THEN NULL; END;
    IF age_years=5 THEN
      BEGIN
        PERFORM hub.admin_fan_subscription_age(session_digest,'verify_player',phone,fan,birth,proof,true);
        RAISE EXCEPTION 'Below-minimum player was approved';
      EXCEPTION WHEN insufficient_privilege OR invalid_parameter_value THEN NULL; END;
      CONTINUE;
    END IF;
    BEGIN
      PERFORM hub.admin_fan_subscription_age(session_digest,'verify_'||audience,phone,fan,birth-1,proof,true);
      RAISE EXCEPTION 'Reviewer could attest a date different from the account birthday';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    BEGIN
      PERFORM hub.admin_fan_subscription_age(session_digest,'verify_'||audience,phone,gen_random_uuid(),birth,proof,true);
      RAISE EXCEPTION 'Reviewer could approve another identity using the same phone';
    EXCEPTION WHEN invalid_parameter_value OR insufficient_privilege THEN NULL; END;
    PERFORM hub.admin_fan_subscription_age(session_digest,'verify_'||audience,phone,fan,birth,proof,true);
    filtered:=hub.read_mobile_fan_plans(fan,phone,'fan',expires,owner_id)->'plans';
    IF jsonb_array_length(filtered) IS DISTINCT FROM 1 OR filtered->0->>'track' IS DISTINCT FROM audience THEN
      RAISE EXCEPTION 'Wrong plan set at age %: %',age_years,filtered;
    END IF;
    UPDATE hub.training_delivery_release SET enabled=false WHERE singleton;
    filtered:=hub.read_mobile_fan_plans(fan,phone,'fan',expires,owner_id)->'plans';
    IF jsonb_array_length(filtered) IS DISTINCT FROM (CASE WHEN audience='parent' THEN 1 ELSE 0 END) THEN
      RAISE EXCEPTION 'Delivery release hold returned the wrong % plan',audience;
    END IF;
    IF audience='player' THEN
      BEGIN
        PERFORM hub.reserve_mobile_fan_payabl(fan,phone,'fan',expires,owner_id,'player',1200,pay,nonce,'ci@example.invalid','Test','Fan');
        RAISE EXCEPTION 'Player checkout accepted before training delivery approval';
      EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    END IF;
    UPDATE hub.training_delivery_release SET enabled=true WHERE singleton;
    BEGIN
      PERFORM hub.reserve_mobile_fan_payabl(fan,phone,'fan',expires,owner_id,'both',1200,pay,nonce,'ci@example.invalid','Test','Fan');
      RAISE EXCEPTION 'Combined checkout bypassed age gates';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    reply:=hub.reserve_mobile_fan_payabl(fan,phone,'fan',expires,owner_id,audience,1200,pay,nonce,'ci@example.invalid','Test','Fan');
    checkout_id:=(reply->>'id')::uuid;
    IF reply->>'status' IS DISTINCT FROM 'pending' OR checkout_id IS NULL THEN RAISE EXCEPTION 'Eligible checkout failed'; END IF;
    BEGIN
      PERFORM hub.read_mobile_fan_next_lesson(fan,phone,'fan',expires,owner_id,audience);
      RAISE EXCEPTION 'Pending payment exposed lessons';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    IF age_years=6 THEN
      -- Only a terminal, reconciled failure may free the single pending order.
      UPDATE finance.payment_requests SET status='review_required' WHERE id=pay;
      reply:=hub.reserve_mobile_fan_payabl(fan,phone,'fan',expires,owner_id,audience,1200,
        gen_random_uuid(),repeat('b',64),'ci@example.invalid','Test','Fan');
      IF (reply->>'created')::boolean IS DISTINCT FROM false OR (reply->>'id')::uuid IS DISTINCT FROM checkout_id THEN
        RAISE EXCEPTION 'Uncertain provider result spawned another order';
      END IF;
      UPDATE finance.payment_requests SET status='failed' WHERE id=pay;
      reply:=hub.read_mobile_fan_subscription(fan,phone,'fan',expires,owner_id);
      IF reply->>'status' IS DISTINCT FROM 'none' THEN RAISE EXCEPTION 'Terminal failure blocked eligible renewal'; END IF;
      pay:=gen_random_uuid();
      nonce:=md5(pay::text)||md5(pay::text||'test');
      reply:=hub.reserve_mobile_fan_payabl(fan,phone,'fan',expires,owner_id,audience,1200,pay,nonce,'ci@example.invalid','Test','Fan');
      IF (reply->>'created')::boolean IS DISTINCT FROM true OR (reply->>'id')::uuid IS NOT DISTINCT FROM checkout_id THEN
        RAISE EXCEPTION 'Renewal after terminal failure did not create one replacement';
      END IF;
    END IF;
    transaction_id:='9900'||age_years::text;
    PERFORM hub.ready_mobile_fan_payabl(fan,phone,'fan',expires,owner_id,pay,'https://sandbox.payabl.com/test',transaction_id);
    IF finance.apply_payabl_notification(pay,nonce,transaction_id,'capture',0,1794260000,
      'LFC'||left(replace(pay::text,'-',''),27),'',1200,'EUR') IS DISTINCT FROM true THEN
      RAISE EXCEPTION 'Synthetic capture failed';
    END IF;
    reply:=hub.read_mobile_fan_subscription(fan,phone,'fan',expires,owner_id);
    IF reply->>'status' IS DISTINCT FROM 'active' OR (reply->>('audience_'||audience))::boolean IS DISTINCT FROM true
      OR (reply->>('audience_'||other_audience))::boolean IS DISTINCT FROM false THEN
      RAISE EXCEPTION 'Payment unlocked incorrect audiences: %',reply;
    END IF;
    PERFORM hub.read_mobile_fan_next_lesson(fan,phone,'fan',expires,owner_id,audience);
    BEGIN
      PERFORM hub.read_mobile_fan_next_lesson(fan,phone,'fan',expires,owner_id,other_audience);
      RAISE EXCEPTION 'Cross-track lesson read allowed for %',audience;
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    PERFORM identity.register_training_mobile_session(device,fan,phone,'fan',expires);
    IF audience='player' THEN
      reply:=hub.start_training_enrollment(device,1,fan,phone,'fan',expires);
      IF reply->>'status' IS DISTINCT FROM 'enrolled' OR reply->>'age_band' IS DISTINCT FROM
        (CASE WHEN age_years=6 THEN 'U6' ELSE 'U18' END) THEN
        RAISE EXCEPTION 'Eligible paid fan could not start age-matched training: %',reply;
      END IF;
    ELSE
      BEGIN
        PERFORM hub.start_training_enrollment(device,1,fan,phone,'fan',expires);
        RAISE EXCEPTION 'Parent subscription unlocked player training';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    END IF;
    IF (SELECT role FROM identity.mobile_identities WHERE id=fan) IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'Fan role changed'; END IF;
    IF age_years=19 THEN
      PERFORM hub.admin_fan_subscription_age(session_digest,'revoke',phone,fan,NULL,proof,NULL);
      reply:=hub.read_mobile_fan_subscription(fan,phone,'fan',expires,owner_id);
      IF reply->>'status' IS DISTINCT FROM 'age_review_required' OR reply->>'checkout_url' IS NOT NULL
        OR (reply->>'audience_parent')::boolean IS DISTINCT FROM false THEN
        RAISE EXCEPTION 'Revoked review exposed the paid parent subscription: %',reply;
      END IF;
      BEGIN
        PERFORM hub.read_mobile_fan_lesson_deliveries(fan,phone,'fan',expires,owner_id,'parent');
        RAISE EXCEPTION 'Revoked parent still received lesson deliveries';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      CONTINUE;
    END IF;
    -- A later correction cannot make a historical approval follow a new DOB.
    UPDATE identity.mobile_identities SET birthday=(today-interval '30 years')::date WHERE id=fan;
    BEGIN
      PERFORM hub.read_mobile_fan_next_lesson(fan,phone,'fan',expires,owner_id,audience);
      RAISE EXCEPTION 'Age proof survived a changed birthday at age %',age_years;
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM hub.read_training_workspace(device,1,fan,phone,'fan',expires);
      RAISE EXCEPTION 'Previously enrolled fan retained training after age proof changed';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
END $age_checks$;
ROLLBACK;
