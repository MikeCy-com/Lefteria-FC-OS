\set ON_ERROR_STOP on
BEGIN;
DO $fixture$
DECLARE
  v_actor uuid:=gen_random_uuid();
  v_reviewer uuid:=gen_random_uuid();
  v_foreign uuid:=gen_random_uuid();
  v_manager uuid:=gen_random_uuid();
  v_actor_session uuid:=gen_random_uuid();
  v_reviewer_session uuid:=gen_random_uuid();
  v_actor_token CONSTANT text:=repeat('1',64);
  v_reviewer_token CONSTANT text:=repeat('2',64);
  v_foreign_token CONSTANT text:=repeat('3',64);
  v_manager_token CONSTANT text:=repeat('4',64);
  v_approval uuid:=gen_random_uuid();
  v_release_approval uuid:=gen_random_uuid();
  v_second_release_approval uuid:=gen_random_uuid();
  v_digest text;
  v_view jsonb;
  v_probe record;
  v_approved_at timestamptz;
  v_youth jsonb;
BEGIN
  IF current_user<>'lefteria_tests'
    OR inet_server_addr() IS DISTINCT FROM '127.0.0.1'::inet
    OR NOT (
      (current_database()='lefteria_rewrite_adult_release_tests' AND inet_server_port() IS NOT DISTINCT FROM 54338)
      OR (current_database()='lefteria_rewrite_identity_tests' AND inet_server_port() IS NOT DISTINCT FROM 54329)
    )
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_revisions)
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_publication_events)
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release)
    OR EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release_events)
    THEN RAISE EXCEPTION 'Dedicated empty loopback migration-owner fixture required'; END IF;
  SELECT to_jsonb(r) INTO v_youth FROM hub.training_delivery_release r WHERE singleton;

  -- Default disallows function/table access even for a generic DB role with hub USAGE.
  CREATE ROLE adult_release_fixture_runtime NOLOGIN;
  GRANT USAGE ON SCHEMA hub TO adult_release_fixture_runtime;
  IF has_function_privilege('adult_release_fixture_runtime',
    'hub.admin_manage_training_academy_adult_learner_release(text,text,integer,integer,integer,text,uuid,boolean)','EXECUTE')
    OR has_table_privilege('adult_release_fixture_runtime',
      'hub.training_academy_adult_learner_release_events','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_table_privilege('adult_release_fixture_runtime',
      'hub.training_academy_adult_learner_release','SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    THEN RAISE EXCEPTION 'Owner-only operator authority widened'; END IF;

  INSERT INTO identity.admin_accounts
    (id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
  VALUES(v_actor,v_actor::text,'Fictional release actor','super_admin',true,'fixture_only',false,false),
        (v_reviewer,v_reviewer::text,'Fictional editorial reviewer','super_admin',true,'fixture_only',false,false),
        (v_foreign,v_foreign::text,'Fictional Club actor','super_admin',true,'fixture_only',false,false),
        (v_manager,v_manager::text,'Fictional Academy manager','manager',true,'fixture_only',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_actor,'lefteria_fc_academy'),(v_reviewer,'lefteria_fc_academy'),
      (v_foreign,'lefteria_fc'),(v_manager,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(v_actor_session,v_actor_token,v_actor,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '10 minutes'),
      (v_reviewer_session,v_reviewer_token,v_reviewer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '10 minutes'),
      (gen_random_uuid(),v_foreign_token,v_foreign,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '10 minutes'),
      (gen_random_uuid(),v_manager_token,v_manager,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '10 minutes');
  v_view:=hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'inspect',NULL,NULL,NULL,NULL,NULL,NULL);
  IF v_view IS DISTINCT FROM '{"sequence":0,"publication":null,"release":null}'::jsonb
    THEN RAISE EXCEPTION 'Unexpected initial private metadata projection'; END IF;
  FOR v_probe IN SELECT x.token FROM (VALUES(v_foreign_token),(v_manager_token),(repeat('0',64))) x(token)
  LOOP
    BEGIN
      PERFORM hub.admin_manage_training_academy_adult_learner_release(v_probe.token,'inspect',NULL,NULL,NULL,NULL,NULL,NULL);
      RAISE EXCEPTION 'Unapproved actor received even private release metadata';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;

  v_digest:=hub.admin_manage_training_academy_adult_editorial(
    v_reviewer_token,'save_draft',0,false,NULL,'Fictional title','Fictional text','Fictional accessible text',NULL,NULL)->>'digest';
  PERFORM hub.admin_manage_training_academy_adult_editorial(
    v_reviewer_token,'approve',1,NULL,v_digest,NULL,NULL,NULL,v_approval,true);
  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'enable',0,1,1,v_digest,v_release_approval,true);
    RAISE EXCEPTION 'Approved draft bypassed publication';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM hub.admin_manage_training_academy_adult_publication(v_actor_token,'publish',0,1,v_digest);
  v_view:=hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'inspect',NULL,NULL,NULL,NULL,NULL,NULL);
  IF v_view->'release' IS DISTINCT FROM 'null'::jsonb OR v_view#>>'{publication,state}' IS DISTINCT FROM 'published'
    OR v_view->>'sequence' IS DISTINCT FROM '0'
    THEN RAISE EXCEPTION 'Private publication unexpectedly enabled learner release'; END IF;

  FOR v_probe IN SELECT * FROM (VALUES
    (0,1,1,v_digest,v_approval,true,'23505'),(0,1,1,v_digest,v_release_approval,false,'22023'),
    (0,1,1,v_digest,'00000000-0000-0000-0000-000000000000'::uuid,true,'22023'),
    (0,2,1,v_digest,v_release_approval,true,'40001'),(0,1,2,v_digest,v_release_approval,true,'40001'),
    (0,1,1,repeat('a',64),v_release_approval,true,'40001'),
    (1,1,1,v_digest,v_release_approval,true,'40001')
  ) AS x(seq,pub,rev,digest,ref,attested,state)
  LOOP
    BEGIN
      PERFORM hub.admin_manage_training_academy_adult_learner_release(
        v_actor_token,'enable',v_probe.seq,v_probe.pub,v_probe.rev,v_probe.digest,v_probe.ref,v_probe.attested);
      RAISE EXCEPTION 'Malformed, unsupported, or stale enable accepted';
    EXCEPTION WHEN OTHERS THEN IF SQLSTATE<>v_probe.state THEN RAISE; END IF; END;
  END LOOP;

  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_reviewer AND organization_id='lefteria_fc_academy';
  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'enable',0,1,1,v_digest,v_release_approval,true);
    RAISE EXCEPTION 'Revoked editorial reviewer did not close enable';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(v_reviewer,'lefteria_fc_academy');

  v_view:=hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'enable',0,1,1,v_digest,v_release_approval,true);
  IF v_view IS DISTINCT FROM jsonb_build_object('sequence',1,'publication',
    jsonb_build_object('state','published','sequence',1,'revision',1,'digest',v_digest),
    'release',jsonb_build_object('enabled',true,'sequence',1,'revision',1,'digest',v_digest))
    THEN RAISE EXCEPTION 'Exact release omitted metadata or leaked extra data'; END IF;
  SELECT approved_at INTO STRICT v_approved_at FROM hub.training_academy_adult_learner_release WHERE singleton;
  IF NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release_events e
      JOIN hub.training_academy_adult_publication_events p ON p.sequence=e.publication_sequence
      WHERE e.sequence=1 AND e.operation='enable' AND e.revision=p.revision AND e.digest=p.digest
        AND e.approval_reference=v_release_approval AND e.actor_id=v_actor AND e.actor_session_id=v_actor_session
        AND e.occurred_at=v_approved_at AND e.occurred_at>=p.occurred_at)
    THEN RAISE EXCEPTION 'The checked projection and immutable release decision did not match'; END IF;

  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'disable',1,2,1,v_digest,NULL,NULL);
    RAISE EXCEPTION 'Wrong pinned emergency target accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'disable',1,1,1,v_digest,NULL,NULL);
  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'enable',0,1,1,v_digest,v_release_approval,true);
    RAISE EXCEPTION 'Stale enable replay restored a disabled current edition';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'enable',2,1,1,v_digest,v_release_approval,true);
    RAISE EXCEPTION 'A recorded release approval was replayed as a new decision';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  v_view:=hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'enable',2,1,1,v_digest,v_second_release_approval,true);
  IF v_view->>'sequence' IS DISTINCT FROM '3' OR v_view#>'{release,enabled}' IS DISTINCT FROM 'true'::jsonb
    THEN RAISE EXCEPTION 'New decision did not restore the exact still-current publication'; END IF;

  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_reviewer AND organization_id='lefteria_fc_academy';
  PERFORM hub.admin_manage_training_academy_adult_publication(v_actor_token,'withdraw',1,1,v_digest);
  v_view:=hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'disable',3,1,1,v_digest,NULL,NULL);
  IF v_view->>'sequence' IS DISTINCT FROM '4' OR v_view#>>'{publication,state}' IS DISTINCT FROM 'withdrawn'
    OR v_view#>'{release,enabled}' IS DISTINCT FROM 'false'::jsonb
    OR NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release
      WHERE singleton AND NOT enabled AND approval_reference=v_second_release_approval AND approved_at>=v_approved_at)
    OR NOT EXISTS(SELECT 1 FROM hub.training_academy_adult_learner_release_events
      WHERE sequence=4 AND operation='disable' AND approval_reference IS NULL AND actor_session_id=v_actor_session)
    THEN RAISE EXCEPTION 'Withdrawal/revocation blocked emergency stop or erased evidence'; END IF;

  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'enable',0,1,1,v_digest,v_release_approval,true);
    RAISE EXCEPTION 'Stale enable replay restored a disabled edition';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE id=v_actor_session;
  BEGIN
    PERFORM hub.admin_manage_training_academy_adult_learner_release(v_actor_token,'inspect',NULL,NULL,NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'Revoked actor session read private release metadata';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  FOR v_probe IN SELECT x.statement FROM (VALUES(
    'UPDATE hub.training_academy_adult_learner_release_events SET occurred_at=clock_timestamp() WHERE sequence=1'),
    ('DELETE FROM hub.training_academy_adult_learner_release_events WHERE sequence=1'),
    ('TRUNCATE hub.training_academy_adult_learner_release_events,hub.training_academy_paired_cutoff_events')) x(statement)
  LOOP
    BEGIN
      -- Explicit FK closure prohibits the dependent table from masking the
      -- parent trigger. This subtransaction rolls back even its temporary DDL.
      IF v_probe.statement LIKE 'TRUNCATE %' THEN
        ALTER TABLE hub.training_academy_paired_cutoff_events DISABLE TRIGGER training_academy_paired_cutoff_event_no_truncate;
      END IF;
      EXECUTE v_probe.statement;
      RAISE EXCEPTION 'Owner mutated immutable learner-release history';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  IF (SELECT count(*) FROM hub.training_academy_adult_learner_release_events)<>4
    OR (SELECT to_jsonb(r) FROM hub.training_delivery_release r WHERE singleton) IS DISTINCT FROM v_youth
    THEN RAISE EXCEPTION 'Unexpected audit decision or youth gate modification'; END IF;
END $fixture$;
ROLLBACK;
\echo PASS Academy 18+ exact learner release authority, evidence, CAS and emergency disable
