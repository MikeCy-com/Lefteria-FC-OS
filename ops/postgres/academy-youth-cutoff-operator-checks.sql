\set ON_ERROR_STOP on
-- Owner-side acceptance fixture only. Fresh disposable database; all fictional
-- writes roll back. Never run this script against a shared or deployed service.
BEGIN;
DO $youth_cutoff_operator_checks$
DECLARE
  v_owner CONSTANT text:='lefteria_fc_academy';
  v_actor uuid:=gen_random_uuid();v_other uuid:=gen_random_uuid();
  v_foreign uuid:=gen_random_uuid();v_manager uuid:=gen_random_uuid();v_preparer uuid:=gen_random_uuid();
  v_session uuid:=gen_random_uuid();v_ref uuid:=gen_random_uuid();v_prep_ref uuid:=gen_random_uuid();
  v_digest text:=repeat('1',64);v_other_digest text:=repeat('2',64);
  v_foreign_digest text:=repeat('3',64);v_manager_digest text:=repeat('4',64);
  v_json jsonb;v_before jsonb;v_denied text;v_stale_ref uuid;
  v_since timestamptz;v_base_approved_at timestamptz;v_preparer_digest text:=repeat('6',64);
BEGIN
  IF current_database()<>'lefteria_rewrite_identity_tests' OR current_user<>'lefteria_tests'
    OR inet_server_addr() IS DISTINCT FROM '127.0.0.1'::inet
    OR inet_server_port() NOT IN (54329,54339)
    OR EXISTS(SELECT 1 FROM hub.training_delivery_release)
    OR EXISTS(SELECT 1 FROM hub.training_academy_continuation_preparation_events)
    OR EXISTS(SELECT 1 FROM hub.training_academy_youth_cutoff_decision)
    THEN RAISE EXCEPTION 'fixture_requires_empty_local_identity_test_database'; END IF;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,
    invite_pending,otp2fa_enabled) VALUES
    (v_actor,'ci-youth-cutoff-actor','CI Exact Academy Super Admin','super_admin',true,'ci-fixture-hash',false,false),
    (v_other,'ci-youth-cutoff-observer','CI Academy Observer','super_admin',true,'ci-fixture-hash',false,false),
    (v_foreign,'ci-youth-cutoff-foreign','CI First Team Super Admin','super_admin',true,'ci-fixture-hash',false,false),
    (v_manager,'ci-youth-cutoff-manager','CI Academy Manager','manager',true,'ci-fixture-hash',false,false),
    (v_preparer,'ci-youth-cutoff-preparer','CI Preparation Super Admin','super_admin',true,'ci-fixture-hash',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_actor,v_owner),(v_other,v_owner),(v_foreign,'lefteria_fc'),(v_manager,v_owner),(v_preparer,v_owner);
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at) VALUES
    (v_session,v_digest,v_actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
    (gen_random_uuid(),v_other_digest,v_other,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
    (gen_random_uuid(),v_foreign_digest,v_foreign,repeat('c',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
    (gen_random_uuid(),v_manager_digest,v_manager,repeat('d',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
    (gen_random_uuid(),v_preparer_digest,v_preparer,repeat('e',64),clock_timestamp(),clock_timestamp()+interval '1 hour');

  IF EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
    WHERE p.oid='hub.admin_manage_training_academy_youth_cutoff(text,text,boolean,uuid)'::regprocedure
      AND a.grantee<>p.proowner AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_class c CROSS JOIN LATERAL aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a
    WHERE c.oid='hub.training_academy_youth_cutoff_decision'::regclass AND a.grantee<>c.relowner)
    THEN RAISE EXCEPTION 'unexpected_nonowner_acl'; END IF;

  FOREACH v_denied IN ARRAY ARRAY[v_foreign_digest,v_manager_digest,repeat('5',64),'invalid'] LOOP
    BEGIN
      PERFORM hub.admin_manage_training_academy_youth_cutoff(v_denied,'bad operation',false,v_ref);
      RAISE EXCEPTION 'unauthorized_actor_reached_validation';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  v_json:=hub.admin_manage_training_academy_youth_cutoff(v_digest,'inspect',NULL,NULL);
  IF v_json IS DISTINCT FROM '{"status":"missing","recorded":false}'::jsonb
    THEN RAISE EXCEPTION 'expected_missing_metadata_only'; END IF;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'missing_release_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_delivery_release) THEN RAISE EXCEPTION 'release_seeded'; END IF;

  INSERT INTO hub.training_delivery_release(singleton,approved_by) VALUES(true,v_other);
  v_json:=hub.admin_manage_training_academy_youth_cutoff(v_digest,'inspect',NULL,NULL);
  IF v_json IS DISTINCT FROM '{"status":"disabled","recorded":false}'::jsonb
    THEN RAISE EXCEPTION 'expected_default_off_metadata_only'; END IF;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'unprepared_release_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET enabled=true,academy_lesson_start_enabled=true WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'mixed_preparation_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release
    SET academy_lesson_start_enabled=false,academy_lesson_continuation_finish_enabled=true WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'reverse_mixed_preparation_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET enabled=false,academy_lesson_start_enabled=true WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'base_delivery_off_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET enabled=true WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'raw_on_flags_without_review_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release
    SET academy_lesson_start_enabled=false,academy_lesson_continuation_finish_enabled=false WHERE singleton;
  v_json:=hub.admin_manage_training_academy_continuation_preparation(v_preparer_digest,'prepare',v_prep_ref,true);
  IF v_json->>'status' IS DISTINCT FROM 'prepared' THEN RAISE EXCEPTION 'real_preparation_not_accepted'; END IF;

  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_prep_ref);
    RAISE EXCEPTION 'reused_preparation_ref_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET approved_by=v_preparer WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'swapped_current_base_reviewer_at_same_timestamp_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET approved_by=v_foreign WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'foreign_base_review_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET approved_by=v_other WHERE singleton;
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_other AND organization_id=v_owner;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'revoked_base_review_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(v_other,v_owner);
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_preparer AND organization_id=v_owner;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'revoked_preparation_review_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(v_preparer,v_owner);
  SELECT approved_at INTO STRICT v_base_approved_at FROM hub.training_delivery_release WHERE singleton;
  UPDATE hub.training_delivery_release SET approved_at=clock_timestamp()+interval '1 hour' WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'future_base_review_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET approved_at=clock_timestamp() WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
    RAISE EXCEPTION 'superseded_base_review_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_delivery_release SET approved_at=v_base_approved_at WHERE singleton;

  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,
      '00000000-0000-0000-0000-000000000000');
    RAISE EXCEPTION 'zero_decision_reference_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',true,v_ref);
    RAISE EXCEPTION 'non_off_cas_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  SELECT to_jsonb(r)-ARRAY['academy_youth_cutoff_enabled','academy_youth_cutoff_approved_by',
    'academy_youth_cutoff_approved_at'] INTO STRICT v_before FROM hub.training_delivery_release r WHERE singleton;
  v_since:=clock_timestamp();
  v_json:=hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_ref);
  IF v_json IS DISTINCT FROM '{"status":"enabled","recorded":true}'::jsonb
    OR NOT EXISTS (SELECT 1 FROM hub.training_academy_youth_cutoff_decision d
      JOIN hub.training_delivery_release r ON r.singleton=d.singleton
      WHERE d.singleton AND d.decision_reference=v_ref AND d.actor_id=v_actor AND d.actor_session_id=v_session
        AND d.occurred_at BETWEEN v_since AND clock_timestamp() AND r.academy_youth_cutoff_enabled
        AND r.academy_youth_cutoff_approved_at=d.occurred_at AND r.academy_youth_cutoff_approved_by=d.actor_id
        AND to_jsonb(r)-ARRAY['academy_youth_cutoff_enabled','academy_youth_cutoff_approved_by',
          'academy_youth_cutoff_approved_at']=v_before)
    OR NOT hub.training_academy_youth_cutoff_enabled()
    THEN RAISE EXCEPTION 'exact_release_and_evidence_not_atomic'; END IF;

  FOREACH v_stale_ref IN ARRAY ARRAY[v_ref,gen_random_uuid()] LOOP
    BEGIN
      PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'enable',false,v_stale_ref);
      RAISE EXCEPTION 'stale_enable_accepted';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_digest,'disable',true,v_ref);
    RAISE EXCEPTION 'ordinary_rollback_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  BEGIN
    UPDATE hub.training_academy_youth_cutoff_decision SET decision_reference=gen_random_uuid();
    RAISE EXCEPTION 'audit_update_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    DELETE FROM hub.training_academy_youth_cutoff_decision;
    RAISE EXCEPTION 'audit_delete_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    -- Include the FK-dependent table, but exercise the cutoff trigger
    -- itself. All DDL remains within this expected-failure subtransaction.
    ALTER TABLE hub.training_academy_paired_cutoff_events DISABLE TRIGGER training_academy_paired_cutoff_event_no_truncate;
    TRUNCATE hub.training_academy_youth_cutoff_decision,hub.training_academy_paired_cutoff_events;
    RAISE EXCEPTION 'audit_truncate_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_actor AND organization_id=v_owner;
  BEGIN
    PERFORM hub.training_academy_youth_cutoff_enabled();
    RAISE EXCEPTION 'revoked_cutoff_historic_approval_failed_open';
  EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
  v_json:=hub.admin_manage_training_academy_youth_cutoff(v_other_digest,'inspect',NULL,NULL);
  IF v_json IS DISTINCT FROM '{"status":"enabled","recorded":true}'::jsonb
    THEN RAISE EXCEPTION 'current_operator_cannot_inspect_after_historical_revocation'; END IF;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=v_other_digest;
  BEGIN
    PERFORM hub.admin_manage_training_academy_youth_cutoff(v_other_digest,'inspect',NULL,NULL);
    RAISE EXCEPTION 'revoked_session_inspected';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $youth_cutoff_operator_checks$;
ROLLBACK;
\echo 'PASS Academy youth cutoff operator: default off, prepared exact CAS, scoped audit and safe rollback'
