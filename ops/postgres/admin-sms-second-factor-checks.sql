\set ON_ERROR_STOP on
BEGIN;
DO $check$
DECLARE
  fixture_admin constant uuid:='61000000-0000-4000-8000-000000000001';
  fixture_enrollment constant uuid:='61000000-0000-4000-8000-000000000002';
  plain_session constant uuid:='61000000-0000-4000-8000-000000000003';
  sms_session constant uuid:='61000000-0000-4000-8000-000000000004';
  fixture_hash constant text:='$2b$12$'||repeat('A',53);
  code constant text:=repeat('a',64);
  client constant text:=repeat('b',64);
  credential constant text:=repeat('c',64);
  challenge constant text:=repeat('d',64);
  plain_token constant text:=repeat('e',64);
  sms_token constant text:=repeat('f',64);
  challenge2 constant text:=repeat('1',64);
  fixture_phone constant text:='+35799000017';
  i integer;
BEGIN
  IF EXISTS (
    SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
    CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
    WHERE n.nspname='identity' AND p.proname IN
      ('issue_admin_sms_challenge','mark_admin_sms_delivered','complete_admin_sms_challenge',
       'admin_sms_required','admin_sms_session_allowed','read_admin_own_sms_setting')
      AND acl.grantee=0 AND acl.privilege_type='EXECUTE'
  ) THEN RAISE EXCEPTION 'SMS functions are publicly executable'; END IF;

  -- Test every role is initially off; coach exercises the actual opt-in.
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
  VALUES (fixture_admin,'fixture-sms-coach','Fixture SMS','coach',true,fixture_hash,false,false);
  IF identity.admin_sms_required(fixture_admin) THEN RAISE EXCEPTION 'New staff account defaulted ON'; END IF;
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  VALUES (plain_session,plain_token,fixture_admin,credential,clock_timestamp(),clock_timestamp()+interval '1 hour');
  SET CONSTRAINTS identity.admin_sms_session_proof_required IMMEDIATE;
  SET CONSTRAINTS identity.admin_sms_session_proof_required DEFERRED;
  IF NOT EXISTS(SELECT 1 FROM identity.read_admin_own_sms_setting(plain_token) WHERE NOT enabled AND NOT phone_approved)
  THEN RAISE EXCEPTION 'Default OFF status incorrect'; END IF;
  IF identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge,code,credential,client,1,'enable',plain_token) IS NOT NULL
  THEN RAISE EXCEPTION 'SMS issued without approved enrollment'; END IF;
  INSERT INTO identity.admin_sms_enrollments(id,admin_account_id,phone,approved_at) VALUES (fixture_enrollment,fixture_admin,fixture_phone,statement_timestamp()-interval '1 second');
  IF identity.admin_sms_required(fixture_admin) OR NOT EXISTS(
    SELECT 1 FROM identity.read_admin_own_sms_setting(plain_token) WHERE NOT enabled AND phone_approved)
  THEN RAISE EXCEPTION 'Phone approval incorrectly enabled SMS'; END IF;
  BEGIN
    UPDATE identity.admin_sms_enrollments SET phone='+35799000018' WHERE id=fixture_enrollment;
    RAISE EXCEPTION 'Enrollment destination was changed in place';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge,code,credential,client,1,'login',NULL) IS NOT NULL
    OR identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge,code,credential,client,1,'enable',sms_token) IS NOT NULL
    OR identity.issue_admin_sms_challenge(fixture_admin,'wrong','coach',challenge,code,credential,client,1,'enable',plain_token) IS NOT NULL
  THEN RAISE EXCEPTION 'Default OFF, session ownership or credential check was bypassed'; END IF;
  IF identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge,code,credential,client,1,'enable',plain_token) IS DISTINCT FROM fixture_phone
  THEN RAISE EXCEPTION 'Approved opt-in challenge was not issued'; END IF;
  IF identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge2,code,credential,client,1,'enable',plain_token) IS NOT NULL
  THEN RAISE EXCEPTION 'SMS cooldown was bypassed'; END IF;
  IF identity.complete_admin_sms_challenge(challenge,code,client,'enable',NULL,NULL,plain_token)
  THEN RAISE EXCEPTION 'Undelivered SMS enabled preference'; END IF;
  IF NOT identity.mark_admin_sms_delivered(challenge) THEN RAISE EXCEPTION 'Delivery transition failed'; END IF;
  IF identity.mark_admin_sms_delivered(challenge)
    OR identity.complete_admin_sms_challenge(challenge,code,client,'login',sms_session,sms_token,NULL)
    OR identity.complete_admin_sms_challenge(challenge,code,client,'disable',NULL,NULL,plain_token)
    OR identity.complete_admin_sms_challenge(challenge,code,client,'enable',NULL,NULL,sms_token)
    OR identity.complete_admin_sms_challenge(challenge,code,repeat('0',64),'enable',NULL,NULL,plain_token)
    OR identity.complete_admin_sms_challenge(challenge,repeat('0',64),client,'enable',NULL,NULL,plain_token)
  THEN RAISE EXCEPTION 'Purpose, replay, session, client or code boundary failed'; END IF;
  IF NOT identity.complete_admin_sms_challenge(challenge,code,client,'enable',NULL,NULL,plain_token)
  THEN RAISE EXCEPTION 'Valid delivered challenge did not enable SMS'; END IF;
  IF NOT identity.admin_sms_required(fixture_admin)
    OR identity.admin_sms_session_allowed(plain_session,fixture_admin)
    OR EXISTS(SELECT 1 FROM identity.admin_sessions s WHERE s.id=plain_session AND s.revoked_at IS NULL)
    OR identity.complete_admin_sms_challenge(challenge,code,client,'enable',NULL,NULL,plain_token)
  THEN RAISE EXCEPTION 'Opt-in failed to revoke old sessions or prevent replay'; END IF;

  -- Simulate direct password-only session admission and force the deferred
  -- constraint now, rather than relying solely on the application guard.
  BEGIN
    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),repeat('2',64),fixture_admin,credential,clock_timestamp(),clock_timestamp()+interval '1 hour');
    SET CONSTRAINTS identity.admin_sms_session_proof_required IMMEDIATE;
    RAISE EXCEPTION 'Password-only session committed after opt-in';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  SET CONSTRAINTS identity.admin_sms_session_proof_required DEFERRED;

  UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '61 seconds',
    expires_at=statement_timestamp()+interval '239 seconds' WHERE admin_account_id=fixture_admin;
  IF identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge2,code,credential,client,1,'login',NULL) IS DISTINCT FROM fixture_phone
  THEN RAISE EXCEPTION 'Enabled staff could not start SMS login'; END IF;
  IF identity.mark_admin_sms_delivered(challenge) THEN RAISE EXCEPTION 'Stale delivery activated a replacement'; END IF;
  IF NOT identity.mark_admin_sms_delivered(challenge2) THEN RAISE EXCEPTION 'Delivery did not activate login'; END IF;
  FOR i IN 1..5 LOOP
    IF identity.complete_admin_sms_challenge(challenge2,repeat('0',64),client,'login',sms_session,sms_token,NULL)
    THEN RAISE EXCEPTION 'Wrong SMS code created a session'; END IF;
  END LOOP;
  IF identity.complete_admin_sms_challenge(challenge2,code,client,'login',sms_session,sms_token,NULL)
  THEN RAISE EXCEPTION 'Sixth attempt was accepted'; END IF;
  UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '6 minutes',
    expires_at=statement_timestamp()-interval '1 minute',delivered_at=statement_timestamp()-interval '5 minutes',attempts=0
    WHERE admin_account_id=fixture_admin;
  IF identity.complete_admin_sms_challenge(challenge2,code,client,'login',sms_session,sms_token,NULL)
  THEN RAISE EXCEPTION 'Expired code was accepted'; END IF;

  IF identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge,code,credential,client,1,'login',NULL) IS DISTINCT FROM fixture_phone
  THEN RAISE EXCEPTION 'Replacement login challenge failed'; END IF;
  IF NOT identity.mark_admin_sms_delivered(challenge) THEN RAISE EXCEPTION 'Delivery failed'; END IF;
  UPDATE identity.admin_accounts SET password_hash='$2b$12$'||repeat('B',53) WHERE id=fixture_admin;
  IF identity.complete_admin_sms_challenge(challenge,code,client,'login',sms_session,sms_token,NULL)
  THEN RAISE EXCEPTION 'Changed credential accepted stale challenge'; END IF;
  UPDATE identity.admin_accounts SET password_hash=fixture_hash WHERE id=fixture_admin;
  IF NOT identity.complete_admin_sms_challenge(challenge,code,client,'login',sms_session,sms_token,NULL)
  THEN RAISE EXCEPTION 'Valid SMS login failed'; END IF;
  SET CONSTRAINTS identity.admin_sms_session_proof_required IMMEDIATE;
  SET CONSTRAINTS identity.admin_sms_session_proof_required DEFERRED;
  IF NOT identity.admin_sms_session_allowed(sms_session,fixture_admin)
    OR NOT EXISTS(SELECT 1 FROM identity.read_admin_own_sms_setting(sms_token) WHERE enabled AND phone_approved)
  THEN RAISE EXCEPTION 'SMS login evidence was not accepted'; END IF;
  IF identity.complete_admin_sms_challenge(challenge,code,client,'login',gen_random_uuid(),repeat('2',64),NULL)
  THEN RAISE EXCEPTION 'SMS login replay succeeded'; END IF;

  UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '61 seconds',
    expires_at=statement_timestamp()+interval '239 seconds' WHERE admin_account_id=fixture_admin;
  IF identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge2,code,credential,client,1,'disable',sms_token) IS DISTINCT FROM fixture_phone
  THEN RAISE EXCEPTION 'Authenticated staff could not request disabling SMS'; END IF;
  IF NOT identity.mark_admin_sms_delivered(challenge2) THEN RAISE EXCEPTION 'Disable SMS delivery failed'; END IF;
  IF identity.complete_admin_sms_challenge(challenge2,repeat('0',64),client,'disable',NULL,NULL,sms_token)
    OR NOT identity.admin_sms_required(fixture_admin)
  THEN RAISE EXCEPTION 'Invalid SMS disabled the requirement'; END IF;
  -- A STABLE read in the same SQL expression as a VOLATILE write can
  -- observe the statement's old snapshot. Assert the write, then the
  -- resulting preference and revocation in separate statements.
  IF NOT identity.complete_admin_sms_challenge(challenge2,code,client,'disable',NULL,NULL,sms_token)
  THEN RAISE EXCEPTION 'Verified disable challenge was refused'; END IF;
  IF identity.admin_sms_required(fixture_admin)
    OR EXISTS(SELECT 1 FROM identity.admin_sessions s WHERE s.id=sms_session AND s.revoked_at IS NULL)
  THEN RAISE EXCEPTION 'Verified disable did not restore OFF and revoke sessions'; END IF;

  -- A verified setting change to OFF is distinct from losing an enrolled phone.
  INSERT INTO identity.admin_sms_preferences(admin_account_id,enrollment_id,enabled_at)
  VALUES(fixture_admin,fixture_enrollment,clock_timestamp());
  UPDATE identity.admin_sms_enrollments SET revoked_at=clock_timestamp() WHERE id=fixture_enrollment;
  IF NOT identity.admin_sms_required(fixture_admin)
    OR identity.issue_admin_sms_challenge(fixture_admin,fixture_hash,'coach',challenge,code,credential,client,1,'login',NULL) IS NOT NULL
  THEN RAISE EXCEPTION 'Revoked destination silently restored password-only access'; END IF;
END $check$;
ROLLBACK;
