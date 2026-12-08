\set ON_ERROR_STOP on
\set ECHO none
-- Migration-owner acceptance on a fresh, disposable loopback database only.
BEGIN;
DO $test$
DECLARE
  v_actor uuid:=gen_random_uuid();v_reviewer uuid:=gen_random_uuid();v_publisher uuid:=gen_random_uuid();
  v_releaser uuid:=gen_random_uuid();v_foreign uuid:=gen_random_uuid();v_manager uuid:=gen_random_uuid();
  v_token CONSTANT text:=repeat('1',64);v_review_token CONSTANT text:=repeat('2',64);
  v_pub_token CONSTANT text:=repeat('3',64);v_release_token CONSTANT text:=repeat('4',64);
  v_foreign_token CONSTANT text:=repeat('5',64);v_manager_token CONSTANT text:=repeat('6',64);
  v_editorial uuid:=gen_random_uuid();v_adult_ref uuid:=gen_random_uuid();
  v_adult_new uuid:=gen_random_uuid();v_prep uuid:=gen_random_uuid();v_pair uuid:=gen_random_uuid();
  v_now timestamptz:=clock_timestamp();v_digest text;v_denied text;v_result jsonb;v_probe record;
  v_before jsonb;v_release_stamp timestamptz;v_check_actor uuid;
BEGIN
  IF current_user<>'lefteria_tests'
    OR inet_server_addr() IS DISTINCT FROM '127.0.0.1'::inet
    OR NOT (
      (current_database()='lefteria_rewrite_paired_cutoff_tests' AND inet_server_port()=54334)
      OR (current_database()='lefteria_rewrite_identity_tests' AND inet_server_port()=54329)
    )
    OR EXISTS(SELECT 1 FROM hub.training_delivery_release)
    OR EXISTS(SELECT 1 FROM hub.training_academy_continuation_preparation_events)
    OR EXISTS(SELECT 1 FROM hub.training_academy_youth_cutoff_decision)
    OR EXISTS(SELECT 1 FROM hub.training_academy_paired_cutoff_events)
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_revisions)
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_publication_events)
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release)
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release_events)
    THEN RAISE EXCEPTION 'expected a fresh disposable paired cutoff fixture'; END IF;

  IF EXISTS(SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
    WHERE p.oid='hub.admin_enable_training_academy_paired_cutoff(text,integer,integer,text,integer,uuid,uuid,boolean)'::regprocedure
      AND a.grantee<>p.proowner AND a.privilege_type='EXECUTE')
    OR EXISTS(SELECT 1 FROM pg_class c CROSS JOIN LATERAL aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a
    WHERE c.oid='hub.training_academy_paired_cutoff_events'::regclass AND a.grantee<>c.relowner)
    THEN RAISE EXCEPTION 'paired cutoff privileges are not owner only'; END IF;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
  VALUES(v_actor,v_actor::text,'CI paired actor','super_admin',true,'fixture_only'),
    (v_reviewer,v_reviewer::text,'CI editorial reviewer','super_admin',true,'fixture_only'),
    (v_publisher,v_publisher::text,'CI publisher','super_admin',true,'fixture_only'),
    (v_releaser,v_releaser::text,'CI release approver','super_admin',true,'fixture_only'),
    (v_foreign,v_foreign::text,'CI Club super administrator','super_admin',true,'fixture_only'),
    (v_manager,v_manager::text,'CI Academy manager','manager',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
  VALUES(v_actor,'lefteria_fc_academy'),(v_reviewer,'lefteria_fc_academy'),
    (v_publisher,'lefteria_fc_academy'),(v_releaser,'lefteria_fc_academy'),
    (v_foreign,'lefteria_fc'),(v_manager,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  SELECT gen_random_uuid(),x.token,x.actor,repeat('e',64),v_now,v_now+interval '1 hour' FROM (VALUES
    (v_token,v_actor),(v_review_token,v_reviewer),(v_pub_token,v_publisher),
    (v_release_token,v_releaser),(v_foreign_token,v_foreign),(v_manager_token,v_manager)
  ) AS x(token,actor);
  FOREACH v_denied IN ARRAY ARRAY[v_foreign_token,v_manager_token,repeat('0',64)] LOOP
    BEGIN
      PERFORM hub.admin_enable_training_academy_paired_cutoff(v_denied,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
      RAISE EXCEPTION 'forbidden authority reached input/state validation';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,repeat('a',64),1,v_adult_ref,v_pair,true);
    RAISE EXCEPTION 'missing row unexpectedly initialized';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  INSERT INTO hub.training_delivery_release(singleton,enabled,approved_by) VALUES(true,true,v_actor);
  PERFORM hub.admin_manage_training_academy_continuation_preparation(v_token,'prepare',v_prep,true);
  v_digest:=hub.admin_manage_training_academy_adult_editorial(
    v_review_token,'save_draft',0,false,NULL,'Fictional lesson','Fictional body','Fictional accessible text',NULL,NULL)->>'digest';
  PERFORM hub.admin_manage_training_academy_adult_editorial(
    v_review_token,'approve',1,NULL,v_digest,NULL,NULL,NULL,v_editorial,true);
  PERFORM hub.admin_manage_training_academy_adult_publication(v_pub_token,'publish',0,1,v_digest);
  BEGIN
    PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,1,v_adult_ref,v_pair,true);
    RAISE EXCEPTION 'private publication bypassed separate learner release';
  EXCEPTION WHEN serialization_failure THEN NULL; END;

  -- Normal writer path; no fixture-only adult release or preparation insertion.
  PERFORM hub.admin_manage_training_academy_adult_learner_release(
    v_release_token,'enable',0,1,1,v_digest,v_adult_ref,true);
  FOR v_probe IN SELECT * FROM (VALUES
    (2,1,v_digest,1,v_adult_ref,v_pair,true,'40001'),
    (1,2,v_digest,1,v_adult_ref,v_pair,true,'40001'),
    (1,1,repeat('b',64),1,v_adult_ref,v_pair,true,'40001'),
    (1,1,v_digest,2,v_adult_ref,v_pair,true,'40001'),
    (1,1,v_digest,1,gen_random_uuid(),v_pair,true,'40001'),
    (1,1,v_digest,1,v_adult_ref,v_editorial,true,'40001'),
    (1,1,v_digest,1,v_adult_ref,v_prep,true,'40001'),
    (1,1,v_digest,1,v_adult_ref,v_adult_ref,true,'22023'),
    (1,1,v_digest,1,v_adult_ref,'00000000-0000-0000-0000-000000000000'::uuid,true,'22023'),
    (1,1,v_digest,1,v_adult_ref,v_pair,false,'22023')
  ) AS x(pub,rev,digest,event,adult_ref,paired_ref,attested,state)
  LOOP
    BEGIN
      PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,v_probe.pub,v_probe.rev,v_probe.digest,
        v_probe.event,v_probe.adult_ref,v_probe.paired_ref,v_probe.attested);
      RAISE EXCEPTION 'mismatched or unreviewed paired cutoff accepted';
    EXCEPTION WHEN OTHERS THEN IF SQLSTATE<>v_probe.state THEN RAISE; END IF; END;
  END LOOP;

  -- Owner test simulation of an unmatched projection timestamp; the
  -- operator may not accept a projection without matching immutable evidence.
  SELECT approved_at INTO STRICT v_release_stamp FROM hub.training_academy_adult_learner_release WHERE singleton;
  UPDATE hub.training_academy_adult_learner_release SET approved_at=v_release_stamp+interval '1 microsecond';
  BEGIN
    PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,1,v_adult_ref,v_pair,true);
    RAISE EXCEPTION 'adult projection newer than its evidence accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_academy_adult_learner_release SET approved_at=v_release_stamp,approved_by=v_actor;
  BEGIN
    PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,1,v_adult_ref,v_pair,true);
    RAISE EXCEPTION 'adult projection actor did not need to match its evidence';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE hub.training_academy_adult_learner_release SET approved_by=v_releaser;
  FOREACH v_check_actor IN ARRAY ARRAY[v_reviewer,v_publisher,v_releaser] LOOP
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_check_actor AND organization_id='lefteria_fc_academy';
    BEGIN
      PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,1,v_adult_ref,v_pair,true);
      RAISE EXCEPTION 'revoked adult authority accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
      VALUES(v_check_actor,'lefteria_fc_academy');
  END LOOP;

  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_publication(v_pub_token,'withdraw',1,1,v_digest);
    BEGIN
      PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,1,v_adult_ref,v_pair,true);
      RAISE EXCEPTION 'withdrawn first edition allowed cutover';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    IF EXISTS(SELECT 1 FROM hub.training_academy_youth_cutoff_decision)
      THEN RAISE EXCEPTION 'withdrawal first unexpectedly wrote cutoff'; END IF;
    RAISE EXCEPTION 'rewind synthetic path' USING ERRCODE='Z9001';
  EXCEPTION WHEN SQLSTATE 'Z9001' THEN NULL; END;

  -- Disable/re-enable that same edition. An old immutable enable event does
  -- not allow a replay after the current adult-release sequence changes.
  PERFORM hub.admin_manage_training_academy_adult_learner_release(v_release_token,'disable',1,1,1,v_digest,NULL,NULL);
  BEGIN
    PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,1,v_adult_ref,v_pair,true);
    RAISE EXCEPTION 'disabled release allowed cutover';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM hub.admin_manage_training_academy_adult_learner_release(
    v_release_token,'enable',2,1,1,v_digest,v_adult_new,true);
  BEGIN
    PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,1,v_adult_ref,v_pair,true);
    RAISE EXCEPTION 'old exact enable event was accepted after replacement';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_academy_youth_cutoff_decision)
    OR EXISTS(SELECT 1 FROM hub.training_academy_paired_cutoff_events)
    OR EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
    THEN RAISE EXCEPTION 'rejected outcomes wrote cutover state'; END IF;

  SELECT to_jsonb(r) INTO v_before FROM hub.training_academy_adult_learner_release r WHERE singleton;
  v_result:=hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,3,v_adult_new,v_pair,true);
  IF v_result IS DISTINCT FROM '{"status":"enabled","recorded":true}'::jsonb
    OR NOT EXISTS(SELECT 1 FROM hub.training_academy_paired_cutoff_events p
      JOIN hub.training_academy_youth_cutoff_decision c ON c.singleton=p.singleton
      JOIN hub.training_academy_adult_learner_release_events a ON a.sequence=p.adult_release_sequence
      WHERE p.singleton AND c.decision_reference=v_pair AND c.actor_id=v_actor
        AND a.sequence=3 AND a.operation='enable' AND a.approval_reference=v_adult_new)
    OR (SELECT to_jsonb(r) FROM hub.training_academy_adult_learner_release r WHERE singleton) IS DISTINCT FROM v_before
    THEN RAISE EXCEPTION 'bad cutover metadata/evidence or adult projection changed'; END IF;
  BEGIN
    PERFORM hub.admin_enable_training_academy_paired_cutoff(v_token,1,1,v_digest,3,v_adult_new,gen_random_uuid(),true);
    RAISE EXCEPTION 'repeated cutover unexpectedly succeeded';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM hub.admin_manage_training_academy_adult_publication(v_pub_token,'withdraw',1,1,v_digest);
  PERFORM hub.admin_manage_training_academy_adult_learner_release(v_release_token,'disable',3,1,1,v_digest,NULL,NULL);
  IF NOT EXISTS(SELECT 1 FROM hub.training_delivery_release WHERE singleton AND academy_youth_cutoff_enabled)
    OR (SELECT count(*) FROM hub.training_academy_paired_cutoff_events)<>1
    THEN RAISE EXCEPTION 'withdrawal or disable reopened youth or changed paired evidence'; END IF;
  FOREACH v_denied IN ARRAY ARRAY['UPDATE hub.training_academy_paired_cutoff_events SET adult_release_sequence=4',
    'DELETE FROM hub.training_academy_paired_cutoff_events','TRUNCATE hub.training_academy_paired_cutoff_events']
  LOOP
    BEGIN
      EXECUTE v_denied;
      RAISE EXCEPTION 'paired evidence is mutable';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  RAISE NOTICE 'Exact paired cutover, stale/mismatched/revoked denials, withdrawal order and immutable evidence passed';
END $test$;
ROLLBACK;
