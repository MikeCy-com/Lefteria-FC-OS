\set ON_ERROR_STOP on
BEGIN;
DO $check$
DECLARE
  fixture_admin_id constant uuid:='61000000-0000-4000-8000-000000000001';
  fixture_enrollment_id constant uuid:='61000000-0000-4000-8000-000000000002';
  fixture_session_id constant uuid:='61000000-0000-4000-8000-000000000003';
  hash constant text:='$2b$12$'||repeat('A',53);
  code constant text:=repeat('a',64);
  client constant text:=repeat('b',64);
  credential constant text:=repeat('c',64);
  challenge constant text:=repeat('d',64);
  session_token constant text:=repeat('e',64);
  second_challenge constant text:=repeat('f',64);
  fixture_phone constant text:='+35799000017';
  i integer;
BEGIN
  IF EXISTS (
    SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
    CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
    WHERE n.nspname='identity' AND p.proname IN
      ('issue_admin_sms_challenge','mark_admin_sms_delivered','complete_admin_sms_challenge')
      AND acl.grantee=0 AND acl.privilege_type='EXECUTE'
  ) THEN RAISE EXCEPTION 'SMS foundation is publicly executable'; END IF;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
  VALUES (fixture_admin_id,'fixture-sms-admin','Fixture SMS','manager',true,hash,false,false);

  IF identity.issue_admin_sms_challenge(fixture_admin_id,hash,'manager',challenge,code,credential,client,1) IS NOT NULL
  THEN RAISE EXCEPTION 'SMS issued without approved enrollment'; END IF;
  INSERT INTO identity.admin_sms_enrollments(id,admin_account_id,phone) VALUES (fixture_enrollment_id,fixture_admin_id,fixture_phone);
  BEGIN
    UPDATE identity.admin_sms_enrollments SET phone='+35799000018' WHERE id=fixture_enrollment_id;
    RAISE EXCEPTION 'Enrollment destination was changed in place';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF identity.issue_admin_sms_challenge(fixture_admin_id,hash,'accountant',challenge,code,credential,client,1) IS NOT NULL
  THEN RAISE EXCEPTION 'SMS issued for wrong role'; END IF;
  IF identity.issue_admin_sms_challenge(fixture_admin_id,'wrong','manager',challenge,code,credential,client,1) IS NOT NULL
  THEN RAISE EXCEPTION 'SMS issued after credential mismatch'; END IF;
  IF identity.issue_admin_sms_challenge(fixture_admin_id,hash,'manager',challenge,code,credential,client,1) IS DISTINCT FROM fixture_phone
  THEN RAISE EXCEPTION 'Approved SMS challenge was not issued'; END IF;
  IF identity.issue_admin_sms_challenge(fixture_admin_id,hash,'manager',second_challenge,code,credential,client,1) IS NOT NULL
  THEN RAISE EXCEPTION 'SMS cooldown was bypassed'; END IF;
  IF identity.complete_admin_sms_challenge(challenge,code,client,fixture_session_id,session_token)
  THEN RAISE EXCEPTION 'Undelivered SMS created a session'; END IF;
  IF NOT identity.mark_admin_sms_delivered(challenge) OR identity.mark_admin_sms_delivered(challenge)
  THEN RAISE EXCEPTION 'Delivery transition is not one-time'; END IF;
  IF identity.complete_admin_sms_challenge(challenge,code,repeat('0',64),fixture_session_id,session_token)
  THEN RAISE EXCEPTION 'Another client redeemed the challenge'; END IF;
  IF identity.complete_admin_sms_challenge(challenge,repeat('0',64),client,fixture_session_id,session_token)
  THEN RAISE EXCEPTION 'Wrong SMS code created a session'; END IF;
  IF NOT identity.complete_admin_sms_challenge(challenge,code,client,fixture_session_id,session_token)
  THEN RAISE EXCEPTION 'Valid delivered challenge did not create a session'; END IF;
  IF identity.complete_admin_sms_challenge(challenge,code,client,gen_random_uuid(),repeat('1',64))
  THEN RAISE EXCEPTION 'SMS challenge replay created another session'; END IF;
  IF NOT EXISTS (SELECT 1 FROM identity.admin_sessions s JOIN identity.admin_sms_session_evidence e ON e.session_id=s.id
    WHERE s.id=fixture_session_id AND s.admin_account_id=fixture_admin_id AND s.credential_digest=credential
      AND s.token_digest=session_token AND e.enrollment_id=fixture_enrollment_id AND e.role='manager'
      AND e.verified_at=s.created_at)
  THEN RAISE EXCEPTION 'SMS evidence and session were not committed together'; END IF;
  IF NOT EXISTS (SELECT 1 FROM identity.admin_sms_challenges c WHERE c.admin_account_id=fixture_admin_id
    AND c.consumed_at IS NOT NULL AND c.attempts=2)
  THEN RAISE EXCEPTION 'Challenge consumption or attempt count is wrong'; END IF;

  -- Only this disposable owner-side fixture advances the clock/cooldown.
  UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '61 seconds',
    expires_at=statement_timestamp()+interval '239 seconds' WHERE admin_account_id=fixture_admin_id;
  IF identity.issue_admin_sms_challenge(fixture_admin_id,hash,'manager',second_challenge,code,credential,client,1) IS DISTINCT FROM fixture_phone
  THEN RAISE EXCEPTION 'Could not issue replacement challenge'; END IF;
  IF identity.mark_admin_sms_delivered(challenge) OR NOT identity.mark_admin_sms_delivered(second_challenge)
  THEN RAISE EXCEPTION 'Stale delivery activated a replacement'; END IF;
  FOR i IN 1..5 LOOP
    IF identity.complete_admin_sms_challenge(second_challenge,repeat('0',64),client,gen_random_uuid(),repeat('1',64))
    THEN RAISE EXCEPTION 'Wrong code created a session'; END IF;
  END LOOP;
  IF identity.complete_admin_sms_challenge(second_challenge,code,client,gen_random_uuid(),repeat('1',64))
  THEN RAISE EXCEPTION 'Sixth attempt was accepted'; END IF;

  UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '6 minutes',
    expires_at=statement_timestamp()-interval '1 minute',delivered_at=statement_timestamp()-interval '5 minutes',attempts=0
    WHERE admin_account_id=fixture_admin_id;
  IF identity.complete_admin_sms_challenge(second_challenge,code,client,gen_random_uuid(),repeat('1',64))
  THEN RAISE EXCEPTION 'Expired code was accepted'; END IF;
  IF identity.issue_admin_sms_challenge(fixture_admin_id,hash,'manager',challenge,code,credential,client,1) IS DISTINCT FROM fixture_phone
    OR NOT identity.mark_admin_sms_delivered(challenge)
  THEN RAISE EXCEPTION 'Could not issue credential-change fixture'; END IF;
  UPDATE identity.admin_accounts SET password_hash='$2b$12$'||repeat('B',53) WHERE id=fixture_admin_id;
  IF identity.complete_admin_sms_challenge(challenge,code,client,gen_random_uuid(),repeat('1',64))
  THEN RAISE EXCEPTION 'Changed credential accepted stale challenge'; END IF;
  UPDATE identity.admin_accounts SET password_hash=hash WHERE id=fixture_admin_id;
  UPDATE identity.admin_sms_enrollments SET revoked_at=clock_timestamp() WHERE id=fixture_enrollment_id;
  IF identity.complete_admin_sms_challenge(challenge,code,client,gen_random_uuid(),repeat('1',64))
  THEN RAISE EXCEPTION 'Revoked enrollment accepted stale challenge'; END IF;
  IF (SELECT count(*) FROM identity.admin_sessions WHERE admin_account_id=fixture_admin_id)<>1
  THEN RAISE EXCEPTION 'Failed SMS attempts created sessions'; END IF;
END $check$;
ROLLBACK;
