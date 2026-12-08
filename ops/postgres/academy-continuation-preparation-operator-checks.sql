\set ON_ERROR_STOP on
\set ECHO none
-- Owner-run synthetic migration acceptance. Never use a real or shared database.
BEGIN;
DO $test$
DECLARE
  v_admin uuid:=gen_random_uuid();v_approver uuid:=gen_random_uuid();
  v_manager uuid:=gen_random_uuid();v_foreign uuid:=gen_random_uuid();
  v_session uuid:=gen_random_uuid();v_decision uuid:=gen_random_uuid();
  v_digest text:=repeat('1',64);v_manager_digest text:=repeat('2',64);
  v_foreign_digest text:=repeat('3',64);v_expired_digest text:=repeat('4',64);
  v_now timestamptz:=clock_timestamp();v_result jsonb;v_before jsonb;v_after jsonb;
  v_case text;v_denied boolean;v_n integer;
BEGIN
  IF current_user<>'lefteria_tests'
    OR inet_server_addr() IS DISTINCT FROM '127.0.0.1'::inet
    OR NOT ((current_database()='lefteria_rewrite_continuation_preparation_tests' AND inet_server_port()=54334)
      OR (current_database()='lefteria_rewrite_identity_tests' AND inet_server_port()=54329))
    OR EXISTS(SELECT 1 FROM hub.training_delivery_release)
    OR EXISTS(SELECT 1 FROM hub.training_academy_continuation_preparation_events)
  THEN RAISE EXCEPTION 'expected the empty, dedicated local preparation fixture'; END IF;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
  VALUES (v_admin,'ci-continue-prep-admin','CI only','super_admin',true,'fixture_only'),
    (v_approver,'ci-continue-prep-reviewer','CI only','super_admin',true,'fixture_only'),
    (v_manager,'ci-continue-prep-manager','CI only','manager',true,'fixture_only'),
    (v_foreign,'ci-continue-prep-foreign','CI only','super_admin',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
  VALUES (v_admin,'lefteria_fc_academy'),(v_approver,'lefteria_fc_academy'),
    (v_manager,'lefteria_fc_academy'),(v_foreign,'lefteria_fc');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  VALUES (v_session,v_digest,v_admin,repeat('e',64),v_now,v_now+interval '1 hour'),
    (gen_random_uuid(),v_manager_digest,v_manager,repeat('e',64),v_now,v_now+interval '1 hour'),
    (gen_random_uuid(),v_foreign_digest,v_foreign,repeat('e',64),v_now,v_now+interval '1 hour'),
    (gen_random_uuid(),v_expired_digest,v_admin,repeat('e',64),v_now-interval '2 hours',v_now-interval '1 hour');

  CREATE ROLE ci_continuation_preparation_untrusted NOLOGIN;
  GRANT USAGE ON SCHEMA hub TO ci_continuation_preparation_untrusted;
  IF has_function_privilege('ci_continuation_preparation_untrusted',
      'hub.admin_manage_training_academy_continuation_preparation(text,text,uuid,boolean)','EXECUTE')
    OR has_table_privilege('ci_continuation_preparation_untrusted',
      'hub.training_academy_continuation_preparation_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege('ci_continuation_preparation_untrusted',
      'hub.training_academy_continuation_preparation_events','SELECT,INSERT,UPDATE,REFERENCES')
  THEN RAISE EXCEPTION 'runtime privilege leaked'; END IF;

  FOREACH v_case IN ARRAY ARRAY[v_manager_digest,v_foreign_digest,v_expired_digest,repeat('9',64)] LOOP
    v_denied:=false;
    BEGIN
      PERFORM hub.admin_manage_training_academy_continuation_preparation(v_case,'inspect',NULL,NULL);
    EXCEPTION WHEN insufficient_privilege THEN v_denied:=true;
    END;
    IF NOT v_denied THEN RAISE EXCEPTION 'unexpected scoped session acceptance'; END IF;
  END LOOP;
  v_result:=hub.admin_manage_training_academy_continuation_preparation(v_digest,'inspect',NULL,NULL);
  IF v_result IS DISTINCT FROM '{"status":"unavailable","lesson_start_enabled":false,"continuation_finish_enabled":false,"youth_cutoff_enabled":false}'::jsonb
  THEN RAISE EXCEPTION 'wrong empty metadata'; END IF;
  v_denied:=false;
  BEGIN
    PERFORM hub.admin_manage_training_academy_continuation_preparation(v_digest,'prepare',v_decision,true);
  EXCEPTION WHEN SQLSTATE '55000' THEN v_denied:=true;
  END;
  IF NOT v_denied OR EXISTS(SELECT 1 FROM hub.training_delivery_release)
  THEN RAISE EXCEPTION 'unexpected initialization'; END IF;

  INSERT INTO hub.training_delivery_release(singleton,enabled,approved_by,approved_at)
  VALUES(true,false,v_approver,v_now-interval '1 second');
  FOREACH v_case IN ARRAY ARRAY['disabled','future','infinite','revoked','cutoff'] LOOP
    IF v_case='future' THEN
      UPDATE hub.training_delivery_release SET enabled=true,approved_at=v_now+interval '1 hour';
    ELSIF v_case='infinite' THEN
      UPDATE hub.training_delivery_release SET approved_at='-infinity';
    ELSIF v_case='revoked' THEN
      UPDATE hub.training_delivery_release SET approved_at=v_now-interval '1 second';
      DELETE FROM identity.admin_organization_grants
        WHERE admin_account_id=v_approver AND organization_id='lefteria_fc_academy';
    ELSIF v_case='cutoff' THEN
      INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
        VALUES(v_approver,'lefteria_fc_academy');
      UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=true,
        academy_youth_cutoff_approved_by=v_approver,academy_youth_cutoff_approved_at=v_now;
    END IF;
    v_denied:=false;
    BEGIN
      PERFORM hub.admin_manage_training_academy_continuation_preparation(v_digest,'prepare',v_decision,true);
    EXCEPTION WHEN SQLSTATE '55000' THEN v_denied:=true;
    END;
    IF NOT v_denied THEN RAISE EXCEPTION 'unavailable gate accepted: %',v_case; END IF;
  END LOOP;
  UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=false,
    academy_youth_cutoff_approved_by=NULL,academy_youth_cutoff_approved_at=NULL;
  FOREACH v_n IN ARRAY ARRAY[1,2,3] LOOP
    UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=(v_n IN (1,3)),
      academy_lesson_continuation_finish_enabled=(v_n IN (2,3));
    v_result:=hub.admin_manage_training_academy_continuation_preparation(v_digest,'inspect',NULL,NULL);
    IF v_result->>'status' IS DISTINCT FROM (CASE WHEN v_n=3 THEN 'inconsistent' ELSE 'mixed' END)
      THEN RAISE EXCEPTION 'wrong mixed or unreviewed compatibility shape'; END IF;
    v_denied:=false;
    BEGIN
      PERFORM hub.admin_manage_training_academy_continuation_preparation(v_digest,'prepare',v_decision,true);
    EXCEPTION WHEN serialization_failure THEN v_denied:=true;
    END;
    IF NOT v_denied THEN RAISE EXCEPTION 'unexpected automatic repair'; END IF;
  END LOOP;
  UPDATE hub.training_delivery_release SET academy_lesson_start_enabled=false,
    academy_lesson_continuation_finish_enabled=false;
  v_denied:=false;
  BEGIN
    PERFORM hub.admin_manage_training_academy_continuation_preparation(v_digest,'prepare',
      '00000000-0000-0000-0000-000000000000',true);
  EXCEPTION WHEN invalid_parameter_value THEN v_denied:=true;
  END;
  IF NOT v_denied THEN RAISE EXCEPTION 'accepted zero decision'; END IF;
  v_denied:=false;
  BEGIN
    PERFORM hub.admin_manage_training_academy_continuation_preparation(v_digest,'prepare',v_decision,false);
  EXCEPTION WHEN invalid_parameter_value THEN v_denied:=true;
  END;
  IF NOT v_denied OR EXISTS(SELECT 1 FROM hub.training_academy_continuation_preparation_events)
    THEN RAISE EXCEPTION 'unreviewed or rejected attempt wrote evidence'; END IF;

  SELECT to_jsonb(r)-ARRAY['academy_lesson_start_enabled','academy_lesson_continuation_finish_enabled']
    INTO v_before FROM hub.training_delivery_release r WHERE singleton;
  v_result:=hub.admin_manage_training_academy_continuation_preparation(v_digest,'prepare',v_decision,true);
  IF v_result IS DISTINCT FROM '{"status":"prepared","lesson_start_enabled":true,"continuation_finish_enabled":true,"youth_cutoff_enabled":false}'::jsonb
  THEN RAISE EXCEPTION 'wrong prepared metadata'; END IF;
  SELECT to_jsonb(r)-ARRAY['academy_lesson_start_enabled','academy_lesson_continuation_finish_enabled']
    INTO v_after FROM hub.training_delivery_release r WHERE singleton;
  IF v_before IS DISTINCT FROM v_after OR NOT EXISTS(
    SELECT 1 FROM hub.training_academy_continuation_preparation_events
      WHERE singleton AND approval_reference=v_decision AND actor_id=v_admin AND actor_session_id=v_session
        AND base_approved_by=v_approver AND base_approved_at=v_now-interval '1 second'
        AND decided_at>=v_now AND decided_at<=clock_timestamp())
  THEN RAISE EXCEPTION 'wrong evidence or another release field changed'; END IF;
  v_denied:=false;
  BEGIN
    PERFORM hub.admin_manage_training_academy_continuation_preparation(v_digest,'prepare',gen_random_uuid(),true);
  EXCEPTION WHEN serialization_failure THEN v_denied:=true;
  END;
  IF NOT v_denied THEN RAISE EXCEPTION 'stale repeat accepted'; END IF;
  -- Test-only change: an audited preparation may never be presented as bound
  -- to a replacement global approval (even if both gates are still ON).
  UPDATE hub.training_delivery_release SET approved_at=v_now WHERE singleton;
  v_result:=hub.admin_manage_training_academy_continuation_preparation(v_digest,'inspect',NULL,NULL);
  IF v_result->>'status' IS DISTINCT FROM 'inconsistent'
    THEN RAISE EXCEPTION 'replaced base approval still presented as the prepared decision'; END IF;
  FOREACH v_case IN ARRAY ARRAY['UPDATE hub.training_academy_continuation_preparation_events SET decided_at=clock_timestamp()',
    'DELETE FROM hub.training_academy_continuation_preparation_events','TRUNCATE hub.training_academy_continuation_preparation_events']
  LOOP
    v_denied:=false;
    BEGIN
      EXECUTE v_case;
    EXCEPTION WHEN raise_exception OR insufficient_privilege OR integrity_constraint_violation THEN v_denied:=true;
    END;
    IF NOT v_denied THEN RAISE EXCEPTION 'preparation evidence is mutable'; END IF;
  END LOOP;
  RAISE NOTICE 'Academy continuation preparation: scope, existing release, CAS, and immutable evidence passed';
END $test$;
ROLLBACK;
