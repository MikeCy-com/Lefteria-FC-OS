\set ON_ERROR_STOP on
\set ECHO none
-- Only synthetic, disposable migrated PostgreSQL. No real player, receipt,
-- external sender, AI worker or production Hostinger connection.
BEGIN;
-- Both history readers serialize timestamptz in UTC. Match their full JSON
-- representation without changing the timezone of the calling fixture.
CREATE FUNCTION pg_temp.expected_calendar_before(timestamptz) RETURNS jsonb
LANGUAGE sql SET timezone='UTC' AS $expected$
  SELECT jsonb_build_object('mode','not_before','not_before',$1)
$expected$;

-- This role exists only inside the rollback-only fixture. No password or login
-- connection is created. SET LOCAL ROLE exercises the real effective ACL.
CREATE ROLE ci_training_passing_verifier LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
-- Same operator grant boundary; fixture may run before runtime bootstrap.
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
\set passing_verifier_role ci_training_passing_verifier
\ir hub-passing-verifier-grant-boundary.sql
CREATE ROLE ci_training_cohort_scheduler LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
\set cohort_scheduler_role ci_training_cohort_scheduler
\ir hub-cohort-scheduler-grant-boundary.sql
DO $learning_position_test$
DECLARE
  super_id uuid:=gen_random_uuid();
  manager_id uuid:=gen_random_uuid();
  other_id uuid:=gen_random_uuid();
  learner uuid:=gen_random_uuid();
  defender_identity uuid:=gen_random_uuid();
  forward_player text:='ci_hub_forward_'||substr(md5(gen_random_uuid()::text),1,16);
  defender_player text:='ci_hub_defender_'||substr(md5(gen_random_uuid()::text),1,16);
  super_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  manager_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  other_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_quiz uuid:=gen_random_uuid();
  result jsonb;quiz jsonb;denied boolean;
  training_sid uuid:=gen_random_uuid();
  training_fan uuid:=gen_random_uuid();
  training_exp timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  training_city uuid:=gen_random_uuid();
  training_location uuid:=gen_random_uuid();
  training_scope uuid:=gen_random_uuid();
  training_group text:='ci-training-group-'||gen_random_uuid()::text;
  training_other_group text:='ci-training-other-'||gen_random_uuid()::text;
  training_enrollment jsonb;
  training_repeat jsonb;
  training_legacy_start timestamptz:=transaction_timestamp()-interval '10 days';
  training_legacy_due timestamptz:=transaction_timestamp()+interval '4 days';
  training_review_case uuid:=gen_random_uuid();
  training_snapshot jsonb;
  training_legacy_quiz uuid:=gen_random_uuid();
  training_completed_quiz uuid:=gen_random_uuid();
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
  VALUES(super_id,'ci-learning-super-'||substr(md5(super_id::text),1,8),
           'Synthetic learning Super Admin','super_admin',true,'fixture_only'),
        (manager_id,'ci-learning-manager-'||substr(md5(manager_id::text),1,8),
           'Synthetic learning manager','manager',true,'fixture_only'),
        (other_id,'ci-learning-other-'||substr(md5(other_id::text),1,8),
           'Synthetic other-owner Super Admin','super_admin',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
  VALUES(super_id,'lefteria_fc_academy'),(manager_id,'lefteria_fc_academy'),
        (other_id,'lefteria_fc');
  INSERT INTO identity.admin_sessions(
    id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
  VALUES(gen_random_uuid(),super_digest,super_id,repeat('a',64),
           clock_timestamp(),clock_timestamp()+interval '1 hour'),
        (gen_random_uuid(),manager_digest,manager_id,repeat('a',64),
           clock_timestamp(),clock_timestamp()+interval '1 hour'),
        (gen_random_uuid(),other_digest,other_id,repeat('a',64),
           clock_timestamp(),clock_timestamp()+interval '1 hour');

  -- Generic AI curriculum briefs, no learner data.
  DECLARE v_brief uuid:=gen_random_uuid();v_topic text;v_projection jsonb;
  BEGIN
    FOREACH v_topic IN ARRAY ARRAY['passing_decisions','passing_execution'] LOOP
      v_projection:=hub.request_admin_ai_education(super_digest,'lefteria_fc_academy',gen_random_uuid(),
        'player',9::smallint,10::smallint,v_topic,'el');
      IF v_projection->>'status' IS DISTINCT FROM 'pending' OR v_projection->>'topic' IS DISTINCT FROM v_topic
        OR v_projection->>'audience' IS DISTINCT FROM 'player'
        OR (SELECT count(*) FROM jsonb_object_keys(v_projection))<>8
        THEN RAISE EXCEPTION 'training_passing_brief_projection_wrong'; END IF;
    END LOOP;
    BEGIN
      PERFORM hub.request_admin_ai_education(other_digest,'lefteria_fc',v_brief,'player',9::smallint,10::smallint,'passing_decisions','el');
      RAISE EXCEPTION 'training_passing_brief_first_team_accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    BEGIN
      PERFORM hub.request_admin_ai_education(super_digest,'lefteria_fc_academy',v_brief,'parent',9::smallint,10::smallint,'passing_execution','el');
      RAISE EXCEPTION 'training_passing_brief_parent_accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    BEGIN
      PERFORM hub.request_admin_ai_education(other_digest,'lefteria_fc_academy',v_brief,'player',9::smallint,10::smallint,'passing_decisions','el');
      RAISE EXCEPTION 'training_passing_brief_foreign_editor_accepted';
    EXCEPTION WHEN SQLSTATE 'P0001' THEN
      -- The existing grant-lock routine reports this specific authorization
      -- denial before the brief writer reaches its own permission check.
      IF SQLERRM IS DISTINCT FROM 'admin_club_grant_lock_missing' THEN RAISE; END IF;
    END;
    RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic passing briefs';
  EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;

  INSERT INTO identity.mobile_identities(
    id,normalized_phone,role,display_name,is_active,platform,created_at)
  VALUES(learner,'35799500451','player','Synthetic verified winger',true,'mobile',clock_timestamp()),
        (defender_identity,'35799500452','player','Synthetic verified fullback',true,'mobile',clock_timestamp());
  INSERT INTO club.roster_import_state
    (id,digest,source_repository,source_commit,environment,
     teams_count,academy_groups_count,players_count,memberships_count,applied_at)
  VALUES('initial',repeat('a',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
         'development',0,0,2,0,clock_timestamp());
  INSERT INTO migration.staff_relationship_import_state
    (id,digest,roster_digest,source_commit,environment,staff_count,
     team_assignments_count,group_assignments_count,group_coaches_count,
     contacts_count,applied_at)
  VALUES('initial',repeat('b',64),repeat('a',64),repeat('a',40),
         'development',0,0,0,0,0,clock_timestamp());
  INSERT INTO migration.account_import_state
    (id,digest,roster_digest,staff_digest,source_commit,environment,
     exported_at,applied_at,counts_json,manifest_bytes)
  VALUES('initial',repeat('c',64),repeat('a',64),repeat('b',64),
         repeat('a',40),'development',clock_timestamp(),clock_timestamp(),
         '{}'::jsonb,decode('00','hex'));
  INSERT INTO club.players(
    id,organization_id,name,number,position,team_type,team_id,
    primary_academy_group_id,image_url,is_active,is_archived,
    is_transferred,has_explicit_picker_fields)
  VALUES(forward_player,'lefteria_fc_academy','Synthetic broad Forward',10,
         'Forward','Academy',NULL,NULL,NULL,true,false,false,true),
        (defender_player,'lefteria_fc_academy','Synthetic broad Defender',4,
         'Defender','Academy',NULL,NULL,NULL,true,false,false,true);
  INSERT INTO identity.canonical_contact_bindings(
    collection,source_id,kind,normalized_phone,player_id,import_digest)
  VALUES('players',forward_player,'player_own','35799500451',forward_player,repeat('c',64)),
        ('players',defender_player,'player_own','35799500452',defender_player,repeat('c',64));
  INSERT INTO identity.mobile_record_links(
    identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
  VALUES(learner,forward_player,'player_own','player','35799500451','players',true),
        (defender_identity,defender_player,'player_own','player','35799500452','players',true);

  -- Training Hub P1a: private candidate is exact Academy roster identity,
  -- not an enrollment or proof of a currently selected device session.
  IF NOT EXISTS (
    SELECT 1 FROM hub.resolve_training_learner_candidate(
      learner,'35799500451','player',clock_timestamp()+interval '1 hour','lefteria_fc_academy') c
    WHERE c.kind='academy_player' AND c.academy_player_id=forward_player AND c.fan_identity_id IS NULL
  ) THEN RAISE EXCEPTION 'training_candidate_wrong_academy_subject'; END IF;
  BEGIN
    PERFORM hub.resolve_training_learner_candidate(
      learner,'35799500452','player',clock_timestamp()+interval '1 hour','lefteria_fc_academy');
    RAISE EXCEPTION 'training_candidate_wrong_phone_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.resolve_training_learner_candidate(
      learner,'35799500451','player',clock_timestamp()+interval '1 hour','lefteria_fc');
    RAISE EXCEPTION 'training_candidate_first_team_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.resolve_training_learner_candidate(
      learner,'35799500451','player',clock_timestamp()-interval '1 second','lefteria_fc_academy');
    RAISE EXCEPTION 'training_candidate_expired_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.players SET is_active=false WHERE id=forward_player;
  BEGIN
    PERFORM hub.resolve_training_learner_candidate(
      learner,'35799500451','player',clock_timestamp()+interval '1 hour','lefteria_fc_academy');
    RAISE EXCEPTION 'training_candidate_inactive_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.players SET is_active=true WHERE id=forward_player;

  -- Verify storage constraints and enrollment uniqueness on synthetic rows.
  INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
    VALUES(learner,'lefteria_fc_academy','academy_player',forward_player);
  INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
    VALUES(learner,1,'U10','all');
  BEGIN
    INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
      VALUES(learner,1,'U10','all');
    RAISE EXCEPTION 'training_duplicate_enrollment_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id,fan_identity_id)
      VALUES(gen_random_uuid(),'lefteria_fc_academy','academy_player',defender_player,defender_identity);
    RAISE EXCEPTION 'training_mixed_subject_accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  BEGIN
    INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
      VALUES(gen_random_uuid(),'lefteria_fc_academy','academy_player',forward_player);
    RAISE EXCEPTION 'training_duplicate_academy_subject_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
      VALUES(gen_random_uuid(),'lefteria_fc','academy_player',defender_player);
    RAISE EXCEPTION 'training_wrong_owner_storage_accepted';
  EXCEPTION WHEN check_violation OR foreign_key_violation THEN NULL; END;
  -- Candidate checks must never create a second subject or an enrollment.
  IF (SELECT count(*) FROM hub.training_learners WHERE academy_player_id IN (forward_player,defender_player))<>1
    THEN RAISE EXCEPTION 'training_candidate_created_storage'; END IF;

  -- Training Hub session authority: explicit OTP-originated registry
  -- fixture, no real login, signed token, SMS or external provider.
  INSERT INTO identity.mobile_identities(
    id,normalized_phone,role,display_name,is_active,platform,created_at)
  VALUES(training_fan,'35799500451','fan','Synthetic same-phone Fan',true,'mobile',clock_timestamp());
  IF identity.register_training_mobile_session(training_sid,learner,'35799500451','player',training_exp)<>1
    THEN RAISE EXCEPTION 'training_session_initial_generation_wrong'; END IF;
  IF NOT EXISTS (
    SELECT 1 FROM hub.resolve_training_session_candidate(training_sid,1,learner,
      '35799500451','player',training_exp,'lefteria_fc_academy') c
    WHERE c.kind='academy_player' AND c.academy_player_id=forward_player
  ) THEN RAISE EXCEPTION 'training_session_candidate_missing'; END IF;
  BEGIN
    PERFORM identity.assert_training_mobile_session(gen_random_uuid(),1,learner,'35799500451','player',training_exp);
    RAISE EXCEPTION 'training_unknown_session_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.assert_training_mobile_session(training_sid,1,learner,'35799500451','player',
      training_exp+interval '1 second');
    RAISE EXCEPTION 'training_extended_token_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.rotate_training_mobile_session(training_sid,1,learner,'35799500451','player',
      training_exp,defender_identity,'player');
    RAISE EXCEPTION 'training_foreign_identity_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF identity.rotate_training_mobile_session(training_sid,1,learner,'35799500451','player',
    training_exp,training_fan,'fan')<>2 THEN RAISE EXCEPTION 'training_switch_generation_wrong'; END IF;
  PERFORM identity.assert_training_mobile_session(training_sid,2,training_fan,'35799500451','fan',training_exp);
  BEGIN
    PERFORM hub.resolve_training_session_candidate(training_sid,2,training_fan,'35799500451','fan',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_unpaid_fan_session_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.assert_training_mobile_session(training_sid,1,learner,'35799500451','player',training_exp);
    RAISE EXCEPTION 'training_stale_player_token_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF identity.rotate_training_mobile_session(training_sid,2,training_fan,'35799500451','fan',
    training_exp,learner,'player')<>3 THEN RAISE EXCEPTION 'training_switch_back_generation_wrong'; END IF;
  PERFORM identity.assert_training_mobile_session(training_sid,3,learner,'35799500451','player',training_exp);
  BEGIN
    PERFORM identity.assert_training_mobile_session(training_sid,1,learner,'35799500451','player',training_exp);
    RAISE EXCEPTION 'training_old_token_resurrected';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.revoke_training_mobile_session(training_sid,1,learner,'35799500451','player',training_exp);
    RAISE EXCEPTION 'training_stale_token_revoked_current_session';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM identity.assert_training_mobile_session(training_sid,3,learner,'35799500451','player',training_exp);
  -- All memberships must be canonical, assigned and active; public group
  -- visibility is unrelated to private eligibility.
  BEGIN
    PERFORM hub.resolve_training_academy_scopes(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_unassigned_player_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO club.football_cities(id,name,slug)
    VALUES(training_city,'Synthetic Training City','ci-'||training_city::text);
  INSERT INTO club.football_locations(id,city_id,name,slug)
    VALUES(training_location,training_city,'Synthetic Training Site','ci-'||training_location::text);
  INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id)
    VALUES(training_scope,'lefteria_fc_academy',training_city);
  INSERT INTO club.academy_groups(id,organization_id,name)
    VALUES(training_group,'lefteria_fc_academy','Synthetic Training Group'),
      (training_other_group,'lefteria_fc_academy','Synthetic Unassigned Group');
  INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
    VALUES('lefteria_fc_academy',training_group,training_city,training_location,training_scope);
  UPDATE club.players SET primary_academy_group_id=training_group WHERE id=forward_player;
  IF NOT EXISTS (
    SELECT 1 FROM hub.resolve_training_academy_scopes(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy') a
    WHERE a.player_id=forward_player AND a.group_id=training_group AND a.city_id=training_city
      AND a.location_id=training_location AND a.scope_id=training_scope
  ) THEN RAISE EXCEPTION 'training_scope_resolution_failed'; END IF;
  -- Reviewed season policy: never infer a birthday from the group label.
  BEGIN
    PERFORM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_unconfigured_age_policy_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled)
    VALUES(1,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-30,
      (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date+300,
      (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date,super_id,true);
  INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band)
    VALUES(1,9,'U10');
  INSERT INTO club.academy_player_private_profiles(player_id,organization_id,birth_date_override,updated_by)
    VALUES(forward_player,'lefteria_fc_academy',
      ((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date,super_id);
  BEGIN
    PERFORM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_partial_age_policy_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band)
    SELECT 1,y,CASE WHEN y=6 THEN 'U6' WHEN y<=8 THEN 'U8' WHEN y<=10 THEN 'U10'
      WHEN y<=12 THEN 'U12' WHEN y<=14 THEN 'U14' WHEN y<=16 THEN 'U16' ELSE 'U18' END
      FROM generate_series(6,18) y WHERE y<>9;
  IF NOT EXISTS (
    SELECT 1 FROM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy') a
    WHERE a.player_id=forward_player AND a.policy_version=1 AND a.age_band='U10' AND a.verified_position='all'
  ) THEN RAISE EXCEPTION 'training_corrected_birth_or_general_position_failed'; END IF;
  -- Remove only the synthetic rows used by the earlier constraint probes,
  -- then exercise the real explicit Start transaction.
  DELETE FROM hub.training_enrollments WHERE learner_id=learner;
  DELETE FROM hub.training_learners WHERE id=learner;
  INSERT INTO hub.learning_schedules(identity_id,organization_id,viewer_role,audience,started_at,next_due_at)
    VALUES(learner,'lefteria_fc_academy','player','player',training_legacy_start,training_legacy_due);
  INSERT INTO hub.player_quiz_tracks(identity_id,organization_id,started_at)
    VALUES(learner,'lefteria_fc_academy',training_legacy_start-interval '2 days');
  training_enrollment:=hub.inspect_training_academy_legacy(training_sid,3,learner,'35799500451','player',
    training_exp,'lefteria_fc_academy');
  IF (training_enrollment->>'review_required')::boolean IS DISTINCT FROM true
    OR (training_enrollment->>'lesson_next_due_at')::timestamptz IS DISTINCT FROM training_legacy_due
    OR (training_enrollment->>'quiz_started_at')::timestamptz IS DISTINCT FROM training_legacy_start-interval '2 days'
  THEN RAISE EXCEPTION 'training_legacy_independent_clocks_not_preserved'; END IF;
  training_enrollment:=hub.start_training_academy_enrollment(training_sid,3,learner,'35799500451','player',
    training_exp,'lefteria_fc_academy');
  IF training_enrollment->>'status' IS DISTINCT FROM 'legacy_review_required'
    OR EXISTS(SELECT 1 FROM hub.training_learners WHERE academy_player_id=forward_player)
    OR NOT EXISTS(SELECT 1 FROM hub.learning_schedules WHERE identity_id=learner
      AND started_at=training_legacy_start AND next_due_at=training_legacy_due)
    OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_tracks WHERE identity_id=learner
      AND started_at=training_legacy_start-interval '2 days')
  THEN RAISE EXCEPTION 'training_legacy_start_reset_or_created_enrollment'; END IF;
  -- Isolate the reconciled-learner fixture from the existing new-learner
  -- assertions. The intentional subtransaction rollback is synthetic only.
  BEGIN
    INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
      reviewed_by,reviewed_at,published_at,created_by)
      VALUES(training_completed_quiz,'lefteria_fc_academy',1,'positioning','all',
        'Synthetic completed Week One','published',super_id,clock_timestamp()-interval '12 days',
        clock_timestamp()-interval '11 days',super_id),
      (training_legacy_quiz,'lefteria_fc_academy',2,'positioning','all',
        'Synthetic legacy Week Two','published',super_id,clock_timestamp()-interval '2 days',
        clock_timestamp()-interval '1 day',super_id);
    INSERT INTO hub.player_quiz_attempts(identity_id,organization_id,quiz_id,score,total,submitted_at)
      VALUES(learner,'lefteria_fc_academy',training_completed_quiz,2,3,training_legacy_start);
    INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
      SELECT gen_random_uuid(),training_legacy_quiz,n,'Synthetic legacy question '||n,
        '["One","Two","Three","Four"]'::jsonb,0,'Synthetic private explanation'
      FROM generate_series(1,3) n;
    INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,super_id,true);
    -- Policy management uses a separate synthetic subtransaction so the
    -- original age policy and enrollment fixtures remain unchanged.
    DECLARE
      v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
      v_bands jsonb:='["U6","U8","U8","U10","U10","U12","U12","U14","U14","U16","U16","U18","U18"]'::jsonb;
      v_policy integer;v_prepared jsonb;v_approval uuid:=gen_random_uuid();v_fan_approval uuid:=gen_random_uuid();
    BEGIN
      BEGIN
        PERFORM hub.admin_manage_training_age_policy(manager_digest,'list',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_policy_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_manage_training_age_policy(other_digest,'list',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_policy_foreign_admin_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_manage_training_age_policy(super_digest,'prepare',NULL,0,v_today-30,v_today+100,
          v_today,v_bands,true,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_policy_stale_active_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      BEGIN
        PERFORM hub.admin_manage_training_age_policy(super_digest,'prepare',NULL,1,v_today-30,v_today+100,
          v_today,'["U6"]'::jsonb,true,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_policy_partial_mapping_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      v_prepared:=hub.admin_manage_training_age_policy(super_digest,'prepare',NULL,1,v_today-30,v_today+100,
        v_today,v_bands,true,NULL,NULL,NULL);
      v_policy:=(v_prepared->>'version')::integer;
      IF v_prepared->>'status' IS DISTINCT FROM 'prepared' OR v_policy<=1
        OR NOT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version=v_policy AND NOT enabled AND fan_enrollment_enabled)
        OR (SELECT count(*) FROM hub.training_age_policy_bands WHERE policy_version=v_policy)<>13
        OR NOT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version=1 AND enabled)
        THEN RAISE EXCEPTION 'training_policy_prepare_changed_authority'; END IF;
      BEGIN
        PERFORM hub.admin_manage_training_age_policy(super_digest,'activate',v_policy,1,NULL,NULL,NULL,NULL,NULL,
          v_approval,v_fan_approval,true);
        RAISE EXCEPTION 'training_policy_self_approval_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
        VALUES(other_id,'lefteria_fc_academy');
      IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(
        hub.admin_manage_training_age_policy(other_digest,'list',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->'policies') p
        WHERE (p->>'version')::integer=v_policy AND (p->>'can_approve')::boolean AND p->'bands'=v_bands)
        THEN RAISE EXCEPTION 'training_policy_review_projection_wrong'; END IF;
      BEGIN
        PERFORM hub.admin_manage_training_age_policy(other_digest,'activate',v_policy,1,NULL,NULL,NULL,NULL,NULL,
          v_approval,NULL,true);
        RAISE EXCEPTION 'training_policy_missing_fan_approval_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      v_prepared:=hub.admin_manage_training_age_policy(other_digest,'activate',v_policy,1,NULL,NULL,NULL,NULL,NULL,
        v_approval,v_fan_approval,true);
      IF v_prepared->>'status' IS DISTINCT FROM 'activated'
        OR NOT EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version=v_policy AND enabled AND reviewed_by=other_id)
        OR EXISTS(SELECT 1 FROM hub.training_age_policies WHERE version=1 AND enabled)
        OR NOT EXISTS(SELECT 1 FROM hub.training_age_policy_events WHERE policy_version=v_policy AND action='activated'
          AND approval_case=v_approval AND fan_approval_case=v_fan_approval)
        THEN RAISE EXCEPTION 'training_policy_activation_failed'; END IF;
      BEGIN
        DELETE FROM hub.training_age_policy_events WHERE policy_version=v_policy;
        RAISE EXCEPTION 'training_policy_history_mutation_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      v_prepared:=hub.admin_manage_training_age_policy(super_digest,'disable',v_policy,v_policy,NULL,NULL,NULL,NULL,NULL,
        NULL,NULL,true);
      IF v_prepared->>'status' IS DISTINCT FROM 'disabled'
        OR EXISTS(SELECT 1 FROM hub.training_age_policies WHERE enabled)
        THEN RAISE EXCEPTION 'training_policy_disable_failed'; END IF;
      BEGIN
        PERFORM hub.admin_manage_training_age_policy(other_digest,'activate',v_policy,0,NULL,NULL,NULL,NULL,NULL,
          gen_random_uuid(),gen_random_uuid(),true);
        RAISE EXCEPTION 'training_policy_retired_reactivation_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION 'synthetic policy transition rollback' USING ERRCODE='P7780';
    EXCEPTION WHEN SQLSTATE 'P7780' THEN NULL; END;

    -- Scenario review is independently versioned and defaults to no play.
    DECLARE
      v_scenario uuid:=gen_random_uuid();v_version uuid;v_result jsonb;v_hash text;
      v_coaching uuid:=gen_random_uuid();v_technical uuid:=gen_random_uuid();
      v_reason text:='Synthetic reviewed passing exercise';
      v_definition jsonb:='{"rule_version":1,"width":2400,"height":1600,"tick_limit":40,"move_speed":50,
        "pressure_speed":10,"ball_speed":400,"contact_radius":40,"initial_carrier":1,"actors":[
        {"id":1,"attacker":true,"start":{"x":300,"y":800}},
        {"id":2,"attacker":true,"start":{"x":1500,"y":800}},
        {"id":3,"attacker":true,"start":{"x":300,"y":1400}},
        {"id":4,"attacker":false,"start":{"x":900,"y":800}}]}'::jsonb;
      v_bad jsonb;
    BEGIN
      IF NOT hub.valid_training_passing_definition(v_definition) THEN RAISE EXCEPTION 'training_valid_scenario_rejected'; END IF;
      FOREACH v_bad IN ARRAY ARRAY[
        NULL::jsonb,'null'::jsonb,'[]'::jsonb,
        v_definition||'{"script":"not allowed"}'::jsonb,
        v_definition||'{"tick_limit":1201}'::jsonb,
        v_definition||'{"rule_version":2}'::jsonb,
        v_definition||'{"initial_carrier":4}'::jsonb,
        v_definition||'{"move_speed":50.5}'::jsonb,
        v_definition||'{"actors":null}'::jsonb,
        jsonb_set(v_definition,'{actors,3,id}','1'),
        jsonb_set(v_definition,'{actors,3,start}',v_definition->'actors'->0->'start'),
        jsonb_set(v_definition,'{actors,0,start,x}','0'),
        jsonb_set(v_definition,'{actors,3,attacker}','true')
      ] LOOP
        IF hub.valid_training_passing_definition(v_bad) IS DISTINCT FROM false
          THEN RAISE EXCEPTION 'training_invalid_scenario_accepted'; END IF;
      END LOOP;
      BEGIN
        PERFORM hub.admin_review_training_passing_scenario(manager_digest,'prepare',v_scenario,0,1,'U10','el','all',
          'Passing space','Find the free player',v_definition,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_scenario_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_review_training_passing_scenario(other_digest,'read',v_scenario,NULL,NULL,NULL,NULL,NULL,
          NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_scenario_foreign_admin_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      v_result:=hub.admin_review_training_passing_scenario(super_digest,'prepare',v_scenario,0,1,'U10','el','all',
        'Passing space','Find the free player',v_definition,NULL,NULL,NULL,NULL,NULL);
      v_version:=(v_result->>'version_id')::uuid;v_hash:=v_result->>'fingerprint';
      IF v_result->>'status' IS DISTINCT FROM 'prepared' OR v_hash !~ '^[0-9a-f]{64}$'
        OR hub.current_training_passing_scenario(v_scenario,1,'U10','el','all') IS NOT NULL
        THEN RAISE EXCEPTION 'training_draft_scenario_visible'; END IF;
      v_result:=hub.admin_review_training_passing_scenario(super_digest,'read',v_scenario,NULL,NULL,NULL,NULL,NULL,
        NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
      IF v_result->'definition' IS DISTINCT FROM v_definition OR v_result->>'fingerprint' IS DISTINCT FROM v_hash
        THEN RAISE EXCEPTION 'training_scenario_inspection_wrong'; END IF;
      BEGIN
        PERFORM hub.admin_review_training_passing_scenario(super_digest,'approve',v_scenario,1,NULL,NULL,NULL,NULL,
          NULL,NULL,NULL,repeat('0',64),v_coaching,v_technical,v_reason,true);
        RAISE EXCEPTION 'training_stale_scenario_approval_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      BEGIN
        PERFORM hub.admin_review_training_passing_scenario(super_digest,'approve',v_scenario,1,NULL,NULL,NULL,NULL,
          NULL,NULL,NULL,v_hash,v_coaching,v_coaching,v_reason,true);
        RAISE EXCEPTION 'training_scenario_same_review_case_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      PERFORM hub.admin_review_training_passing_scenario(super_digest,'approve',v_scenario,1,NULL,NULL,NULL,NULL,
        NULL,NULL,NULL,v_hash,v_coaching,v_technical,v_reason,true);
      IF hub.current_training_passing_scenario(v_scenario,1,'U10','el','all') IS DISTINCT FROM v_version
        OR hub.current_training_passing_scenario(v_scenario,1,'U8','el','all') IS NOT NULL
        OR hub.current_training_passing_scenario(v_scenario,1,'U10','en','all') IS NOT NULL
        OR hub.current_training_passing_scenario(v_scenario,1,'U10','el','striker') IS NOT NULL
        THEN RAISE EXCEPTION 'training_scenario_scope_wrong'; END IF;
      v_result:=hub.admin_review_training_passing_scenario(super_digest,'prepare',v_scenario,1,1,'U10','el','all',
        'Passing space','Find the free player',jsonb_set(v_definition,'{tick_limit}','50'),NULL,NULL,NULL,NULL,NULL);
      v_hash:=v_result->>'fingerprint';v_version:=(v_result->>'version_id')::uuid;
      IF hub.current_training_passing_scenario(v_scenario,1,'U10','el','all') IS NOT NULL
        THEN RAISE EXCEPTION 'training_old_scenario_fallback_accepted'; END IF;
      BEGIN
        PERFORM hub.admin_review_training_passing_scenario(super_digest,'approve',v_scenario,2,NULL,NULL,NULL,NULL,
          NULL,NULL,NULL,v_hash,v_technical,gen_random_uuid(),v_reason,true);
        RAISE EXCEPTION 'training_reused_scenario_review_case_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      PERFORM hub.admin_review_training_passing_scenario(super_digest,'approve',v_scenario,2,NULL,NULL,NULL,NULL,
        NULL,NULL,NULL,v_hash,gen_random_uuid(),gen_random_uuid(),v_reason,true);
      IF hub.current_training_passing_scenario(v_scenario,1,'U10','el','all') IS DISTINCT FROM v_version
        THEN RAISE EXCEPTION 'training_new_scenario_version_unavailable'; END IF;
      PERFORM hub.admin_review_training_passing_scenario(super_digest,'withdraw',v_scenario,2,NULL,NULL,NULL,NULL,
        NULL,NULL,NULL,v_hash,NULL,NULL,v_reason,true);
      IF hub.current_training_passing_scenario(v_scenario,1,'U10','el','all') IS NOT NULL
        OR (SELECT count(*) FROM hub.training_passing_scenario_versions WHERE scenario_id=v_scenario)<>2
        THEN RAISE EXCEPTION 'training_scenario_withdrawal_failed'; END IF;
      BEGIN
        DELETE FROM hub.training_passing_scenario_versions WHERE scenario_id=v_scenario;
        RAISE EXCEPTION 'training_scenario_history_deleted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7788',MESSAGE='rollback synthetic scenario history';
    EXCEPTION WHEN SQLSTATE 'P7788' THEN NULL; END;

    -- Exact revision/band approvals are separate from legacy publication.
    DECLARE
      v_content uuid:=gen_random_uuid();v_revision uuid:=gen_random_uuid();
      v_next uuid:=gen_random_uuid();v_result jsonb;
      v_unit_quiz uuid:=gen_random_uuid();v_unit uuid;v_hash text;v_clock jsonb;
      v_release timestamptz:='2026-03-26T14:00:00Z';
      v_objective text:='Synthetic reviewed passing objective';
      v_reason text:='Synthetic age suitability decision';
    BEGIN
      INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
        provenance,approved_by,approved_at,published_at)
        VALUES(v_content,'lefteria_fc_academy','article','published','CI band-reviewed lesson',true,
          9,10,'human',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
      INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
        VALUES(v_revision,v_content,1,'Synthetic football lesson','passed','passed');
      IF EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(1,'U10') e WHERE e.content_id=v_content)
        THEN RAISE EXCEPTION 'training_unclassified_lesson_visible'; END IF;
      BEGIN
        PERFORM hub.admin_manage_training_lesson_band(manager_digest,'read',v_content,1,'U10','el',
          NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_manager_lesson_review_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_manage_training_lesson_band(other_digest,'read',v_content,1,'U10','el',
          NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_foreign_lesson_review_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      v_result:=hub.admin_manage_training_lesson_band(super_digest,'read',v_content,1,'U10','el',
        NULL,NULL,NULL,NULL,NULL,NULL);
      IF v_result->>'status' IS DISTINCT FROM 'review' OR v_result->>'revision_id' IS DISTINCT FROM v_revision::text
        OR v_result->>'decision_version' IS DISTINCT FROM '0'
        OR v_result->>'current_approval' IS DISTINCT FROM 'false'
        THEN RAISE EXCEPTION 'training_lesson_read_projection_wrong'; END IF;
      BEGIN
        PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U8','el',
          v_revision,1,0,'passing',v_reason,true);
        RAISE EXCEPTION 'training_incompatible_age_approved';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U10','el',
          v_revision,1,0,'passing',v_reason,false);
        RAISE EXCEPTION 'training_unattested_lesson_approved';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      v_result:=hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U10','el',
        v_revision,1,0,'passing',v_reason,true);
      IF v_result->>'status' IS DISTINCT FROM 'approved'
        OR NOT EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(1,'U10') e
          WHERE e.content_id=v_content AND e.revision_id=v_revision AND e.locale='el' AND e.topic='passing')
        OR EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(1,'U8') e WHERE e.content_id=v_content)
        OR EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(1,'U10') e WHERE e.content_id=v_content AND e.locale='en')
        THEN RAISE EXCEPTION 'training_band_review_scope_wrong'; END IF;
      BEGIN
        PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U10','el',
          v_revision,1,0,'passing',v_reason,true);
        RAISE EXCEPTION 'training_stale_decision_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      v_result:=hub.admin_manage_training_lesson_band(super_digest,'withdraw',v_content,1,'U10','el',
        v_revision,1,1,'passing',v_reason,true);
      IF v_result->>'status' IS DISTINCT FROM 'withdrawn'
        OR EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(1,'U10') e WHERE e.content_id=v_content)
        THEN RAISE EXCEPTION 'training_withdrawn_lesson_visible'; END IF;
      PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U10','el',
        v_revision,1,2,'passing',v_reason,true);
      INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
        VALUES(v_next,v_content,2,'Synthetic new revision','passed','passed');
      UPDATE hub.content SET version=2 WHERE id=v_content;
      IF EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(1,'U10') e WHERE e.content_id=v_content)
        THEN RAISE EXCEPTION 'training_old_revision_approval_carried'; END IF;
      BEGIN
        PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U10','el',
          v_revision,1,3,'passing',v_reason,true);
        RAISE EXCEPTION 'training_stale_revision_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U10','el',
        v_next,2,3,'passing',v_reason,true);
      IF NOT EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(1,'U10') e WHERE e.content_id=v_content AND e.revision_id=v_next)
        THEN RAISE EXCEPTION 'training_reviewed_new_revision_missing'; END IF;
      BEGIN
        DELETE FROM hub.training_lesson_band_events WHERE content_id=v_content;
        RAISE EXCEPTION 'training_lesson_review_history_deleted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      -- The fixture uses an unused week rather than editing legacy quiz history.
      INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
        reviewed_by,reviewed_at,published_at,created_by)
        VALUES(v_unit_quiz,'lefteria_fc_academy',17,'passing','all','Synthetic unit assessment',
          'published',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',super_id);
      INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
        SELECT gen_random_uuid(),v_unit_quiz,n,'Synthetic passing question '||n,
          '["One","Two","Three","Four"]'::jsonb,0,'Synthetic explanation' FROM generate_series(1,3) n;
      v_hash:=hub.training_quiz_fingerprint(v_unit_quiz);
      IF v_hash !~ '^[0-9a-f]{64}$' THEN RAISE EXCEPTION 'training_quiz_hash_invalid'; END IF;
      v_result:=hub.admin_training_curriculum(super_digest,'list',1,'U10','el','all',17,
        NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
      IF v_result->>'status' IS DISTINCT FROM 'curriculum' OR v_result->>'version' IS DISTINCT FROM '0'
        OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_result->'lessons') e WHERE e->>'id'=v_content::text)
        OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_result->'quizzes') e WHERE e->>'id'=v_unit_quiz::text)
        OR v_result ? 'questions' OR v_result ? 'fingerprint'
        THEN RAISE EXCEPTION 'training_curriculum_picker_wrong'; END IF;
      BEGIN
        PERFORM hub.admin_training_curriculum(manager_digest,'list',1,'U10','el','all',17,
          NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_curriculum_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_curriculum(other_digest,'inspect',1,'U10','el','all',17,
          NULL,v_content,NULL,v_unit_quiz,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_curriculum_foreign_admin_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_curriculum(super_digest,'inspect',1,'U8','el','all',17,
          NULL,v_content,NULL,v_unit_quiz,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_curriculum_wrong_band_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      v_result:=hub.admin_training_curriculum(super_digest,'inspect',1,'U10','el','all',17,
        NULL,v_content,NULL,v_unit_quiz,NULL,NULL,NULL,NULL,NULL);
      IF v_result->>'status' IS DISTINCT FROM 'inspection'
        OR v_result->>'fingerprint' IS DISTINCT FROM v_hash
        OR v_result->>'revision_id' IS DISTINCT FROM v_next::text
        OR v_result->>'lesson_decision_version' IS DISTINCT FROM '4'
        OR jsonb_array_length(v_result->'questions')<>3
        OR v_result->'questions'->0->>'correct_index' IS DISTINCT FROM '0'
        THEN RAISE EXCEPTION 'training_curriculum_inspection_wrong'; END IF;

      BEGIN
        PERFORM hub.admin_review_training_unit(manager_digest,'approve',1,'U10','el','all',17,0,
          v_content,4,v_unit_quiz,v_hash,v_objective,10,v_reason,true);
        RAISE EXCEPTION 'training_unit_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_review_training_unit(super_digest,'approve',1,'U10','el','all',17,0,
          v_content,4,v_unit_quiz,repeat('0',64),v_objective,10,v_reason,true);
        RAISE EXCEPTION 'training_unit_stale_quiz_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      BEGIN
        PERFORM hub.admin_review_training_unit(super_digest,'approve',1,'U10','el','striker',17,0,
          v_content,4,v_unit_quiz,v_hash,v_objective,10,v_reason,true);
        RAISE EXCEPTION 'training_unit_incompatible_position_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_review_training_unit(super_digest,'approve',1,'U10','el','all',17,0,
          v_content,3,v_unit_quiz,v_hash,v_objective,10,v_reason,true);
        RAISE EXCEPTION 'training_unit_stale_lesson_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      v_result:=hub.admin_training_curriculum(super_digest,'approve',1,'U10','el','all',17,0,
        v_content,4,v_unit_quiz,v_hash,v_objective,10,v_reason,true);
      v_unit:=(v_result->>'unit_version_id')::uuid;
      IF v_result->>'status' IS DISTINCT FROM 'approved'
        OR hub.current_training_unit_version(1,'U10','el','all',17) IS DISTINCT FROM v_unit
        OR hub.current_training_unit_version(1,'U8','el','all',17) IS NOT NULL
        OR hub.current_training_unit_version(1,'U10','en','all',17) IS NOT NULL
        OR hub.current_training_unit_version(1,'U10','el','striker',17) IS NOT NULL
        OR hub.current_training_unit_version(1,'U10','el','all',16) IS NOT NULL
      THEN RAISE EXCEPTION 'training_unit_scope_wrong'; END IF;
      UPDATE hub.player_quiz_questions SET correct_index=1 WHERE quiz_id=v_unit_quiz AND sequence=1;
      IF hub.current_training_unit_version(1,'U10','el','all',17) IS NOT NULL
        THEN RAISE EXCEPTION 'training_unit_changed_key_remained_eligible'; END IF;
      v_hash:=hub.training_quiz_fingerprint(v_unit_quiz);
      PERFORM hub.admin_review_training_unit(super_digest,'approve',1,'U10','el','all',17,1,
        v_content,4,v_unit_quiz,v_hash,v_objective,10,v_reason,true);
      PERFORM hub.admin_review_training_unit(super_digest,'withdraw',1,'U10','el','all',17,2,
        NULL,NULL,NULL,NULL,NULL,NULL,v_reason,true);
      IF hub.current_training_unit_version(1,'U10','el','all',17) IS NOT NULL
        OR (SELECT count(*) FROM hub.training_unit_versions WHERE quiz_id=v_unit_quiz)<>3
        THEN RAISE EXCEPTION 'training_unit_withdrawal_or_history_wrong'; END IF;
      BEGIN
        DELETE FROM hub.training_unit_versions WHERE quiz_id=v_unit_quiz;
        RAISE EXCEPTION 'training_unit_history_deleted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      -- Exact 96/168 elapsed hours cross the Cyprus DST change without
      -- shifting the personal quiz/next-unit unlock by an hour.
      v_clock:=hub.training_unit_clock(v_release,v_release,NULL,v_release+interval '95 hours 59 minutes');
      IF v_clock->>'quiz_ready' IS DISTINCT FROM 'false' THEN RAISE EXCEPTION 'training_quiz_early'; END IF;
      v_clock:=hub.training_unit_clock(v_release,NULL,NULL,v_release+interval '168 hours');
      IF v_clock->>'quiz_ready' IS DISTINCT FROM 'false' OR v_clock->>'next_ready' IS DISTINCT FROM 'false'
        THEN RAISE EXCEPTION 'training_clock_missing_prerequisite'; END IF;
      v_clock:=hub.training_unit_clock(v_release,v_release,NULL,v_release+interval '96 hours');
      IF v_clock->>'quiz_ready' IS DISTINCT FROM 'true'
        OR (v_clock->>'quiz_at')::timestamptz IS DISTINCT FROM v_release+interval '96 hours'
        OR v_clock->>'next_ready' IS DISTINCT FROM 'false' THEN RAISE EXCEPTION 'training_d4_wrong'; END IF;
      v_clock:=hub.training_unit_clock(v_release,v_release,v_release+interval '96 hours',v_release+interval '167 hours 59 minutes');
      IF v_clock->>'next_ready' IS DISTINCT FROM 'false' THEN RAISE EXCEPTION 'training_next_early'; END IF;
      v_clock:=hub.training_unit_clock(v_release,v_release,v_release+interval '96 hours',v_release+interval '168 hours');
      IF v_clock->>'next_ready' IS DISTINCT FROM 'true' OR v_clock->>'quiz_ready' IS DISTINCT FROM 'false'
        THEN RAISE EXCEPTION 'training_d7_wrong'; END IF;
      BEGIN
        PERFORM hub.training_unit_clock(v_release,v_release,v_release+interval '95 hours',v_release+interval '168 hours');
        RAISE EXCEPTION 'training_early_assessment_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      -- Keep the approved fixture through the reconciliation checks below.
      -- The enclosing synthetic subtransaction rolls it back.
    END;
    -- A second isolated legacy history is mature enough to transfer, but
    -- already unlocked quiz 2 must still run in the old grader.
    DECLARE
      v_learner uuid;v_unit uuid;v_assignment uuid;v_body jsonb;v_again jsonb;
      v_cutover_content uuid:=gen_random_uuid();v_cutover_revision uuid:=gen_random_uuid();
      v_cutover_quiz uuid:=gen_random_uuid();v_answers jsonb;v_fingerprint text;
      v_old_quiz_start timestamptz:=clock_timestamp()-interval '30 days';
      v_old_lesson_due timestamptz:=clock_timestamp()-interval '1 day';
      v_reason text:='Synthetic legacy transfer authorization';
    BEGIN
      UPDATE hub.learning_schedules SET next_due_at=v_old_lesson_due
        WHERE identity_id=learner AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player';
      UPDATE hub.player_quiz_tracks SET started_at=v_old_quiz_start
        WHERE identity_id=learner AND organization_id='lefteria_fc_academy';
      v_fingerprint:=hub.training_legacy_snapshot(learner,'player')->>'fingerprint';
      PERFORM hub.admin_review_training_legacy(super_digest,learner,'player',forward_player,v_fingerprint,gen_random_uuid(),true);
      v_body:=hub.start_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
      v_learner:=(v_body->>'learner_id')::uuid;
      IF v_body->>'status' IS DISTINCT FROM 'enrolled' OR v_learner IS NULL
        OR NOT EXISTS(SELECT 1 FROM hub.training_legacy_links h
          WHERE h.learner_id=v_learner AND h.legacy_quiz_id=training_legacy_quiz)
        THEN RAISE EXCEPTION 'academy_cutover_link_not_pinned_to_existing_quiz'; END IF;
      BEGIN
        PERFORM hub.process_due_mobile_lesson_schedules(50);
        IF NOT EXISTS(SELECT 1 FROM hub.learning_schedules WHERE identity_id=learner
          AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player'
          AND enabled AND next_due_at>v_old_lesson_due)
          THEN RAISE EXCEPTION 'academy_cutover_default_off_suppressed_legacy_delivery'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7785',MESSAGE='rollback default-off legacy worker fixture';
      EXCEPTION WHEN SQLSTATE 'P7785' THEN NULL; END;
      INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,super_id,true);
      PERFORM hub.process_due_mobile_lesson_schedules(50);
      IF NOT EXISTS(SELECT 1 FROM hub.learning_schedules WHERE identity_id=learner
        AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player'
        AND enabled AND next_due_at=v_old_lesson_due AND cycle=0)
        OR EXISTS(SELECT 1 FROM hub.learning_delivery_inbox WHERE identity_id=learner
          AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player')
        THEN RAISE EXCEPTION 'academy_cutover_worker_advanced_reserved_legacy_clock'; END IF;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'legacy_transition_required'
        THEN RAISE EXCEPTION 'academy_cutover_superseded_grandfathered_quiz'; END IF;
      SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',0) ORDER BY sequence)
        INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=training_legacy_quiz;
      PERFORM hub.submit_mobile_player_weekly_quiz(learner,'35799500451','player',training_exp,
        'lefteria_fc_academy',training_legacy_quiz,v_answers);
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'legacy_transition_required'
        THEN RAISE EXCEPTION 'academy_cutover_accepted_stale_legacy_review'; END IF;
      v_fingerprint:=hub.training_legacy_snapshot(learner,'player')->>'fingerprint';
      PERFORM hub.admin_review_training_legacy(super_digest,learner,'player',forward_player,v_fingerprint,gen_random_uuid(),true);
      IF NOT EXISTS(SELECT 1 FROM hub.training_academy_legacy_start(v_learner,learner) c
        WHERE c.next_unit=3 AND c.source_fingerprint=v_fingerprint)
        OR EXISTS(SELECT 1 FROM hub.training_academy_legacy_start(v_learner,gen_random_uuid()))
        THEN RAISE EXCEPTION 'academy_cutover_wrong_learner_or_week'; END IF;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'no_approved_unit'
        OR EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE learner_id=v_learner)
        THEN RAISE EXCEPTION 'academy_cutover_skipped_missing_unit'; END IF;
      INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
        provenance,approved_by,approved_at,published_at)
        VALUES(v_cutover_content,'lefteria_fc_academy','article','published','Synthetic transfer lesson',
          true,9,10,'human',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
      INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
        VALUES(v_cutover_revision,v_cutover_content,1,'Synthetic transfer lesson body','passed','passed');
      PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_cutover_content,1,'U10','el',
        v_cutover_revision,1,0,'positioning',v_reason,true);
      INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
        reviewed_by,reviewed_at,published_at,created_by)
        VALUES(v_cutover_quiz,'lefteria_fc_academy',3,'positioning','all','Synthetic transfer assessment',
          'published',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',super_id);
      INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
        SELECT gen_random_uuid(),v_cutover_quiz,n,'Synthetic transfer question '||n,
          '["One","Two","Three","Four"]'::jsonb,0,'Synthetic explanation' FROM generate_series(1,3) n;
      v_body:=hub.admin_review_training_unit(super_digest,'approve',1,'U10','el','all',3,0,v_cutover_content,1,
        v_cutover_quiz,hub.training_quiz_fingerprint(v_cutover_quiz),'Synthetic positioning objective',10,v_reason,true);
      v_unit:=(v_body->>'unit_version_id')::uuid;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'read',NULL,NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'not_released'
        OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
        THEN RAISE EXCEPTION 'academy_cutover_read_created_assignment'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,0,'paused',NULL,
          'Synthetic first native cutover hold',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
          OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
          OR EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE learner_id=v_learner)
          OR NOT EXISTS(SELECT 1 FROM hub.learning_schedules WHERE identity_id=learner
            AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player'
            AND enabled AND started_at=training_legacy_start AND next_due_at=v_old_lesson_due)
          OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_tracks WHERE identity_id=learner AND started_at=v_old_quiz_start)
          THEN RAISE EXCEPTION 'school_group_calendar_cutover_not_atomic'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback group calendar cutover hold';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback group calendar cutover hold' THEN RAISE; END IF;
      END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,0,'paused',NULL,
          'Synthetic personal first native cutover hold',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
          OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
          OR EXISTS(SELECT 1 FROM hub.training_lesson_ready_notices n JOIN hub.training_learner_units a ON a.id=n.assignment_id
            WHERE a.learner_id=v_learner)
          OR EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE learner_id=v_learner)
          OR NOT EXISTS(SELECT 1 FROM hub.learning_schedules WHERE identity_id=learner
            AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player'
            AND enabled AND started_at=training_legacy_start AND next_due_at=v_old_lesson_due)
          OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_tracks WHERE identity_id=learner AND started_at=v_old_quiz_start)
          THEN RAISE EXCEPTION 'school_player_calendar_cutover_not_atomic'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback personal calendar cutover hold';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback personal calendar cutover hold' THEN RAISE; END IF;
      END;
      v_body:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL);
      v_assignment:=(v_body->>'assignment_id')::uuid;
      v_again:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL);
      IF v_body->>'status' IS DISTINCT FROM 'released' OR v_body->>'unit_number' IS DISTINCT FROM '3'
        OR v_body->>'unit_version_id' IS DISTINCT FROM v_unit::text
        OR v_again->>'assignment_id' IS DISTINCT FROM v_assignment::text
        OR v_again->>'released_at' IS DISTINCT FROM v_body->>'released_at'
        OR (v_body->'clock'->>'quiz_ready')::boolean IS DISTINCT FROM false
        OR NOT EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers c
          WHERE c.learner_id=v_learner AND c.assignment_id=v_assignment AND c.source_fingerprint=v_fingerprint)
        OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_attempts
          WHERE identity_id=learner AND organization_id='lefteria_fc_academy' AND quiz_id=training_completed_quiz
            AND score=2 AND total=3 AND submitted_at=training_legacy_start)
        OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_attempts
          WHERE identity_id=learner AND organization_id='lefteria_fc_academy' AND quiz_id=training_legacy_quiz
            AND score=3 AND total=3)
        OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_tracks WHERE identity_id=learner AND started_at=v_old_quiz_start)
        OR NOT EXISTS(SELECT 1 FROM hub.learning_schedules
          WHERE identity_id=learner AND started_at=training_legacy_start AND next_due_at=v_old_lesson_due AND NOT enabled)
        THEN RAISE EXCEPTION 'academy_cutover_reset_legacy_or_duplicate_current_assignment'; END IF;
      IF hub.read_mobile_player_weekly_quiz(learner,'35799500451','player',training_exp,
        'lefteria_fc_academy')->'quiz' IS DISTINCT FROM 'null'::jsonb
        THEN RAISE EXCEPTION 'academy_cutover_left_legacy_week_visible'; END IF;
      SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',0) ORDER BY sequence)
        INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=v_cutover_quiz;
      BEGIN
        PERFORM hub.submit_mobile_player_weekly_quiz(learner,'35799500451','player',training_exp,
          'lefteria_fc_academy',v_cutover_quiz,v_answers);
        RAISE EXCEPTION 'academy_cutover_allowed_duplicate_legacy_grade';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      BEGIN
        PERFORM hub.start_mobile_player_quiz_track(learner,'35799500451','player',training_exp,'lefteria_fc_academy');
        RAISE EXCEPTION 'academy_cutover_allowed_old_quiz_start';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.start_mobile_lesson_schedule(learner,'35799500451','player',training_exp,'lefteria_fc_academy');
        RAISE EXCEPTION 'academy_cutover_allowed_old_lesson_schedule_restart';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        DELETE FROM hub.training_academy_legacy_cutovers WHERE learner_id=v_learner;
        RAISE EXCEPTION 'academy_cutover_evidence_deleted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      UPDATE hub.training_delivery_release SET enabled=false WHERE singleton;
      PERFORM hub.process_due_mobile_lesson_schedules(50);
      IF NOT EXISTS(SELECT 1 FROM hub.learning_schedules WHERE identity_id=learner
        AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player'
        AND NOT enabled AND next_due_at=v_old_lesson_due)
        THEN RAISE EXCEPTION 'academy_cutover_default_off_restarted_completed_transfer'; END IF;
      RAISE EXCEPTION USING ERRCODE='P7784',MESSAGE='rollback synthetic Academy cutover';
    EXCEPTION WHEN SQLSTATE 'P7784' THEN NULL; END;

    training_repeat:=hub.admin_select_training_learner(super_digest,'player','roster',forward_player);
    IF training_repeat->>'status' IS DISTINCT FROM 'selected'
      OR training_repeat->>'identity_id' IS DISTINCT FROM learner::text
      OR training_repeat->>'academy_player_id' IS DISTINCT FROM forward_player
      OR training_repeat->>'display_name' IS DISTINCT FROM 'Synthetic broad Forward'
      OR training_repeat->>'current_policy_version' IS DISTINCT FROM '1'
      OR training_repeat ? 'normalized_phone' OR training_repeat ? 'birth_date'
    THEN RAISE EXCEPTION 'training_roster_selection_wrong_subject'; END IF;
    IF hub.admin_select_training_learner(super_digest,'player','phone','35799500451')->>'identity_id'
      IS DISTINCT FROM learner::text
      OR hub.admin_select_training_learner(super_digest,'player','roster','unknown-fixture-player')->>'status'
        IS DISTINCT FROM 'not_found'
    THEN RAISE EXCEPTION 'training_exact_selection_failed'; END IF;
    BEGIN
      PERFORM hub.admin_select_training_learner(manager_digest,'player','roster',forward_player);
      RAISE EXCEPTION 'training_manager_selection_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    training_snapshot:=hub.admin_training_review(super_digest,'legacy_read',learner,'player',NULL,
      NULL,NULL,NULL,NULL,NULL,NULL);
    IF training_snapshot->>'status' IS DISTINCT FROM 'snapshot'
      OR training_snapshot->>'academy_player_id' IS DISTINCT FROM forward_player
      OR training_snapshot->>'source_identity_id' IS DISTINCT FROM learner::text
      OR (training_snapshot->>'has_history')::boolean IS DISTINCT FROM true
      OR (training_snapshot->>'quiz_started_at')::timestamptz IS DISTINCT FROM training_legacy_start-interval '2 days'
      OR (training_snapshot->>'quiz_next_due_at')::timestamptz IS DISTINCT FROM training_legacy_start-interval '2 days'+interval '168 hours'
      OR (training_snapshot->>'attempt_count')::integer IS DISTINCT FROM 1
    THEN RAISE EXCEPTION 'training_legacy_snapshot_clocks_wrong'; END IF;
    BEGIN
      PERFORM hub.admin_review_training_legacy(manager_digest,learner,'player',forward_player,
        training_snapshot->>'fingerprint',training_review_case,true);
      RAISE EXCEPTION 'training_legacy_manager_review_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM hub.admin_review_training_legacy(super_digest,learner,'player',defender_player,
        training_snapshot->>'fingerprint',training_review_case,true);
      RAISE EXCEPTION 'training_legacy_wrong_player_review_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM hub.admin_review_training_legacy(super_digest,learner,'player',forward_player,
        training_snapshot->>'fingerprint',training_review_case,false);
      RAISE EXCEPTION 'training_legacy_unattested_review_accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    PERFORM hub.admin_training_review(super_digest,'legacy_verify',learner,'player',NULL,NULL,NULL,
      training_review_case,forward_player,training_snapshot->>'fingerprint',true);
    -- A changed legacy schedule invalidates the exact reviewed snapshot.
    UPDATE hub.learning_schedules SET next_due_at=training_legacy_due+interval '1 day'
      WHERE identity_id=learner AND organization_id='lefteria_fc_academy' AND viewer_role='player' AND audience='player';
    training_repeat:=hub.start_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
    IF training_repeat->>'status' IS DISTINCT FROM 'legacy_review_required'
      OR EXISTS(SELECT 1 FROM hub.training_learners WHERE academy_player_id=forward_player)
    THEN RAISE EXCEPTION 'training_legacy_stale_review_enrolled'; END IF;
    -- Review the changed current evidence, without rewriting the previous review.
    training_snapshot:=hub.training_legacy_snapshot(learner,'player');
    PERFORM hub.admin_review_training_legacy(super_digest,learner,'player',forward_player,
      training_snapshot->>'fingerprint',gen_random_uuid(),true);
    training_repeat:=hub.start_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
    IF training_repeat->>'status' IS DISTINCT FROM 'enrolled'
      OR (training_repeat->>'created')::boolean IS DISTINCT FROM true
      OR NOT EXISTS(SELECT 1 FROM hub.training_legacy_links l
        WHERE l.learner_id=(training_repeat->>'learner_id')::uuid AND l.source_identity_id=learner
          AND l.lesson_started_at=training_legacy_start AND l.lesson_next_due_at=training_legacy_due+interval '1 day'
          AND l.quiz_started_at=training_legacy_start-interval '2 days'
          AND l.next_unit_not_before=training_legacy_due+interval '1 day'
          AND l.legacy_quiz_id=training_legacy_quiz)
      OR (SELECT count(*) FROM hub.training_legacy_reviews WHERE source_identity_id=learner)<>2
    THEN RAISE EXCEPTION 'training_legacy_reconciliation_failed'; END IF;
    IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(
      hub.read_training_workspace(training_sid,3,learner,'35799500451','player',training_exp)->'classrooms') room
      WHERE room->>'topic'='passing' AND room->>'locale'='el' AND (room->>'reviewed_lessons')::integer>=1)
      THEN RAISE EXCEPTION 'training_workspace_missing_reviewed_classroom'; END IF;
    IF (hub.read_mobile_player_weekly_quiz(learner,'35799500451','player',
      training_exp,'lefteria_fc_academy')->'quiz'->>'id')::uuid IS DISTINCT FROM training_legacy_quiz
      OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_tracks WHERE identity_id=learner
        AND started_at=training_legacy_start-interval '2 days')
      OR NOT EXISTS(SELECT 1 FROM hub.player_quiz_attempts WHERE identity_id=learner
        AND organization_id='lefteria_fc_academy' AND quiz_id=training_completed_quiz
        AND score=2 AND total=3 AND submitted_at=training_legacy_start)
    THEN RAISE EXCEPTION 'training_legacy_available_quiz_or_original_grade_lost'; END IF;
    IF hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL)->>'status' IS DISTINCT FROM 'legacy_transition_required'
      THEN RAISE EXCEPTION 'training_parallel_legacy_clock_allowed'; END IF;
    training_enrollment:=hub.start_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
    IF (training_enrollment->>'created')::boolean IS DISTINCT FROM false
      OR training_enrollment->>'learner_id' IS DISTINCT FROM training_repeat->>'learner_id'
      OR training_enrollment->>'started_at' IS DISTINCT FROM training_repeat->>'started_at'
    THEN RAISE EXCEPTION 'training_legacy_repeat_start_reset'; END IF;
    BEGIN
      DELETE FROM hub.training_legacy_links WHERE learner_id=(training_repeat->>'learner_id')::uuid;
      RAISE EXCEPTION 'training_legacy_link_deleted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback synthetic reconciled fixture';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
  -- Fixture-only cleanup to test a genuinely new learner.
  DELETE FROM hub.learning_schedules WHERE identity_id=learner AND organization_id='lefteria_fc_academy';
  DELETE FROM hub.player_quiz_tracks WHERE identity_id=learner AND organization_id='lefteria_fc_academy';
  training_repeat:=hub.read_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
  IF training_repeat->>'status' IS DISTINCT FROM 'not_started'
    OR EXISTS(SELECT 1 FROM hub.training_learners WHERE academy_player_id=forward_player)
  THEN RAISE EXCEPTION 'training_status_read_created_learner'; END IF;
  training_enrollment:=hub.start_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
  IF training_enrollment->>'status' IS DISTINCT FROM 'enrolled'
    OR (training_enrollment->>'created')::boolean IS DISTINCT FROM true
    OR training_enrollment->>'age_band' IS DISTINCT FROM 'U10'
    OR training_enrollment->>'verified_position' IS DISTINCT FROM 'all'
  THEN RAISE EXCEPTION 'training_explicit_start_failed'; END IF;
  training_repeat:=hub.read_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
  IF training_repeat->>'status' IS DISTINCT FROM 'enrolled'
    OR (training_repeat->>'created')::boolean IS DISTINCT FROM false
    OR training_repeat->>'learner_id' IS DISTINCT FROM training_enrollment->>'learner_id'
  THEN RAISE EXCEPTION 'training_status_read_wrong_learner'; END IF;
  training_repeat:=hub.start_training_enrollment(training_sid,3,learner,'35799500451','player',training_exp);
  IF (training_repeat->>'created')::boolean IS DISTINCT FROM false
    OR training_repeat->>'learner_id' IS DISTINCT FROM training_enrollment->>'learner_id'
    OR training_repeat->>'started_at' IS DISTINCT FROM training_enrollment->>'started_at'
  THEN RAISE EXCEPTION 'training_duplicate_start_reset_history'; END IF;
  -- Test first-unit assignment using only this disposable new learner.
  DECLARE
    v_content uuid:=gen_random_uuid();v_revision uuid:=gen_random_uuid();v_quiz_id uuid:=gen_random_uuid();
    v_unit uuid;v_assignment uuid;v_result jsonb;v_first jsonb;v_done jsonb;
    v_reason text:='Synthetic reviewed unit suitability';v_learner uuid:=(training_enrollment->>'learner_id')::uuid;
    v_scenario uuid:=gen_random_uuid();v_scenario_version uuid;v_scenario_hash text;v_mapping_case uuid:=gen_random_uuid();
    v_definition jsonb:='{"rule_version":1,"width":2400,"height":1600,"tick_limit":40,"move_speed":50,"pressure_speed":10,"ball_speed":400,"contact_radius":40,"initial_carrier":1,"actors":[{"id":1,"attacker":true,"start":{"x":300,"y":800}},{"id":2,"attacker":true,"start":{"x":1500,"y":800}},{"id":3,"attacker":true,"start":{"x":300,"y":1400}},{"id":4,"attacker":false,"start":{"x":900,"y":800}}]}'::jsonb;
  BEGIN
    IF hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
      'read',NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'not_released'
      OR hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
      'release','el',NULL,NULL)->>'status' IS DISTINCT FROM 'no_approved_unit'
      OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
      THEN RAISE EXCEPTION 'training_unapproved_release_created_assignment'; END IF;
    BEGIN
      PERFORM hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'read',NULL,NULL,NULL,NULL);
      RAISE EXCEPTION 'training_delivery_default_gate_open';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    BEGIN
      PERFORM hub.read_training_educational_achievements(training_sid,3,learner,'35799500451','player',training_exp);
      RAISE EXCEPTION 'training_achievement_default_gate_open';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,super_id,true);
    DECLARE v_badges jsonb;
    BEGIN
      v_badges:=hub.read_training_educational_achievements(training_sid,3,learner,'35799500451','player',training_exp);
      IF v_badges->>'status' IS DISTINCT FROM 'available' OR v_badges->>'catalog_version' IS DISTINCT FROM '1'
        OR jsonb_array_length(v_badges->'items')<>7
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_badges->'items') a
          WHERE a->>'earned' IS DISTINCT FROM 'false' OR a->>'progress' IS DISTINCT FROM '0'
            OR (SELECT count(*) FROM jsonb_object_keys(a))<>4)
        THEN RAISE EXCEPTION 'training_achievement_empty_catalog_wrong'; END IF;
    END;
    IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
      'read',NULL,NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'not_released'
      THEN RAISE EXCEPTION 'training_delivery_approved_read_wrong'; END IF;
    INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,super_id,true);
    INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
      provenance,approved_by,approved_at,published_at)
      VALUES(v_content,'lefteria_fc_academy','article','published','Synthetic first lesson',true,9,10,
        'human',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
    INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
      VALUES(v_revision,v_content,1,'Synthetic first lesson body','passed','passed');
    PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_content,1,'U10','el',
      v_revision,1,0,'passing',v_reason,true);
    INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
      reviewed_by,reviewed_at,published_at,created_by)
      VALUES(v_quiz_id,'lefteria_fc_academy',1,'passing','all','Synthetic first assessment',
        'published',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',super_id);
    INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
      SELECT gen_random_uuid(),v_quiz_id,n,'Synthetic first question '||n,
        '["One","Two","Three","Four"]'::jsonb,0,'Synthetic explanation' FROM generate_series(1,3) n;
    v_result:=hub.admin_review_training_unit(super_digest,'approve',1,'U10','el','all',1,0,
      v_content,1,v_quiz_id,hub.training_quiz_fingerprint(v_quiz_id),'Synthetic passing objective',10,v_reason,true);
    v_unit:=(v_result->>'unit_version_id')::uuid;
    v_result:=hub.admin_review_training_passing_scenario(super_digest,'prepare',v_scenario,0,1,'U10','el','all',
      'Passing space','Find the free player',v_definition,NULL,NULL,NULL,NULL,NULL);
    v_scenario_version:=(v_result->>'version_id')::uuid;v_scenario_hash:=v_result->>'fingerprint';
    BEGIN
      PERFORM hub.admin_map_training_passing_unit(super_digest,v_unit,v_scenario_version,v_mapping_case,true);
      RAISE EXCEPTION 'training_game_unapproved_mapping_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    PERFORM hub.admin_review_training_passing_scenario(super_digest,'approve',v_scenario,1,NULL,NULL,NULL,NULL,
      NULL,NULL,NULL,v_scenario_hash,gen_random_uuid(),gen_random_uuid(),v_reason,true);
    BEGIN
      PERFORM hub.admin_map_training_passing_unit(manager_digest,v_unit,v_scenario_version,v_mapping_case,true);
      RAISE EXCEPTION 'training_game_manager_mapping_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    PERFORM hub.admin_map_training_passing_unit(super_digest,v_unit,v_scenario_version,v_mapping_case,true);
    PERFORM hub.admin_map_training_passing_unit(super_digest,v_unit,v_scenario_version,v_mapping_case,true);
    -- School calendar uses the real enrolled player's approved unit.
    -- The complete fixture rolls back, including every setting and audit row.
    DECLARE
      v_rule jsonb;v_request uuid:=gen_random_uuid();v_future timestamptz:=clock_timestamp()+interval '3 days';
    BEGIN
      v_rule:=hub.admin_training_school_calendar(super_digest,'read',NULL,NULL,NULL,NULL,NULL,NULL);
      IF v_rule->>'can_edit' IS DISTINCT FROM 'true' OR jsonb_array_length(v_rule->'rules')<>8
        OR (v_rule->>'evaluated_at')::timestamptz IS NULL
        OR (v_rule->>'evaluated_at')::timestamptz>clock_timestamp()
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_rule->'rules') r WHERE r->>'revision'<>'0' OR r->>'mode'<>'normal')
        THEN RAISE EXCEPTION 'training_school_calendar_default_changed'; END IF;
      v_rule:=hub.admin_training_school_calendar(manager_digest,'read',NULL,NULL,NULL,NULL,NULL,NULL);
      IF v_rule->>'can_edit' IS DISTINCT FROM 'false' THEN RAISE EXCEPTION 'training_school_calendar_manager_scope'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_calendar(manager_digest,'save','all',0,'paused',NULL,'Synthetic manager school-wide attempt',gen_random_uuid());
        RAISE EXCEPTION 'training_school_calendar_manager_global_write';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_calendar(other_digest,'read',NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'training_school_calendar_cross_owner';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;

      v_rule:=hub.admin_training_school_calendar(super_digest,'save','all',0,'paused',NULL,'Synthetic Academy holiday pause',v_request);
      IF v_rule->'rules'->0->>'revision' IS DISTINCT FROM '1'
        OR v_rule->'rules'->0->>'mode' IS DISTINCT FROM 'paused'
        OR hub.training_school_release_permitted('U10') OR hub.training_school_release_permitted('U8')
        THEN RAISE EXCEPTION 'training_school_calendar_global_pause'; END IF;
      IF (hub.admin_training_school_calendar(super_digest,'save','all',0,'paused',NULL,'Synthetic Academy holiday pause',v_request)-'evaluated_at') IS DISTINCT FROM (v_rule-'evaluated_at')
        OR (SELECT count(*) FROM hub.training_school_calendar_events WHERE scope='all')<>1
        THEN RAISE EXCEPTION 'training_school_calendar_replay'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_calendar(super_digest,'save','all',0,'normal',NULL,'Synthetic conflicting revision',gen_random_uuid());
        RAISE EXCEPTION 'training_school_calendar_stale_write';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
        OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
        THEN RAISE EXCEPTION 'training_school_calendar_manual_release_bypass'; END IF;
      -- Test the canonical insertion boundary, not just the UI or API gate.
      BEGIN
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_unit,1,clock_timestamp());
        RAISE EXCEPTION 'training_school_calendar_assignment_bypass';
      EXCEPTION WHEN SQLSTATE 'P1802' THEN NULL; END;

      PERFORM hub.admin_training_school_calendar(super_digest,'save','all',1,'normal',NULL,'Synthetic holiday pause lifted',gen_random_uuid());
      PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',0,'not_before',v_future,'Synthetic category release date',gen_random_uuid());
      IF hub.training_school_release_permitted('U10') OR NOT hub.training_school_release_permitted('U8')
        OR hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'locked'
        OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
        THEN RAISE EXCEPTION 'training_school_calendar_category_time_gate'; END IF;
      v_rule:=hub.admin_training_school_calendar(manager_digest,'read',NULL,NULL,NULL,NULL,NULL,NULL);
      IF EXISTS(SELECT 1 FROM jsonb_array_elements(v_rule->'rules') r WHERE r->'reason' IS DISTINCT FROM 'null'::jsonb)
        THEN RAISE EXCEPTION 'training_school_calendar_manager_private_reason'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',1,'not_before',
          clock_timestamp()-interval '1 day','Synthetic invalid release date',gen_random_uuid());
        RAISE EXCEPTION 'training_school_calendar_past_date_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',1,'normal',NULL,'Synthetic category restriction lifted',gen_random_uuid());
      IF NOT hub.training_school_release_permitted('U10')
        THEN RAISE EXCEPTION 'training_school_calendar_resume'; END IF;
      -- Preserve a pristine calendar for the unrelated fixtures below.
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school calendar fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback school calendar fixture' THEN RAISE; END IF;
    END;
    -- Exact-group restrictions add to the existing school/band gate. Every
    -- row below is synthetic, owned by this rollback-only fixture. Neither a
    -- missing rule nor a reset changes the current canonical membership set.
    DECLARE
      v_rule jsonb;v_again jsonb;v_request uuid:=gen_random_uuid();v_before jsonb;v_after jsonb;
      v_future timestamptz:=clock_timestamp()+interval '3 days';v_assignment uuid;v_replacement uuid;
      v_release timestamptz:=clock_timestamp()-interval '170 hours';v_answers jsonb;v_saved jsonb;
    BEGIN
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_group_calendar),
        (SELECT count(*) FROM hub.training_school_group_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_before;
      v_rule:=hub.admin_training_school_group_calendar(super_digest,'read',training_group,NULL,NULL,NULL,NULL,NULL);
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_group_calendar),
        (SELECT count(*) FROM hub.training_school_group_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_after;
      IF v_rule->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy' OR v_rule->>'can_edit' IS DISTINCT FROM 'true'
        OR (SELECT count(*) FROM jsonb_object_keys(v_rule))<>4
        OR v_rule->'rule' IS DISTINCT FROM jsonb_build_object('group_id',training_group,'revision',0,'mode','normal',
          'not_before',NULL,'reason',NULL,'changed_at',NULL)
        OR v_before IS DISTINCT FROM v_after OR NOT hub.training_school_group_release_permitted(v_learner,false)
        OR hub.training_school_group_release_permitted(gen_random_uuid(),false)
        THEN RAISE EXCEPTION 'school_group_calendar_default_or_read_write'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(manager_digest,'read',training_group,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_group_calendar_manager_read';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(manager_digest,'save',training_group,0,'paused',NULL,
          'Synthetic manager group attempt',gen_random_uuid());
        RAISE EXCEPTION 'school_group_calendar_manager_write';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(other_digest,'read',training_group,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_group_calendar_other_org';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(super_digest,'read','missing-'||gen_random_uuid(),NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_group_calendar_unknown_group';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(super_digest,'read',training_group,0,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_group_calendar_read_decision_value';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      v_rule:=hub.admin_training_school_group_calendar(super_digest,'save',training_group,0,'paused',NULL,
        'Synthetic exact group holiday',v_request);
      v_again:=hub.admin_training_school_group_calendar(super_digest,'save',training_group,0,'paused',NULL,
        'Synthetic exact group holiday',v_request);
      IF v_rule->'rule'->>'revision' IS DISTINCT FROM '1' OR v_rule->'rule'->>'mode' IS DISTINCT FROM 'paused'
        OR (v_rule-'evaluated_at') IS DISTINCT FROM (v_again-'evaluated_at')
        OR (SELECT count(*) FROM hub.training_school_group_calendar_events WHERE group_id=training_group)<>1
        OR hub.training_school_group_release_permitted(v_learner,false)
        OR hub.training_school_group_release_permitted(v_learner,true)
        THEN RAISE EXCEPTION 'school_group_calendar_pause_or_replay'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,0,'normal',NULL,
          'Synthetic exact group holiday',v_request);
        RAISE EXCEPTION 'school_group_calendar_conflicting_replay';
      EXCEPTION WHEN unique_violation THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,0,'normal',NULL,
          'Synthetic stale group reset',gen_random_uuid());
        RAISE EXCEPTION 'school_group_calendar_stale';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
        OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
        THEN RAISE EXCEPTION 'school_group_calendar_manual_first_bypass'; END IF;
      BEGIN
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_unit,1,clock_timestamp());
        RAISE EXCEPTION 'school_group_calendar_insert_bypass';
      EXCEPTION WHEN SQLSTATE 'P1802' THEN NULL; END;
      BEGIN
        DELETE FROM hub.training_school_group_calendar_events WHERE request_id=v_request;
        RAISE EXCEPTION 'school_group_calendar_evidence_deleted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,1,'normal',NULL,
        'Synthetic no additional group restriction',gen_random_uuid());
      BEGIN
        PERFORM hub.admin_training_school_calendar(super_digest,'save','all',0,'paused',NULL,
          'Synthetic school remains paused',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
          THEN RAISE EXCEPTION 'school_group_calendar_reset_overrode_school'; END IF;
        PERFORM hub.admin_training_school_calendar(super_digest,'save','all',1,'normal',NULL,
          'Synthetic school pause lifted',gen_random_uuid());
        PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',0,'not_before',v_future,
          'Synthetic age band remains delayed',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
          THEN RAISE EXCEPTION 'school_group_calendar_reset_overrode_band'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback group school intersection';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback group school intersection' THEN RAISE; END IF;
      END;
      INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id)
        VALUES('lefteria_fc_academy',forward_player,training_group),('lefteria_fc_academy',forward_player,training_other_group);
      IF hub.training_school_group_release_permitted(v_learner,false)
        THEN RAISE EXCEPTION 'school_group_calendar_unmapped_membership'; END IF;
      INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
        VALUES('lefteria_fc_academy',training_other_group,training_city,training_location,training_scope);
      IF NOT hub.training_school_group_release_permitted(v_learner,false)
        THEN RAISE EXCEPTION 'school_group_calendar_duplicate_membership'; END IF;
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_other_group,0,'paused',NULL,
        'Synthetic secondary group pause',gen_random_uuid());
      IF hub.training_school_group_release_permitted(v_learner,false)
        OR hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
        THEN RAISE EXCEPTION 'school_group_calendar_secondary_bypass'; END IF;
      UPDATE club.players SET primary_academy_group_id=NULL WHERE id=forward_player;
      IF hub.training_school_group_release_permitted(v_learner,false)
        THEN RAISE EXCEPTION 'school_group_calendar_secondary_only_bypass'; END IF;
      DELETE FROM club.player_academy_groups WHERE organization_id='lefteria_fc_academy'
        AND player_id=forward_player AND academy_group_id=training_other_group;
      IF NOT hub.training_school_group_release_permitted(v_learner,false)
        THEN RAISE EXCEPTION 'school_group_calendar_left_group_still_blocked'; END IF;
      UPDATE club.players SET primary_academy_group_id=training_group WHERE id=forward_player;
      INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id)
        VALUES('lefteria_fc_academy',forward_player,training_other_group);
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,2,'not_before',v_future,
        'Synthetic first group delayed date',gen_random_uuid());
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_other_group,1,'not_before',v_future+interval '1 day',
        'Synthetic later secondary group date',gen_random_uuid());
      IF hub.training_school_group_release_permitted(v_learner,false)
        THEN RAISE EXCEPTION 'school_group_calendar_before_date'; END IF;
      -- Fixture-only clock anchors, scoped to these new exact rules; the
      -- enclosing subtransaction removes them and all their evidence.
      UPDATE hub.training_school_group_calendar SET not_before=clock_timestamp()
        WHERE group_id=training_group AND revision=3 AND changed_by=super_id;
      IF hub.training_school_group_release_permitted(v_learner,false)
        THEN RAISE EXCEPTION 'school_group_calendar_earlier_date_overrode_later'; END IF;
      UPDATE hub.training_school_group_calendar SET not_before=clock_timestamp()
        WHERE group_id=training_other_group AND revision=2 AND changed_by=super_id;
      IF NOT hub.training_school_group_release_permitted(v_learner,false)
        THEN RAISE EXCEPTION 'school_group_calendar_at_date'; END IF;
      UPDATE hub.training_school_group_calendar SET not_before=clock_timestamp()-interval '1 second'
        WHERE group_id IN (training_group,training_other_group) AND changed_by=super_id;
      IF NOT hub.training_school_group_release_permitted(v_learner,true)
        OR (hub.admin_training_school_group_calendar(super_digest,'read',training_group,NULL,NULL,NULL,NULL,NULL)
          ->'rule'->>'not_before')::timestamptz>=clock_timestamp()
        THEN RAISE EXCEPTION 'school_group_calendar_historical_date'; END IF;
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,3,'normal',NULL,
        'Synthetic first group normal reset',gen_random_uuid());
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_other_group,2,'normal',NULL,
        'Synthetic second group normal reset',gen_random_uuid());
      UPDATE club.academy_groups SET name='Synthetic renamed existing group' WHERE id=training_group;
      UPDATE club.football_locations SET is_active=false WHERE id=training_location;
      IF hub.training_school_group_release_permitted(v_learner,false)
        OR hub.admin_training_school_group_calendar(super_digest,'read',training_group,NULL,NULL,NULL,NULL,NULL)
          ->'rule'->>'revision' IS DISTINCT FROM '4'
        THEN RAISE EXCEPTION 'school_group_calendar_inactive_geography'; END IF;
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,4,'normal',NULL,
        'Synthetic inactive group reset remains available',gen_random_uuid());
      UPDATE club.football_locations SET is_active=true WHERE id=training_location;
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
        VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_assignment;
      SELECT to_jsonb(a) INTO v_saved FROM hub.training_learner_units a WHERE a.id=v_assignment;
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,5,'paused',NULL,
        'Synthetic prospective pause after issue',gen_random_uuid());
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'read',NULL,NULL,NULL,NULL)->>'assignment_id' IS DISTINCT FROM v_assignment::text
        OR (SELECT to_jsonb(a) FROM hub.training_learner_units a WHERE a.id=v_assignment) IS DISTINCT FROM v_saved
        THEN RAISE EXCEPTION 'school_group_calendar_changed_issued_work'; END IF;
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
        VALUES(v_learner,v_unit,1,v_release,1,v_assignment,clock_timestamp()) RETURNING id INTO v_replacement;
      IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units a JOIN hub.training_learner_units p ON p.id=a.replaces_assignment_id
        WHERE a.id=v_replacement AND a.released_at=p.released_at AND a.school_next_hours=p.school_next_hours
          AND a.school_practice_hours=p.school_practice_hours AND a.school_assessment_hours=p.school_assessment_hours
          AND a.school_cadence_all_revision=p.school_cadence_all_revision AND a.school_cadence_band_revision=p.school_cadence_band_revision
          AND a.school_assessment_all_revision=p.school_assessment_all_revision AND a.school_assessment_band_revision=p.school_assessment_band_revision)
        THEN RAISE EXCEPTION 'school_group_calendar_replacement_changed_pin'; END IF;
      PERFORM hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'complete',NULL,v_replacement,v_unit,NULL);
      SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',0) ORDER BY sequence)
        INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=v_quiz_id;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'submit',NULL,v_replacement,v_unit,v_answers)->>'status' IS DISTINCT FROM 'assessed'
        THEN RAISE EXCEPTION 'school_group_calendar_blocked_existing_assessment'; END IF;
      IF has_table_privilege('ci_training_cohort_scheduler','hub.training_school_group_calendar','SELECT,INSERT,UPDATE,DELETE')
        OR has_table_privilege('ci_training_passing_verifier','hub.training_school_group_calendar_events','SELECT,INSERT,UPDATE,DELETE')
        OR has_function_privilege('ci_training_cohort_scheduler',
          'hub.admin_training_school_group_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
        OR has_function_privilege('ci_training_passing_verifier','hub.training_school_group_release_permitted(uuid,boolean)','EXECUTE')
        THEN RAISE EXCEPTION 'school_group_calendar_runtime_leak'; END IF;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school group calendar fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback school group calendar fixture' THEN RAISE; END IF;
    END;
    -- Personal calendars are restrictions on new native assignments, not
    -- enrollment or reminder preferences. Every mutation here rolls back.
    DECLARE
      v_rule jsonb;v_again jsonb;v_before jsonb;v_after jsonb;v_saved jsonb;v_answers jsonb;
      v_request uuid:=gen_random_uuid();v_future timestamptz:=clock_timestamp()+interval '3 days';
      v_assignment uuid;v_replacement uuid;v_release timestamptz:=clock_timestamp()-interval '170 hours';
    BEGIN
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_player_calendar),
        (SELECT count(*) FROM hub.training_school_player_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_before;
      v_rule:=hub.admin_training_school_player_calendar(super_digest,'read',forward_player,NULL,NULL,NULL,NULL,NULL);
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_player_calendar),
        (SELECT count(*) FROM hub.training_school_player_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_after;
      IF (SELECT count(*) FROM jsonb_object_keys(v_rule))<>4
        OR v_rule->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy' OR v_rule->>'can_edit' IS DISTINCT FROM 'true'
        OR v_rule->'rule' IS DISTINCT FROM jsonb_build_object('player_id',forward_player,'revision',0,'mode','normal',
          'not_before',NULL,'reason',NULL,'changed_at',NULL) OR v_before IS DISTINCT FROM v_after
        OR NOT hub.training_school_player_release_permitted(v_learner,false)
        OR hub.training_school_player_release_permitted(gen_random_uuid(),false)
        THEN RAISE EXCEPTION 'school_player_calendar_default_or_read_write'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(manager_digest,'read',forward_player,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_player_calendar_manager_read';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(other_digest,'read',forward_player,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_player_calendar_other_owner';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(super_digest,'read','missing-player',NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_player_calendar_missing_player';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(super_digest,'read',forward_player,0,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_player_calendar_read_decision_value';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

      -- The second canonical player is not enrolled and needs no current
      -- group geography to configure a restriction. No delivery activation.
      UPDATE hub.training_delivery_release SET enabled=false WHERE singleton;
      UPDATE club.football_locations SET is_active=false WHERE id=training_location;
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',defender_player,0,'paused',NULL,
        'Synthetic restriction before enrollment',gen_random_uuid());
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',defender_player,1,'normal',NULL,
        'Synthetic personal reset while delivery disabled',gen_random_uuid());
      IF EXISTS(SELECT 1 FROM hub.training_learners WHERE academy_player_id=defender_player)
        OR hub.admin_training_school_player_calendar(super_digest,'read',defender_player,NULL,NULL,NULL,NULL,NULL)
          ->'rule'->>'revision' IS DISTINCT FROM '2'
        THEN RAISE EXCEPTION 'school_player_calendar_implicit_enrollment'; END IF;
      UPDATE club.football_locations SET is_active=true WHERE id=training_location;
      UPDATE hub.training_delivery_release SET enabled=true WHERE singleton;

      v_rule:=hub.admin_training_school_player_calendar(super_digest,'save',forward_player,0,'paused',NULL,
        'Synthetic personal next unit restriction',v_request);
      v_again:=hub.admin_training_school_player_calendar(super_digest,'save',forward_player,0,'paused',NULL,
        'Synthetic personal next unit restriction',v_request);
      IF (v_rule-'evaluated_at') IS DISTINCT FROM (v_again-'evaluated_at')
        OR v_rule->'rule'->>'revision' IS DISTINCT FROM '1'
        OR (SELECT count(*) FROM hub.training_school_player_calendar_events WHERE player_id=forward_player)<>1
        OR hub.training_school_player_release_permitted(v_learner,false)
        OR hub.training_school_player_release_permitted(v_learner,true)
        THEN RAISE EXCEPTION 'school_player_calendar_pause_or_replay'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,0,'normal',NULL,
          'Synthetic personal next unit restriction',v_request);
        RAISE EXCEPTION 'school_player_calendar_conflicting_replay';
      EXCEPTION WHEN unique_violation THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(super_digest,'save',defender_player,0,'paused',NULL,
          'Synthetic personal next unit restriction',v_request);
        RAISE EXCEPTION 'school_player_calendar_cross_player_replay';
      EXCEPTION WHEN unique_violation THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,0,'normal',NULL,
          'Synthetic stale personal reset',gen_random_uuid());
        RAISE EXCEPTION 'school_player_calendar_stale';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
        OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner)
        OR EXISTS(SELECT 1 FROM hub.training_lesson_ready_notices n JOIN hub.training_learner_units a ON a.id=n.assignment_id
          WHERE a.learner_id=v_learner)
        THEN RAISE EXCEPTION 'school_player_calendar_first_release_bypass'; END IF;
      BEGIN
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_unit,1,clock_timestamp());
        RAISE EXCEPTION 'school_player_calendar_insert_bypass';
      EXCEPTION WHEN SQLSTATE 'P1802' THEN NULL; END;
      BEGIN
        DELETE FROM hub.training_school_player_calendar_events WHERE request_id=v_request;
        RAISE EXCEPTION 'school_player_calendar_history_mutable';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,1,'normal',NULL,
        'Synthetic no additional personal restriction',gen_random_uuid());
      BEGIN
        PERFORM hub.admin_training_school_calendar(super_digest,'save','all',0,'paused',NULL,
          'Synthetic wider school restriction',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
          THEN RAISE EXCEPTION 'school_player_calendar_overrode_school'; END IF;
        PERFORM hub.admin_training_school_calendar(super_digest,'save','all',1,'normal',NULL,
          'Synthetic wider school reset',gen_random_uuid());
        PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',0,'not_before',v_future,
          'Synthetic wider band delay',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
          THEN RAISE EXCEPTION 'school_player_calendar_overrode_band'; END IF;
        PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',1,'normal',NULL,
          'Synthetic wider band reset',gen_random_uuid());
        PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,0,'paused',NULL,
          'Synthetic wider group restriction',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'release','el',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
          THEN RAISE EXCEPTION 'school_player_calendar_overrode_group'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7778',MESSAGE='rollback personal calendar intersections';
      EXCEPTION WHEN SQLSTATE 'P7778' THEN
        IF SQLERRM<>'rollback personal calendar intersections' THEN RAISE; END IF;
      END;
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,2,'not_before',v_future,
        'Synthetic personal future date',gen_random_uuid());
      IF hub.training_school_player_release_permitted(v_learner,false) THEN RAISE EXCEPTION 'school_player_calendar_before_date'; END IF;
      -- Exact owned fixture anchors exercise the deadline boundary without
      -- changing wall clock or waiting. This subtransaction removes them.
      UPDATE hub.training_school_player_calendar SET not_before=clock_timestamp()
        WHERE player_id=forward_player AND revision=3 AND changed_by=super_id;
      IF NOT hub.training_school_player_release_permitted(v_learner,false) THEN RAISE EXCEPTION 'school_player_calendar_at_date'; END IF;
      UPDATE hub.training_school_player_calendar SET not_before=clock_timestamp()-interval '1 second'
        WHERE player_id=forward_player AND revision=3 AND changed_by=super_id;
      IF NOT hub.training_school_player_release_permitted(v_learner,true)
        OR hub.admin_training_school_player_calendar(super_digest,'read',forward_player,NULL,NULL,NULL,NULL,NULL)
          ->'rule'->>'mode' IS DISTINCT FROM 'not_before'
        OR (SELECT count(*) FROM hub.training_school_player_calendar_events WHERE player_id=forward_player)<>3
        THEN RAISE EXCEPTION 'school_player_calendar_expiry_invented_reset'; END IF;
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,3,'normal',NULL,
        'Synthetic personal deadline reset',gen_random_uuid());
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
        VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_assignment;
      UPDATE hub.training_delivery_release SET quiz_reminders_enabled=true WHERE singleton;
      v_rule:=hub.mobile_training_delivery_with_reminders(training_sid,3,learner,'35799500451','player',training_exp,
        'set_reminders',NULL,NULL,NULL,NULL,true);
      IF v_rule->>'quiz_reminder' IS DISTINCT FROM 'true' THEN RAISE EXCEPTION 'school_player_calendar_reminder_fixture'; END IF;
      SELECT jsonb_build_array((SELECT to_jsonb(a) FROM hub.training_learner_units a WHERE id=v_assignment),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_lesson_ready_notices n
          JOIN hub.training_learner_units a ON a.id=n.assignment_id WHERE a.learner_id=v_learner),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminders n WHERE learner_id=v_learner)) INTO v_saved;
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,4,'paused',NULL,
        'Synthetic prospective personal hold after issue',gen_random_uuid());
      SELECT jsonb_build_array((SELECT to_jsonb(a) FROM hub.training_learner_units a WHERE id=v_assignment),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_lesson_ready_notices n
          JOIN hub.training_learner_units a ON a.id=n.assignment_id WHERE a.learner_id=v_learner),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminders n WHERE learner_id=v_learner)) INTO v_after;
      v_rule:=hub.mobile_training_delivery_with_reminders(training_sid,3,learner,'35799500451','player',training_exp,
        'read',NULL,NULL,NULL,NULL,NULL);
      IF v_saved IS DISTINCT FROM v_after OR v_rule->>'quiz_reminder' IS DISTINCT FROM 'true'
        OR v_rule->>'assignment_id' IS DISTINCT FROM v_assignment::text
        THEN RAISE EXCEPTION 'school_player_calendar_changed_issued_work_or_reminder'; END IF;
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
        VALUES(v_learner,v_unit,1,v_release,1,v_assignment,clock_timestamp()) RETURNING id INTO v_replacement;
      IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units a JOIN hub.training_learner_units p ON p.id=a.replaces_assignment_id
        WHERE a.id=v_replacement AND a.released_at=p.released_at AND a.school_next_hours=p.school_next_hours
          AND a.school_practice_hours=p.school_practice_hours AND a.school_assessment_hours=p.school_assessment_hours
          AND a.school_cadence_all_revision=p.school_cadence_all_revision AND a.school_cadence_band_revision=p.school_cadence_band_revision
          AND a.school_assessment_all_revision=p.school_assessment_all_revision AND a.school_assessment_band_revision=p.school_assessment_band_revision)
        THEN RAISE EXCEPTION 'school_player_calendar_replacement_changed_pin'; END IF;
      PERFORM hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'complete',NULL,v_replacement,v_unit,NULL);
      SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',0) ORDER BY sequence)
        INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=v_quiz_id;
      IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'submit',NULL,v_replacement,v_unit,v_answers)->>'status' IS DISTINCT FROM 'assessed'
        THEN RAISE EXCEPTION 'school_player_calendar_blocked_existing_assessment'; END IF;
      IF has_table_privilege('ci_training_cohort_scheduler','hub.training_school_player_calendar','SELECT,INSERT,UPDATE,DELETE')
        OR has_table_privilege('ci_training_passing_verifier','hub.training_school_player_calendar_events','SELECT,INSERT,UPDATE,DELETE')
        OR has_function_privilege('ci_training_cohort_scheduler',
          'hub.admin_training_school_player_calendar(text,text,text,integer,text,timestamptz,text,uuid)','EXECUTE')
        OR has_function_privilege('ci_training_passing_verifier','hub.training_school_player_release_permitted(uuid,boolean)','EXECUTE')
        THEN RAISE EXCEPTION 'school_player_calendar_runtime_leak'; END IF;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school player calendar fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback school player calendar fixture' THEN RAISE; END IF;
    END;
    -- Read only one exact player's immutable personal decisions. The new reader must
    -- neither manufacture a default event nor infer anything about delivery.
    DECLARE
      v_history jsonb;v_first jsonb;v_older jsonb;v_before jsonb;v_after jsonb;
      v_initial jsonb:='{"mode":"normal","not_before":null}'::jsonb;
      v_request uuid;v_index integer;v_reason text;v_mode text;
      v_future timestamptz:=clock_timestamp()+interval '3 days';
      v_recorded timestamptz:=clock_timestamp()-interval '10 days';
      v_gap_player text:='ci-player-history-gap-'||gen_random_uuid()::text;
    BEGIN
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_player_calendar),
        (SELECT count(*) FROM hub.training_school_player_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_before;
      v_history:=hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL);
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_player_calendar),
        (SELECT count(*) FROM hub.training_school_player_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_after;
      IF (SELECT count(*) FROM jsonb_object_keys(v_history))<>7
        OR v_history->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy'
        OR v_history->>'can_view_reasons' IS DISTINCT FROM 'true' OR v_history->>'player_id' IS DISTINCT FROM forward_player
        OR v_history->>'latest_revision' IS DISTINCT FROM '0' OR v_history->'initial_values' IS DISTINCT FROM v_initial
        OR v_history->'next_before_revision' IS DISTINCT FROM 'null'::jsonb OR v_history->'entries' IS DISTINCT FROM '[]'::jsonb
        OR v_before IS DISTINCT FROM v_after
        THEN RAISE EXCEPTION 'school_player_history_sparse_default_or_write'; END IF;
      -- Configuration evidence remains independent of enrollment, delivery
      -- activation and group geography. This branch changes only owned state.
      BEGIN
        UPDATE hub.training_delivery_release SET enabled=false WHERE singleton;
        UPDATE club.football_locations SET is_active=false WHERE id=training_location;
        IF hub.admin_training_school_player_calendar_history(super_digest,defender_player,NULL)->>'latest_revision' IS DISTINCT FROM '0'
          OR hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL)->>'latest_revision' IS DISTINCT FROM '0'
          OR EXISTS(SELECT 1 FROM hub.training_learners WHERE academy_player_id=defender_player)
          THEN RAISE EXCEPTION 'school_player_history_requires_learning_or_geography'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7778',MESSAGE='rollback personal history independent authority';
      EXCEPTION WHEN SQLSTATE 'P7778' THEN
        IF SQLERRM<>'rollback personal history independent authority' THEN RAISE; END IF;
      END;
      FOR v_index IN 1..27 LOOP
        v_mode:=CASE WHEN v_index%2=1 THEN 'paused' ELSE 'not_before' END;
        v_reason:='Synthetic player history decision '||v_index;
        v_request:=gen_random_uuid();
        PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,v_index-1,v_mode,
          CASE WHEN v_mode='not_before' THEN v_future END,v_reason,v_request);
      END LOOP;
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,26,'paused',NULL,v_reason,v_request);
      v_first:=hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL);
      IF v_first->>'latest_revision' IS DISTINCT FROM '27' OR jsonb_array_length(v_first->'entries')<>25
        OR v_first->>'next_before_revision' IS DISTINCT FROM '3'
        OR v_first->'entries'->0->>'revision' IS DISTINCT FROM '27'
        OR v_first->'entries'->24->>'revision' IS DISTINCT FROM '3'
        OR v_first->'entries'->24->'before' IS DISTINCT FROM pg_temp.expected_calendar_before(v_future)
        OR (SELECT count(*) FROM hub.training_school_player_calendar_events WHERE organization_id='lefteria_fc_academy' AND player_id=forward_player)<>27
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_first->'entries') e WHERE (SELECT count(*) FROM jsonb_object_keys(e))<>5
          OR (SELECT count(*) FROM jsonb_object_keys(e->'before'))<>2 OR (SELECT count(*) FROM jsonb_object_keys(e->'after'))<>2)
        THEN RAISE EXCEPTION 'school_player_history_page_predecessor_or_replay'; END IF;
      PERFORM hub.admin_training_school_player_calendar(super_digest,'save',forward_player,27,'normal',NULL,
        'Synthetic recorded player normal reset',gen_random_uuid());
      v_older:=hub.admin_training_school_player_calendar_history(super_digest,forward_player,3);
      IF v_older->>'latest_revision' IS DISTINCT FROM '28' OR jsonb_array_length(v_older->'entries')<>2
        OR v_older->'entries'->0->>'revision' IS DISTINCT FROM '2' OR v_older->'entries'->1->>'revision' IS DISTINCT FROM '1'
        OR v_older->'entries'->1->'before' IS DISTINCT FROM v_initial
        OR v_older->'entries'->0->'after' IS DISTINCT FROM v_first->'entries'->24->'before'
        OR v_older->'next_before_revision' IS DISTINCT FROM 'null'::jsonb
        OR jsonb_array_length(hub.admin_training_school_player_calendar_history(super_digest,forward_player,1)->'entries')<>0
        THEN RAISE EXCEPTION 'school_player_history_append_changed_older_page'; END IF;
      v_history:=hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL);
      IF v_history->'entries'->0->>'revision' IS DISTINCT FROM '28' OR v_history->'entries'->0->'after' IS DISTINCT FROM v_initial
        OR v_history->'entries'->0->'before' IS DISTINCT FROM '{"mode":"paused","not_before":null}'::jsonb
        OR v_history IS DISTINCT FROM hub.admin_training_school_player_calendar_history(super_digest,forward_player,2147483646)
        THEN RAISE EXCEPTION 'school_player_history_reset_or_cursor'; END IF;
      -- Another canonical player has equal and backward recorded timestamps,
      -- plus a date that has expired. None is a reason to reorder its events.
      INSERT INTO hub.training_school_player_calendar(player_id,revision,mode,reason,changed_by,changed_at)
        VALUES(defender_player,3,'normal','Synthetic historical player decision',super_id,v_recorded-interval '1 day');
      INSERT INTO hub.training_school_player_calendar_events(request_id,player_id,revision,mode,not_before,reason,actor_id,recorded_at)
        SELECT gen_random_uuid(),defender_player,n,CASE n WHEN 1 THEN 'not_before' WHEN 2 THEN 'paused' ELSE 'normal' END,
          CASE WHEN n=1 THEN v_recorded+interval '1 day' END,'Synthetic historical player decision',super_id,
          CASE WHEN n=3 THEN v_recorded-interval '1 day' ELSE v_recorded END FROM generate_series(1,3) n;
      v_history:=hub.admin_training_school_player_calendar_history(super_digest,defender_player,NULL);
      IF v_history->>'latest_revision' IS DISTINCT FROM '3' OR jsonb_array_length(v_history->'entries')<>3
        OR v_history->'entries'->0->>'revision' IS DISTINCT FROM '3'
        OR v_history->'entries'->2->>'revision' IS DISTINCT FROM '1'
        OR (v_history->'entries'->2->'after'->>'not_before')::timestamptz<>v_recorded+interval '1 day'
        OR (v_history->'entries'->0->>'recorded_at')::timestamptz<>v_recorded-interval '1 day'
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_history->'entries') e WHERE e->>'reason'<>'Synthetic historical player decision')
        OR (hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL)->>'latest_revision')<>'28'
        THEN RAISE EXCEPTION 'school_player_history_cross_player_or_timestamp_order'; END IF;
      FOREACH v_mode IN ARRAY ARRAY['mode','reason','time'] LOOP
        BEGIN
          UPDATE hub.training_school_player_calendar
            SET mode=CASE WHEN v_mode='mode' THEN 'paused' ELSE mode END,
              reason=CASE WHEN v_mode='reason' THEN 'Synthetic unmatched current reason' ELSE reason END,
              changed_at=CASE WHEN v_mode='time' THEN changed_at+interval '1 second' ELSE changed_at END
            WHERE organization_id='lefteria_fc_academy' AND player_id=forward_player AND revision=28 AND changed_by=super_id;
          BEGIN
            PERFORM hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL);
            RAISE EXCEPTION 'school_player_history_mismatched_head_accepted';
          EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
          BEGIN
            PERFORM hub.admin_training_school_player_calendar_history(super_digest,forward_player,1);
            RAISE EXCEPTION 'school_player_history_empty_page_ignored_bad_head';
          EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
          RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback player history head mismatch';
        EXCEPTION WHEN SQLSTATE 'P7777' THEN
          IF SQLERRM<>'rollback player history head mismatch' THEN RAISE; END IF;
        END;
      END LOOP;
      -- A FULL page of revisions2..26 passes size/order checks but lacks the
      -- real predecessor of its last row. Never substitute revision zero.
      INSERT INTO club.players(id,organization_id,name,number,position,team_type,
        is_active,is_archived,is_transferred,has_explicit_picker_fields)
        VALUES(v_gap_player,'lefteria_fc_academy','Synthetic missing history predecessor',1,'Forward','Academy',
          true,false,false,true);
      INSERT INTO hub.training_school_player_calendar(player_id,revision,mode,reason,changed_by,changed_at)
        VALUES(v_gap_player,26,'normal','Synthetic missing player predecessor',super_id,v_recorded);
      INSERT INTO hub.training_school_player_calendar_events(request_id,player_id,revision,mode,reason,actor_id,recorded_at)
        SELECT gen_random_uuid(),v_gap_player,n,'normal','Synthetic missing player predecessor',super_id,v_recorded
          FROM generate_series(2,26) n;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar_history(super_digest,v_gap_player,27);
        RAISE EXCEPTION 'school_player_history_missing_predecessor_accepted';
      EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar_history(manager_digest,forward_player,NULL);
        RAISE EXCEPTION 'school_player_history_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar_history(other_digest,forward_player,NULL);
        RAISE EXCEPTION 'school_player_history_other_owner_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar_history(super_digest,'missing-'||gen_random_uuid(),NULL);
        RAISE EXCEPTION 'school_player_history_unknown_player_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_player_calendar_history(super_digest,forward_player,0);
        RAISE EXCEPTION 'school_player_history_zero_cursor_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        UPDATE club.players SET is_active=false WHERE organization_id='lefteria_fc_academy' AND id=forward_player;
        BEGIN
          PERFORM hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL);
          RAISE EXCEPTION 'school_player_history_inactive_subject_accepted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        RAISE EXCEPTION USING ERRCODE='P7778',MESSAGE='rollback personal history inactive subject';
      EXCEPTION WHEN SQLSTATE 'P7778' THEN
        IF SQLERRM<>'rollback personal history inactive subject' THEN RAISE; END IF;
      END;
      BEGIN
        UPDATE identity.admin_sessions SET created_at=clock_timestamp()-interval '2 hours',
          expires_at=clock_timestamp()-interval '1 second'
          WHERE token_digest=super_digest AND admin_account_id=super_id;
        BEGIN
          PERFORM hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL);
          RAISE EXCEPTION 'school_player_history_expired_session_accepted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        RAISE EXCEPTION USING ERRCODE='P7778',MESSAGE='rollback personal history expired session';
      EXCEPTION WHEN SQLSTATE 'P7778' THEN
        IF SQLERRM<>'rollback personal history expired session' THEN RAISE; END IF;
      END;
      IF has_function_privilege('ci_training_cohort_scheduler','hub.admin_training_school_player_calendar_history(text,text,integer)','EXECUTE')
        OR has_function_privilege('ci_training_passing_verifier','hub.admin_training_school_player_calendar_history(text,text,integer)','EXECUTE')
        THEN RAISE EXCEPTION 'school_player_history_runtime_granted'; END IF;
      SELECT jsonb_build_array(
        (SELECT jsonb_agg(to_jsonb(r) ORDER BY player_id) FROM hub.training_school_player_calendar r),
        (SELECT jsonb_agg(to_jsonb(e) ORDER BY player_id,revision) FROM hub.training_school_player_calendar_events e),
        (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM hub.training_learner_units a),
        (SELECT jsonb_agg(to_jsonb(e) ORDER BY learner_id) FROM hub.training_enrollments e),
        (SELECT jsonb_agg(to_jsonb(c) ORDER BY assignment_id) FROM hub.training_unit_lesson_completions c),
        (SELECT jsonb_agg(to_jsonb(g) ORDER BY assignment_id) FROM hub.training_unit_assessments g),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY assignment_id) FROM hub.training_lesson_ready_notices n),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_notice_queue n),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminders n),
        (SELECT count(*) FROM audit.security_events)) INTO v_before;
      PERFORM hub.admin_training_school_player_calendar_history(super_digest,forward_player,NULL);
      PERFORM hub.admin_training_school_player_calendar_history(super_digest,forward_player,3);
      PERFORM hub.admin_training_school_player_calendar_history(super_digest,defender_player,NULL);
      SELECT jsonb_build_array(
        (SELECT jsonb_agg(to_jsonb(r) ORDER BY player_id) FROM hub.training_school_player_calendar r),
        (SELECT jsonb_agg(to_jsonb(e) ORDER BY player_id,revision) FROM hub.training_school_player_calendar_events e),
        (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM hub.training_learner_units a),
        (SELECT jsonb_agg(to_jsonb(e) ORDER BY learner_id) FROM hub.training_enrollments e),
        (SELECT jsonb_agg(to_jsonb(c) ORDER BY assignment_id) FROM hub.training_unit_lesson_completions c),
        (SELECT jsonb_agg(to_jsonb(g) ORDER BY assignment_id) FROM hub.training_unit_assessments g),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY assignment_id) FROM hub.training_lesson_ready_notices n),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_notice_queue n),
        (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminders n),
        (SELECT count(*) FROM audit.security_events)) INTO v_after;
      IF v_before IS DISTINCT FROM v_after THEN RAISE EXCEPTION 'school_player_history_reader_wrote_data'; END IF;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school player history fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback school player history fixture' THEN RAISE; END IF;
    END;
    -- Read only one exact group's immutable decisions. The new reader must
    -- neither manufacture a default event nor infer anything about delivery.
    DECLARE
      v_history jsonb;v_first jsonb;v_older jsonb;v_before jsonb;v_after jsonb;
      v_initial jsonb:='{"mode":"normal","not_before":null}'::jsonb;
      v_request uuid;v_index integer;v_reason text;v_mode text;
      v_future timestamptz:=clock_timestamp()+interval '3 days';
      v_recorded timestamptz:=clock_timestamp()-interval '10 days';
      v_gap_group text:='ci-group-history-gap-'||gen_random_uuid()::text;
    BEGIN
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_group_calendar),
        (SELECT count(*) FROM hub.training_school_group_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_before;
      v_history:=hub.admin_training_school_group_calendar_history(super_digest,training_group,NULL);
      SELECT jsonb_build_array((SELECT count(*) FROM hub.training_school_group_calendar),
        (SELECT count(*) FROM hub.training_school_group_calendar_events),(SELECT count(*) FROM audit.security_events)) INTO v_after;
      IF (SELECT count(*) FROM jsonb_object_keys(v_history))<>7
        OR v_history->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy'
        OR v_history->>'can_view_reasons' IS DISTINCT FROM 'true' OR v_history->>'group_id' IS DISTINCT FROM training_group
        OR v_history->>'latest_revision' IS DISTINCT FROM '0' OR v_history->'initial_values' IS DISTINCT FROM v_initial
        OR v_history->'next_before_revision' IS DISTINCT FROM 'null'::jsonb OR v_history->'entries' IS DISTINCT FROM '[]'::jsonb
        OR v_before IS DISTINCT FROM v_after
        THEN RAISE EXCEPTION 'school_group_history_sparse_default_or_write'; END IF;
      FOR v_index IN 1..27 LOOP
        v_mode:=CASE WHEN v_index%2=1 THEN 'paused' ELSE 'not_before' END;
        v_reason:='Synthetic group history decision '||v_index;
        v_request:=gen_random_uuid();
        PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,v_index-1,v_mode,
          CASE WHEN v_mode='not_before' THEN v_future END,v_reason,v_request);
      END LOOP;
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,26,'paused',NULL,v_reason,v_request);
      v_first:=hub.admin_training_school_group_calendar_history(super_digest,training_group,NULL);
      IF v_first->>'latest_revision' IS DISTINCT FROM '27' OR jsonb_array_length(v_first->'entries')<>25
        OR v_first->>'next_before_revision' IS DISTINCT FROM '3'
        OR v_first->'entries'->0->>'revision' IS DISTINCT FROM '27'
        OR v_first->'entries'->24->>'revision' IS DISTINCT FROM '3'
        OR v_first->'entries'->24->'before' IS DISTINCT FROM pg_temp.expected_calendar_before(v_future)
        OR (SELECT count(*) FROM hub.training_school_group_calendar_events WHERE group_id=training_group)<>27
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_first->'entries') e WHERE (SELECT count(*) FROM jsonb_object_keys(e))<>5
          OR (SELECT count(*) FROM jsonb_object_keys(e->'before'))<>2 OR (SELECT count(*) FROM jsonb_object_keys(e->'after'))<>2)
        THEN RAISE EXCEPTION 'school_group_history_page_predecessor_or_replay'; END IF;
      PERFORM hub.admin_training_school_group_calendar(super_digest,'save',training_group,27,'normal',NULL,
        'Synthetic recorded group normal reset',gen_random_uuid());
      v_older:=hub.admin_training_school_group_calendar_history(super_digest,training_group,3);
      IF v_older->>'latest_revision' IS DISTINCT FROM '28' OR jsonb_array_length(v_older->'entries')<>2
        OR v_older->'entries'->0->>'revision' IS DISTINCT FROM '2' OR v_older->'entries'->1->>'revision' IS DISTINCT FROM '1'
        OR v_older->'entries'->1->'before' IS DISTINCT FROM v_initial
        OR v_older->'entries'->0->'after' IS DISTINCT FROM v_first->'entries'->24->'before'
        OR v_older->'next_before_revision' IS DISTINCT FROM 'null'::jsonb
        OR jsonb_array_length(hub.admin_training_school_group_calendar_history(super_digest,training_group,1)->'entries')<>0
        THEN RAISE EXCEPTION 'school_group_history_append_changed_older_page'; END IF;
      v_history:=hub.admin_training_school_group_calendar_history(super_digest,training_group,NULL);
      IF v_history->'entries'->0->>'revision' IS DISTINCT FROM '28' OR v_history->'entries'->0->'after' IS DISTINCT FROM v_initial
        OR v_history->'entries'->0->'before' IS DISTINCT FROM '{"mode":"paused","not_before":null}'::jsonb
        OR v_history IS DISTINCT FROM hub.admin_training_school_group_calendar_history(super_digest,training_group,2147483646)
        THEN RAISE EXCEPTION 'school_group_history_reset_or_cursor'; END IF;
      -- Another canonical group has equal and backward recorded timestamps,
      -- plus a date that has expired. None is a reason to reorder its events.
      INSERT INTO hub.training_school_group_calendar(group_id,revision,mode,reason,changed_by,changed_at)
        VALUES(training_other_group,3,'normal','Synthetic historical group decision',super_id,v_recorded-interval '1 day');
      INSERT INTO hub.training_school_group_calendar_events(request_id,group_id,revision,mode,not_before,reason,actor_id,recorded_at)
        SELECT gen_random_uuid(),training_other_group,n,CASE n WHEN 1 THEN 'not_before' WHEN 2 THEN 'paused' ELSE 'normal' END,
          CASE WHEN n=1 THEN v_recorded+interval '1 day' END,'Synthetic historical group decision',super_id,
          CASE WHEN n=3 THEN v_recorded-interval '1 day' ELSE v_recorded END FROM generate_series(1,3) n;
      v_history:=hub.admin_training_school_group_calendar_history(super_digest,training_other_group,NULL);
      IF v_history->>'latest_revision' IS DISTINCT FROM '3' OR jsonb_array_length(v_history->'entries')<>3
        OR v_history->'entries'->0->>'revision' IS DISTINCT FROM '3'
        OR v_history->'entries'->2->>'revision' IS DISTINCT FROM '1'
        OR (v_history->'entries'->2->'after'->>'not_before')::timestamptz<>v_recorded+interval '1 day'
        OR (v_history->'entries'->0->>'recorded_at')::timestamptz<>v_recorded-interval '1 day'
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_history->'entries') e WHERE e->>'reason'<>'Synthetic historical group decision')
        OR (hub.admin_training_school_group_calendar_history(super_digest,training_group,NULL)->>'latest_revision')<>'28'
        THEN RAISE EXCEPTION 'school_group_history_cross_group_or_timestamp_order'; END IF;
      BEGIN
        UPDATE hub.training_school_group_calendar SET reason='Synthetic unmatched current reason'
          WHERE group_id=training_group AND revision=28 AND changed_by=super_id;
        BEGIN
          PERFORM hub.admin_training_school_group_calendar_history(super_digest,training_group,NULL);
          RAISE EXCEPTION 'school_group_history_mismatched_head_accepted';
        EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback group history head mismatch';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback group history head mismatch' THEN RAISE; END IF;
      END;
      -- A FULL page of revisions2..26 passes size/order checks but lacks the
      -- real predecessor of its last row. Never substitute revision zero.
      INSERT INTO club.academy_groups(id,organization_id,name)
        VALUES(v_gap_group,'lefteria_fc_academy','Synthetic missing history predecessor');
      INSERT INTO hub.training_school_group_calendar(group_id,revision,mode,reason,changed_by,changed_at)
        VALUES(v_gap_group,26,'normal','Synthetic missing group predecessor',super_id,v_recorded);
      INSERT INTO hub.training_school_group_calendar_events(request_id,group_id,revision,mode,reason,actor_id,recorded_at)
        SELECT gen_random_uuid(),v_gap_group,n,'normal','Synthetic missing group predecessor',super_id,v_recorded
          FROM generate_series(2,26) n;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar_history(super_digest,v_gap_group,27);
        RAISE EXCEPTION 'school_group_history_missing_predecessor_accepted';
      EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar_history(manager_digest,training_group,NULL);
        RAISE EXCEPTION 'school_group_history_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar_history(other_digest,training_group,NULL);
        RAISE EXCEPTION 'school_group_history_other_owner_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar_history(super_digest,'missing-'||gen_random_uuid(),NULL);
        RAISE EXCEPTION 'school_group_history_unknown_group_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_group_calendar_history(super_digest,training_group,0);
        RAISE EXCEPTION 'school_group_history_zero_cursor_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      IF has_function_privilege('ci_training_cohort_scheduler','hub.admin_training_school_group_calendar_history(text,text,integer)','EXECUTE')
        OR has_function_privilege('ci_training_passing_verifier','hub.admin_training_school_group_calendar_history(text,text,integer)','EXECUTE')
        THEN RAISE EXCEPTION 'school_group_history_runtime_granted'; END IF;
      SELECT jsonb_build_array(
        (SELECT jsonb_agg(to_jsonb(r) ORDER BY group_id) FROM hub.training_school_group_calendar r),
        (SELECT jsonb_agg(to_jsonb(e) ORDER BY group_id,revision) FROM hub.training_school_group_calendar_events e),
        (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM hub.training_learner_units a),
        (SELECT count(*) FROM audit.security_events)) INTO v_before;
      PERFORM hub.admin_training_school_group_calendar_history(super_digest,training_group,NULL);
      PERFORM hub.admin_training_school_group_calendar_history(super_digest,training_group,3);
      PERFORM hub.admin_training_school_group_calendar_history(super_digest,training_other_group,NULL);
      SELECT jsonb_build_array(
        (SELECT jsonb_agg(to_jsonb(r) ORDER BY group_id) FROM hub.training_school_group_calendar r),
        (SELECT jsonb_agg(to_jsonb(e) ORDER BY group_id,revision) FROM hub.training_school_group_calendar_events e),
        (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM hub.training_learner_units a),
        (SELECT count(*) FROM audit.security_events)) INTO v_after;
      IF v_before IS DISTINCT FROM v_after THEN RAISE EXCEPTION 'school_group_history_reader_wrote_data'; END IF;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school group history fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback school group history fixture' THEN RAISE; END IF;
    END;
    -- Selected-player timing is a read of recorded native evidence, not a
    -- learner read, permission preview, or new delivery operation.
    DECLARE
      v_page jsonb;v_saved jsonb;v_before text;v_after text;v_assignment uuid;v_replacement uuid;
      v_release timestamptz:=date_trunc('second',clock_timestamp())-interval '1000 hours';
      v_case integer;v_quiz_hours integer;v_practice_hours integer;
      v_state_sql text:=$timing_state$
        SELECT md5(jsonb_build_array(
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_calendar r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_cadence r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_assessment r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_cadence_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_assessment_events e),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY group_id) FROM hub.training_school_group_calendar r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY group_id,revision) FROM hub.training_school_group_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM hub.training_learner_units a),
          (SELECT jsonb_agg(to_jsonb(c) ORDER BY assignment_id) FROM hub.training_unit_lesson_completions c),
          (SELECT jsonb_agg(to_jsonb(g) ORDER BY assignment_id) FROM hub.training_unit_assessments g),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_lesson_ready_notices n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_notice_queue n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminders n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_academy_auto_release n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_delivery_release n),
          (SELECT count(*) FROM audit.security_events))::text)
      $timing_state$;
    BEGIN
      -- A second existing synthetic player has no native enrollment. Give
      -- it only this block's canonical active geography, then roll it back.
      UPDATE club.players SET primary_academy_group_id=training_group WHERE id=defender_player;
      v_page:=hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',defender_player);
      IF v_page->>'status' IS DISTINCT FROM 'not_enrolled' OR v_page->'unit' IS DISTINCT FROM 'null'::jsonb
        THEN RAISE EXCEPTION 'player_timing_invented_enrollment'; END IF;
      v_page:=hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player);
      IF v_page->>'status' IS DISTINCT FROM 'not_assigned' OR v_page->'unit' IS DISTINCT FROM 'null'::jsonb
        OR v_page->>'player_id' IS DISTINCT FROM forward_player
        OR v_page->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy'
        OR (SELECT count(*) FROM jsonb_object_keys(v_page))<>5 OR NOT isfinite((v_page->>'evaluated_at')::timestamptz)
        THEN RAISE EXCEPTION 'player_timing_empty_projection_changed'; END IF;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_timing(manager_digest,'lefteria_fc_academy',forward_player);
        RAISE EXCEPTION 'player_timing_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_timing(other_digest,'lefteria_fc_academy',forward_player);
        RAISE EXCEPTION 'player_timing_other_owner_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc',forward_player);
        RAISE EXCEPTION 'player_timing_foreign_scope_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',' '||forward_player);
        RAISE EXCEPTION 'player_timing_bad_player_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy','missing-timing-player');
        RAISE EXCEPTION 'player_timing_missing_player_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      IF has_function_privilege('ci_training_passing_verifier','hub.read_admin_player_training_unit_timing(text,text,text)','EXECUTE')
        OR has_function_privilege('ci_training_cohort_scheduler','hub.read_admin_player_training_unit_timing(text,text,text)','EXECUTE')
        THEN RAISE EXCEPTION 'player_timing_runtime_granted'; END IF;

      FOR v_case IN 1..4 LOOP
        BEGIN
          IF v_case=2 THEN
            PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,7,168,
              'Synthetic later optional practice',gen_random_uuid());
          ELSIF v_case=3 THEN
            -- A numeric default saved at a positive revision is not initial
            -- history; assessment remains a separate band-only decision.
            PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,7,48,
              'Synthetic recorded cadence defaults',gen_random_uuid());
            PERFORM hub.admin_training_school_assessment(super_digest,'save','U10',0,672,
              'Synthetic assessment beyond cadence',gen_random_uuid());
          ELSIF v_case=4 THEN
            PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',0,14,108,
              'Synthetic separate category cadence',gen_random_uuid());
            PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,96,
              'Synthetic recorded assessment defaults',gen_random_uuid());
          END IF;
          v_quiz_hours:=CASE WHEN v_case=3 THEN 672 ELSE 96 END;
          v_practice_hours:=CASE WHEN v_case=2 THEN 168 WHEN v_case=4 THEN 108 ELSE 48 END;
          INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
            VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_assignment;
          EXECUTE v_state_sql INTO v_before;
          v_page:=hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player);
          EXECUTE v_state_sql INTO v_after;
          IF v_before IS DISTINCT FROM v_after OR v_page->>'status' IS DISTINCT FROM 'recorded'
            OR (SELECT count(*) FROM jsonb_object_keys(v_page->'unit'))<>9
            OR (SELECT count(*) FROM jsonb_object_keys(v_page->'unit'->'cadence'))<>5
            OR (SELECT count(*) FROM jsonb_object_keys(v_page->'unit'->'assessment'))<>4
            OR v_page->'unit'->>'unit_number' IS DISTINCT FROM '1'
            OR v_page->'unit'->>'lesson_completed' IS DISTINCT FROM 'false'
            OR v_page->'unit'->>'assessment_completed' IS DISTINCT FROM 'false'
            OR (v_page->'unit'->>'released_at')::timestamptz IS DISTINCT FROM v_release
            OR (v_page->'unit'->>'practice_at')::timestamptz IS DISTINCT FROM v_release+make_interval(hours=>v_practice_hours)
            OR (v_page->'unit'->>'quiz_at')::timestamptz IS DISTINCT FROM v_release+make_interval(hours=>v_quiz_hours)
            OR (v_page->'unit'->>'next_at')::timestamptz IS DISTINCT FROM v_release+make_interval(hours=>CASE WHEN v_case=4 THEN 336 ELSE 168 END)
            OR (v_page->'unit'->'cadence'->>'practice_hours')::integer IS DISTINCT FROM v_practice_hours
            OR (v_page->'unit'->'assessment'->>'quiz_hours')::integer IS DISTINCT FROM v_quiz_hours
            THEN RAISE EXCEPTION 'player_timing_recorded_projection_wrong: %',v_case; END IF;
          v_saved:=v_page->'unit';
          IF v_case=1 AND (v_saved->'cadence' IS DISTINCT FROM
              '{"next_hours":168,"practice_hours":48,"band":null,"all_revision":0,"band_revision":0}'::jsonb
            OR v_saved->'assessment' IS DISTINCT FROM '{"quiz_hours":96,"band":null,"all_revision":0,"band_revision":0}'::jsonb)
            THEN RAISE EXCEPTION 'player_timing_invented_default_band'; END IF;
          IF v_case=3 AND (v_saved->'cadence' IS DISTINCT FROM
              '{"next_hours":168,"practice_hours":48,"band":"U10","all_revision":1,"band_revision":0}'::jsonb
            OR v_saved->'assessment' IS DISTINCT FROM '{"quiz_hours":672,"band":"U10","all_revision":0,"band_revision":1}'::jsonb)
            THEN RAISE EXCEPTION 'player_timing_reset_or_independent_pin_lost'; END IF;
          IF v_case=4 AND v_saved->'assessment' IS DISTINCT FROM
            '{"quiz_hours":96,"band":"U10","all_revision":1,"band_revision":0}'::jsonb
            THEN RAISE EXCEPTION 'player_timing_assessment_reset_became_default'; END IF;

          IF v_case=1 THEN
            PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,28,168,
              'Synthetic future cadence must not retime',gen_random_uuid());
            PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,672,
              'Synthetic future assessment must not retime',gen_random_uuid());
            IF hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player)->'unit' IS DISTINCT FROM v_saved
              THEN RAISE EXCEPTION 'player_timing_read_current_rules'; END IF;
            INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
              VALUES(v_assignment,v_unit,v_release+interval '1 hour');
            INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
              VALUES(v_learner,v_unit,1,v_release,1,v_assignment,clock_timestamp()) RETURNING id INTO v_replacement;
            IF hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player)->'unit' IS DISTINCT FROM v_saved
              THEN RAISE EXCEPTION 'player_timing_replacement_inherited_completion_or_current_pins'; END IF;
            -- Source-only evidence remains readable after classification or
            -- approval changes; it never promises learner access.
            UPDATE club.players SET position='Midfielder' WHERE id=forward_player;
            PERFORM hub.admin_review_training_unit(super_digest,'withdraw',1,'U10','el','all',1,1,
              NULL,NULL,NULL,NULL,NULL,NULL,'Synthetic withdrawn recorded timing',true);
            IF hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player)->'unit' IS DISTINCT FROM v_saved
              THEN RAISE EXCEPTION 'player_timing_recomputed_live_eligibility'; END IF;
          ELSE
            INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
              VALUES(v_assignment,v_unit,v_release+interval '1 hour');
            IF v_case=3 THEN
              BEGIN
                INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
                  VALUES(v_assignment,v_unit,2,3,v_release+interval '100 hours',repeat('a',64));
                BEGIN
                  PERFORM hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player);
                  RAISE EXCEPTION 'player_timing_invalid_grade_returned';
                EXCEPTION WHEN object_not_in_prerequisite_state THEN
                  IF SQLERRM<>'training_unit_timing_unavailable' THEN RAISE; END IF;
                END;
                RAISE EXCEPTION USING ERRCODE='P7778',MESSAGE='rollback malformed timing grade';
              EXCEPTION WHEN SQLSTATE 'P7778' THEN
                IF SQLERRM<>'rollback malformed timing grade' THEN RAISE; END IF;
              END;
            END IF;
            INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
              VALUES(v_assignment,v_unit,2,3,v_release+make_interval(hours=>v_quiz_hours),repeat('a',64));
            v_page:=hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player);
            IF v_page->'unit'->>'lesson_completed' IS DISTINCT FROM 'true'
              OR v_page->'unit'->>'assessment_completed' IS DISTINCT FROM 'true'
              THEN RAISE EXCEPTION 'player_timing_own_completion_lost'; END IF;
          END IF;
          RAISE EXCEPTION USING ERRCODE='P7778',MESSAGE='rollback timing variant';
        EXCEPTION WHEN SQLSTATE 'P7778' THEN
          IF SQLERRM<>'rollback timing variant' THEN RAISE; END IF;
        END;
      END LOOP;
      UPDATE club.football_locations SET is_active=false WHERE id=training_location;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player);
        RAISE EXCEPTION 'player_timing_inactive_geography_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      UPDATE club.football_locations SET is_active=true WHERE id=training_location;
      UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=super_digest;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_timing(super_digest,'lefteria_fc_academy',forward_player);
        RAISE EXCEPTION 'player_timing_revoked_session_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback player timing fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback player timing fixture' THEN RAISE; END IF;
    END;
    -- Native unit history keeps every exact assignment, including replaced
    -- work, with one bounded page snapshot and no learner operation.
    DECLARE
      v_page jsonb;v_saved jsonb;v_expected jsonb;v_before text;v_after text;
      v_original uuid;v_previous uuid;v_next uuid;v_third uuid;v_fifth uuid;v_third_unit uuid;v_fifth_unit uuid;
      v_release timestamptz:=date_trunc('second',clock_timestamp())-interval '2000 hours';
      v_n integer;v_bad record;
      v_state_sql text:=$unit_history_state$
        SELECT md5(jsonb_build_array(
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_calendar r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_cadence r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_assessment r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_cadence_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_assessment_events e),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY group_id) FROM hub.training_school_group_calendar r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY group_id,revision) FROM hub.training_school_group_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(a) ORDER BY id) FROM hub.training_learner_units a),
          (SELECT jsonb_agg(to_jsonb(c) ORDER BY assignment_id) FROM hub.training_unit_lesson_completions c),
          (SELECT jsonb_agg(to_jsonb(g) ORDER BY assignment_id) FROM hub.training_unit_assessments g),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_lesson_ready_notices n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_notice_queue n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_quiz_reminders n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_academy_auto_release n),
          (SELECT jsonb_agg(to_jsonb(n) ORDER BY to_jsonb(n)::text) FROM hub.training_delivery_release n),
          (SELECT count(*) FROM audit.security_events))::text)
      $unit_history_state$;
    BEGIN
      UPDATE club.players SET primary_academy_group_id=training_group WHERE id=defender_player;
      v_page:=hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',defender_player,NULL,NULL);
      IF v_page->>'status' IS DISTINCT FROM 'not_enrolled' OR v_page->'entries' IS DISTINCT FROM '[]'::jsonb
        OR v_page->'next_before' IS DISTINCT FROM 'null'::jsonb
        THEN RAISE EXCEPTION 'player_history_invented_enrollment'; END IF;
      v_page:=hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
      IF v_page->>'status' IS DISTINCT FROM 'not_assigned' OR v_page->'entries' IS DISTINCT FROM '[]'::jsonb
        OR v_page->'next_before' IS DISTINCT FROM 'null'::jsonb
        OR v_page->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy'
        OR v_page->>'player_id' IS DISTINCT FROM forward_player OR (SELECT count(*) FROM jsonb_object_keys(v_page))<>6
        OR NOT isfinite((v_page->>'evaluated_at')::timestamptz)
        THEN RAISE EXCEPTION 'player_history_empty_projection_wrong'; END IF;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_history(manager_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
        RAISE EXCEPTION 'player_history_manager_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_history(other_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
        RAISE EXCEPTION 'player_history_other_owner_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc',forward_player,NULL,NULL);
        RAISE EXCEPTION 'player_history_foreign_owner_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',' '||forward_player,NULL,NULL);
        RAISE EXCEPTION 'player_history_bad_player_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy','missing-history-player',NULL,NULL);
        RAISE EXCEPTION 'player_history_missing_player_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      FOR v_bad IN SELECT * FROM (VALUES(NULL::integer,0),(1,NULL::integer),(0,0),(521,0),(1,-1)) b(unit_number,attempt) LOOP
        BEGIN
          PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,v_bad.unit_number,v_bad.attempt);
          RAISE EXCEPTION 'player_history_bad_cursor_accepted';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      END LOOP;
      IF has_function_privilege('ci_training_passing_verifier','hub.read_admin_player_training_unit_history(text,text,text,integer,integer)','EXECUTE')
        OR has_function_privilege('ci_training_cohort_scheduler','hub.read_admin_player_training_unit_history(text,text,text,integer,integer)','EXECUTE')
        THEN RAISE EXCEPTION 'player_history_runtime_granted'; END IF;

      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
        VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_original;
      INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
        VALUES(v_original,v_unit,v_release+interval '1 hour');
      v_previous:=v_original;
      FOR v_n IN 1..24 LOOP
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
          VALUES(v_learner,v_unit,1,v_release,v_n,v_previous,clock_timestamp()) RETURNING id INTO v_next;
        v_previous:=v_next;
      END LOOP;
      INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
        VALUES(v_previous,v_unit,v_release+interval '1 hour');
      INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
        VALUES(v_previous,v_unit,0,3,v_release+interval '96 hours',repeat('c',64));
      v_page:=hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
      IF v_page->>'status' IS DISTINCT FROM 'recorded' OR jsonb_array_length(v_page->'entries')<>25
        OR v_page->'next_before' IS DISTINCT FROM 'null'::jsonb
        OR v_page->'entries'->0->'assessment' IS DISTINCT FROM '{"score":0,"total":3}'::jsonb
        OR v_page->'entries'->24->>'lesson_completed' IS DISTINCT FROM 'true'
        OR v_page->'entries'->24->'assessment' IS DISTINCT FROM 'null'::jsonb
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_page->'entries') WITH ORDINALITY p(entry,n)
          WHERE (entry->>'unit_number')::integer<>1 OR (entry->>'attempt')::integer<>25-n
            OR (entry->>'released_at')::timestamptz<>v_release OR (SELECT count(*) FROM jsonb_object_keys(entry))<>5)
        THEN RAISE EXCEPTION 'player_history_terminal_25_or_own_grade_wrong'; END IF;
      IF hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,1,2147483647)->'entries'
        IS DISTINCT FROM v_page->'entries' THEN RAISE EXCEPTION 'player_history_max_cursor_not_supported'; END IF;
      v_page:=hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,1,0);
      IF v_page->>'status' IS DISTINCT FROM 'recorded' OR v_page->'entries' IS DISTINCT FROM '[]'::jsonb
        OR v_page->'next_before' IS DISTINCT FROM 'null'::jsonb
        THEN RAISE EXCEPTION 'player_history_exhaustion_became_unassigned'; END IF;

      -- Distinct actual unit versions retain legal gaps. A cursor need not
      -- name an existing tuple, and an assignment's own version owns its grade.
      FOR v_n IN SELECT n FROM (VALUES(3),(5)) numbers(n) LOOP
        INSERT INTO hub.training_unit_versions(policy_version,age_band,locale,position,unit_number,version,action,
          lesson_content_id,lesson_decision_version,quiz_id,quiz_fingerprint,objective,estimated_minutes,reviewed_by,review_reason)
          SELECT policy_version,age_band,locale,position,v_n,1,action,lesson_content_id,lesson_decision_version,
            quiz_id,quiz_fingerprint,objective,estimated_minutes,reviewed_by,'Synthetic bounded player history'
          FROM hub.training_unit_versions WHERE id=v_unit RETURNING id INTO v_next;
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_next,v_n,v_release+make_interval(hours=>v_n*168)) RETURNING id INTO v_previous;
        IF v_n=3 THEN v_third:=v_previous;v_third_unit:=v_next;
        ELSE v_fifth:=v_previous;v_fifth_unit:=v_next; END IF;
      END LOOP;
      INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
        VALUES(v_third,v_third_unit,v_release+interval '505 hours');
      -- The malformed record is SECOND, proving validation cannot be limited
      -- to the latest assignment or silently discard a corrupt older record.
      BEGIN
        INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
          VALUES(v_third,v_third_unit,20,20,v_release+interval '506 hours',repeat('d',64));
        BEGIN
          PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
          RAISE EXCEPTION 'player_history_nonfirst_invalid_grade_returned';
        EXCEPTION WHEN object_not_in_prerequisite_state THEN
          IF SQLERRM<>'training_unit_history_unavailable' THEN RAISE; END IF;
        END;
        RAISE EXCEPTION USING ERRCODE='P7778',MESSAGE='rollback malformed history grade';
      EXCEPTION WHEN SQLSTATE 'P7778' THEN
        IF SQLERRM<>'rollback malformed history grade' THEN RAISE; END IF;
      END;
      INSERT INTO hub.training_unit_assessments(assignment_id,unit_version_id,score,total,submitted_at,answer_digest)
        VALUES(v_third,v_third_unit,20,20,v_release+interval '600 hours',repeat('d',64));
      v_page:=hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
      IF jsonb_array_length(v_page->'entries')<>25 OR v_page->'next_before' IS DISTINCT FROM '{"unit_number":1,"attempt":2}'::jsonb
        OR v_page->'entries'->1->'assessment' IS DISTINCT FROM '{"score":20,"total":20}'::jsonb
        OR v_page->'entries'->0->'assessment' IS DISTINCT FROM 'null'::jsonb
        OR v_page->'entries'->2->'assessment' IS DISTINCT FROM '{"score":0,"total":3}'::jsonb
        THEN RAISE EXCEPTION 'player_history_bounded_tuple_page_wrong'; END IF;
      v_saved:=hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,1,2)->'entries';
      IF jsonb_array_length(v_saved)<>2 OR v_saved->0->>'attempt' IS DISTINCT FROM '1'
        OR v_saved->1->>'attempt' IS DISTINCT FROM '0'
        OR v_saved->0->>'lesson_completed' IS DISTINCT FROM 'false'
        OR v_saved->1->>'lesson_completed' IS DISTINCT FROM 'true'
        THEN RAISE EXCEPTION 'player_history_split_chain_inherited_evidence'; END IF;
      IF hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,4,0)->'entries'->0->>'unit_number'
        IS DISTINCT FROM '3' THEN RAISE EXCEPTION 'player_history_invented_unit_continuity'; END IF;
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
        VALUES(v_learner,v_fifth_unit,5,v_release+interval '840 hours',1,v_fifth,clock_timestamp());
      IF hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,1,2)->'entries' IS DISTINCT FROM v_saved
        OR hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL)->'entries'->0->>'attempt'
          IS DISTINCT FROM '1' THEN RAISE EXCEPTION 'player_history_new_replacement_broke_older_cursor'; END IF;
      v_expected:=hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL)->'entries';
      PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,28,168,'Synthetic history later cadence',gen_random_uuid());
      PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,672,'Synthetic history later assessment',gen_random_uuid());
      UPDATE club.players SET position='Midfielder' WHERE id=forward_player;
      PERFORM hub.admin_review_training_unit(super_digest,'withdraw',1,'U10','el','all',1,1,
        NULL,NULL,NULL,NULL,NULL,NULL,'Synthetic withdrawn history source',true);
      EXECUTE v_state_sql INTO v_before;
      IF hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL)->'entries'
        IS DISTINCT FROM v_expected THEN RAISE EXCEPTION 'player_history_recomputed_current_policy_or_source'; END IF;
      PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,1,2);
      PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,1,0);
      EXECUTE v_state_sql INTO v_after;
      IF v_before IS DISTINCT FROM v_after THEN RAISE EXCEPTION 'player_history_read_wrote_data'; END IF;
      UPDATE club.football_locations SET is_active=false WHERE id=training_location;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
        RAISE EXCEPTION 'player_history_inactive_geography_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      UPDATE club.football_locations SET is_active=true WHERE id=training_location;
      UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=super_digest;
      BEGIN
        PERFORM hub.read_admin_player_training_unit_history(super_digest,'lefteria_fc_academy',forward_player,NULL,NULL);
        RAISE EXCEPTION 'player_history_revoked_session_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback player unit history fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback player unit history fixture' THEN RAISE; END IF;
    END;
    -- Prospective cadence uses the real approved unit and authenticated
    -- learner path, with disposable historical anchors and no real player.
    DECLARE
      v_cadence jsonb;v_pinned uuid;v_replacement uuid;v_page jsonb;v_answers jsonb;v_graded jsonb;v_clock jsonb;
      v_request uuid:=gen_random_uuid();v_release timestamptz:=clock_timestamp()-interval '170 hours';
      v_done timestamptz;v_grade_time timestamptz;
    BEGIN
      v_cadence:=hub.admin_training_school_cadence(super_digest,'read',NULL,NULL,NULL,NULL,NULL,NULL);
      IF v_cadence->>'can_edit' IS DISTINCT FROM 'true' OR jsonb_array_length(v_cadence->'rules')<>8
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_cadence->'rules') r WHERE r->>'revision'<>'0' OR r->>'next_days'<>'7' OR r->>'practice_hours'<>'48')
        THEN RAISE EXCEPTION 'school_cadence_default_changed'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_cadence(manager_digest,'save','all',0,10,48,'Synthetic manager school scope',gen_random_uuid());
        RAISE EXCEPTION 'school_cadence_manager_write';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_cadence(other_digest,'read',NULL,NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_cadence_other_owner';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,6,48,'Synthetic below policy floor',gen_random_uuid());
        RAISE EXCEPTION 'school_cadence_shortened_floor';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,7,47,'Synthetic early practice invalid',gen_random_uuid());
        RAISE EXCEPTION 'school_practice_shortened_floor';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,7,169,'Synthetic excessive practice delay',gen_random_uuid());
        RAISE EXCEPTION 'school_practice_exceeds_limit';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      v_cadence:=hub.admin_training_school_cadence(super_digest,'save','all',0,10,72,'Synthetic school learning pace',v_request);
      IF hub.admin_training_school_cadence(super_digest,'save','all',0,10,72,'Synthetic school learning pace',v_request) IS DISTINCT FROM v_cadence
        OR (SELECT count(*) FROM hub.training_school_cadence_events WHERE scope='all')<>1
        THEN RAISE EXCEPTION 'school_cadence_duplicate_request'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_cadence(super_digest,'save','all',0,11,48,'Synthetic stale school setting',gen_random_uuid());
        RAISE EXCEPTION 'school_cadence_stale_revision';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',0,14,108,'Synthetic category extra practice',gen_random_uuid());
      v_cadence:=hub.admin_training_school_cadence(manager_digest,'read',NULL,NULL,NULL,NULL,NULL,NULL);
      IF v_cadence->>'can_edit' IS DISTINCT FROM 'false'
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_cadence->'rules') r WHERE r->'reason' IS DISTINCT FROM 'null'::jsonb)
        THEN RAISE EXCEPTION 'school_cadence_manager_private_reason'; END IF;
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
        VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_pinned;
      IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id=v_pinned AND school_next_hours=336 AND school_practice_hours=108
        AND school_cadence_band='U10' AND school_cadence_all_revision=1 AND school_cadence_band_revision=1)
        THEN RAISE EXCEPTION 'school_cadence_assignment_pin'; END IF;
      v_page:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'read',NULL,NULL,NULL,NULL);
      IF v_page->>'assignment_id' IS DISTINCT FROM v_pinned::text
        OR (v_page->'clock'->>'next_at')::timestamptz IS DISTINCT FROM v_release+interval '336 hours'
        OR (v_page->'clock'->>'quiz_at')::timestamptz IS DISTINCT FROM v_release+interval '96 hours'
        OR (v_page->'clock'->>'practice_at')::timestamptz IS DISTINCT FROM v_release+interval '108 hours'
        THEN RAISE EXCEPTION 'school_cadence_learner_clock'; END IF;
      PERFORM hub.admin_training_school_cadence(super_digest,'save','all',1,7,48,'Synthetic future school reset',gen_random_uuid());
      PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',1,7,48,'Synthetic future category reset',gen_random_uuid());
      -- Canonical insertion fixture for a same-week recovery chain. This
      -- tests the pin boundary only, not editorial recovery approval.
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
        VALUES(v_learner,v_unit,1,v_release,1,v_pinned,clock_timestamp()) RETURNING id INTO v_replacement;
      IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id=v_replacement AND school_next_hours=336 AND school_practice_hours=108
        AND school_cadence_band='U10' AND school_cadence_all_revision=1 AND school_cadence_band_revision=1)
        THEN RAISE EXCEPTION 'school_cadence_recovery_pin'; END IF;
      PERFORM hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
        'complete',NULL,v_replacement,v_unit);
      SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',0) ORDER BY sequence)
        INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=v_quiz_id;
      v_graded:=hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
        'submit',v_replacement,v_unit,v_answers);
      IF v_graded->>'status' IS DISTINCT FROM 'assessed'
        OR hub.advance_training_unit(training_sid,3,learner,'35799500451','player',training_exp,
          v_replacement,v_unit)->>'status' IS DISTINCT FROM 'locked'
        THEN RAISE EXCEPTION 'school_cadence_assessed_unit_advanced_early'; END IF;
      SELECT completed_at INTO STRICT v_done FROM hub.training_unit_lesson_completions WHERE assignment_id=v_replacement;
      SELECT submitted_at INTO STRICT v_grade_time FROM hub.training_unit_assessments WHERE assignment_id=v_replacement;
      v_clock:=hub.training_school_assignment_clock(v_replacement,v_done,v_grade_time,v_release+interval '335 hours 59 minutes');
      IF v_clock->>'next_ready' IS DISTINCT FROM 'false'
        OR hub.training_school_assignment_clock(v_replacement,v_done,v_grade_time,v_release+interval '336 hours')->>'next_ready' IS DISTINCT FROM 'true'
        THEN RAISE EXCEPTION 'school_cadence_elapsed_boundary'; END IF;
      UPDATE hub.training_delivery_release SET auto_academy_release_enabled=true WHERE singleton;
      INSERT INTO hub.training_academy_auto_release(learner_id,identity_id,enabled,changed_at,next_check_at)
        VALUES(v_learner,learner,true,clock_timestamp()-interval '1 minute',clock_timestamp()-interval '1 minute');
      PERFORM hub.process_due_training_academy_auto_release(50);
      IF EXISTS(SELECT 1 FROM hub.training_learner_units WHERE learner_id=v_learner AND unit_number>1)
        OR NOT EXISTS(SELECT 1 FROM hub.training_academy_auto_release WHERE learner_id=v_learner
          AND next_check_at=v_release+interval '336 hours')
        THEN RAISE EXCEPTION 'school_cadence_worker_ignored_pin'; END IF;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school cadence fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback school cadence fixture' THEN RAISE; END IF;
    END;
    -- Assessment settings are independent of cadence and apply at the
    -- immutable native assignment boundary. Real authority, strict clocks,
    -- questions and submissions are exercised with this enrolled learner.
    DECLARE
      v_settings jsonb;v_pinned uuid;v_replacement uuid;v_page jsonb;v_clock jsonb;v_answers jsonb;
      v_request uuid:=gen_random_uuid();v_release timestamptz:=clock_timestamp()-interval '170 hours';
      v_fan_learner uuid:=gen_random_uuid();v_fan_assignment uuid;v_fan_identity uuid:=gen_random_uuid();
    BEGIN
      v_settings:=hub.admin_training_school_assessment(super_digest,'read',NULL,NULL,NULL,NULL,NULL);
      IF v_settings->>'can_edit' IS DISTINCT FROM 'true' OR jsonb_array_length(v_settings->'rules')<>8
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_settings->'rules') r
          WHERE r->>'revision'<>'0' OR r->>'quiz_hours'<>'96' OR r->'reason' IS DISTINCT FROM 'null'::jsonb
            OR r->'changed_at' IS DISTINCT FROM 'null'::jsonb)
        THEN RAISE EXCEPTION 'school_assessment_default_changed'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_assessment(manager_digest,'save','all',0,120,'Synthetic manager school scope',gen_random_uuid());
        RAISE EXCEPTION 'school_assessment_manager_write';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_assessment(other_digest,'read',NULL,NULL,NULL,NULL,NULL);
        RAISE EXCEPTION 'school_assessment_other_owner';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,95,'Synthetic below policy floor',gen_random_uuid());
        RAISE EXCEPTION 'school_assessment_shortened_floor';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,673,'Synthetic excessive assessment delay',gen_random_uuid());
        RAISE EXCEPTION 'school_assessment_exceeds_limit';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      -- A later school decision must not relock already issued work or the
      -- recovery of that same issued unit. No immutable row is edited here.
      BEGIN
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_pinned;
        PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,672,'Synthetic later assessment decision',gen_random_uuid());
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
          VALUES(v_learner,v_unit,1,v_release,1,v_pinned,clock_timestamp()) RETURNING id INTO v_replacement;
        IF EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id IN (v_pinned,v_replacement)
          AND (school_assessment_hours<>96 OR school_assessment_band IS NOT NULL
            OR school_assessment_all_revision<>0 OR school_assessment_band_revision<>0))
          THEN RAISE EXCEPTION 'school_assessment_existing_assignment_retimed'; END IF;
        v_page:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'complete',NULL,v_replacement,v_unit,NULL);
        IF (v_page->'clock'->>'quiz_at')::timestamptz IS DISTINCT FROM v_release+interval '96 hours'
          OR hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
            'read',v_replacement,v_unit,NULL)->>'status' IS DISTINCT FROM 'ready'
          THEN RAISE EXCEPTION 'school_assessment_existing_questions_relocked'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback existing assessment timing';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback existing assessment timing' THEN RAISE; END IF;
      END;
      v_settings:=hub.admin_training_school_assessment(super_digest,'save','all',0,192,'Synthetic school assessment opening',v_request);
      IF hub.admin_training_school_assessment(super_digest,'save','all',0,192,'Synthetic school assessment opening',v_request) IS DISTINCT FROM v_settings
        OR (SELECT count(*) FROM hub.training_school_assessment_events WHERE scope='all')<>1
        THEN RAISE EXCEPTION 'school_assessment_duplicate_request'; END IF;
      BEGIN
        PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,193,'Synthetic school assessment opening',v_request);
        RAISE EXCEPTION 'school_assessment_replayed_different_timing';
      EXCEPTION WHEN unique_violation THEN NULL; END;
      BEGIN
        PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,216,'Synthetic stale school setting',gen_random_uuid());
        RAISE EXCEPTION 'school_assessment_stale_revision';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      PERFORM hub.admin_training_school_assessment(super_digest,'save','U10',0,240,'Synthetic category assessment opening',gen_random_uuid());
      v_settings:=hub.admin_training_school_assessment(manager_digest,'read',NULL,NULL,NULL,NULL,NULL);
      IF v_settings->>'can_edit' IS DISTINCT FROM 'false'
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_settings->'rules') r WHERE r->'reason' IS DISTINCT FROM 'null'::jsonb)
        THEN RAISE EXCEPTION 'school_assessment_manager_private_reason'; END IF;
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,
        school_assessment_hours,school_assessment_all_revision)
        VALUES(v_learner,v_unit,1,v_release,96,0) RETURNING id INTO v_pinned;
      IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id=v_pinned AND school_assessment_hours=240
        AND school_assessment_band='U10' AND school_assessment_all_revision=1 AND school_assessment_band_revision=1)
        THEN RAISE EXCEPTION 'school_assessment_assignment_pin'; END IF;
      v_clock:=hub.training_school_assignment_clock(v_pinned,v_release,NULL,v_release+interval '239 hours 59 minutes 59 seconds');
      IF (SELECT count(*) FROM jsonb_object_keys(v_clock))<>5 OR v_clock->>'quiz_ready' IS DISTINCT FROM 'false'
        OR (v_clock->>'quiz_at')::timestamptz IS DISTINCT FROM v_release+interval '240 hours'
        OR (v_clock->>'practice_at')::timestamptz IS DISTINCT FROM v_release+interval '48 hours'
        OR (v_clock->>'next_at')::timestamptz IS DISTINCT FROM v_release+interval '168 hours'
        OR hub.training_school_assignment_clock(v_pinned,v_release,NULL,v_release+interval '240 hours')->>'quiz_ready' IS DISTINCT FROM 'true'
        OR hub.training_school_assignment_clock(v_pinned,v_release,NULL,v_release+interval '240 hours 1 second')->>'quiz_ready' IS DISTINCT FROM 'true'
        OR hub.training_school_assignment_clock(v_pinned,NULL,NULL,v_release+interval '700 hours')->>'quiz_ready' IS DISTINCT FROM 'false'
        THEN RAISE EXCEPTION 'school_assessment_elapsed_boundary_or_contract'; END IF;
      BEGIN
        PERFORM hub.training_school_assignment_clock(v_pinned,v_release,v_release+interval '96 hours',v_release+interval '700 hours');
        RAISE EXCEPTION 'school_assessment_early_grade_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.training_school_assignment_clock(v_pinned,v_release+interval '241 hours',v_release+interval '240 hours',v_release+interval '700 hours');
        RAISE EXCEPTION 'school_assessment_grade_before_completion';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      IF hub.training_school_assignment_clock(v_pinned,v_release,v_release+interval '240 hours',v_release+interval '240 hours')->>'next_ready' IS DISTINCT FROM 'true'
        THEN RAISE EXCEPTION 'school_assessment_invented_successor_delay'; END IF;
      PERFORM hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
        'complete',NULL,v_pinned,v_unit);
      SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',0) ORDER BY sequence)
        INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=v_quiz_id;
      IF hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
          'read',v_pinned,v_unit,NULL) IS DISTINCT FROM '{"status":"locked"}'::jsonb
        OR hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
          'submit',v_pinned,v_unit,v_answers) IS DISTINCT FROM '{"status":"locked"}'::jsonb
        OR hub.mobile_training_assessment_feedback(training_sid,3,learner,'35799500451','player',training_exp,
          v_pinned,v_unit,v_answers) IS DISTINCT FROM '{"status":"locked"}'::jsonb
        OR EXISTS(SELECT 1 FROM hub.training_unit_assessments WHERE assignment_id=v_pinned)
        THEN RAISE EXCEPTION 'school_assessment_early_question_or_submission'; END IF;
      BEGIN
        PERFORM hub.training_unit_assessment(training_sid,1,learner,'35799500451','player',training_exp,
          'read',v_pinned,v_unit,NULL);
        RAISE EXCEPTION 'school_assessment_stale_session';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      -- A native Fan assignment must ignore Academy rules and injected pins.
      -- Fan subscription/assessment authorization is exercised separately by
      -- the existing real Fan journey; this checks its canonical timing row.
      INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at)
        VALUES(v_fan_identity,'35799500459','fan','Synthetic assessment Fan',true,'mobile',clock_timestamp());
      INSERT INTO hub.training_learners(id,organization_id,kind,fan_identity_id)
        VALUES(v_fan_learner,'lefteria_fc_academy','fan_player',v_fan_identity);
      INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
        VALUES(v_fan_learner,1,'U10','all');
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,
        school_assessment_hours,school_assessment_band,school_assessment_all_revision)
        VALUES(v_fan_learner,v_unit,1,v_release,672,'U10',1) RETURNING id INTO v_fan_assignment;
      v_clock:=hub.training_school_assignment_clock(v_fan_assignment,v_release,NULL,v_release+interval '96 hours');
      IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id=v_fan_assignment AND school_assessment_hours=96
        AND school_assessment_band IS NULL AND school_assessment_all_revision=0 AND school_assessment_band_revision=0)
        OR v_clock->>'quiz_ready' IS DISTINCT FROM 'true'
        OR (v_clock->>'quiz_at')::timestamptz IS DISTINCT FROM v_release+interval '96 hours'
        THEN RAISE EXCEPTION 'school_assessment_changed_fan_clock'; END IF;
      PERFORM hub.admin_training_school_assessment(super_digest,'save','all',1,96,'Synthetic future school reset',gen_random_uuid());
      PERFORM hub.admin_training_school_assessment(super_digest,'save','U10',1,96,'Synthetic future category reset',gen_random_uuid());
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at,attempt,replaces_assignment_id,replacement_recorded_at)
        VALUES(v_learner,v_unit,1,v_release,1,v_pinned,clock_timestamp()) RETURNING id INTO v_replacement;
      IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units WHERE id=v_replacement AND school_assessment_hours=240
        AND school_assessment_band='U10' AND school_assessment_all_revision=1 AND school_assessment_band_revision=1)
        OR hub.training_school_assessment_at(v_replacement) IS DISTINCT FROM v_release+interval '240 hours'
        THEN RAISE EXCEPTION 'school_assessment_recovery_pin'; END IF;
      BEGIN
        UPDATE hub.training_learner_units SET school_assessment_hours=96 WHERE id=v_replacement;
        RAISE EXCEPTION 'school_assessment_pin_mutated';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        UPDATE hub.training_school_assessment_events SET quiz_hours=96 WHERE request_id=v_request;
        RAISE EXCEPTION 'school_assessment_history_mutated';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school assessment settings';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback school assessment settings' THEN RAISE; END IF;
    END;
    -- Real notice workers and authenticated reminders on either side of the
    -- configured opening and its 48-hour reminder offset. Each candidate is
    -- new, past-dated synthetic evidence; no clock or immutable row is edited.
    FOR v_assessment_case IN 1..4 LOOP
      DECLARE
        v_pinned uuid;v_page jsonb;v_questions jsonb;v_grade jsonb;v_answers jsonb;v_done_at timestamptz;
        v_release timestamptz:=clock_timestamp()-CASE v_assessment_case
          WHEN 1 THEN interval '239 hours 50 minutes' WHEN 2 THEN interval '240 hours 10 minutes'
          WHEN 3 THEN interval '287 hours 50 minutes' ELSE interval '288 hours 10 minutes' END;
        v_notice_count integer;v_quiz_ready boolean:=v_assessment_case>1;v_reminder boolean:=v_assessment_case=4;
        v_notice_body jsonb;
      BEGIN
        PERFORM hub.admin_training_school_assessment(super_digest,'save','all',0,240,'Synthetic whole-school opening',gen_random_uuid());
        PERFORM hub.admin_training_school_assessment(super_digest,'save','U10',0,192,'Synthetic earlier category opening',gen_random_uuid());
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_pinned;
        IF hub.training_school_assessment_at(v_pinned) IS DISTINCT FROM v_release+interval '240 hours'
          THEN RAISE EXCEPTION 'school_assessment_global_precedence'; END IF;
        UPDATE hub.training_delivery_release SET quiz_notices_enabled=true,quiz_reminders_enabled=true WHERE singleton;
        v_page:=hub.mobile_training_delivery_with_reminders(training_sid,3,learner,'35799500451','player',training_exp,
          'set_reminders',NULL,NULL,NULL,NULL,true);
        IF (v_page->>'quiz_reminder')::boolean IS DISTINCT FROM v_reminder
          OR v_page->'clock'->>'quiz_ready' IS DISTINCT FROM 'false'
          OR hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
            'read',v_pinned,v_unit,NULL)->>'status' IS DISTINCT FROM 'locked'
          THEN RAISE EXCEPTION 'school_assessment_incomplete_lesson_reminder'; END IF;
        PERFORM hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'complete',NULL,v_pinned,v_unit,NULL);
        SELECT completed_at INTO STRICT v_done_at FROM hub.training_unit_lesson_completions WHERE assignment_id=v_pinned;
        IF NOT EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue WHERE assignment_id=v_pinned
          AND next_check_at=greatest(v_release+interval '240 hours',v_done_at) AND ready_at IS NULL AND surfaced_at IS NULL)
          THEN RAISE EXCEPTION 'school_assessment_completion_queue_clock'; END IF;
        FOR v_worker_case IN 0..1 LOOP
          BEGIN
            UPDATE hub.training_delivery_release SET academy_youth_cutoff_enabled=v_worker_case=1,
              academy_youth_cutoff_approved_by=CASE WHEN v_worker_case=1 THEN super_id END,
              academy_youth_cutoff_approved_at=CASE WHEN v_worker_case=1 THEN clock_timestamp() END WHERE singleton;
            -- A due candidate must be checked against its pin even if the
            -- queue was scheduled early; the queue date grants no readiness.
            UPDATE hub.training_quiz_notice_queue SET next_check_at=clock_timestamp()-interval '1 minute'
              WHERE assignment_id=v_pinned;
            v_notice_count:=hub.process_due_training_academy_quiz_notices(50);
            IF v_notice_count<>(CASE WHEN v_quiz_ready THEN 1 ELSE 0 END)
              OR EXISTS(SELECT 1 FROM hub.training_quiz_notice_queue WHERE assignment_id=v_pinned
                AND ((ready_at IS NOT NULL) IS DISTINCT FROM v_quiz_ready OR surfaced_at IS NOT NULL))
              THEN RAISE EXCEPTION 'school_assessment_worker_pin_gate: % / %',v_assessment_case,v_worker_case; END IF;
            v_notice_body:=hub.mobile_training_delivery_with_quiz_notice(training_sid,3,learner,'35799500451','player',training_exp,
              'read',NULL,NULL,NULL,NULL);
            IF (v_notice_body->>'quiz_ready_notice')::boolean IS DISTINCT FROM v_quiz_ready
              OR hub.process_due_training_academy_quiz_notices(50)<>0
              THEN RAISE EXCEPTION 'school_assessment_notice_delivery_or_repeat'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school assessment worker branch';
          EXCEPTION WHEN SQLSTATE 'P7777' THEN
            IF SQLERRM<>'rollback school assessment worker branch' THEN RAISE; END IF;
          END;
        END LOOP;
        v_page:=hub.mobile_training_delivery_with_reminders(training_sid,3,learner,'35799500451','player',training_exp,
          'read',NULL,NULL,NULL,NULL,NULL);
        IF (v_page->'clock'->>'quiz_ready')::boolean IS DISTINCT FROM v_quiz_ready
          OR (v_page->>'quiz_reminder')::boolean IS DISTINCT FROM v_reminder
          THEN RAISE EXCEPTION 'school_assessment_reminder_elapsed_boundary'; END IF;
        PERFORM hub.mobile_training_delivery_with_reminders(training_sid,3,learner,'35799500451','player',training_exp,
          'read',NULL,NULL,NULL,NULL,NULL);
        IF (SELECT count(*) FROM hub.training_quiz_reminders WHERE learner_id=v_learner AND unit_number=1)
          <>(CASE WHEN v_reminder THEN 1 ELSE 0 END)
          THEN RAISE EXCEPTION 'school_assessment_reminder_duplicate'; END IF;
        v_questions:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'assessment',NULL,v_pinned,v_unit,NULL);
        SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',0) ORDER BY sequence)
          INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=v_quiz_id;
        IF NOT v_quiz_ready THEN
          IF v_questions IS DISTINCT FROM '{"status":"locked"}'::jsonb
            OR hub.mobile_training_assessment_feedback(training_sid,3,learner,'35799500451','player',training_exp,
              v_pinned,v_unit,v_answers) IS DISTINCT FROM '{"status":"locked"}'::jsonb
            THEN RAISE EXCEPTION 'school_assessment_early_api_payload'; END IF;
        ELSE
          IF v_questions->>'status' IS DISTINCT FROM 'ready' OR jsonb_array_length(v_questions->'questions')<>3
            OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_questions->'questions') q WHERE q?'correct_index' OR q?'explanation')
            THEN RAISE EXCEPTION 'school_assessment_question_disclosure'; END IF;
          PERFORM hub.admin_training_school_assessment(super_digest,'save','all',1,672,'Synthetic future assessment delay',gen_random_uuid());
          v_grade:=hub.mobile_training_assessment_feedback(training_sid,3,learner,'35799500451','player',training_exp,
            v_pinned,v_unit,v_answers);
          IF v_grade->>'status' IS DISTINCT FROM 'assessed' OR jsonb_array_length(v_grade->'feedback')<>3
            OR (v_grade->>'submitted_at')::timestamptz<v_release+interval '240 hours'
            OR hub.mobile_training_assessment_feedback(training_sid,3,learner,'35799500451','player',training_exp,
              v_pinned,v_unit,v_answers) IS DISTINCT FROM v_grade
            THEN RAISE EXCEPTION 'school_assessment_submit_or_replay'; END IF;
          v_page:=hub.mobile_training_delivery_with_reminders(training_sid,3,learner,'35799500451','player',training_exp,
            'read',NULL,NULL,NULL,NULL,NULL);
          IF v_page->'clock'->>'next_ready' IS DISTINCT FROM 'true'
            OR v_page->>'quiz_reminder' IS DISTINCT FROM 'false'
            OR v_page->>'quiz_ready_notice' IS DISTINCT FROM 'false'
            THEN RAISE EXCEPTION 'school_assessment_completed_progress_or_reminder'; END IF;
        END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school assessment boundary fixture';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback school assessment boundary fixture' THEN RAISE; END IF;
      END;
    END LOOP;
    -- Separate optional practice availability from assessment/progression.
    -- Each synthetic case rolls back, so no artificial assignment or run
    -- survives to the original learning journey below. Test the real server
    -- clock and authorized run API on both sides of the pinned boundary.
    FOR v_practice_case IN 1..2 LOOP
      DECLARE
        v_practice_assignment uuid;v_practice_run uuid;v_practice_page jsonb;v_practice_reply jsonb;
        v_practice_request uuid:=gen_random_uuid();
        v_practice_release timestamptz:=clock_timestamp()-
          CASE WHEN v_practice_case=1 THEN interval '107 hours 50 minutes' ELSE interval '108 hours 10 minutes' END;
      BEGIN
        PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',0,7,108,
          'Synthetic optional practice delay',gen_random_uuid());
        INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
          VALUES(v_learner,v_unit,1,v_practice_release) RETURNING id INTO v_practice_assignment;
        UPDATE hub.training_delivery_release SET passing_game_enabled=true WHERE singleton;
        PERFORM hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
          'complete',NULL,v_practice_assignment,v_unit);
        v_practice_page:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'read',NULL,NULL,NULL,NULL);
        IF (v_practice_page->'clock'->>'practice_at')::timestamptz IS DISTINCT FROM v_practice_release+interval '108 hours'
          OR (v_practice_page->'clock'->>'quiz_at')::timestamptz IS DISTINCT FROM v_practice_release+interval '96 hours'
          OR hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
            'read',v_practice_assignment,v_unit,NULL)->>'status' IS DISTINCT FROM 'ready'
          THEN RAISE EXCEPTION 'school_practice_changed_quiz_or_clock'; END IF;
        IF v_practice_case=1 THEN
          PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',1,7,48,
            'Synthetic future earlier practice',gen_random_uuid());
          IF hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
              'start',v_practice_assignment,v_unit,v_practice_request,NULL)->>'status' IS DISTINCT FROM 'locked'
            OR hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp)
              ->>'status' IS DISTINCT FROM 'current_unit_first'
            OR EXISTS(SELECT 1 FROM hub.training_passing_runs WHERE assignment_id=v_practice_assignment)
            THEN RAISE EXCEPTION 'school_practice_opened_before_pinned_time'; END IF;
        ELSE
          v_practice_reply:=hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
            'start',v_practice_assignment,v_unit,v_practice_request,NULL);
          v_practice_run:=(v_practice_reply->>'run_id')::uuid;
          IF v_practice_reply->>'status' IS DISTINCT FROM 'issued' OR v_practice_run IS NULL
            THEN RAISE EXCEPTION 'school_practice_not_open_after_pinned_time'; END IF;
          PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',1,7,168,
            'Synthetic future later practice',gen_random_uuid());
          IF hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
              'read',v_practice_assignment,v_unit,NULL,v_practice_run) IS DISTINCT FROM v_practice_reply
            THEN RAISE EXCEPTION 'school_practice_relocked_issued_run'; END IF;
        END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school practice fixture';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback school practice fixture' THEN RAISE; END IF;
      END;
    END LOOP;
    -- Isolated past-release fixture tests elapsed time without changing the
    -- real clock, weakening immutable triggers or accepting a client date.
    DECLARE
      v_old_assignment uuid;v_second_content uuid:=gen_random_uuid();v_second_revision uuid:=gen_random_uuid();
      v_second_quiz uuid:=gen_random_uuid();v_second_unit uuid;v_second_assignment uuid;
      v_answers jsonb;v_reordered jsonb;v_grade jsonb;v_retry jsonb;v_page jsonb;
      v_release timestamptz:=clock_timestamp()-interval '170 hours';
      v_game_request uuid:=gen_random_uuid();v_run uuid;v_game jsonb;v_game_retry jsonb;
    BEGIN
      INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
        VALUES(v_learner,v_unit,1,v_release) RETURNING id INTO v_old_assignment;
      -- Read recorded decisions without changing the existing assignment or
      -- any setting/evidence. All synthetic history, including deliberately
      -- incomplete streams, is contained in this rollback-only subtransaction.
      DECLARE
        v_kind text;v_history jsonb;v_first_page jsonb;v_older jsonb;v_initial jsonb;
        v_reason text;v_request uuid;v_index integer;v_cursor integer;
        v_state_before jsonb;v_state_after jsonb;
        v_recorded timestamptz:=date_trunc('second',clock_timestamp())-interval '60 days';
      BEGIN
        FOREACH v_kind IN ARRAY ARRAY['calendar','cadence','assessment'] LOOP
          v_initial:=CASE v_kind
            WHEN 'calendar' THEN '{"mode":"normal","not_before":null}'::jsonb
            WHEN 'cadence' THEN '{"next_days":7,"practice_hours":48}'::jsonb
            ELSE '{"quiz_hours":96}'::jsonb END;
          v_history:=hub.admin_training_school_settings_history(super_digest,v_kind,'U10',NULL);
          IF (SELECT count(*) FROM jsonb_object_keys(v_history))<>8
            OR v_history->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy'
            OR v_history->>'kind' IS DISTINCT FROM v_kind OR v_history->>'scope' IS DISTINCT FROM 'U10'
            OR v_history->>'can_view_reasons' IS DISTINCT FROM 'true'
            OR v_history->>'latest_revision' IS DISTINCT FROM '0'
            OR v_history->'initial_values' IS DISTINCT FROM v_initial
            OR v_history->'entries' IS DISTINCT FROM '[]'::jsonb
            OR v_history->'next_before_revision' IS DISTINCT FROM 'null'::jsonb
            THEN RAISE EXCEPTION 'school_history_default_projection: %',v_kind; END IF;

          FOR v_index IN 1..27 LOOP
            v_request:=gen_random_uuid();v_reason:='Synthetic school history decision '||v_index;
            IF v_kind='calendar' THEN
              PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',v_index-1,
                CASE WHEN v_index%2=1 THEN 'paused' ELSE 'normal' END,NULL,v_reason,v_request);
            ELSIF v_kind='cadence' THEN
              PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',v_index-1,
                7+v_index%22,48+24*(v_index%6),v_reason,v_request);
            ELSE
              PERFORM hub.admin_training_school_assessment(super_digest,'save','U10',v_index-1,
                96+4*v_index,v_reason,v_request);
            END IF;
          END LOOP;
          -- Replay the actual last write. It must remain one recorded decision.
          IF v_kind='calendar' THEN
            PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',26,'paused',NULL,v_reason,v_request);
          ELSIF v_kind='cadence' THEN
            PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',26,12,120,v_reason,v_request);
          ELSE
            PERFORM hub.admin_training_school_assessment(super_digest,'save','U10',26,204,v_reason,v_request);
          END IF;
          v_first_page:=hub.admin_training_school_settings_history(super_digest,v_kind,'U10',NULL);
          IF v_first_page->>'latest_revision' IS DISTINCT FROM '27'
            OR jsonb_array_length(v_first_page->'entries')<>25
            OR v_first_page->>'next_before_revision' IS DISTINCT FROM '3'
            OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_first_page->'entries') WITH ORDINALITY p(value,position)
              WHERE (p.value->>'revision')::integer<>28-p.position
                OR (SELECT count(*) FROM jsonb_object_keys(p.value))<>5
                OR p.value->>'reason' IS DISTINCT FROM 'Synthetic school history decision '||(28-p.position))
            THEN RAISE EXCEPTION 'school_history_revision_page_or_replay: %',v_kind; END IF;
          v_cursor:=(v_first_page->>'next_before_revision')::integer;

          -- A reset is a real new revision, even though its values equal the
          -- initial baseline. It cannot enter a previously bounded older page.
          IF v_kind='calendar' THEN
            PERFORM hub.admin_training_school_calendar(super_digest,'save','U10',27,'normal',NULL,
              'Synthetic history reset to initial values',gen_random_uuid());
          ELSIF v_kind='cadence' THEN
            PERFORM hub.admin_training_school_cadence(super_digest,'save','U10',27,7,48,
              'Synthetic history reset to initial values',gen_random_uuid());
          ELSE
            PERFORM hub.admin_training_school_assessment(super_digest,'save','U10',27,96,
              'Synthetic history reset to initial values',gen_random_uuid());
          END IF;
          v_older:=hub.admin_training_school_settings_history(super_digest,v_kind,'U10',v_cursor);
          v_history:=hub.admin_training_school_settings_history(super_digest,v_kind,'U10',NULL);
          IF v_older->>'latest_revision' IS DISTINCT FROM '28'
            OR jsonb_array_length(v_older->'entries')<>2
            OR v_older->'entries'->0->>'revision' IS DISTINCT FROM '2'
            OR v_older->'entries'->1->>'revision' IS DISTINCT FROM '1'
            OR v_older->'next_before_revision' IS DISTINCT FROM 'null'::jsonb
            OR v_first_page->'entries'->24->'before' IS DISTINCT FROM v_older->'entries'->0->'after'
            OR v_older->'entries'->0->'before' IS DISTINCT FROM v_older->'entries'->1->'after'
            OR v_older->'entries'->1->'before' IS DISTINCT FROM v_initial
            OR v_history->'entries'->0->>'revision' IS DISTINCT FROM '28'
            OR v_history->'entries'->0->'after' IS DISTINCT FROM v_initial
            OR v_history->'entries'->0->'before' IS DISTINCT FROM v_first_page->'entries'->0->'after'
            THEN RAISE EXCEPTION 'school_history_page_predecessor_or_intervening_reset: %',v_kind; END IF;
          IF hub.admin_training_school_settings_history(super_digest,v_kind,'U10',1)->'entries' IS DISTINCT FROM '[]'::jsonb
            OR hub.admin_training_school_settings_history(super_digest,v_kind,'U10',2147483646) IS DISTINCT FROM v_history
            OR hub.admin_training_school_settings_history(super_digest,v_kind,'all',NULL)->>'latest_revision' IS DISTINCT FROM '0'
            THEN RAISE EXCEPTION 'school_history_cursor_or_scope_isolation: %',v_kind; END IF;
          v_history:=hub.admin_training_school_settings_history(manager_digest,v_kind,'U10',NULL);
          IF v_history->>'can_view_reasons' IS DISTINCT FROM 'false'
            OR jsonb_array_length(v_history->'entries')<>25
            OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_history->'entries') e
              WHERE e->'reason' IS DISTINCT FROM 'null'::jsonb OR (SELECT count(*) FROM jsonb_object_keys(e))<>5)
            THEN RAISE EXCEPTION 'school_history_manager_private_reason: %',v_kind; END IF;
        END LOOP;

        -- Owner-only synthetic records exercise historical dates and equal or
        -- backward wall-clock instants, without mutating immutable events or
        -- weakening triggers. Ordering must use revision, not recorded_at.
        INSERT INTO hub.training_school_calendar_events(request_id,scope,revision,mode,not_before,reason,actor_id,recorded_at)
          SELECT gen_random_uuid(),'U12',n,CASE WHEN n=1 THEN 'not_before' ELSE 'normal' END,
            CASE WHEN n=1 THEN v_recorded+interval '1 day' END,'Synthetic historical calendar decision',super_id,
            v_recorded-CASE WHEN n=3 THEN interval '1 day' ELSE interval '0 days' END FROM generate_series(1,3) n;
        UPDATE hub.training_school_calendar SET revision=3,mode='normal',not_before=NULL,
          reason='Synthetic historical calendar decision',changed_by=super_id,changed_at=v_recorded-interval '1 day' WHERE scope='U12';
        INSERT INTO hub.training_school_cadence_events(request_id,scope,revision,next_days,practice_hours,reason,actor_id,recorded_at)
          SELECT gen_random_uuid(),'U12',n,7+n,48,'Synthetic historical cadence decision',super_id,
            v_recorded-CASE WHEN n=3 THEN interval '1 day' ELSE interval '0 days' END FROM generate_series(1,3) n;
        UPDATE hub.training_school_cadence SET revision=3,next_days=10,practice_hours=48,
          reason='Synthetic historical cadence decision',changed_by=super_id,changed_at=v_recorded-interval '1 day' WHERE scope='U12';
        INSERT INTO hub.training_school_assessment_events(request_id,scope,revision,quiz_hours,reason,actor_id,recorded_at)
          SELECT gen_random_uuid(),'U12',n,96+24*n,'Synthetic historical assessment decision',super_id,
            v_recorded-CASE WHEN n=3 THEN interval '1 day' ELSE interval '0 days' END FROM generate_series(1,3) n;
        UPDATE hub.training_school_assessment SET revision=3,quiz_hours=168,
          reason='Synthetic historical assessment decision',changed_by=super_id,changed_at=v_recorded-interval '1 day' WHERE scope='U12';
        FOREACH v_kind IN ARRAY ARRAY['calendar','cadence','assessment'] LOOP
          v_history:=hub.admin_training_school_settings_history(super_digest,v_kind,'U12',NULL);
          IF jsonb_array_length(v_history->'entries')<>3
            OR v_history->'entries'->0->>'revision' IS DISTINCT FROM '3'
            OR v_history->'entries'->1->>'revision' IS DISTINCT FROM '2'
            OR v_history->'entries'->2->>'revision' IS DISTINCT FROM '1'
            OR (v_history->'entries'->0->>'recorded_at')::timestamptz<>v_recorded-interval '1 day'
            OR v_history->'entries'->1->>'recorded_at' IS DISTINCT FROM v_history->'entries'->2->>'recorded_at'
            OR (v_kind='calendar' AND (v_history->'entries'->2->'after'->>'not_before')::timestamptz<>v_recorded+interval '1 day')
            THEN RAISE EXCEPTION 'school_history_used_wall_clock_order_or_rejected_past: %',v_kind; END IF;
        END LOOP;

        -- This full 25-row page is contiguous (26..2); only its last row's
        -- predecessor is missing. Count/order checks alone cannot reject it,
        -- and revision zero must never substitute for the missing revision 1.
        -- No immutable event is deleted to create this synthetic corruption.
        INSERT INTO hub.training_school_calendar_events(request_id,scope,revision,mode,reason,actor_id,recorded_at)
          SELECT gen_random_uuid(),'U14',n,'normal','Synthetic missing calendar predecessor',super_id,v_recorded
            FROM generate_series(2,26) n;
        UPDATE hub.training_school_calendar SET revision=26,mode='normal',not_before=NULL,
          reason='Synthetic missing calendar predecessor',changed_by=super_id,changed_at=v_recorded WHERE scope='U14';
        INSERT INTO hub.training_school_cadence_events(request_id,scope,revision,next_days,practice_hours,reason,actor_id,recorded_at)
          SELECT gen_random_uuid(),'U14',n,7,48,'Synthetic missing cadence predecessor',super_id,v_recorded
            FROM generate_series(2,26) n;
        UPDATE hub.training_school_cadence SET revision=26,next_days=7,practice_hours=48,
          reason='Synthetic missing cadence predecessor',changed_by=super_id,changed_at=v_recorded WHERE scope='U14';
        INSERT INTO hub.training_school_assessment_events(request_id,scope,revision,quiz_hours,reason,actor_id,recorded_at)
          SELECT gen_random_uuid(),'U14',n,96,'Synthetic missing assessment predecessor',super_id,v_recorded
            FROM generate_series(2,26) n;
        UPDATE hub.training_school_assessment SET revision=26,quiz_hours=96,
          reason='Synthetic missing assessment predecessor',changed_by=super_id,changed_at=v_recorded WHERE scope='U14';
        FOREACH v_kind IN ARRAY ARRAY['calendar','cadence','assessment'] LOOP
          BEGIN
            PERFORM hub.admin_training_school_settings_history(super_digest,v_kind,'U14',27);
            RAISE EXCEPTION 'school_history_fabricated_missing_predecessor: %',v_kind;
          EXCEPTION WHEN object_not_in_prerequisite_state THEN
            IF SQLERRM<>'training_school_settings_history_unavailable' THEN RAISE; END IF;
          END;
        END LOOP;
        -- A matching page must also have a coherent current head. Read-only
        -- validation must not repair or hide evidence with a mismatched head.
        BEGIN
          UPDATE hub.training_school_assessment SET quiz_hours=192 WHERE scope='U10';
          BEGIN
            PERFORM hub.admin_training_school_settings_history(super_digest,'assessment','U10',3);
            RAISE EXCEPTION 'school_history_inconsistent_head_accepted';
          EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
          RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback inconsistent history head';
        EXCEPTION WHEN SQLSTATE 'P7777' THEN
          IF SQLERRM<>'rollback inconsistent history head' THEN RAISE; END IF;
        END;

        FOREACH v_cursor IN ARRAY ARRAY[-1,0,2147483647] LOOP
          BEGIN
            PERFORM hub.admin_training_school_settings_history(super_digest,'assessment','U10',v_cursor);
            RAISE EXCEPTION 'school_history_invalid_cursor_accepted';
          EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        END LOOP;
        BEGIN
          PERFORM hub.admin_training_school_settings_history(super_digest,'Calendar','U10',NULL);
          RAISE EXCEPTION 'school_history_noncanonical_kind_accepted';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        BEGIN
          PERFORM hub.admin_training_school_settings_history(super_digest,'calendar','u10',NULL);
          RAISE EXCEPTION 'school_history_noncanonical_scope_accepted';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        BEGIN
          PERFORM hub.admin_training_school_settings_history(super_digest,NULL,'all',NULL);
          RAISE EXCEPTION 'school_history_missing_kind_accepted';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        BEGIN
          PERFORM hub.admin_training_school_settings_history(other_digest,'calendar','all',NULL);
          RAISE EXCEPTION 'school_history_other_organization_accepted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM hub.admin_training_school_settings_history(repeat('0',64),'calendar','all',NULL);
          RAISE EXCEPTION 'school_history_unknown_session_accepted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        SET LOCAL ROLE ci_training_cohort_scheduler;
        BEGIN
          PERFORM hub.admin_training_school_settings_history(super_digest,'calendar','all',NULL);
          RAISE EXCEPTION 'school_history_worker_granted_admin_reader';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        RESET ROLE;
        BEGIN
          UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=manager_digest;
          BEGIN
            PERFORM hub.admin_training_school_settings_history(manager_digest,'calendar','U10',3);
            RAISE EXCEPTION 'school_history_revoked_session_read_older_page';
          EXCEPTION WHEN insufficient_privilege THEN NULL; END;
          RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback history session revocation';
        EXCEPTION WHEN SQLSTATE 'P7777' THEN
          IF SQLERRM<>'rollback history session revocation' THEN RAISE; END IF;
        END;

        SELECT jsonb_build_array(
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_calendar r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_cadence r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_assessment r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_cadence_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_assessment_events e),
          (SELECT to_jsonb(a) FROM hub.training_learner_units a WHERE id=v_old_assignment),
          (SELECT count(*) FROM audit.security_events)) INTO v_state_before;
        FOREACH v_kind IN ARRAY ARRAY['calendar','cadence','assessment'] LOOP
          PERFORM hub.admin_training_school_settings_history(super_digest,v_kind,'U10',NULL);
          PERFORM hub.admin_training_school_settings_history(manager_digest,v_kind,'U12',2);
        END LOOP;
        SELECT jsonb_build_array(
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_calendar r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_cadence r),
          (SELECT jsonb_agg(to_jsonb(r) ORDER BY scope) FROM hub.training_school_assessment r),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_calendar_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_cadence_events e),
          (SELECT jsonb_agg(to_jsonb(e) ORDER BY scope,revision) FROM hub.training_school_assessment_events e),
          (SELECT to_jsonb(a) FROM hub.training_learner_units a WHERE id=v_old_assignment),
          (SELECT count(*) FROM audit.security_events)) INTO v_state_after;
        IF v_state_after IS DISTINCT FROM v_state_before
          THEN RAISE EXCEPTION 'school_history_reader_changed_evidence_or_assignment'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school settings history';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback school settings history' THEN RAISE; END IF;
      END;
      BEGIN
        PERFORM hub.admin_training_school_calendar(super_digest,'save','all',0,'paused',NULL,'Synthetic pause after assignment',gen_random_uuid());
        IF hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
          'read',NULL,NULL,NULL,NULL)->>'assignment_id' IS DISTINCT FROM v_old_assignment::text
          THEN RAISE EXCEPTION 'training_school_calendar_existing_assignment_hidden'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback school calendar existing assignment check';
      EXCEPTION WHEN SQLSTATE 'P7777' THEN
        IF SQLERRM<>'rollback school calendar existing assignment check' THEN RAISE; END IF;
      END;
      BEGIN
        PERFORM hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
          'start',v_old_assignment,v_unit,v_game_request,NULL);
        RAISE EXCEPTION 'training_game_default_gate_open';
      EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
      UPDATE hub.training_delivery_release SET passing_game_enabled=true WHERE singleton;
      v_game:=hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
        'start',v_old_assignment,v_unit,v_game_request,NULL);
      v_run:=(v_game->>'run_id')::uuid;
      IF v_game->>'status' IS DISTINCT FROM 'issued' OR v_run IS NULL
        OR v_game->>'scenario_version_id' IS DISTINCT FROM v_scenario_version::text
        OR v_game->'definition' IS DISTINCT FROM v_definition OR v_game->>'fingerprint' IS DISTINCT FROM v_scenario_hash
        OR (v_game->>'expires_at')::timestamptz>(v_game->>'issued_at')::timestamptz+interval '15 minutes'
        OR (v_game->>'expires_at')::timestamptz>training_exp
        THEN RAISE EXCEPTION 'training_game_run_projection_wrong'; END IF;
      v_game_retry:=hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
        'start',v_old_assignment,v_unit,v_game_request,NULL);
      IF v_game_retry IS DISTINCT FROM v_game OR hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
        'read',v_old_assignment,v_unit,NULL,v_run) IS DISTINCT FROM v_game
        OR hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
        'start',v_old_assignment,v_unit,gen_random_uuid(),NULL)->>'status' IS DISTINCT FROM 'run_in_progress'
        THEN RAISE EXCEPTION 'training_game_run_retry_or_concurrency_wrong'; END IF;
      BEGIN
        PERFORM hub.training_passing_run(training_sid,1,learner,'35799500451','player',training_exp,
          'read',v_old_assignment,v_unit,NULL,v_run);
        RAISE EXCEPTION 'training_game_stale_session_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
          'read',gen_random_uuid(),v_unit,NULL,v_run);
        RAISE EXCEPTION 'training_game_foreign_assignment_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
          'read',v_old_assignment,v_unit,NULL,gen_random_uuid());
        RAISE EXCEPTION 'training_game_foreign_run_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        DELETE FROM hub.training_passing_runs WHERE id=v_run;
        RAISE EXCEPTION 'training_game_run_history_deleted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      -- A withdrawn scenario must not be replayable; roll back the
      -- synthetic withdrawal to preserve later independent fixture checks.
      BEGIN
        PERFORM hub.admin_review_training_passing_scenario(super_digest,'withdraw',v_scenario,1,NULL,NULL,NULL,NULL,
          NULL,NULL,NULL,v_scenario_hash,NULL,NULL,v_reason,true);
        IF hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
          'read',v_old_assignment,v_unit,NULL,v_run)->>'status' IS DISTINCT FROM 'no_approved_scenario'
          THEN RAISE EXCEPTION 'training_game_withdrawn_scenario_visible'; END IF;
        RAISE EXCEPTION USING ERRCODE='P7790',MESSAGE='rollback synthetic scenario withdrawal';
      EXCEPTION WHEN SQLSTATE 'P7790' THEN NULL; END;
      -- The actual restricted role can read only issued authority, not
      -- issue runs or access raw identity/result tables.
      SET LOCAL ROLE ci_training_passing_verifier;
      IF hub.read_training_passing_verifier_authority(training_sid,3,learner,'35799500451','player',training_exp,
        v_old_assignment,v_unit,v_run) IS DISTINCT FROM v_game
        THEN RAISE EXCEPTION 'verifier_authority_projection_wrong'; END IF;
      BEGIN
        PERFORM hub.read_training_passing_verifier_authority(training_sid,1,learner,'35799500451','player',training_exp,
          v_old_assignment,v_unit,v_run);
        RAISE EXCEPTION 'verifier_stale_session_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
          'start',v_old_assignment,v_unit,gen_random_uuid(),NULL);
        RAISE EXCEPTION 'verifier_can_issue_run';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM 1 FROM hub.training_passing_results;
        RAISE EXCEPTION 'verifier_can_read_raw_results';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RESET ROLE;
      -- Synthetic summary: SQL tests the closure boundary, not .NET replay.
      -- Use an exact two-tick intercepted run; never fake client wall time.
      PERFORM pg_sleep(0.21);
      BEGIN
        PERFORM hub.record_training_passing_result(training_sid,3,learner,'35799500451','player',training_exp,
          v_old_assignment,v_unit,v_run,v_scenario_version,v_scenario_hash,repeat('a',64),1,2,1,1,0,2,2);
        RAISE EXCEPTION 'training_game_incomplete_result_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.record_training_passing_result(training_sid,3,learner,'35799500451','player',training_exp,
          v_old_assignment,v_unit,v_run,v_scenario_version,repeat('b',64),repeat('a',64),1,2,1,0,1,0,0);
        RAISE EXCEPTION 'training_game_wrong_source_result_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.record_training_passing_result(training_sid,1,learner,'35799500451','player',training_exp,
          v_old_assignment,v_unit,v_run,v_scenario_version,v_scenario_hash,repeat('a',64),1,2,1,0,1,0,0);
        RAISE EXCEPTION 'training_game_stale_result_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      SET LOCAL ROLE ci_training_passing_verifier;
      v_game:=hub.record_training_passing_result(training_sid,3,learner,'35799500451','player',training_exp,
        v_old_assignment,v_unit,v_run,v_scenario_version,v_scenario_hash,repeat('a',64),1,2,1,0,1,0,0);
      IF v_game->>'status' IS DISTINCT FROM 'completed' OR v_game->>'intercepted' IS DISTINCT FROM '1'
        OR v_game->>'decision_points' IS DISTINCT FROM '0' OR v_game->>'execution_points' IS DISTINCT FROM '0'
        OR v_game ? 'command_digest'
        THEN RAISE EXCEPTION 'training_game_result_projection_wrong'; END IF;
      v_game_retry:=hub.record_training_passing_result(training_sid,3,learner,'35799500451','player',training_exp,
        v_old_assignment,v_unit,v_run,v_scenario_version,v_scenario_hash,repeat('a',64),1,2,1,0,1,0,0);
      IF v_game_retry IS DISTINCT FROM v_game THEN RAISE EXCEPTION 'training_game_result_retry_reset'; END IF;
      RESET ROLE;
      -- The recommendation engine does not classify one mistake as a
      -- repeated weakness, nor recommend practice ahead of the lesson.
      IF hub.training_passing_focus_v1(1,1)<>'none'
        OR hub.training_passing_focus_v1(2,2)<>'passing_decisions'
        OR hub.training_passing_focus_v1(1,2)<>'passing_execution'
        OR hub.training_passing_focus_v1(0,0)<>'none'
        THEN RAISE EXCEPTION 'training_passing_focus_policy_wrong'; END IF;
      v_game_retry:=hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp);
      IF v_game_retry IS DISTINCT FROM jsonb_build_object('status','current_unit_first','policy_version',1)
        THEN RAISE EXCEPTION 'training_recommendation_bypassed_lesson'; END IF;
      BEGIN
        PERFORM hub.read_training_passing_recommendation(training_sid,1,learner,'35799500451','player',training_exp);
        RAISE EXCEPTION 'training_recommendation_stale_session_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      SET LOCAL ROLE ci_training_passing_verifier;
      BEGIN
        PERFORM hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp);
        RAISE EXCEPTION 'training_recommendation_verifier_access';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RESET ROLE;
      -- Historical evidence is available only through the owner projection.
      -- A single interception is an insufficient sample, not a zero rating.
      v_game_retry:=hub.read_training_passing_history(training_sid,3,learner,'35799500451','player',training_exp);
      IF v_game_retry->>'status' IS DISTINCT FROM 'available'
        OR jsonb_array_length(v_game_retry->'samples')<>1
        OR v_game_retry->'samples'->0->>'scenario_version_id' IS DISTINCT FROM v_scenario_version::text
        OR v_game_retry->'samples'->0->>'completed_runs' IS DISTINCT FROM '1'
        OR v_game_retry->'samples'->0->>'opportunities' IS DISTINCT FROM '1'
        OR v_game_retry->'samples'->0->>'intercepted' IS DISTINCT FROM '1'
        OR v_game_retry->'samples'->0->>'evidence_status' IS DISTINCT FROM 'insufficient'
        OR v_game_retry->'samples'->0->'decision_percent' IS DISTINCT FROM 'null'::jsonb
        OR v_game_retry->'samples'->0->'execution_percent' IS DISTINCT FROM 'null'::jsonb
        OR v_game_retry::text LIKE '%command_digest%' OR v_game_retry::text LIKE '%learner_id%'
        THEN RAISE EXCEPTION 'training_game_history_projection_wrong'; END IF;
      BEGIN
        PERFORM hub.read_training_passing_history(training_sid,1,learner,'35799500451','player',training_exp);
        RAISE EXCEPTION 'training_game_history_stale_session_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      BEGIN
        PERFORM hub.read_training_passing_history(training_sid,3,gen_random_uuid(),'35799500451','player',training_exp);
        RAISE EXCEPTION 'training_game_history_foreign_identity_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      SET LOCAL ROLE ci_training_passing_verifier;
      BEGIN
        PERFORM hub.read_training_passing_history(training_sid,3,learner,'35799500451','player',training_exp);
        RAISE EXCEPTION 'training_game_history_verifier_access';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RESET ROLE;
      BEGIN
        PERFORM hub.record_training_passing_result(training_sid,3,learner,'35799500451','player',training_exp,
          v_old_assignment,v_unit,v_run,v_scenario_version,v_scenario_hash,repeat('b',64),1,2,1,0,1,0,0);
        RAISE EXCEPTION 'training_game_changed_result_digest_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      BEGIN
        UPDATE hub.training_passing_results SET decision_points=2 WHERE run_id=v_run;
        RAISE EXCEPTION 'training_game_result_history_mutated';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      v_game_retry:=hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
        'start',v_old_assignment,v_unit,gen_random_uuid(),NULL);
      IF v_game_retry->>'status' IS DISTINCT FROM 'issued' OR v_game_retry->>'run_id' IS NOT DISTINCT FROM v_run::text
        THEN RAISE EXCEPTION 'training_game_closed_run_blocks_practice'; END IF;
      SELECT jsonb_agg(jsonb_build_object('question_id',id,'selected_index',1) ORDER BY sequence)
        INTO v_answers FROM hub.player_quiz_questions WHERE quiz_id=v_quiz_id;
      IF hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
        'read',v_old_assignment,v_unit,NULL)->>'status' IS DISTINCT FROM 'locked'
        OR hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
        'submit',v_old_assignment,v_unit,v_answers)->>'status' IS DISTINCT FROM 'locked'
        OR hub.advance_training_unit(training_sid,3,learner,'35799500451','player',training_exp,
        v_old_assignment,v_unit)->>'status' IS DISTINCT FROM 'locked'
        THEN RAISE EXCEPTION 'training_missing_lesson_or_assessment_unlocked'; END IF;
      PERFORM hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
        'complete',NULL,v_old_assignment,v_unit);
      -- Isolated owner-seeded aggregate fixtures exercise the recommendation
      -- selection logic, not the replay engine (tested independently). Roll
      -- back these rows so the subsequent assessment tests remain unchanged.
      DECLARE
        v_fixture_run uuid;v_index integer;v_focus_result jsonb;
        v_expected jsonb:=jsonb_build_object('status','optional_practice','policy_version',1,
          'focus','passing_decisions','assignment_id',v_old_assignment,'unit_version_id',v_unit,
          'scenario_version_id',v_scenario_version);
      BEGIN
        IF hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp)
          IS DISTINCT FROM jsonb_build_object('status','no_repeated_difficulty','policy_version',1)
          THEN RAISE EXCEPTION 'training_recommendation_single_small_sample'; END IF;
        -- Execution is a repeated terminal interception signal, not a
        -- percentage threshold that Rule V1 makes impossible at this sample size.
        BEGIN
          FOR v_index IN 1..2 LOOP
            INSERT INTO hub.training_passing_runs(learner_id,assignment_id,unit_version_id,scenario_version_id,
              identity_id,device_session_id,generation,request_id,issued_at,expires_at)
            VALUES(v_learner,v_old_assignment,v_unit,v_scenario_version,learner,training_sid,3,gen_random_uuid(),
              clock_timestamp()-interval '10 minutes',clock_timestamp()-interval '5 minutes')
            RETURNING id INTO v_fixture_run;
            INSERT INTO hub.training_passing_results(run_id,command_digest,rule_version,ticks,opportunities,
              received,intercepted,decision_points,execution_points,completed_at)
            VALUES(v_fixture_run,repeat('d',64),1,40,5,4,1,8,8,clock_timestamp()-interval '9 minutes');
            v_focus_result:=hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp);
            IF v_index=1 AND v_focus_result IS DISTINCT FROM jsonb_build_object('status','no_repeated_difficulty','policy_version',1)
              THEN RAISE EXCEPTION 'training_recommendation_single_interception_selected'; END IF;
            IF v_index=2 AND v_focus_result IS DISTINCT FROM jsonb_set(v_expected,'{focus}','"passing_execution"'::jsonb)
              THEN RAISE EXCEPTION 'training_recommendation_repeated_interceptions_not_selected'; END IF;
          END LOOP;
          RAISE EXCEPTION USING ERRCODE='P7793',MESSAGE='rollback synthetic terminal-interception aggregates';
        EXCEPTION WHEN SQLSTATE 'P7793' THEN NULL; END;
        FOR v_index IN 1..3 LOOP
          INSERT INTO hub.training_passing_runs(learner_id,assignment_id,unit_version_id,scenario_version_id,
            identity_id,device_session_id,generation,request_id,issued_at,expires_at)
          VALUES(v_learner,v_old_assignment,v_unit,v_scenario_version,learner,training_sid,3,gen_random_uuid(),
            clock_timestamp()-interval '10 minutes',clock_timestamp()-interval '5 minutes')
          RETURNING id INTO v_fixture_run;
          INSERT INTO hub.training_passing_results(run_id,command_digest,rule_version,ticks,opportunities,
            received,intercepted,decision_points,execution_points,completed_at)
          VALUES(v_fixture_run,repeat('c',64),1,40,5,5,0,
            CASE WHEN v_index=2 THEN 6 ELSE 5 END,10,clock_timestamp()-interval '9 minutes');
          v_focus_result:=hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp);
          IF v_index<3 AND v_focus_result IS DISTINCT FROM jsonb_build_object('status','no_repeated_difficulty','policy_version',1)
            THEN RAISE EXCEPTION 'training_recommendation_insufficient_or_threshold_wrong'; END IF;
          IF v_index=3 AND v_focus_result IS DISTINCT FROM v_expected
            THEN RAISE EXCEPTION 'training_recommendation_repeated_decisions_not_selected'; END IF;
        END LOOP;
        IF hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp)
          IS DISTINCT FROM v_expected THEN RAISE EXCEPTION 'training_recommendation_read_not_repeatable'; END IF;
        -- Several verified runs in one unit must not inflate practice
        -- milestones, and lesson completion does not equal assessment.
        DECLARE v_badges jsonb;
        BEGIN
          v_badges:=hub.read_training_educational_achievements(training_sid,3,learner,'35799500451','player',training_exp);
          IF NOT (v_badges->'items' @> '[{"code":"first_lesson","target":1,"progress":1,"earned":true},
            {"code":"first_assessment","target":1,"progress":0,"earned":false},
            {"code":"first_football_iq","target":1,"progress":1,"earned":true},
            {"code":"football_iq_explorer","target":5,"progress":1,"earned":false},
            {"code":"football_iq_scholar","target":10,"progress":1,"earned":false}]'::jsonb)
            THEN RAISE EXCEPTION 'training_achievement_repeated_practice_inflated'; END IF;
          IF v_badges IS DISTINCT FROM hub.read_training_educational_achievements(training_sid,3,learner,'35799500451','player',training_exp)
            THEN RAISE EXCEPTION 'training_achievement_read_not_repeatable'; END IF;
        END;
        BEGIN
          PERFORM hub.read_training_educational_achievements(training_sid,1,learner,'35799500451','player',training_exp);
          RAISE EXCEPTION 'training_achievement_stale_session_accepted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        SET LOCAL ROLE ci_training_passing_verifier;
        BEGIN
          PERFORM hub.read_training_educational_achievements(training_sid,3,learner,'35799500451','player',training_exp);
          RAISE EXCEPTION 'training_achievement_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        RESET ROLE;
        -- One verified learner can signal one curriculum gap in a week,
        -- regardless of refreshes or repeated practice. No single-child brief.
        DECLARE
          cohort_week date:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
          cohort_player text;cohort_learner uuid;cohort_index integer;
          cohort_before integer;cohort_brief uuid;
        BEGIN
          IF hub.record_training_cohort_demand(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM '{"status":"disabled"}'::jsonb
            THEN RAISE EXCEPTION 'cohort_signal_default_on'; END IF;
          BEGIN
            PERFORM hub.admin_manage_training_cohort_release(manager_digest,'update',0,true,gen_random_uuid(),true);
            RAISE EXCEPTION 'cohort_manager_release_accepted';
          EXCEPTION WHEN insufficient_privilege THEN NULL; END;
          IF hub.admin_manage_training_cohort_release(super_digest,'read',NULL,NULL,NULL,NULL)
            IS DISTINCT FROM '{"status":"available","revision":0,"enabled":false}'::jsonb
            THEN RAISE EXCEPTION 'cohort_release_default_invalid'; END IF;
          BEGIN
            UPDATE hub.training_delivery_release SET cohort_ai_demand_enabled=true WHERE singleton;
            IF hub.record_training_cohort_demand(training_sid,3,learner,'35799500451','player',training_exp)
              IS DISTINCT FROM '{"status":"disabled"}'::jsonb
              THEN RAISE EXCEPTION 'cohort_unaudited_gate_accepted'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7796',MESSAGE='rollback unaudited gate';
          EXCEPTION WHEN SQLSTATE 'P7796' THEN NULL; END;
          BEGIN
            PERFORM hub.admin_manage_training_cohort_release(super_digest,'update',0,true,gen_random_uuid(),false);
            RAISE EXCEPTION 'cohort_unattested_release_accepted';
          EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
          BEGIN
            UPDATE hub.training_review_release SET enabled=false WHERE singleton;
            BEGIN
              PERFORM hub.admin_manage_training_cohort_release(super_digest,'update',0,true,gen_random_uuid(),true);
              RAISE EXCEPTION 'cohort_release_without_safeguarding';
            EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
            RAISE EXCEPTION USING ERRCODE='P7796',MESSAGE='rollback revoked review';
          EXCEPTION WHEN SQLSTATE 'P7796' THEN NULL; END;
          IF hub.admin_manage_training_cohort_release(super_digest,'update',0,true,gen_random_uuid(),true)
            IS DISTINCT FROM '{"status":"available","revision":1,"enabled":true}'::jsonb
            THEN RAISE EXCEPTION 'cohort_release_transition_failed'; END IF;
          BEGIN
            PERFORM hub.admin_manage_training_cohort_release(super_digest,'update',0,false,gen_random_uuid(),true);
            RAISE EXCEPTION 'cohort_release_stale_revision_accepted';
          EXCEPTION WHEN serialization_failure THEN NULL; END;
          IF hub.record_training_cohort_demand(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM '{"status":"recorded"}'::jsonb
            THEN RAISE EXCEPTION 'cohort_signal_not_recorded'; END IF;
          IF hub.mobile_training_cohort_demand(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM '{"status":"accepted"}'::jsonb
            THEN RAISE EXCEPTION 'cohort_runtime_projection_exposed'; END IF;
          BEGIN
            UPDATE hub.training_review_release SET enabled=false WHERE singleton;
            DELETE FROM hub.training_cohort_demand_signals WHERE learner_id=v_learner;
            IF hub.mobile_training_cohort_demand(training_sid,3,learner,'35799500451','player',training_exp)
              IS DISTINCT FROM '{"status":"accepted"}'::jsonb
              OR EXISTS(SELECT 1 FROM hub.training_cohort_demand_signals WHERE learner_id=v_learner)
              THEN RAISE EXCEPTION 'cohort_signal_survived_safeguarding_withdrawal'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7796',MESSAGE='rollback safeguarding withdrawal';
          EXCEPTION WHEN SQLSTATE 'P7796' THEN NULL; END;
          PERFORM hub.record_training_cohort_demand(training_sid,3,learner,'35799500451','player',training_exp);
          IF (SELECT count(*) FROM hub.training_cohort_demand_signals WHERE learner_id=v_learner AND week_start=cohort_week)<>1
            THEN RAISE EXCEPTION 'cohort_signal_duplicate'; END IF;
          IF hub.admin_queue_training_cohort_brief(super_digest,'U10','el','passing_decisions')
            IS DISTINCT FROM '{"status":"insufficient_demand"}'::jsonb
            THEN RAISE EXCEPTION 'cohort_single_child_brief'; END IF;
          BEGIN
            PERFORM hub.record_training_cohort_demand(training_sid,1,learner,'35799500451','player',training_exp);
            RAISE EXCEPTION 'cohort_stale_session_accepted';
          EXCEPTION WHEN insufficient_privilege THEN NULL; END;
          -- Synthetic owner-seeded signals exercise aggregate privacy and
          -- queue deduplication, not the player recommendation verifier.
          FOR cohort_index IN 1..4 LOOP
            cohort_player:='ci_cohort_'||replace(gen_random_uuid()::text,'-','');
            cohort_learner:=gen_random_uuid();
            INSERT INTO club.players(id,organization_id,name,number,position,team_type,team_id,
              primary_academy_group_id,image_url,is_active,is_archived,is_transferred,has_explicit_picker_fields)
              VALUES(cohort_player,'lefteria_fc_academy','Synthetic cohort player',10,'Forward','Academy',NULL,NULL,NULL,true,false,false,true);
            INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
              VALUES(cohort_learner,'lefteria_fc_academy','academy_player',cohort_player);
            INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
              VALUES(cohort_learner,1,'U10','all');
            INSERT INTO hub.training_cohort_demand_signals(learner_id,week_start,policy_version,age_band,locale,focus)
              VALUES(cohort_learner,cohort_week,1,'U10','el','passing_decisions');
          END LOOP;
          -- Expiration needs no generation approval and exposes no row count.
          INSERT INTO hub.training_cohort_demand_signals(learner_id,week_start,policy_version,age_band,locale,focus)
            VALUES(v_learner,cohort_week-7,1,'U10','el','passing_decisions');
          SET LOCAL ROLE ci_training_cohort_scheduler;
          IF hub.expire_training_cohort_demand() IS DISTINCT FROM true
            THEN RAISE EXCEPTION 'cohort_expiry_failed'; END IF;
          IF hub.expire_training_cohort_demand() IS DISTINCT FROM true
            THEN RAISE EXCEPTION 'cohort_repeat_expiry_failed'; END IF;
          IF hub.run_training_cohort_schedule() IS DISTINCT FROM '{"status":"disabled"}'::jsonb
            THEN RAISE EXCEPTION 'cohort_expiry_or_approval_boundary_failed'; END IF;
          RESET ROLE;
          IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_signals WHERE week_start<cohort_week)
            OR NOT EXISTS(SELECT 1 FROM hub.training_cohort_demand_signals WHERE learner_id=v_learner AND week_start=cohort_week)
            THEN RAISE EXCEPTION 'cohort_expiry_deleted_wrong_week'; END IF;
          IF hub.admin_manage_training_cohort_schedule(super_digest,'read',NULL,NULL,NULL)
            IS DISTINCT FROM '{"status":"available","release_revision":1,"approval":"not_approved","eligible":false,"evaluated_today":false}'::jsonb
            THEN RAISE EXCEPTION 'cohort_schedule_initial_status_invalid'; END IF;
          BEGIN
            PERFORM hub.admin_manage_training_cohort_schedule(manager_digest,'approve',1,gen_random_uuid(),true);
            RAISE EXCEPTION 'cohort_schedule_manager_approval_accepted';
          EXCEPTION WHEN insufficient_privilege THEN NULL; END;
          BEGIN
            PERFORM hub.admin_manage_training_cohort_schedule(super_digest,'approve',2,gen_random_uuid(),true);
            RAISE EXCEPTION 'cohort_schedule_stale_approval_accepted';
          EXCEPTION WHEN serialization_failure THEN NULL; END;
          IF hub.admin_manage_training_cohort_schedule(super_digest,'approve',1,gen_random_uuid(),true)
            IS DISTINCT FROM '{"status":"available","release_revision":1,"approval":"approved","eligible":true,"evaluated_today":false}'::jsonb
            THEN RAISE EXCEPTION 'cohort_schedule_approval_failed'; END IF;
          BEGIN
            IF hub.admin_manage_training_cohort_schedule(super_digest,'revoke',1,gen_random_uuid(),true)
              IS DISTINCT FROM '{"status":"available","release_revision":1,"approval":"revoked","eligible":false,"evaluated_today":false}'::jsonb
              OR hub.run_training_cohort_schedule() IS DISTINCT FROM '{"status":"disabled"}'::jsonb
              THEN RAISE EXCEPTION 'cohort_schedule_revocation_failed'; END IF;
            BEGIN
              PERFORM hub.admin_manage_training_cohort_schedule(super_digest,'approve',1,gen_random_uuid(),true);
              RAISE EXCEPTION 'cohort_schedule_revoked_revision_reapproved';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            IF NOT hub.training_cohort_release_current() THEN RAISE EXCEPTION 'schedule_stop_disabled_manual_queue'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7796',MESSAGE='rollback schedule revocation fixture';
          EXCEPTION WHEN SQLSTATE 'P7796' THEN NULL; END;
          -- Exercise the scheduled path in a rollback-only subtransaction,
          -- then prove the original manual path still works independently.
          BEGIN
            SELECT count(*) INTO cohort_before FROM hub.ai_education_briefs;
            SET LOCAL ROLE ci_training_cohort_scheduler;
            IF hub.run_training_cohort_schedule()
              IS DISTINCT FROM '{"status":"evaluated","queued_briefs":1}'::jsonb
              THEN RAISE EXCEPTION 'cohort_scheduler_did_not_queue'; END IF;
            BEGIN
              PERFORM hub.claim_ai_education_brief(gen_random_uuid());
              RAISE EXCEPTION 'cohort_scheduler_claimed_ai_job';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            BEGIN
              PERFORM hub.queue_training_cohort_brief_internal(super_id,NULL,'U10','el','passing_decisions');
              RAISE EXCEPTION 'cohort_scheduler_bypassed_daily_authority';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            BEGIN
              PERFORM 1 FROM hub.training_cohort_demand_signals;
              RAISE EXCEPTION 'cohort_scheduler_read_individual_signals';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            RESET ROLE;
            IF hub.admin_manage_training_cohort_schedule(super_digest,'read',NULL,NULL,NULL)
              IS DISTINCT FROM '{"status":"available","release_revision":1,"approval":"approved","eligible":true,"evaluated_today":true}'::jsonb
              THEN RAISE EXCEPTION 'cohort_schedule_status_did_not_record_daily_run'; END IF;
            IF (SELECT count(*) FROM hub.ai_education_briefs)<>cohort_before+1
              OR NOT EXISTS(SELECT 1 FROM hub.training_cohort_schedule_runs
                WHERE run_day=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
                  AND release_revision=1 AND queued_briefs=1)
              OR NOT EXISTS(SELECT 1 FROM hub.training_cohort_demand_briefs c
                JOIN hub.ai_education_briefs b ON b.id=c.brief_id
                WHERE c.week_start=cohort_week AND c.policy_version=1 AND c.age_band='U10'
                  AND c.locale='el' AND c.focus='passing_decisions' AND b.requested_by=super_id
                  AND b.status='pending')
              THEN RAISE EXCEPTION 'cohort_scheduler_provenance_invalid'; END IF;
            IF hub.run_training_cohort_schedule() IS DISTINCT FROM '{"status":"already_evaluated"}'::jsonb
              OR hub.admin_queue_training_cohort_brief(super_digest,'U10','el','passing_decisions')
                IS DISTINCT FROM '{"status":"already_requested"}'::jsonb
              OR (SELECT count(*) FROM hub.ai_education_briefs)<>cohort_before+1
              THEN RAISE EXCEPTION 'cohort_scheduler_duplicate'; END IF;
            BEGIN
              UPDATE hub.training_cohort_schedule_runs SET queued_briefs=0;
              RAISE EXCEPTION 'cohort_schedule_history_mutated';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            RAISE EXCEPTION USING ERRCODE='P7796',MESSAGE='rollback scheduled queue fixture';
          EXCEPTION WHEN SQLSTATE 'P7796' THEN NULL; END;
          SELECT count(*) INTO cohort_before FROM hub.ai_education_briefs;
          IF hub.admin_queue_training_cohort_brief(super_digest,'U10','el','passing_decisions')
            IS DISTINCT FROM '{"status":"queued"}'::jsonb
            THEN RAISE EXCEPTION 'cohort_threshold_queue_failed'; END IF;
          SELECT brief_id INTO STRICT cohort_brief FROM hub.training_cohort_demand_briefs
            WHERE week_start=cohort_week AND policy_version=1 AND age_band='U10' AND locale='el' AND focus='passing_decisions';
          IF NOT EXISTS(SELECT 1 FROM hub.ai_education_briefs WHERE id=cohort_brief AND organization_id='lefteria_fc_academy'
            AND audience='player' AND topic='passing_decisions' AND language='el' AND status='pending')
            OR (SELECT count(*) FROM hub.ai_education_briefs)<>cohort_before+1
            THEN RAISE EXCEPTION 'cohort_generic_brief_invalid'; END IF;
          IF hub.admin_queue_training_cohort_brief(super_digest,'U10','el','passing_decisions')
            IS DISTINCT FROM '{"status":"already_requested"}'::jsonb
            OR (SELECT count(*) FROM hub.ai_education_briefs)<>cohort_before+1
            THEN RAISE EXCEPTION 'cohort_brief_duplicate'; END IF;
          IF hub.run_training_cohort_schedule() IS DISTINCT FROM '{"status":"evaluated","queued_briefs":0}'::jsonb
            THEN RAISE EXCEPTION 'cohort_scheduler_duplicate_manual_brief'; END IF;
          -- Simulate a provider request already in flight with a valid lease.
          -- Exercise the real completion function, without provider traffic.
          DECLARE
            inflight_lease uuid:=gen_random_uuid();
            inflight_content uuid:=gen_random_uuid();
            inflight_revision uuid:=gen_random_uuid();
            inflight_result jsonb;
          BEGIN
            UPDATE hub.ai_education_briefs SET status='processing',attempts=1,
              started_at=clock_timestamp(),lease_id=inflight_lease,
              leased_until=clock_timestamp()+interval '90 seconds' WHERE id=cohort_brief;
            BEGIN
              inflight_result:=hub.complete_ai_education_brief(cohort_brief,inflight_lease,
                inflight_content,inflight_revision,'Synthetic passing practice',
                btrim(repeat('Synthetic optional passing guidance. ',4)),'test-model','education-v1');
              IF inflight_result->>'draft_status' IS DISTINCT FROM 'ai_draft'
                OR inflight_result->>'text_review' IS DISTINCT FROM 'pending'
                OR inflight_result->>'visual_review' IS DISTINCT FROM 'pending'
                THEN RAISE EXCEPTION 'cohort_completion_not_reviewable_draft'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7795',MESSAGE='rollback synthetic permitted draft';
            EXCEPTION WHEN SQLSTATE 'P7795' THEN NULL; END;
            UPDATE hub.training_review_release SET enabled=false WHERE singleton;
            BEGIN
              PERFORM hub.complete_ai_education_brief(cohort_brief,inflight_lease,
                inflight_content,inflight_revision,'Synthetic passing practice',
                btrim(repeat('Synthetic optional passing guidance. ',4)),'test-model','education-v1');
              RAISE EXCEPTION 'cohort_completion_survived_safeguarding_withdrawal';
            EXCEPTION WHEN object_not_in_prerequisite_state THEN
              IF SQLERRM<>'training_cohort_completion_disabled' THEN RAISE; END IF;
            END;
            IF EXISTS(SELECT 1 FROM hub.content WHERE id=inflight_content)
              OR NOT EXISTS(SELECT 1 FROM hub.ai_education_briefs
                WHERE id=cohort_brief AND status='processing' AND lease_id=inflight_lease)
              THEN RAISE EXCEPTION 'cohort_denied_completion_changed_state'; END IF;
            -- Restore the pending synthetic job for the existing stopped
            -- worker-claim regression below.
            UPDATE hub.ai_education_briefs SET status='pending',attempts=0,
              started_at=NULL,lease_id=NULL,leased_until=NULL WHERE id=cohort_brief;
          END;
          IF hub.run_training_cohort_schedule() IS DISTINCT FROM '{"status":"disabled"}'::jsonb
            THEN RAISE EXCEPTION 'cohort_scheduler_survived_safeguarding_withdrawal'; END IF;
          IF hub.admin_queue_training_cohort_brief(super_digest,'U10','el','passing_decisions')
            IS DISTINCT FROM '{"status":"disabled"}'::jsonb OR hub.training_cohort_release_current()
            THEN RAISE EXCEPTION 'cohort_queue_survived_safeguarding_withdrawal'; END IF;
          IF hub.admin_manage_training_cohort_release(super_digest,'update',1,false,gen_random_uuid(),true)
            IS DISTINCT FROM '{"status":"available","revision":2,"enabled":false}'::jsonb
            THEN RAISE EXCEPTION 'cohort_emergency_stop_failed'; END IF;
          IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_signals)
            OR (SELECT count(*) FROM hub.training_cohort_release_events)<>2
            THEN RAISE EXCEPTION 'cohort_emergency_stop_retained_signals_or_lost_audit'; END IF;
          -- Claim only through the existing worker authority, never a provider.
          -- A stopped cohort brief remains pending even if a generic job is claimed.
          PERFORM hub.claim_ai_education_brief(gen_random_uuid());
          IF NOT EXISTS(SELECT 1 FROM hub.ai_education_briefs WHERE id=cohort_brief AND status='pending')
            THEN RAISE EXCEPTION 'cohort_worker_claim_survived_stop'; END IF;
          BEGIN
            UPDATE hub.training_cohort_release_events SET enabled=false WHERE revision=1;
            RAISE EXCEPTION 'cohort_release_history_mutated';
          EXCEPTION WHEN insufficient_privilege THEN NULL; END;
          RAISE EXCEPTION USING ERRCODE='P7796',MESSAGE='rollback synthetic cohort demand';
        EXCEPTION WHEN SQLSTATE 'P7796' THEN NULL; END;
        -- Supplemental material requires exact source topic, locale and a
        -- current independent band approval. Owner-seeded synthetic editorial
        -- rows are rolled back with the recommendation fixture.
        DECLARE
          v_article uuid:=gen_random_uuid();v_article_revision uuid:=gen_random_uuid();
          v_brief uuid:=gen_random_uuid();v_read jsonb;
          v_body text:=repeat('Synthetic optional passing guidance. ',4);
          v_none jsonb:='{"status":"no_material","policy_version":1}'::jsonb;
        BEGIN
          IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_unapproved_default'; END IF;
          INSERT INTO hub.content(id,organization_id,kind,status,title,audience_parent,audience_player,age_min,age_max,
            provenance,approved_by,approved_at,published_at)
          VALUES(v_article,'lefteria_fc_academy','article','published','Synthetic supplementary passing article',false,true,9,10,
            'ai',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
          INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
            VALUES(v_article_revision,v_article,1,v_body,'passed','passed');
          INSERT INTO hub.ai_education_briefs(id,organization_id,requested_by,audience,age_min,age_max,topic,language,
            status,attempts,completed_at,content_id)
          VALUES(v_brief,'lefteria_fc_academy',super_id,'player',9,10,'passing_decisions','el',
            'completed',1,clock_timestamp(),v_article);
          IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_missing_band_review_exposed'; END IF;
          PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_article,1,'U10','en',
            v_article_revision,1,0,'passing',v_reason,true);
          IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_wrong_locale_exposed'; END IF;
          PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_article,1,'U10','el',
            v_article_revision,1,0,'passing',v_reason,true);
          v_read:=hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp);
          IF v_read IS DISTINCT FROM jsonb_build_object('status','optional_material','policy_version',1,
            'focus','passing_decisions','assignment_id',v_old_assignment,'unit_version_id',v_unit,
            'scenario_version_id',v_scenario_version,'content_id',v_article,'revision_id',v_article_revision,
            'title','Synthetic supplementary passing article','body',v_body)
            THEN RAISE EXCEPTION 'training_material_exact_reviewed_match_wrong'; END IF;
          IF hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
            'read',NULL,NULL,NULL) IS DISTINCT FROM jsonb_build_object('status','available',
            'assignment_id',v_old_assignment,'unit_version_id',v_unit,'revision_id',v_article_revision,'acknowledged',false)
            THEN RAISE EXCEPTION 'training_material_ack_default_wrong'; END IF;
          -- No real endpoint, provider or outbound delivery. Exercise the
          -- actual consent and candidate authority in a rollback subtransaction.
          DECLARE
            v_sub uuid:=gen_random_uuid();v_hash text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);v_queue uuid;
            v_now_local timestamp:=clock_timestamp() AT TIME ZONE 'Asia/Nicosia';
            v_wall_minute integer:=extract(hour FROM v_now_local)::integer*60+extract(minute FROM v_now_local)::integer;
          BEGIN
            INSERT INTO club.mobile_push_subscriptions(id,identity_id,endpoint_hash,endpoint,p256dh,auth_secret)
              VALUES(v_sub,learner,v_hash,'https://fcm.googleapis.com/fcm/send/synthetic',repeat('a',87),repeat('b',22));
            IF hub.training_material_push_preference(training_sid,3,learner,'35799500451','player',training_exp,v_hash,NULL)
              IS DISTINCT FROM '{"enabled":false}'::jsonb OR hub.training_material_push_eligible(v_sub)
              THEN RAISE EXCEPTION 'training_material_push_default_on'; END IF;
            PERFORM hub.enqueue_training_material_push('player',v_sub);
            IF EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE device_kind='player' AND device_id=v_sub)
              THEN RAISE EXCEPTION 'training_material_queue_without_consent'; END IF;
            IF hub.training_material_push_preference(training_sid,3,learner,'35799500451','player',training_exp,v_hash,true)
              IS DISTINCT FROM '{"enabled":true}'::jsonb THEN RAISE EXCEPTION 'training_material_push_optin_failed'; END IF;
            IF NOT hub.training_material_push_eligible(v_sub)
              THEN RAISE EXCEPTION 'training_material_push_unread_not_eligible'; END IF;
            BEGIN
              PERFORM hub.scan_training_material_push(26);
              RAISE EXCEPTION 'training_material_scan_unbounded';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            UPDATE hub.training_material_push_scan_state SET player_after=NULL,fan_after=NULL,queue_after=NULL WHERE singleton;
            IF hub.scan_training_material_push(1) IS DISTINCT FROM true
              THEN RAISE EXCEPTION 'training_material_scan_projection'; END IF;
            IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_scan_state WHERE singleton AND player_after=v_sub)
              THEN RAISE EXCEPTION 'training_material_scan_cursor_not_advanced'; END IF;
            IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE device_kind='player' AND device_id=v_sub AND status='pending')
              THEN RAISE EXCEPTION 'training_material_scan_no_queue'; END IF;
            PERFORM hub.scan_training_material_push(1);
            IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_scan_state WHERE singleton AND player_after IS NULL)
              THEN RAISE EXCEPTION 'training_material_scan_cursor_not_wrapped'; END IF;
            PERFORM hub.scan_training_material_push(1);
            PERFORM hub.enqueue_training_material_push('player',v_sub);
            PERFORM hub.enqueue_training_material_push('player',v_sub);
            SELECT id INTO STRICT v_queue FROM hub.training_material_push_queue
              WHERE device_kind='player' AND device_id=v_sub AND assignment_id=v_old_assignment
                AND unit_version_id=v_unit AND revision_id=v_article_revision AND status='pending'
                AND device_session_id=training_sid AND generation=3;
            IF (SELECT count(*) FROM hub.training_material_push_queue WHERE device_kind='player' AND device_id=v_sub)<>1
              OR NOT hub.recheck_training_material_push(v_queue)
              THEN RAISE EXCEPTION 'training_material_queue_dedup_or_target'; END IF;
            -- Quiet windows apply to local wall minutes [start,end), including
            -- both occurrences of a repeated local minute when clocks fall back.
            IF hub.training_material_push_quiet_open('Asia/Nicosia',480,540,'2026-01-15 05:59:59+00') IS DISTINCT FROM true
              OR hub.training_material_push_quiet_open('Asia/Nicosia',480,540,'2026-01-15 06:00:00+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('Asia/Nicosia',480,540,'2026-01-15 06:59:59+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('Asia/Nicosia',480,540,'2026-01-15 07:00:00+00') IS DISTINCT FROM true
              OR hub.training_material_push_quiet_open('Asia/Nicosia',1320,360,'2026-01-15 20:00:00+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('Asia/Nicosia',1320,360,'2026-01-16 00:30:00+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('Asia/Nicosia',1320,360,'2026-01-16 04:00:00+00') IS DISTINCT FROM true
              THEN RAISE EXCEPTION 'training_material_push_quiet_local_boundaries_wrong'; END IF;
            IF hub.training_material_push_quiet_open('Asia/Nicosia',180,240,'2026-03-29 00:59:59+00') IS DISTINCT FROM true
              OR hub.training_material_push_quiet_open('Asia/Nicosia',180,240,'2026-03-29 01:00:00+00') IS DISTINCT FROM true
              OR hub.training_material_push_quiet_open('Asia/Nicosia',225,255,'2026-03-29 00:59:59+00') IS DISTINCT FROM true
              OR hub.training_material_push_quiet_open('Asia/Nicosia',225,255,'2026-03-29 01:00:00+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('Asia/Nicosia',180,240,'2026-10-25 00:30:00+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('Asia/Nicosia',180,240,'2026-10-25 01:30:00+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('Asia/Nicosia',180,240,'2026-10-25 02:00:00+00') IS DISTINCT FROM true
              THEN RAISE EXCEPTION 'training_material_push_quiet_cyprus_dst_wrong'; END IF;
            IF hub.training_material_push_quiet_open('Europe/London',480,540,'2026-01-15 06:30:00+00') IS DISTINCT FROM true
              OR hub.training_material_push_quiet_open('Europe/London',480,540,'2026-01-15 08:30:00+00') IS DISTINCT FROM false
              OR hub.training_material_push_quiet_open('UTC',480,540,'2026-01-15 09:00:00+00') IS DISTINCT FROM true
              THEN RAISE EXCEPTION 'training_material_push_quiet_non_cyprus_zone_wrong'; END IF;
            BEGIN
              PERFORM hub.training_material_push_quiet_open('Not/A_Zone',480,540,'2026-01-15 06:00:00+00');
              RAISE EXCEPTION 'training_material_push_quiet_invalid_zone_accepted';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            BEGIN
              PERFORM hub.training_material_push_quiet_open('Asia/Nicosia',480,480,'2026-01-15 06:00:00+00');
              RAISE EXCEPTION 'training_material_push_quiet_empty_window_accepted';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            BEGIN
              PERFORM hub.training_material_push_quiet_open('Asia/Nicosia',-1,1440,'2026-01-15 06:00:00+00');
              RAISE EXCEPTION 'training_material_push_quiet_invalid_minutes_accepted';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
            IF EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
              THEN RAISE EXCEPTION 'training_material_push_missing_quiet_policy_claimed'; END IF;
            IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id=v_queue
              AND status='pending' AND attempt_count=0 AND lease_token IS NULL AND next_attempt_at IS NULL)
              THEN RAISE EXCEPTION 'training_material_push_missing_quiet_policy_spent_attempt'; END IF;
            BEGIN
              INSERT INTO hub.training_material_push_quiet_hours(device_kind,device_id,device_session_id,generation,
                timezone_name,quiet_start_minute,quiet_end_minute)
                VALUES('player',v_sub,training_sid,2,'Asia/Nicosia',(v_wall_minute+120)%1440,(v_wall_minute+180)%1440);
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              IF EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                THEN RAISE EXCEPTION 'training_material_push_stale_policy_generation_claimed'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id=v_queue
                AND status='pending' AND attempt_count=0 AND lease_token IS NULL)
                THEN RAISE EXCEPTION 'training_material_push_stale_policy_generation_spent_attempt'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic stale quiet policy';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            -- Only this exact owner-seeded synthetic binding permits a claim.
            INSERT INTO hub.training_material_push_quiet_hours(device_kind,device_id,device_session_id,generation,
              timezone_name,quiet_start_minute,quiet_end_minute)
              VALUES('player',v_sub,training_sid,3,'Asia/Nicosia',(v_wall_minute+120)%1440,(v_wall_minute+180)%1440);
            DECLARE
              v_other uuid:=gen_random_uuid();v_other_hash text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
              v_blocked uuid:='00000000-0000-4000-8000-000000000001';v_open uuid:='00000000-0000-4000-8000-000000000002';
              v_claim record;
            BEGIN
              UPDATE hub.training_material_push_queue SET id=v_blocked WHERE id=v_queue;
              UPDATE hub.training_material_push_quiet_hours
                SET quiet_start_minute=(v_wall_minute+1410)%1440,quiet_end_minute=(v_wall_minute+30)%1440
                WHERE device_kind='player' AND device_id=v_sub AND device_session_id=training_sid AND generation=3;
              INSERT INTO club.mobile_push_subscriptions(id,identity_id,endpoint_hash,endpoint,p256dh,auth_secret)
                VALUES(v_other,learner,v_other_hash,'https://fcm.googleapis.com/fcm/send/synthetic-other',repeat('c',87),repeat('d',22));
              PERFORM hub.training_material_push_preference(training_sid,3,learner,'35799500451','player',training_exp,v_other_hash,true);
              PERFORM hub.enqueue_training_material_push('player',v_other);
              UPDATE hub.training_material_push_queue SET id=v_open WHERE device_kind='player' AND device_id=v_other;
              INSERT INTO hub.training_material_push_quiet_hours(device_kind,device_id,device_session_id,generation,
                timezone_name,quiet_start_minute,quiet_end_minute)
                VALUES('player',v_other,training_sid,3,'Asia/Nicosia',(v_wall_minute+120)%1440,(v_wall_minute+180)%1440);
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              IF EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                THEN RAISE EXCEPTION 'training_material_push_claim_skipped_budget_or_leased_quiet_row'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id=v_blocked
                AND status='pending' AND attempt_count=0 AND lease_token IS NULL AND next_attempt_at IS NULL)
                OR NOT EXISTS(SELECT 1 FROM hub.training_material_push_scan_state WHERE singleton AND claim_after=v_blocked)
                THEN RAISE EXCEPTION 'training_material_push_quiet_spent_attempt_or_did_not_advance_cursor'; END IF;
              SELECT * INTO STRICT v_claim FROM hub.claim_training_material_push(1);
              IF v_claim.queue_id IS DISTINCT FROM v_open
                THEN RAISE EXCEPTION 'training_material_push_quiet_starved_later_open_row'; END IF;
              IF EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                THEN RAISE EXCEPTION 'training_material_push_claim_cursor_wrapped_too_early'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_scan_state WHERE singleton AND claim_after IS NULL)
                THEN RAISE EXCEPTION 'training_material_push_claim_cursor_did_not_wrap'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic quiet queue fairness';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            DECLARE
              v_claim record;
            BEGIN
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              SELECT * INTO STRICT v_claim FROM hub.claim_training_material_push(1);
              IF v_claim.queue_id IS DISTINCT FROM v_queue
                OR hub.may_dispatch_training_material_push(v_queue,v_claim.lease_token) IS DISTINCT FROM true
                OR hub.may_dispatch_training_material_push(v_queue,gen_random_uuid()) IS DISTINCT FROM false
                THEN RAISE EXCEPTION 'training_material_push_pre_dispatch_did_not_require_exact_open_lease'; END IF;
              DELETE FROM hub.training_material_push_quiet_hours
                WHERE device_kind='player' AND device_id=v_sub AND device_session_id=training_sid AND generation=3;
              IF hub.may_dispatch_training_material_push(v_queue,v_claim.lease_token) IS DISTINCT FROM false
                THEN RAISE EXCEPTION 'training_material_push_pre_dispatch_missing_policy_accepted'; END IF;
              INSERT INTO hub.training_material_push_quiet_hours(device_kind,device_id,device_session_id,generation,
                timezone_name,quiet_start_minute,quiet_end_minute)
                VALUES('player',v_sub,training_sid,3,'Asia/Nicosia',(v_wall_minute+1410)%1440,(v_wall_minute+30)%1440);
              IF hub.may_dispatch_training_material_push(v_queue,v_claim.lease_token) IS DISTINCT FROM false
                THEN RAISE EXCEPTION 'training_material_push_pre_dispatch_ignored_new_quiet_window'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                WHERE id=v_queue AND status='pending' AND lease_token=v_claim.lease_token
                  AND lease_until=v_claim.lease_until AND attempt_count=1)
                THEN RAISE EXCEPTION 'training_material_push_pre_dispatch_quiet_changed_live_lease'; END IF;
              -- Settlement of an existing lease is not a fresh dispatch.
              IF hub.finish_training_material_push(v_queue,v_claim.lease_token,'complete') IS DISTINCT FROM true
                THEN RAISE EXCEPTION 'training_material_push_quiet_incorrectly_blocked_settlement'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic late quiet check';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            DECLARE
              v_claim record;
            BEGIN
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              SELECT * INTO STRICT v_claim FROM hub.claim_training_material_push(1);
              PERFORM identity.revoke_training_mobile_session(training_sid,3,learner,'35799500451','player',training_exp);
              IF hub.may_dispatch_training_material_push(v_queue,v_claim.lease_token) IS DISTINCT FROM false
                THEN RAISE EXCEPTION 'training_material_push_pre_dispatch_ignored_revoked_session'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id=v_queue AND status='cancelled'
                AND lease_token IS NULL AND lease_until IS NULL)
                THEN RAISE EXCEPTION 'training_material_push_pre_dispatch_did_not_clear_revoked_lease'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic dispatch revocation';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            -- Exercise owner-only leasing against the same real synthetic
            -- consent/assignment/session verifier, never against a provider.
            DECLARE
              v_first record;v_reclaimed record;v_deadline timestamptz;
            BEGIN
              SELECT expires_at INTO STRICT v_deadline
                FROM hub.training_material_push_queue WHERE id=v_queue;
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              SELECT * INTO STRICT v_first FROM hub.claim_training_material_push(1);
              IF v_first.queue_id IS DISTINCT FROM v_queue OR v_first.lease_token IS NULL
                OR v_first.lease_until<=clock_timestamp() OR v_first.lease_until>v_deadline
                OR (to_jsonb(v_first)-ARRAY['queue_id','lease_token','lease_until']) IS DISTINCT FROM '{}'::jsonb
                THEN RAISE EXCEPTION 'training_material_push_unbounded_claim'; END IF;
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              IF EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                THEN RAISE EXCEPTION 'training_material_push_duplicate_claim'; END IF;
              UPDATE hub.training_material_push_queue SET lease_until=clock_timestamp()-interval '1 second'
                WHERE id=v_queue;
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              SELECT * INTO STRICT v_reclaimed FROM hub.claim_training_material_push(1);
              IF v_reclaimed.queue_id IS DISTINCT FROM v_queue
                OR v_reclaimed.lease_token IS NOT DISTINCT FROM v_first.lease_token
                THEN RAISE EXCEPTION 'training_material_push_expired_claim_not_rotated'; END IF;
              IF hub.finish_training_material_push(v_queue,v_first.lease_token,'complete') IS DISTINCT FROM false
                THEN RAISE EXCEPTION 'training_material_push_expired_claim_not_fenced'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                WHERE id=v_queue AND status='pending' AND lease_token=v_reclaimed.lease_token AND expires_at=v_deadline)
                THEN RAISE EXCEPTION 'training_material_push_stale_token_changed_current_lease'; END IF;
              UPDATE hub.training_material_push_queue SET lease_until=clock_timestamp()-interval '1 second'
                WHERE id=v_queue;
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              SELECT * INTO STRICT v_reclaimed FROM hub.claim_training_material_push(1);
              UPDATE hub.training_material_push_queue SET lease_until=clock_timestamp()-interval '1 second'
                WHERE id=v_queue;
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              IF EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                THEN RAISE EXCEPTION 'training_material_push_expired_lease_exceeded_attempt_cap'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                WHERE id=v_queue AND status='cancelled' AND attempt_count=3 AND lease_token IS NULL
                  AND lease_until IS NULL AND expires_at=v_deadline)
                THEN RAISE EXCEPTION 'training_material_push_exhausted_lease_not_terminal'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic stale push lease';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            BEGIN
              PERFORM hub.claim_training_material_push(26);
              RAISE EXCEPTION 'training_material_push_claim_unbounded';
            EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
            DECLARE
              v_claim record;v_old_token uuid;v_deadline timestamptz;
              v_retry_floor timestamptz;v_attempt integer;
            BEGIN
              SELECT expires_at INTO STRICT v_deadline
                FROM hub.training_material_push_queue WHERE id=v_queue;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                WHERE id=v_queue AND expires_at=queued_at+interval '48 hours')
                THEN RAISE EXCEPTION 'training_material_push_initial_deadline_wrong'; END IF;
              FOR v_attempt IN 1..3 LOOP
                UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
                SELECT * INTO STRICT v_claim FROM hub.claim_training_material_push(1);
                IF v_claim.queue_id IS DISTINCT FROM v_queue OR v_claim.lease_token IS NULL
                  OR v_claim.lease_token IS NOT DISTINCT FROM v_old_token
                  OR v_claim.lease_until>v_deadline
                  OR NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                    WHERE id=v_queue AND attempt_count=v_attempt AND expires_at=v_deadline)
                  THEN RAISE EXCEPTION 'training_material_push_retry_claim_wrong'; END IF;
                v_old_token:=v_claim.lease_token;
                v_retry_floor:=clock_timestamp()+interval '5 minutes';
                IF hub.finish_training_material_push(v_queue,v_old_token,'retry') IS DISTINCT FROM true
                  THEN RAISE EXCEPTION 'training_material_push_current_retry_denied'; END IF;
                UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
                IF EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                  THEN RAISE EXCEPTION 'training_material_push_retry_claimed_before_delay'; END IF;
                IF v_attempt<3 THEN
                  IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                    WHERE id=v_queue AND status='pending' AND next_attempt_at>=v_retry_floor
                      AND next_attempt_at<=clock_timestamp()+interval '5 minutes'
                      AND lease_token IS NULL AND lease_until IS NULL AND expires_at=v_deadline)
                    THEN RAISE EXCEPTION 'training_material_push_retry_delay_or_deadline_wrong'; END IF;
                  -- Advance only the synthetic row's retry clock, not the
                  -- current approval, original queue age or 48-hour deadline.
                  UPDATE hub.training_material_push_queue
                    SET next_attempt_at=clock_timestamp()-interval '1 second' WHERE id=v_queue;
                ELSIF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                  WHERE id=v_queue AND status='cancelled' AND attempt_count=3
                    AND lease_token IS NULL AND lease_until IS NULL AND next_attempt_at IS NULL
                    AND expires_at=v_deadline)
                  THEN RAISE EXCEPTION 'training_material_push_retry_not_terminal_after_attempt_cap'; END IF;
              END LOOP;
              PERFORM hub.enqueue_training_material_push('player',v_sub);
              IF (SELECT count(*) FROM hub.training_material_push_queue WHERE device_kind='player' AND device_id=v_sub)<>1
                OR EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                THEN RAISE EXCEPTION 'training_material_push_terminated_attempts_requeued'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic bounded push retries';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            DECLARE
              v_claim record;v_deadline timestamptz;
            BEGIN
              v_deadline:=clock_timestamp()+interval '90 seconds';
              UPDATE hub.training_material_push_queue
                SET queued_at=v_deadline-interval '48 hours',expires_at=v_deadline WHERE id=v_queue;
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              SELECT * INTO STRICT v_claim FROM hub.claim_training_material_push(1);
              IF v_claim.queue_id IS DISTINCT FROM v_queue OR v_claim.lease_until IS DISTINCT FROM v_deadline
                THEN RAISE EXCEPTION 'training_material_push_lease_not_capped_at_deadline'; END IF;
              IF hub.finish_training_material_push(v_queue,v_claim.lease_token,'retry') IS DISTINCT FROM true
                THEN RAISE EXCEPTION 'training_material_push_deadline_retry_not_consumed'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                WHERE id=v_queue AND status='cancelled' AND expires_at=v_deadline
                  AND lease_token IS NULL AND lease_until IS NULL AND next_attempt_at IS NULL)
                THEN RAISE EXCEPTION 'training_material_push_retry_crossed_deadline'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic push deadline';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            DECLARE
              v_claim record;v_revocation integer;
            BEGIN
              FOR v_revocation IN 1..4 LOOP
                BEGIN
                  UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
                  SELECT * INTO STRICT v_claim FROM hub.claim_training_material_push(1);
                  IF v_revocation=1 THEN
                    PERFORM hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
                      'acknowledge',v_old_assignment,v_unit,v_article_revision);
                  ELSIF v_revocation=2 THEN
                    PERFORM hub.training_material_push_preference(training_sid,3,learner,'35799500451','player',training_exp,v_hash,false);
                  ELSIF v_revocation=3 THEN
                    UPDATE club.mobile_push_subscriptions SET revoked_at=clock_timestamp() WHERE id=v_sub;
                  ELSE
                    PERFORM identity.revoke_training_mobile_session(training_sid,3,learner,'35799500451','player',training_exp);
                  END IF;
                  IF hub.finish_training_material_push(v_queue,v_claim.lease_token,'complete') IS DISTINCT FROM false
                    THEN RAISE EXCEPTION 'training_material_push_finish_ignored_revoked_authority_%',v_revocation; END IF;
                  IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                    WHERE id=v_queue AND status='cancelled' AND lease_token IS NULL AND lease_until IS NULL)
                    THEN RAISE EXCEPTION 'training_material_push_finish_retained_revoked_lease_%',v_revocation; END IF;
                  RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic push authority revocation';
                EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
              END LOOP;
            END;
            DECLARE
              v_claim record;
            BEGIN
              UPDATE hub.training_material_push_scan_state SET claim_after=NULL WHERE singleton;
              SELECT * INTO STRICT v_claim FROM hub.claim_training_material_push(1);
              IF hub.finish_training_material_push(v_queue,v_claim.lease_token,'complete') IS DISTINCT FROM true
                THEN RAISE EXCEPTION 'training_material_push_current_completion_denied'; END IF;
              IF hub.finish_training_material_push(v_queue,v_claim.lease_token,'complete') IS DISTINCT FROM false
                THEN RAISE EXCEPTION 'training_material_push_completion_replayed'; END IF;
              PERFORM hub.enqueue_training_material_push('player',v_sub);
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue
                WHERE id=v_queue AND status='completed' AND lease_token IS NULL AND lease_until IS NULL)
                OR (SELECT count(*) FROM hub.training_material_push_queue WHERE device_kind='player' AND device_id=v_sub)<>1
                OR EXISTS(SELECT 1 FROM hub.claim_training_material_push(1))
                THEN RAISE EXCEPTION 'training_material_push_completed_marker_not_durable'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic push completion';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            BEGIN
              UPDATE hub.training_material_push_queue SET queued_at=clock_timestamp()-interval '49 hours',
                expires_at=clock_timestamp()-interval '1 hour' WHERE id=v_queue;
              IF hub.recheck_training_material_push(v_queue)
                THEN RAISE EXCEPTION 'training_material_queue_expired_eligible'; END IF;
              IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id=v_queue AND status='cancelled')
                THEN RAISE EXCEPTION 'training_material_queue_expired_not_cancelled'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback queue expiration';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            BEGIN
              PERFORM hub.training_material_push_preference(training_sid,1,learner,'35799500451','player',training_exp,v_hash,true);
              RAISE EXCEPTION 'training_material_push_stale_session_accepted';
            EXCEPTION WHEN insufficient_privilege THEN NULL; END;
            BEGIN
              UPDATE hub.training_material_push_preferences SET generation=1 WHERE subscription_id=v_sub;
              IF hub.training_material_push_eligible(v_sub)
                THEN RAISE EXCEPTION 'training_material_push_stale_generation_eligible'; END IF;
              IF hub.recheck_training_material_push(v_queue)
                THEN RAISE EXCEPTION 'training_material_queue_stale_generation_eligible'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback stale generation';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            BEGIN
              UPDATE club.mobile_push_subscriptions SET revoked_at=clock_timestamp() WHERE id=v_sub;
              IF hub.training_material_push_eligible(v_sub)
                THEN RAISE EXCEPTION 'training_material_push_revoked_device_eligible'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback device revocation';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            BEGIN
              PERFORM hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
                'acknowledge',v_old_assignment,v_unit,v_article_revision);
              IF hub.training_material_push_eligible(v_sub)
                THEN RAISE EXCEPTION 'training_material_push_acknowledged_eligible'; END IF;
              IF hub.recheck_training_material_push(v_queue)
                THEN RAISE EXCEPTION 'training_material_queue_acknowledged_eligible'; END IF;
              RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback temporary acknowledgment';
            EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
            IF hub.training_material_push_preference(training_sid,3,learner,'35799500451','player',training_exp,v_hash,false)
              IS DISTINCT FROM '{"enabled":false}'::jsonb THEN RAISE EXCEPTION 'training_material_push_optout_failed'; END IF;
            IF hub.training_material_push_eligible(v_sub)
              THEN RAISE EXCEPTION 'training_material_push_optout_eligible'; END IF;
            UPDATE hub.training_material_push_scan_state SET queue_after=NULL WHERE singleton;
            PERFORM hub.scan_training_material_push(1);
            IF hub.recheck_training_material_push(v_queue)
              THEN RAISE EXCEPTION 'training_material_queue_optout_eligible'; END IF;
            IF NOT EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE id=v_queue AND status='cancelled')
              THEN RAISE EXCEPTION 'training_material_queue_optout_not_cancelled'; END IF;
            PERFORM hub.training_material_push_preference(training_sid,3,learner,'35799500451','player',training_exp,v_hash,true);
            PERFORM hub.enqueue_training_material_push('player',v_sub);
            IF EXISTS(SELECT 1 FROM hub.training_material_push_queue WHERE device_id=v_sub AND status='pending')
              THEN RAISE EXCEPTION 'training_material_queue_cancelled_revived'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7794',MESSAGE='rollback synthetic push consent';
          EXCEPTION WHEN SQLSTATE 'P7794' THEN NULL; END;
          BEGIN
            PERFORM hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
              'acknowledge',v_old_assignment,v_unit,gen_random_uuid());
            RAISE EXCEPTION 'training_material_ack_wrong_revision_accepted';
          EXCEPTION WHEN serialization_failure THEN
            IF SQLERRM<>'training_material_ack_stale' THEN RAISE; END IF;
          END;
          BEGIN
            PERFORM hub.training_passing_material_acknowledgment(training_sid,1,learner,'35799500451','player',training_exp,
              'acknowledge',v_old_assignment,v_unit,v_article_revision);
            RAISE EXCEPTION 'training_material_ack_stale_session_accepted';
          EXCEPTION WHEN insufficient_privilege THEN NULL; END;
          IF hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
            'acknowledge',v_old_assignment,v_unit,v_article_revision)->>'acknowledged' IS DISTINCT FROM 'true'
            THEN RAISE EXCEPTION 'training_material_ack_not_recorded'; END IF;
          PERFORM hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
            'acknowledge',v_old_assignment,v_unit,v_article_revision);
          IF (SELECT count(*) FROM hub.training_material_acknowledgments
            WHERE assignment_id=v_old_assignment AND revision_id=v_article_revision)<>1
            THEN RAISE EXCEPTION 'training_material_ack_duplicate'; END IF;
          IF hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
            'read',NULL,NULL,NULL)->>'acknowledged' IS DISTINCT FROM 'true'
            THEN RAISE EXCEPTION 'training_material_ack_not_persistent'; END IF;
          -- Each negative fixture modifies only the synthetic row and
          -- rolls back before the next independent check.
          BEGIN
            UPDATE hub.ai_education_briefs SET topic='passing_execution' WHERE id=v_brief;
            IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
              IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_wrong_focus_exposed'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7795',MESSAGE='rollback mismatched brief';
          EXCEPTION WHEN SQLSTATE 'P7795' THEN NULL; END;
          BEGIN
            UPDATE hub.ai_education_briefs SET language='en' WHERE id=v_brief;
            IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
              IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_wrong_brief_language_exposed'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7795',MESSAGE='rollback wrong brief language';
          EXCEPTION WHEN SQLSTATE 'P7795' THEN NULL; END;
          BEGIN
            UPDATE hub.ai_education_briefs SET age_min=8 WHERE id=v_brief;
            IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
              IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_wrong_brief_age_exposed'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7795',MESSAGE='rollback wrong brief age';
          EXCEPTION WHEN SQLSTATE 'P7795' THEN NULL; END;
          BEGIN
            -- Seed a future curriculum reference using the exact reviewed
            -- article, not a released assignment or altered current unit.
            INSERT INTO hub.training_unit_versions(policy_version,age_band,locale,position,unit_number,version,
              action,lesson_content_id,lesson_decision_version,quiz_id,quiz_fingerprint,objective,
              estimated_minutes,reviewed_by,review_reason)
            SELECT policy_version,age_band,locale,position,520,1,'approved',v_article,1,quiz_id,
              quiz_fingerprint,'Synthetic future unit',10,super_id,v_reason
              FROM hub.training_unit_versions WHERE id=v_unit;
            IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
              IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_future_curriculum_exposed'; END IF;
            RAISE EXCEPTION USING ERRCODE='P7795',MESSAGE='rollback future curriculum reference';
          EXCEPTION WHEN SQLSTATE 'P7795' THEN NULL; END;
          IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM v_read THEN RAISE EXCEPTION 'training_material_negative_fixture_changed_match'; END IF;
          PERFORM hub.admin_manage_training_lesson_band(super_digest,'withdraw',v_article,1,'U10','el',
            v_article_revision,1,1,'passing',v_reason,true);
          IF hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM v_none THEN RAISE EXCEPTION 'training_material_withdrawn_review_exposed'; END IF;
          IF hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
            'read',NULL,NULL,NULL) IS DISTINCT FROM '{"status":"no_material"}'::jsonb
            THEN RAISE EXCEPTION 'training_material_ack_withdrawn_projection'; END IF;
          BEGIN
            PERFORM hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
              'acknowledge',v_old_assignment,v_unit,v_article_revision);
            RAISE EXCEPTION 'training_material_ack_withdrawn_accepted';
          EXCEPTION WHEN serialization_failure THEN
            IF SQLERRM<>'training_material_ack_stale' THEN RAISE; END IF;
          END;
        END;
        BEGIN
          PERFORM hub.read_training_passing_material(training_sid,1,learner,'35799500451','player',training_exp);
          RAISE EXCEPTION 'training_material_stale_session_accepted';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        SET LOCAL ROLE ci_training_passing_verifier;
        BEGIN
          PERFORM hub.read_training_passing_material(training_sid,3,learner,'35799500451','player',training_exp);
          RAISE EXCEPTION 'training_material_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM hub.training_passing_material_acknowledgment(training_sid,3,learner,'35799500451','player',training_exp,
            'read',NULL,NULL,NULL);
          RAISE EXCEPTION 'training_material_ack_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM 1 FROM hub.training_material_acknowledgments;
          RAISE EXCEPTION 'training_material_ack_verifier_table_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM hub.training_material_push_eligible(gen_random_uuid());
          RAISE EXCEPTION 'training_material_push_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM 1 FROM hub.training_material_push_preferences;
          RAISE EXCEPTION 'training_material_push_verifier_table_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM hub.enqueue_training_material_push('player',gen_random_uuid());
          RAISE EXCEPTION 'training_material_queue_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM 1 FROM hub.training_material_push_queue;
          RAISE EXCEPTION 'training_material_queue_verifier_table_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM 1 FROM hub.claim_training_material_push(1);
          RAISE EXCEPTION 'training_material_push_claim_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM hub.finish_training_material_push(gen_random_uuid(),gen_random_uuid(),'complete');
          RAISE EXCEPTION 'training_material_push_finish_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM hub.may_dispatch_training_material_push(gen_random_uuid(),gen_random_uuid());
          RAISE EXCEPTION 'training_material_push_dispatch_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM 1 FROM hub.training_material_push_quiet_hours;
          RAISE EXCEPTION 'training_material_push_quiet_verifier_table_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM hub.scan_training_material_push(1);
          RAISE EXCEPTION 'training_material_scan_verifier_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM 1 FROM hub.training_material_push_scan_state;
          RAISE EXCEPTION 'training_material_scan_verifier_table_access';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        RESET ROLE;
        BEGIN
          PERFORM hub.admin_review_training_passing_scenario(super_digest,'withdraw',v_scenario,1,NULL,NULL,NULL,NULL,
            NULL,NULL,NULL,v_scenario_hash,NULL,NULL,v_reason,true);
          IF hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp)
            IS DISTINCT FROM jsonb_build_object('status','no_approved_practice','policy_version',1)
            THEN RAISE EXCEPTION 'training_recommendation_withdrawn_scenario_selected'; END IF;
          RAISE EXCEPTION USING ERRCODE='P7792',MESSAGE='rollback recommendation scenario withdrawal';
        EXCEPTION WHEN SQLSTATE 'P7792' THEN NULL; END;
        BEGIN
          UPDATE hub.training_delivery_release SET passing_game_enabled=false WHERE singleton;
          PERFORM hub.read_training_passing_recommendation(training_sid,3,learner,'35799500451','player',training_exp);
          RAISE EXCEPTION 'training_recommendation_disabled_gate_accepted';
        EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
        RAISE EXCEPTION USING ERRCODE='P7791',MESSAGE='rollback synthetic recommendation aggregates';
      EXCEPTION WHEN SQLSTATE 'P7791' THEN NULL; END;
      v_page:=hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
        'read',v_old_assignment,v_unit,NULL);
      IF v_page->>'status' IS DISTINCT FROM 'ready' OR jsonb_array_length(v_page->'questions')<>3
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_page->'questions') q
          WHERE q ? 'correct_index' OR q ? 'explanation' OR q ? 'answer_digest')
        THEN RAISE EXCEPTION 'training_assessment_read_wrong_or_key_leaked'; END IF;
      BEGIN
        PERFORM hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
          'submit',v_old_assignment,v_unit,jsonb_build_array(v_answers->0,v_answers->0,v_answers->2));
        RAISE EXCEPTION 'training_duplicate_question_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
          'submit',v_old_assignment,v_unit,jsonb_set(v_answers,'{0,question_id}',to_jsonb(gen_random_uuid())));
        RAISE EXCEPTION 'training_foreign_question_accepted';
      EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
      BEGIN
        PERFORM hub.training_unit_assessment(training_sid,1,learner,'35799500451','player',training_exp,
          'submit',v_old_assignment,v_unit,v_answers);
        RAISE EXCEPTION 'training_stale_assessment_session_accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      v_grade:=hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
        'submit',v_old_assignment,v_unit,v_answers);
      IF v_grade->>'status' IS DISTINCT FROM 'assessed' OR v_grade->>'score' IS DISTINCT FROM '0'
        OR v_grade->>'total' IS DISTINCT FROM '3' OR v_grade ? 'answer_digest' OR v_grade ? 'questions'
        THEN RAISE EXCEPTION 'training_server_score_wrong'; END IF;
      v_reordered:=jsonb_build_array(v_answers->2,v_answers->0,v_answers->1);
      v_retry:=hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
        'submit',v_old_assignment,v_unit,v_reordered);
      IF v_retry IS DISTINCT FROM v_grade THEN RAISE EXCEPTION 'training_assessment_retry_changed_grade'; END IF;
      -- Even an assessment scoring zero is a learning milestone. Retried
      -- submissions never create a second completed unit.
      IF NOT (hub.read_training_educational_achievements(training_sid,3,learner,'35799500451','player',training_exp)->'items'
        @> '[{"code":"first_assessment","target":1,"progress":1,"earned":true},
          {"code":"learning_consistency","target":4,"progress":1,"earned":false},
          {"code":"football_scholar","target":10,"progress":1,"earned":false}]'::jsonb)
        THEN RAISE EXCEPTION 'training_achievement_assessment_effort_wrong'; END IF;
      BEGIN
        PERFORM hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
          'submit',v_old_assignment,v_unit,jsonb_set(v_answers,'{0,selected_index}','0'::jsonb));
        RAISE EXCEPTION 'training_assessment_rescore_accepted';
      EXCEPTION WHEN serialization_failure THEN NULL; END;
      IF hub.advance_training_unit(training_sid,3,learner,'35799500451','player',training_exp,
        v_old_assignment,v_unit)->>'status' IS DISTINCT FROM 'no_approved_next_unit'
        THEN RAISE EXCEPTION 'training_unpublished_next_released'; END IF;
      INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
        provenance,approved_by,approved_at,published_at)
        VALUES(v_second_content,'lefteria_fc_academy','article','published','Synthetic second lesson',true,9,10,
          'human',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
      INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
        VALUES(v_second_revision,v_second_content,1,'Synthetic second lesson body','passed','passed');
      PERFORM hub.admin_manage_training_lesson_band(super_digest,'approve',v_second_content,1,'U10','el',
        v_second_revision,1,0,'passing',v_reason,true);
      INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
        reviewed_by,reviewed_at,published_at,created_by)
        VALUES(v_second_quiz,'lefteria_fc_academy',2,'passing','all','Synthetic second assessment',
          'published',super_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',super_id);
      INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
        SELECT gen_random_uuid(),v_second_quiz,n,'Synthetic second question '||n,
          '["One","Two","Three","Four"]'::jsonb,0,'Synthetic explanation' FROM generate_series(1,3) n;
      v_page:=hub.admin_review_training_unit(super_digest,'approve',1,'U10','el','all',2,0,
        v_second_content,1,v_second_quiz,hub.training_quiz_fingerprint(v_second_quiz),
        'Synthetic second passing objective',10,v_reason,true);
      v_second_unit:=(v_page->>'unit_version_id')::uuid;
      v_page:=hub.advance_training_unit(training_sid,3,learner,'35799500451','player',training_exp,
        v_old_assignment,v_unit);
      v_second_assignment:=(v_page->>'assignment_id')::uuid;
      IF v_page->>'status' IS DISTINCT FROM 'released' OR v_page->>'unit_number' IS DISTINCT FROM '2'
        OR v_page->>'unit_version_id' IS DISTINCT FROM v_second_unit::text
        OR (v_page->>'released_at')::timestamptz<v_release+interval '168 hours'
        OR v_page->>'lesson_completed_at' IS NOT NULL OR v_page->>'assessment' IS NOT NULL
        OR v_page->'clock'->>'quiz_ready' IS DISTINCT FROM 'false'
        THEN RAISE EXCEPTION 'training_d7_advancement_or_new_clock_wrong'; END IF;
      v_retry:=hub.advance_training_unit(training_sid,3,learner,'35799500451','player',training_exp,
        v_old_assignment,v_unit);
      IF v_retry->>'assignment_id' IS DISTINCT FROM v_second_assignment::text
        OR v_retry->>'released_at' IS DISTINCT FROM v_page->>'released_at'
        OR (SELECT count(*) FROM hub.training_learner_units WHERE learner_id=v_learner)<>2
        THEN RAISE EXCEPTION 'training_advance_retry_skipped_or_reset'; END IF;
      BEGIN
        UPDATE hub.training_unit_assessments SET score=3 WHERE assignment_id=v_old_assignment;
        RAISE EXCEPTION 'training_assessment_history_mutated';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7782',MESSAGE='rollback synthetic assessment progression';
    EXCEPTION WHEN SQLSTATE 'P7782' THEN NULL; END;
    IF hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
      'read',NULL,NULL,NULL)->>'status' IS DISTINCT FROM 'not_released'
      OR hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
      'release','en',NULL,NULL)->>'status' IS DISTINCT FROM 'no_approved_unit'
      THEN RAISE EXCEPTION 'training_read_or_unreviewed_locale_released'; END IF;
    v_first:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
      'release','el',NULL,NULL,NULL);
    v_assignment:=(v_first->>'assignment_id')::uuid;
    UPDATE hub.training_delivery_release SET passing_game_enabled=true WHERE singleton;
    IF hub.training_passing_run(training_sid,3,learner,'35799500451','player',training_exp,
      'start',v_assignment,v_unit,gen_random_uuid(),NULL)->>'status' IS DISTINCT FROM 'locked'
      OR EXISTS(SELECT 1 FROM hub.training_passing_runs WHERE learner_id=v_learner)
      THEN RAISE EXCEPTION 'training_game_d2_gate_wrong'; END IF;
    IF v_first->>'status' IS DISTINCT FROM 'released' OR v_assignment IS NULL
      OR v_first->>'unit_version_id' IS DISTINCT FROM v_unit::text
      OR v_first->'lesson'->>'revision_id' IS DISTINCT FROM v_revision::text
      OR v_first->'lesson'->>'body' IS DISTINCT FROM 'Synthetic first lesson body'
      OR v_first->>'lesson_completed_at' IS NOT NULL
      OR v_first->'clock'->>'quiz_ready' IS DISTINCT FROM 'false'
      OR v_first ? 'questions' OR v_first ? 'quiz_fingerprint'
      THEN RAISE EXCEPTION 'training_first_assignment_projection_invalid'; END IF;
    v_result:=hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
      'release','el',NULL,NULL);
    IF v_result->>'assignment_id' IS DISTINCT FROM v_first->>'assignment_id'
      OR v_result->>'released_at' IS DISTINCT FROM v_first->>'released_at'
      THEN RAISE EXCEPTION 'training_assignment_retry_reset_clock'; END IF;
    BEGIN
      PERFORM hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
        'complete',NULL,gen_random_uuid(),v_unit);
      RAISE EXCEPTION 'training_foreign_assignment_completed';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    BEGIN
      PERFORM hub.training_learner_unit(training_sid,1,learner,'35799500451','player',training_exp,
        'read',NULL,NULL,NULL);
      RAISE EXCEPTION 'training_stale_session_read_unit';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    v_done:=hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
      'complete',NULL,v_assignment,v_unit,NULL);
    IF v_done->>'lesson_completed_at' IS NULL OR v_done->'clock'->>'quiz_ready' IS DISTINCT FROM 'false'
      THEN RAISE EXCEPTION 'training_completion_or_d4_gate_wrong'; END IF;
    IF hub.training_unit_assessment(training_sid,3,learner,'35799500451','player',training_exp,
      'read',v_assignment,v_unit,NULL)->>'status' IS DISTINCT FROM 'locked'
      OR hub.advance_training_unit(training_sid,3,learner,'35799500451','player',training_exp,
      v_assignment,v_unit)->>'status' IS DISTINCT FROM 'locked'
      THEN RAISE EXCEPTION 'training_early_quiz_or_advance_allowed'; END IF;
    v_result:=hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
      'complete',NULL,v_assignment,v_unit);
    IF v_result->>'lesson_completed_at' IS DISTINCT FROM v_done->>'lesson_completed_at'
      OR (SELECT count(*) FROM hub.training_learner_units WHERE learner_id=v_learner)<>1
      OR (SELECT count(*) FROM hub.training_unit_lesson_completions WHERE assignment_id=v_assignment)<>1
      OR EXISTS(SELECT 1 FROM hub.learning_schedules WHERE identity_id=learner AND organization_id='lefteria_fc_academy')
      OR EXISTS(SELECT 1 FROM hub.player_quiz_tracks WHERE identity_id=learner AND organization_id='lefteria_fc_academy')
      THEN RAISE EXCEPTION 'training_completion_retry_or_legacy_clock_wrong'; END IF;
    PERFORM hub.admin_review_training_unit(super_digest,'withdraw',1,'U10','el','all',1,1,
      NULL,NULL,NULL,NULL,NULL,NULL,v_reason,true);
    v_result:=hub.training_learner_unit(training_sid,3,learner,'35799500451','player',training_exp,
      'read',NULL,NULL,NULL);
    IF v_result->>'status' IS DISTINCT FROM 'unit_review_required' OR v_result ? 'lesson'
      OR NOT EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions WHERE assignment_id=v_assignment)
      THEN RAISE EXCEPTION 'training_withdrawal_leaked_content_or_erased_evidence'; END IF;
    UPDATE hub.training_delivery_release SET enabled=false WHERE singleton;
    BEGIN
      PERFORM hub.mobile_training_delivery(training_sid,3,learner,'35799500451','player',training_exp,
        'read',NULL,NULL,NULL,NULL);
      RAISE EXCEPTION 'training_delivery_disabled_gate_open';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    RAISE EXCEPTION USING ERRCODE='P7781',MESSAGE='rollback synthetic first unit';
  EXCEPTION WHEN SQLSTATE 'P7781' THEN NULL; END;
  UPDATE club.academy_player_private_profiles SET
    birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '11 years')::date
    WHERE player_id=forward_player;
  training_repeat:=hub.start_training_academy_enrollment(training_sid,3,learner,'35799500451','player',
    training_exp,'lefteria_fc_academy');
  IF (training_repeat->>'classification_changed')::boolean IS DISTINCT FROM true
    OR training_repeat->>'age_band' IS DISTINCT FROM 'U10'
    OR training_repeat->>'started_at' IS DISTINCT FROM training_enrollment->>'started_at'
  THEN RAISE EXCEPTION 'training_age_transition_rewrote_original_enrollment'; END IF;
  BEGIN
    PERFORM hub.start_training_academy_enrollment(training_sid,1,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_stale_session_reopened_enrollment';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.academy_player_private_profiles SET birth_date_override=NULL WHERE player_id=forward_player;
  BEGIN
    PERFORM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_unknown_age_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.academy_player_private_profiles
    SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '5 years')::date
    WHERE player_id=forward_player;
  BEGIN
    PERFORM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_under_six_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.academy_player_private_profiles
    SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '19 years')::date
    WHERE player_id=forward_player;
  BEGIN
    PERFORM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_adult_age_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.academy_player_private_profiles
    SET birth_date_override=((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date
    WHERE player_id=forward_player;
  UPDATE hub.training_age_policies SET enabled=false WHERE version=1;
  BEGIN
    PERFORM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_disabled_age_policy_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE hub.training_age_policies SET enabled=true WHERE version=1;
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=super_id AND organization_id='lefteria_fc_academy';
  BEGIN
    PERFORM hub.resolve_training_academy_classification(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_ungranted_age_policy_reviewer_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(super_id,'lefteria_fc_academy');
  DELETE FROM club.academy_player_private_profiles WHERE player_id=forward_player;

  UPDATE club.football_locations SET is_active=false WHERE id=training_location;
  BEGIN
    PERFORM hub.resolve_training_academy_scopes(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_inactive_location_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.football_locations SET is_active=true WHERE id=training_location;
  UPDATE club.football_cities SET is_active=false WHERE id=training_city;
  BEGIN
    PERFORM hub.resolve_training_academy_scopes(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_inactive_city_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.football_cities SET is_active=true WHERE id=training_city;
  INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id)
    VALUES('lefteria_fc_academy',forward_player,training_other_group);
  BEGIN
    PERFORM hub.resolve_training_academy_scopes(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_additional_unassigned_group_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  DELETE FROM club.player_academy_groups
    WHERE organization_id='lefteria_fc_academy' AND player_id=forward_player
      AND academy_group_id=training_other_group;
  PERFORM hub.resolve_training_academy_scopes(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
  UPDATE club.players SET primary_academy_group_id=NULL WHERE id=forward_player;
  BEGIN
    PERFORM hub.resolve_training_academy_scopes(training_sid,3,learner,'35799500451','player',
      training_exp,'lefteria_fc_academy');
    RAISE EXCEPTION 'training_removed_membership_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  UPDATE identity.mobile_identities SET is_active=false WHERE id=learner;
  BEGIN
    PERFORM identity.assert_training_mobile_session(training_sid,3,learner,'35799500451','player',training_exp);
    RAISE EXCEPTION 'training_disabled_identity_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.mobile_identities SET is_active=true WHERE id=learner;
  PERFORM identity.revoke_training_mobile_session(training_sid,3,learner,'35799500451','player',training_exp);
  BEGIN
    PERFORM identity.assert_training_mobile_session(training_sid,3,learner,'35799500451','player',training_exp);
    RAISE EXCEPTION 'training_revoked_session_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.register_training_mobile_session(training_sid,learner,'35799500451','player',training_exp);
    RAISE EXCEPTION 'training_revoked_session_recreated';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.register_training_mobile_session(gen_random_uuid(),learner,'35799500451','player',
      date_trunc('second',clock_timestamp())-interval '1 second');
    RAISE EXCEPTION 'training_expired_session_registered';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Broad "Forward" must never be silently interpreted as striker or winger.
  IF hub.assert_current_quiz_player(learner,'35799500451','player',
       clock_timestamp()+interval '1 hour','lefteria_fc_academy')<>'all'
  THEN RAISE EXCEPTION 'unverified_forward_was_guessed'; END IF;
  result:=hub.read_admin_player_learning_position(
    super_digest,'lefteria_fc_academy',forward_player);
  IF result->>'effective_position'<>'all'
    OR (result->>'version')::bigint<>0
    OR result->>'specialization' IS NOT NULL
  THEN RAISE EXCEPTION 'unverified_forward_admin_read_invalid'; END IF;

  -- Manager, ungranted Super Admin, and foreign organization cannot approve.
  denied:=false;
  BEGIN
    PERFORM hub.set_admin_player_learning_position(
      manager_digest,'lefteria_fc_academy',forward_player,'Forward',0,'winger',
      'Coaching staff verified right winger');
  EXCEPTION WHEN insufficient_privilege OR raise_exception THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'manager_approved_player_specialization'; END IF;
  denied:=false;
  BEGIN
    PERFORM hub.read_admin_player_learning_position(
      other_digest,'lefteria_fc_academy',forward_player);
  EXCEPTION WHEN insufficient_privilege OR raise_exception THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'ungranted_super_admin_read_specialization'; END IF;
  denied:=false;
  BEGIN
    PERFORM hub.set_admin_player_learning_position(
      super_digest,'lefteria_fc',forward_player,'Forward',0,'striker',
      'Approved forward training specialty');
  EXCEPTION WHEN insufficient_privilege OR raise_exception OR no_data_found THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'cross_club_specialization_applied'; END IF;

  result:=hub.set_admin_player_learning_position(
    super_digest,'lefteria_fc_academy',forward_player,'Forward',0,'winger',
    'Coaching staff verified right winger');
  IF result->>'specialization'<>'winger'
    OR result->>'roster_position'<>'Forward'
    OR (result->>'version')::bigint<>1
    OR hub.assert_current_quiz_player(learner,'35799500451','player',
      clock_timestamp()+interval '1 hour','lefteria_fc_academy')<>'winger'
  THEN RAISE EXCEPTION 'verified_winger_not_selected_by_player'; END IF;
  IF (SELECT count(*) FROM hub.player_learning_specialization_events
      WHERE player_id=forward_player AND actor_id=super_id)<>1
  THEN RAISE EXCEPTION 'specialization_audit_missing'; END IF;

  -- Week 1 is still the individual starting point; an independent approved
  -- specialist quiz beats the general bank without exposing other positions.
  INSERT INTO hub.player_quizzes(
    id,organization_id,week_number,topic,position,title,status,
    reviewed_by,reviewed_at,published_at,created_by)
  VALUES(v_quiz,'lefteria_fc_academy',1,'positioning','winger',
         'Synthetic Winger Week One','published',super_id,
         clock_timestamp()-interval '2 days',
         clock_timestamp()-interval '1 day',super_id);
  INSERT INTO hub.player_quiz_questions(
    id,quiz_id,sequence,prompt,choices,correct_index,explanation)
  VALUES(gen_random_uuid(),v_quiz,1,'When should a winger stay wide on attack?',
           '["Stay wide","Leave","Stop","None"]'::jsonb,0,'Fixture private answer'),
        (gen_random_uuid(),v_quiz,2,'How does a winger help a quick transition?',
           '["Press","Sprint","Wait","Rest"]'::jsonb,1,'Fixture private answer'),
        (gen_random_uuid(),v_quiz,3,'Which support angle helps the fullback?',
           '["Outside","Inside","None","Back"]'::jsonb,1,'Fixture private answer');
  PERFORM hub.start_mobile_player_quiz_track(
    learner,'35799500451','player',clock_timestamp()+interval '1 hour',
    'lefteria_fc_academy');
  quiz:=hub.read_mobile_player_weekly_quiz(
    learner,'35799500451','player',clock_timestamp()+interval '1 hour',
    'lefteria_fc_academy');
  IF (quiz->'quiz'->>'id')::uuid IS DISTINCT FROM v_quiz
    OR (quiz->'quiz'->>'week_number')::integer<>1
    OR quiz::text LIKE '%correct_index%'
    OR quiz::text LIKE '%Fixture private answer%'
  THEN RAISE EXCEPTION 'verified_winger_week_one_quiz_invalid'; END IF;

  -- A Defender may be independently verified as fullback, not striker.
  result:=hub.set_admin_player_learning_position(
    super_digest,'lefteria_fc_academy',defender_player,'Defender',0,'fullback',
    'Coach verified both fullback duties');
  IF hub.assert_current_quiz_player(defender_identity,'35799500452','player',
    clock_timestamp()+interval '1 hour','lefteria_fc_academy')<>'fullback'
  THEN RAISE EXCEPTION 'verified_fullback_not_selected'; END IF;
  denied:=false;
  BEGIN
    PERFORM hub.set_admin_player_learning_position(
      super_digest,'lefteria_fc_academy',defender_player,'Defender',1,'striker',
      'This is not a compatible role');
  EXCEPTION WHEN invalid_parameter_value THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'incompatible_defender_striker_accepted'; END IF;
  denied:=false;
  BEGIN
    PERFORM hub.set_admin_player_learning_position(
      super_digest,'lefteria_fc_academy',forward_player,'Forward',0,'striker',
      'Stale editor version should fail');
  EXCEPTION WHEN serialization_failure THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'stale_specialization_version_accepted'; END IF;

  -- Changing canonical position invalidates the historical specialization
  -- immediately, until a Super Admin verifies the NEW canonical role.
  UPDATE club.players SET position='Midfielder' WHERE id=forward_player;
  IF hub.assert_current_quiz_player(learner,'35799500451','player',
    clock_timestamp()+interval '1 hour','lefteria_fc_academy')<>'midfielder'
  THEN RAISE EXCEPTION 'stale_specialization_survived_roster_change'; END IF;
  result:=hub.read_admin_player_learning_position(
    super_digest,'lefteria_fc_academy',forward_player);
  IF result->>'specialization' IS NOT NULL
    OR NOT (result->>'needs_reverification')::boolean
    OR (result->>'version')::bigint<>1
  THEN RAISE EXCEPTION 'roster_change_not_flagged_for_reverification'; END IF;
  denied:=false;
  BEGIN
    PERFORM hub.set_admin_player_learning_position(
      super_digest,'lefteria_fc_academy',forward_player,'Forward',1,'winger',
      'Expected roster should fail now');
  EXCEPTION WHEN serialization_failure THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'stale_canonical_roster_write_accepted'; END IF;
  result:=hub.set_admin_player_learning_position(
    super_digest,'lefteria_fc_academy',forward_player,'Midfielder',1,'winger',
    'Coach reverified midfielder wing role');
  IF (result->>'version')::bigint<>2
    OR (result->>'needs_reverification')::boolean
    OR result->>'effective_position'<>'winger'
  THEN RAISE EXCEPTION 'position_reverification_invalid'; END IF;
  result:=hub.set_admin_player_learning_position(
    super_digest,'lefteria_fc_academy',forward_player,'Midfielder',2,'all',
    'Coach withdrew individual specialty');
  IF (result->>'version')::bigint<>3
    OR result->>'specialization' IS NOT NULL
    OR result->>'effective_position'<>'midfielder'
  THEN RAISE EXCEPTION 'specialty_revocation_did_not_fallback'; END IF;
  IF (SELECT count(*) FROM hub.player_learning_specialization_events
      WHERE player_id=forward_player)<>3
  THEN RAISE EXCEPTION 'audit_history_lost_on_revoke'; END IF;

  -- Session revocation cannot be bypassed using the previously valid digest.
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp()
    WHERE token_digest=super_digest;
  denied:=false;
  BEGIN
    PERFORM hub.read_admin_player_learning_position(
      super_digest,'lefteria_fc_academy',forward_player);
  EXCEPTION WHEN insufficient_privilege OR raise_exception THEN denied:=true; END;
  IF NOT denied THEN RAISE EXCEPTION 'revoked_admin_session_read_specialization'; END IF;
END
$learning_position_test$;
ROLLBACK;
