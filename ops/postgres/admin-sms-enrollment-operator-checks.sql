\set ON_ERROR_STOP on
BEGIN;
DO $check$
DECLARE
  target constant uuid:='62000000-0000-4000-8000-000000000001';
  other constant uuid:='62000000-0000-4000-8000-000000000002';
  plain_session constant uuid:='62000000-0000-4000-8000-000000000003';
  first_session constant uuid:='62000000-0000-4000-8000-000000000004';
  recovered_session constant uuid:='62000000-0000-4000-8000-000000000005';
  fixture_hash constant text:='$2b$12$'||repeat('A',53);
  code constant text:=repeat('a',64);
  client constant text:=repeat('b',64);
  credential constant text:=repeat('c',64);
  plain_digest constant text:=repeat('d',64);
  enable_token constant text:=repeat('e',64);
  first_token constant text:=repeat('f',64);
  first_digest constant text:=repeat('1',64);
  lost_token constant text:=repeat('2',64);
  recovered_token constant text:=repeat('3',64);
  recovered_digest constant text:=repeat('4',64);
  first_phone constant text:='+35799000027';
  next_phone constant text:='+35799000028';
  approve_case constant uuid:='62000000-0000-4000-8000-000000000010';
  review_a constant uuid:='62000000-0000-4000-8000-000000000011';
  review_b constant uuid:='62000000-0000-4000-8000-000000000012';
  first_enrollment uuid;
  next_enrollment uuid;
BEGIN
  IF EXISTS (
    SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
    CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
    WHERE n.nspname='identity' AND p.proname IN
      ('require_admin_sms_operator','operator_admin_sms_status','operator_change_admin_sms_enrollment')
      AND acl.grantee=0 AND acl.privilege_type='EXECUTE')
  THEN RAISE EXCEPTION 'SMS operator functions are publicly executable'; END IF;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
  VALUES(target,'fixture-sms-recovery','Fixture recovery','coach',true,fixture_hash,false,false),
    (other,'fixture-sms-other','Fixture other','manager',true,fixture_hash,false,false);
  IF NOT EXISTS(SELECT 1 FROM identity.operator_admin_sms_status(target)
    WHERE eligible AND NOT enabled AND latest_enrollment_id IS NULL AND NOT phone_approved)
  THEN RAISE EXCEPTION 'Initial operator status incorrect'; END IF;
  BEGIN
    PERFORM identity.operator_change_admin_sms_enrollment(target,'coach',NULL,false,'approve',first_phone,
      approve_case,review_a,review_a,true);
    RAISE EXCEPTION 'Duplicate reviewer reference was accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM identity.operator_change_admin_sms_enrollment(target,'coach',NULL,false,'approve',first_phone,
      approve_case,review_a,review_b,false);
    RAISE EXCEPTION 'Missing possession confirmation was accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  IF identity.operator_change_admin_sms_enrollment(target,'coach',NULL,false,'approve',first_phone,
    approve_case,review_a,review_b,true) IS DISTINCT FROM approve_case
  THEN RAISE EXCEPTION 'Operator approval failed'; END IF;
  SELECT latest_enrollment_id INTO first_enrollment FROM identity.operator_admin_sms_status(target);
  IF first_enrollment IS NULL OR NOT EXISTS(SELECT 1 FROM identity.operator_admin_sms_status(target)
    WHERE NOT enabled AND phone_approved)
  THEN RAISE EXCEPTION 'Approval did not preserve default OFF'; END IF;
  BEGIN
    PERFORM identity.operator_change_admin_sms_enrollment(other,'manager',NULL,false,'approve',next_phone,
      gen_random_uuid(),review_a,gen_random_uuid(),true);
    RAISE EXCEPTION 'Reused review reference accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM identity.operator_change_admin_sms_enrollment(other,'manager',NULL,false,'approve',first_phone,
      gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),true);
    RAISE EXCEPTION 'Shared active destination accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  IF EXISTS(SELECT 1 FROM identity.admin_sms_enrollments e WHERE e.admin_account_id=other)
  THEN RAISE EXCEPTION 'Failed approval partially persisted'; END IF;

  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  VALUES(plain_session,plain_digest,target,credential,clock_timestamp(),clock_timestamp()+interval '1 hour');
  SET CONSTRAINTS identity.admin_sms_session_proof_required IMMEDIATE;
  SET CONSTRAINTS identity.admin_sms_session_proof_required DEFERRED;
  IF identity.issue_admin_sms_challenge(target,fixture_hash,'coach',enable_token,code,credential,client,1,'enable',plain_digest)
    IS DISTINCT FROM first_phone THEN RAISE EXCEPTION 'Opt-in issuance failed'; END IF;
  IF NOT identity.mark_admin_sms_delivered(enable_token) THEN RAISE EXCEPTION 'Opt-in delivery failed'; END IF;
  IF NOT identity.complete_admin_sms_challenge(enable_token,code,client,'enable',NULL,NULL,plain_digest)
  THEN RAISE EXCEPTION 'Opt-in verification failed'; END IF;
  UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '61 seconds',
    expires_at=statement_timestamp()+interval '239 seconds' WHERE admin_account_id=target;
  IF identity.issue_admin_sms_challenge(target,fixture_hash,'coach',first_token,code,credential,client,1,'login',NULL)
    IS DISTINCT FROM first_phone THEN RAISE EXCEPTION 'First login issuance failed'; END IF;
  IF NOT identity.mark_admin_sms_delivered(first_token) THEN RAISE EXCEPTION 'First login delivery failed'; END IF;
  IF NOT identity.complete_admin_sms_challenge(first_token,code,client,'login',first_session,first_digest,NULL)
  THEN RAISE EXCEPTION 'First login verification failed'; END IF;
  SET CONSTRAINTS identity.admin_sms_session_proof_required IMMEDIATE;
  SET CONSTRAINTS identity.admin_sms_session_proof_required DEFERRED;
  UPDATE identity.admin_sms_challenges SET created_at=statement_timestamp()-interval '61 seconds',
    expires_at=statement_timestamp()+interval '239 seconds' WHERE admin_account_id=target;
  IF identity.issue_admin_sms_challenge(target,fixture_hash,'coach',lost_token,code,credential,client,1,'login',NULL)
    IS DISTINCT FROM first_phone THEN RAISE EXCEPTION 'Lost-phone fixture issuance failed'; END IF;
  IF NOT identity.mark_admin_sms_delivered(lost_token) THEN RAISE EXCEPTION 'Lost-phone fixture delivery failed'; END IF;

  BEGIN
    PERFORM identity.operator_change_admin_sms_enrollment(target,'coach',NULL,true,'replace',next_phone,
      gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),true);
    RAISE EXCEPTION 'Stale recovery expected enrollment accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM identity.operator_change_admin_sms_enrollment(target,'coach',first_enrollment,true,'revoke',NULL,
    gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),false);
  IF NOT EXISTS(SELECT 1 FROM identity.operator_admin_sms_status(target)
    WHERE enabled AND NOT phone_approved AND latest_enrollment_id=first_enrollment)
    OR EXISTS(SELECT 1 FROM identity.admin_sessions s WHERE s.admin_account_id=target AND s.revoked_at IS NULL)
    OR EXISTS(SELECT 1 FROM identity.admin_sms_challenges c WHERE c.admin_account_id=target)
  THEN RAISE EXCEPTION 'Lost phone did not fail closed'; END IF;
  IF identity.complete_admin_sms_challenge(lost_token,code,client,'login',gen_random_uuid(),repeat('5',64),NULL)
  THEN RAISE EXCEPTION 'Old delivered code survived revocation'; END IF;
  IF identity.issue_admin_sms_challenge(target,fixture_hash,'coach',recovered_token,code,credential,client,1,'login',NULL)
    IS NOT NULL THEN RAISE EXCEPTION 'Revoked phone still received login challenge'; END IF;

  PERFORM identity.operator_change_admin_sms_enrollment(target,'coach',first_enrollment,true,'replace',next_phone,
    gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),true);
  SELECT latest_enrollment_id INTO next_enrollment FROM identity.operator_admin_sms_status(target);
  IF next_enrollment IS NULL OR next_enrollment=first_enrollment OR NOT EXISTS(
    SELECT 1 FROM identity.operator_admin_sms_status(target) WHERE enabled AND phone_approved)
    OR identity.admin_sms_session_allowed(first_session,target)
  THEN RAISE EXCEPTION 'Recovery changed preference or restored stale proof'; END IF;
  IF identity.issue_admin_sms_challenge(target,fixture_hash,'coach',recovered_token,code,credential,client,1,'login',NULL)
    IS DISTINCT FROM next_phone THEN RAISE EXCEPTION 'Recovery login did not use new phone'; END IF;
  IF NOT identity.mark_admin_sms_delivered(recovered_token) THEN RAISE EXCEPTION 'Recovery delivery failed'; END IF;
  IF NOT identity.complete_admin_sms_challenge(recovered_token,code,client,'login',recovered_session,recovered_digest,NULL)
  THEN RAISE EXCEPTION 'Recovery verification failed'; END IF;
  SET CONSTRAINTS identity.admin_sms_session_proof_required IMMEDIATE;
  IF NOT identity.admin_sms_session_allowed(recovered_session,target)
    OR (SELECT count(*) FROM identity.admin_sms_operator_events e WHERE e.admin_account_id=target)<>3
    OR (SELECT count(*) FROM identity.admin_sms_operator_reviews r
      JOIN identity.admin_sms_operator_events e ON e.case_id=r.case_id WHERE e.admin_account_id=target)<>6
    OR EXISTS(SELECT 1 FROM identity.admin_sms_operator_events e WHERE e.admin_account_id=target AND e.enabled_before<>e.enabled_after)
    OR NOT EXISTS(SELECT 1 FROM identity.admin_sms_operator_events e WHERE e.admin_account_id=target
      AND e.action='replace' AND e.previous_enrollment_id=first_enrollment AND e.next_enrollment_id=next_enrollment)
  THEN RAISE EXCEPTION 'Recovery evidence or new session incorrect'; END IF;
END $check$;
ROLLBACK;
