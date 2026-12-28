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
