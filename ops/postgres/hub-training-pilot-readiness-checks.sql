\set ON_ERROR_STOP on
\set ECHO none
-- This test alone may create synthetic curriculum, in the exact disposable
-- integration database. No learner, assignment, or delivery is provisioned.
DO $guard$
BEGIN
  IF current_database() IS DISTINCT FROM 'lefteria_rewrite_identity_tests'
     OR current_user IS DISTINCT FROM 'lefteria_tests'
     OR session_user IS DISTINCT FROM 'lefteria_tests'
     OR (SELECT pg_catalog.pg_get_userbyid(datdba) FROM pg_catalog.pg_database
         WHERE datname=current_database()) IS DISTINCT FROM 'lefteria_tests'
     OR current_setting('port') IS DISTINCT FROM '54329'
     OR (inet_server_addr() IS NOT NULL AND host(inet_server_addr()) <> '127.0.0.1') THEN
    RAISE EXCEPTION 'training_pilot_fixture_wrong_database';
  END IF;
END $guard$;
BEGIN;
\ir hub-training-pilot-readiness-probe.sql

CREATE FUNCTION pg_temp.assert_pilot_slots(
  _policy integer,_band text,_locale text,_position text,_audience text,
  _expected boolean[],_check text
) RETURNS void LANGUAGE plpgsql SECURITY INVOKER AS $assert$
DECLARE v_slots integer[];v_ready boolean[];
BEGIN
  SELECT array_agg(unit_number ORDER BY unit_number),array_agg(ready ORDER BY unit_number) INTO v_slots,v_ready
    FROM pg_temp.training_pilot_readiness(_policy,_band,_locale,_position,_audience);
  IF v_slots IS DISTINCT FROM ARRAY[1,2,3,4] OR v_ready IS DISTINCT FROM _expected THEN
    RAISE EXCEPTION USING MESSAGE=_check;
  END IF;
END $assert$;

DO $fixture$
DECLARE
  v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  v_writer uuid:=gen_random_uuid();v_reviewer uuid:=gen_random_uuid();
  v_pack_reviewer uuid:=gen_random_uuid();v_capstone_reviewer uuid:=gen_random_uuid();
  v_writer_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_reviewer_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_pack_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_capstone_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_bands CONSTANT jsonb:='["U6","U8","U8","U10","U10","U12","U12","U14","U14","U16","U16","U18","U18"]';
  v_all CONSTANT boolean[]:=ARRAY[true,true,true,true];
  v_none CONSTANT boolean[]:=ARRAY[false,false,false,false];
  v_reason CONSTANT text:='Synthetic reviewed curriculum for isolated readiness tests';
  v_previous integer;v_policy integer;v_other_policy integer;v_week integer;
  v_lesson uuid;v_revision uuid;v_quiz uuid;v_position text;
  v_lessons uuid[]:=ARRAY[]::uuid[];v_quizzes uuid[]:=ARRAY[]::uuid[];
  v_pack_version uuid;v_legacy_version uuid;v_pack jsonb;v_pack_items jsonb;v_bad_items jsonb;
  v_pack_order uuid[];v_disciplines text[];v_snapshot jsonb;v_capstone jsonb;
  v_header_count bigint;v_item_count bigint;v_assignment_count bigint;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(v_writer,'ci-pilot-writer-'||v_writer,'Synthetic curriculum reviewer','super_admin',true,'fixture_only'),
          (v_reviewer,'ci-pilot-review-'||v_reviewer,'Synthetic policy reviewer','super_admin',true,'fixture_only'),
          (v_pack_reviewer,'ci-pack-review-'||v_pack_reviewer,'Synthetic pack reviewer','super_admin',true,'fixture_only'),
          (v_capstone_reviewer,'ci-capstone-review-'||v_capstone_reviewer,'Synthetic capstone reviewer','super_admin',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_writer,'lefteria_fc_academy'),(v_reviewer,'lefteria_fc_academy'),
      (v_pack_reviewer,'lefteria_fc_academy'),(v_capstone_reviewer,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_writer_digest,v_writer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
          (gen_random_uuid(),v_reviewer_digest,v_reviewer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
          (gen_random_uuid(),v_pack_digest,v_pack_reviewer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
          (gen_random_uuid(),v_capstone_digest,v_capstone_reviewer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,v_writer,true);
  SELECT coalesce(max(version),0) INTO v_previous FROM hub.training_age_policies WHERE enabled;
  v_other_policy:=(hub.admin_manage_training_age_policy(v_writer_digest,'prepare',NULL,v_previous,v_today-30,
    v_today+100,v_today,v_bands,false,NULL,NULL,NULL)->>'version')::integer;
  v_policy:=(hub.admin_manage_training_age_policy(v_writer_digest,'prepare',NULL,v_previous,v_today-30,
    v_today+100,v_today,v_bands,true,NULL,NULL,NULL)->>'version')::integer;
  PERFORM hub.admin_manage_training_age_policy(v_reviewer_digest,'activate',v_policy,v_previous,NULL,NULL,
    NULL,NULL,NULL,gen_random_uuid(),gen_random_uuid(),true);

  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_none,'training_pilot_empty');
  FOR v_week IN 1..4 LOOP
    v_lesson:=gen_random_uuid();v_revision:=gen_random_uuid();
    INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
      provenance,approved_by,approved_at,published_at)
      VALUES(v_lesson,'lefteria_fc_academy','article','published','Synthetic week lesson',true,9,10,
        'human',v_writer,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
    INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
      VALUES(v_revision,v_lesson,1,'Synthetic lesson text for week '||v_week,'passed','passed');
    PERFORM hub.admin_manage_training_lesson_band(v_writer_digest,'approve',v_lesson,v_policy,'U10','el',
      v_revision,1,0,'passing',v_reason,true);
    v_lessons:=array_append(v_lessons,v_lesson);
    FOREACH v_position IN ARRAY ARRAY['all','striker'] LOOP
      v_quiz:=gen_random_uuid();
      INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
        reviewed_by,reviewed_at,published_at,created_by)
        VALUES(v_quiz,'lefteria_fc_academy',v_week,'passing',v_position,'Synthetic weekly assessment',
          'published',v_writer,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',v_writer);
      INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
        SELECT gen_random_uuid(),v_quiz,n,'Synthetic week '||v_week||' question '||n,'["One","Two","Three","Four"]'::jsonb,
          0,'Synthetic explanation' FROM generate_series(1,3) n;
      PERFORM hub.admin_review_training_unit(v_writer_digest,'approve',v_policy,'U10','el',v_position,v_week,
        0,v_lesson,1,v_quiz,hub.training_quiz_fingerprint(v_quiz),'Synthetic weekly objective',10,v_reason,true);
      IF v_position='all' THEN v_quizzes:=array_append(v_quizzes,v_quiz); END IF;
    END LOOP;
    IF v_week=3 THEN
      PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',ARRAY[true,true,true,false],
        'training_pilot_fourth_week_missing');
    END IF;
  END LOOP;
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_all,'training_pilot_four_weeks');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','striker','academy_player',v_all,'training_pilot_exact_specialization');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','fan_player',v_all,'training_pilot_fan_four_weeks');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','striker','fan_player',v_none,'training_pilot_fan_position_denied');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','en','all','academy_player',v_none,'training_pilot_locale_fallback');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','goalkeeper','academy_player',v_none,'training_pilot_position_fallback');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U8','el','all','academy_player',v_none,'training_pilot_band_fallback');
  PERFORM pg_temp.assert_pilot_slots(v_other_policy,'U10','el','all','academy_player',v_none,'training_pilot_policy_fallback');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','parent',v_none,'training_pilot_invalid_audience');
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all',NULL,v_none,'training_pilot_null_audience');

  BEGIN
    PERFORM hub.admin_review_training_unit(v_writer_digest,'withdraw',v_policy,'U10','el','all',3,1,
      NULL,NULL,NULL,NULL,NULL,NULL,v_reason,true);
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',ARRAY[true,true,false,true],
      'training_pilot_withdrawn_week');
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    -- A newly reviewed revision invalidates the old decision pointer without
    -- withdrawing or rewriting that older unit.
    v_revision:=gen_random_uuid();
    INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
      VALUES(v_revision,v_lessons[2],2,'Synthetic updated lesson text','passed','passed');
    UPDATE hub.content SET version=2 WHERE id=v_lessons[2];
    PERFORM hub.admin_manage_training_lesson_band(v_writer_digest,'approve',v_lessons[2],v_policy,'U10','el',
      v_revision,2,1,'passing',v_reason,true);
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',ARRAY[true,false,true,true],
      'training_pilot_stale_lesson_review');
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    UPDATE hub.player_quiz_questions SET correct_index=1 WHERE quiz_id=v_quizzes[4] AND sequence=1;
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','fan_player',ARRAY[true,true,true,false],
      'training_pilot_changed_quiz_fingerprint');
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_writer AND organization_id='lefteria_fc_academy';
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_none,'training_pilot_curriculum_grant_revoked');
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_reviewer AND organization_id='lefteria_fc_academy';
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','fan_player',v_none,'training_pilot_policy_grant_revoked');
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    DELETE FROM hub.training_age_policy_bands WHERE policy_version=v_policy AND age_years=18;
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_none,'training_pilot_incomplete_policy');
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    UPDATE hub.training_age_policies SET fan_enrollment_enabled=false WHERE version=v_policy;
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','fan_player',v_none,'training_pilot_fan_policy_gate');
    PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_all,'training_pilot_academy_separate_gate');
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;

  -- Prepared pack membership is not a pilot release. Use the existing
  -- synthetic reviewed sources and one new, canonical version/capstone.
  v_quiz:=gen_random_uuid();
  INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
    reviewed_by,reviewed_at,published_at,created_by)
    VALUES(v_quiz,'lefteria_fc_academy',5,'passing','all','Synthetic pack capstone',
      'published',v_writer,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',v_writer);
  INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
    SELECT gen_random_uuid(),v_quiz,n,'Synthetic pack question '||n,'["One","Two","Three","Four"]'::jsonb,
      0,'Synthetic explanation' FROM generate_series(1,3) n;
  PERFORM hub.admin_review_training_unit(v_writer_digest,'approve',v_policy,'U10','el','all',5,
    0,v_lessons[1],1,v_quiz,hub.training_quiz_fingerprint(v_quiz),'Synthetic weekly pack objective',10,v_reason,true);
  v_pack_version:=hub.current_training_unit_version(v_policy,'U10','el','all',5);
  IF v_pack_version IS NULL THEN RAISE EXCEPTION 'training_pack_fixture_version_missing'; END IF;
  v_pack_items:=jsonb_build_array(
    jsonb_build_object('lesson_content_id',v_lessons[1],'lesson_decision_version',1,'discipline','technical'),
    jsonb_build_object('lesson_content_id',v_lessons[2],'lesson_decision_version',1,'discipline','technical'),
    jsonb_build_object('lesson_content_id',v_lessons[3],'lesson_decision_version',1,'discipline','tactical'),
    jsonb_build_object('lesson_content_id',v_lessons[4],'lesson_decision_version',1,'discipline','physical'));

  BEGIN
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,jsonb_build_array(v_pack_items->0),v_reason,true);
    RAISE EXCEPTION 'training_pack_single_item_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_pack_items,v_reason,false);
    RAISE EXCEPTION 'training_pack_unattested_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    v_bad_items:=jsonb_set(v_pack_items,'{1,discipline}','"unknown"'::jsonb);
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_bad_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_unknown_discipline_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    v_bad_items:=jsonb_set(v_pack_items,'{1}',v_pack_items->0);
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_bad_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_duplicate_lesson_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    v_bad_items:=jsonb_set(v_pack_items,'{1,lesson_decision_version}','2'::jsonb);
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_bad_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_stale_lesson_decision_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    v_bad_items:=jsonb_set(v_pack_items,'{1,lesson_content_id}',to_jsonb(gen_random_uuid()));
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_bad_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_unknown_lesson_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    v_bad_items:=jsonb_build_array(v_pack_items->1,v_pack_items->0,v_pack_items->2,v_pack_items->3);
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_bad_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_anchor_mismatch_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_writer AND organization_id='lefteria_fc_academy';
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_pack_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_revoked_reviewer_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_unit_pack_items WHERE unit_version_id=v_pack_version)
    OR EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes WHERE unit_version_id=v_pack_version)
    THEN RAISE EXCEPTION 'training_pack_rejected_attempt_left_partial_membership'; END IF;

  v_pack:=hub.admin_prepare_training_unit_pack(v_pack_digest,v_pack_version,v_pack_items,v_reason,true);
  IF v_pack->>'status' IS DISTINCT FROM 'prepared' OR (v_pack->>'unit_version_id')::uuid IS DISTINCT FROM v_pack_version
    OR (v_pack->>'item_count')::integer IS DISTINCT FROM 4 OR (v_pack->>'delivery_enabled')::boolean IS DISTINCT FROM false
    THEN RAISE EXCEPTION 'training_pack_preparation_receipt_invalid'; END IF;
  -- Execute the real deferred composite FK check in the rolled-back fixture,
  -- rather than relying on an outer transaction that never commits.
  SET CONSTRAINTS hub.training_unit_pack_item_shape_fk IMMEDIATE;
  SET CONSTRAINTS hub.training_unit_pack_item_shape_fk DEFERRED;
  SELECT array_agg(lesson_content_id ORDER BY sequence),array_agg(discipline ORDER BY sequence)
    INTO v_pack_order,v_disciplines FROM hub.training_unit_pack_items WHERE unit_version_id=v_pack_version;
  IF v_pack_order IS DISTINCT FROM v_lessons OR v_disciplines IS DISTINCT FROM ARRAY['technical','technical','tactical','physical']
    OR NOT EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes s WHERE s.unit_version_id=v_pack_version
      AND s.delivery_mode='pack_prepared' AND s.item_count=4 AND s.reviewed_by=v_pack_reviewer
      AND s.policy_version=v_policy AND s.age_band='U10' AND s.locale='el')
    OR EXISTS(SELECT 1 FROM hub.training_learner_units a WHERE a.unit_version_id=v_pack_version)
    THEN RAISE EXCEPTION 'training_pack_exact_membership_not_preserved'; END IF;
  BEGIN
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_pack_version,v_pack_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_reseal_accepted';
  EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
  BEGIN
    UPDATE hub.training_unit_pack_items SET discipline='physical' WHERE unit_version_id=v_pack_version AND sequence=1;
    RAISE EXCEPTION 'training_pack_item_mutation_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    DELETE FROM hub.training_unit_pack_items WHERE unit_version_id=v_pack_version AND sequence=1;
    RAISE EXCEPTION 'training_pack_item_deletion_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    UPDATE hub.training_unit_delivery_shapes SET item_count=5 WHERE unit_version_id=v_pack_version;
    RAISE EXCEPTION 'training_pack_shape_mutation_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    INSERT INTO hub.training_unit_pack_items(unit_version_id,sequence,policy_version,age_band,locale,item_count,
      lesson_content_id,lesson_decision_version,discipline)
      VALUES(v_pack_version,5,v_policy,'U10','el',4,v_lessons[1],1,'technical');
    RAISE EXCEPTION 'training_pack_late_item_accepted';
  EXCEPTION WHEN check_violation OR unique_violation THEN NULL; END;

  -- Whole-membership and explicit capstone review remain distinct from delivery.
  v_snapshot:=hub.current_prepared_training_pack(v_pack_version);
  IF v_snapshot IS NULL OR jsonb_array_length(v_snapshot->'members')<>4
    OR (v_snapshot->>'unit_version_id')::uuid IS DISTINCT FROM v_pack_version
    OR (v_snapshot->>'quiz_id')::uuid IS DISTINCT FROM v_quiz
    OR v_snapshot->>'quiz_fingerprint' IS DISTINCT FROM hub.training_quiz_fingerprint(v_quiz)
    OR hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM false
    THEN RAISE EXCEPTION 'training_pack_capstone_preparation_missing'; END IF;
  IF hub.current_prepared_training_pack(hub.current_training_unit_version(v_policy,'U10','el','all',1)) IS NOT NULL
    THEN RAISE EXCEPTION 'training_pack_capstone_legacy_accepted'; END IF;
  BEGIN
    PERFORM hub.admin_review_training_pack_capstone(v_capstone_digest,v_pack_version,v_snapshot,v_reason,false);
    RAISE EXCEPTION 'training_pack_capstone_unattested_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM hub.admin_review_training_pack_capstone(v_capstone_digest,v_pack_version,
      jsonb_set(v_snapshot,'{members,1,discipline}','"physical"'::jsonb),v_reason,true);
    RAISE EXCEPTION 'training_pack_capstone_wrong_membership_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  BEGIN
    PERFORM hub.admin_review_training_pack_capstone(v_capstone_digest,v_pack_version,
      jsonb_set(v_snapshot,'{quiz_fingerprint}',to_jsonb(repeat('0',64))),v_reason,true);
    RAISE EXCEPTION 'training_pack_capstone_wrong_quiz_accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  BEGIN
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_capstone_reviewer AND organization_id='lefteria_fc_academy';
    PERFORM hub.admin_review_training_pack_capstone(v_capstone_digest,v_pack_version,v_snapshot,v_reason,true);
    RAISE EXCEPTION 'training_pack_capstone_unauthorized_review_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    INSERT INTO hub.training_pack_capstone_reviews(unit_version_id,reviewed_by,reviewed_at,review_reason)
      VALUES(v_pack_version,v_capstone_reviewer,clock_timestamp(),v_reason);
    RAISE EXCEPTION 'training_pack_capstone_supplied_time_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_pack_capstone_reviews WHERE unit_version_id=v_pack_version)
    THEN RAISE EXCEPTION 'training_pack_capstone_rejected_review_left_evidence'; END IF;

  v_capstone:=hub.admin_review_training_pack_capstone(v_capstone_digest,v_pack_version,v_snapshot,v_reason,true);
  IF v_capstone->>'status' IS DISTINCT FROM 'capstone_reviewed'
    OR (v_capstone->>'delivery_enabled')::boolean IS DISTINCT FROM false
    OR hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM true
    OR NOT EXISTS(SELECT 1 FROM hub.training_pack_capstone_reviews WHERE unit_version_id=v_pack_version AND reviewed_by=v_capstone_reviewer)
    THEN RAISE EXCEPTION 'training_pack_capstone_review_not_preserved'; END IF;
  BEGIN
    PERFORM hub.admin_review_training_pack_capstone(v_capstone_digest,v_pack_version,v_snapshot,v_reason,true);
    RAISE EXCEPTION 'training_pack_capstone_duplicate_review_accepted';
  EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
  BEGIN
    -- The anchor remains approved, but the reviewed second member does not.
    SELECT revision_id INTO STRICT v_revision FROM hub.training_lesson_band_events
      WHERE content_id=v_lessons[2] AND policy_version=v_policy AND age_band='U10' AND locale='el' AND decision_version=1;
    PERFORM hub.admin_manage_training_lesson_band(v_writer_digest,'withdraw',v_lessons[2],v_policy,'U10','el',
      v_revision,1,1,'passing',v_reason,true);
    IF hub.current_training_unit_version(v_policy,'U10','el','all',5) IS DISTINCT FROM v_pack_version
      OR hub.current_prepared_training_pack(v_pack_version) IS NOT NULL
      OR hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM false
      THEN RAISE EXCEPTION 'training_pack_capstone_non_anchor_withdrawal_accepted'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    v_revision:=gen_random_uuid();
    INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
      VALUES(v_revision,v_lessons[3],2,'Synthetic updated non-anchor pack lesson','passed','passed');
    UPDATE hub.content SET version=2 WHERE id=v_lessons[3];
    PERFORM hub.admin_manage_training_lesson_band(v_writer_digest,'approve',v_lessons[3],v_policy,'U10','el',
      v_revision,2,1,'passing',v_reason,true);
    IF hub.current_training_unit_version(v_policy,'U10','el','all',5) IS DISTINCT FROM v_pack_version
      OR hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM false
      THEN RAISE EXCEPTION 'training_pack_capstone_non_anchor_supersession_accepted'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_pack_reviewer AND organization_id='lefteria_fc_academy';
    IF hub.current_training_unit_version(v_policy,'U10','el','all',5) IS DISTINCT FROM v_pack_version
      OR hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM false
      THEN RAISE EXCEPTION 'training_pack_capstone_revoked_pack_reviewer_accepted'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=v_capstone_reviewer AND organization_id='lefteria_fc_academy';
    IF hub.current_prepared_training_pack(v_pack_version) IS NULL
      OR hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM false
      THEN RAISE EXCEPTION 'training_pack_capstone_revoked_capstone_reviewer_accepted'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    UPDATE hub.player_quiz_questions SET correct_index=1 WHERE quiz_id=v_quiz AND sequence=1;
    IF hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM false
      THEN RAISE EXCEPTION 'training_pack_capstone_changed_quiz_accepted'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7940',MESSAGE='training_pilot_subtransaction_reset';
  EXCEPTION WHEN SQLSTATE 'P7940' THEN NULL; END;
  BEGIN
    UPDATE hub.training_pack_capstone_reviews SET review_reason='Mutated review' WHERE unit_version_id=v_pack_version;
    RAISE EXCEPTION 'training_pack_capstone_mutation_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    DELETE FROM hub.training_pack_capstone_reviews WHERE unit_version_id=v_pack_version;
    RAISE EXCEPTION 'training_pack_capstone_deletion_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    TRUNCATE hub.training_pack_capstone_reviews;
    RAISE EXCEPTION 'training_pack_capstone_truncate_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF hub.current_prepared_training_pack(v_pack_version) IS DISTINCT FROM v_snapshot
    OR hub.training_pack_capstone_current(v_pack_version) IS DISTINCT FROM true
    OR NOT EXISTS(SELECT 1 FROM hub.training_pack_capstone_reviews WHERE unit_version_id=v_pack_version AND reviewed_by=v_capstone_reviewer)
    OR hub.training_scalar_unit_permitted(v_pack_version) IS DISTINCT FROM false
    OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_version_id=v_pack_version)
    THEN RAISE EXCEPTION 'training_pack_capstone_history_or_hold_changed'; END IF;
  RAISE NOTICE 'Prepared pack capstone: exact membership and quiz, separate reviewers, stale member/revocation/quiz rejection, immutable evidence and delivery hold';

  -- Assert actual enabled BEFORE INSERT trigger ordering, not just names
  -- in the migration. The existing strict learner pinning must remain.
  IF NOT EXISTS (
    SELECT 1 FROM pg_catalog.pg_trigger g JOIN pg_catalog.pg_trigger a
      ON a.tgrelid=g.tgrelid
    WHERE g.tgrelid='hub.training_learner_units'::regclass
      AND g.tgname='training_00_unit_delivery_shape_guard' AND a.tgname='training_school_assessment_guard'
      AND NOT g.tgisinternal AND NOT a.tgisinternal
      AND (g.tgtype::integer & 7)=7 AND (a.tgtype::integer & 7)=7
      AND g.tgenabled IN ('O','A') AND a.tgenabled IN ('O','A')
      AND g.tgname::text COLLATE "C" < a.tgname::text COLLATE "C"
  ) THEN RAISE EXCEPTION 'training_pack_guard_precedence_missing'; END IF;
  BEGIN
    -- The shape guard must deny the old scalar writer before any enrollment
    -- foreign key; no learner or assignment is provisioned by this probe.
    INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
      VALUES(gen_random_uuid(),gen_random_uuid(),v_pack_version,5,clock_timestamp());
    RAISE EXCEPTION 'training_pack_legacy_assignment_accepted';
  EXCEPTION WHEN SQLSTATE '55000' THEN
    IF SQLERRM<>'training_pack_delivery_not_enabled' THEN RAISE; END IF;
  END;

  BEGIN
    INSERT INTO hub.training_pack_item_starts(assignment_id,unit_version_id,sequence)
      VALUES(gen_random_uuid(),v_pack_version,1);
    RAISE EXCEPTION 'training_pack_missing_assignment_start_accepted';
  EXCEPTION WHEN foreign_key_violation THEN
    IF SQLERRM<>'training_pack_start_assignment_missing' THEN RAISE; END IF;
  END;
  BEGIN
    INSERT INTO hub.training_pack_item_completions(assignment_id,unit_version_id,sequence)
      VALUES(gen_random_uuid(),v_pack_version,1);
    RAISE EXCEPTION 'training_pack_missing_start_completion_accepted';
  EXCEPTION WHEN foreign_key_violation THEN
    IF SQLERRM<>'training_pack_completion_start_missing' THEN RAISE; END IF;
  END;
  BEGIN
    INSERT INTO hub.training_pack_item_starts(assignment_id,unit_version_id,sequence,started_at)
      VALUES(gen_random_uuid(),v_pack_version,1,clock_timestamp());
    RAISE EXCEPTION 'training_pack_supplied_start_time_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN
    IF SQLERRM<>'training_pack_start_time_server_only' THEN RAISE; END IF;
  END;
  BEGIN
    INSERT INTO hub.training_pack_item_completions(assignment_id,unit_version_id,sequence,completed_at)
      VALUES(gen_random_uuid(),v_pack_version,1,'infinity');
    RAISE EXCEPTION 'training_pack_supplied_completion_time_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN
    IF SQLERRM<>'training_pack_completion_time_server_only' THEN RAISE; END IF;
  END;
  BEGIN
    TRUNCATE hub.training_pack_item_completions;
    RAISE EXCEPTION 'training_pack_item_completion_truncate_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    TRUNCATE hub.training_pack_item_starts,hub.training_pack_item_completions;
    RAISE EXCEPTION 'training_pack_item_evidence_truncate_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_pack_item_starts)
    OR EXISTS(SELECT 1 FROM hub.training_pack_item_completions)
    THEN RAISE EXCEPTION 'training_pack_rejected_item_evidence_left_rows'; END IF;
  RAISE NOTICE 'Prepared pack item evidence: missing assignment/start and supplied times denied, joint truncate refused';

  -- The owner helper and direct scalar completion trigger must reject a
  -- real reviewed pack even before a nonexistent assignment reaches its FK.
  IF hub.training_scalar_unit_permitted(v_pack_version) IS DISTINCT FROM false
    THEN RAISE EXCEPTION 'training_pack_scalar_helper_accepted'; END IF;
  BEGIN
    INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
      VALUES(gen_random_uuid(),v_pack_version,clock_timestamp());
    RAISE EXCEPTION 'training_pack_scalar_completion_accepted';
  EXCEPTION WHEN SQLSTATE '55000' THEN
    IF SQLERRM<>'training_delivery_disabled' THEN RAISE; END IF;
  END;
  IF EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions WHERE unit_version_id=v_pack_version)
    OR EXISTS(SELECT 1 FROM hub.training_lesson_ready_notices WHERE unit_version_id=v_pack_version)
    THEN RAISE EXCEPTION 'training_pack_scalar_probe_left_evidence'; END IF;
  IF EXISTS(SELECT 1 FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid=p.pronamespace
    WHERE n.nspname='hub' AND p.proname IN ('training_scalar_unit_permitted','guard_training_scalar_lesson_completion')
      AND EXISTS(SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a WHERE a.grantee=0))
    THEN RAISE EXCEPTION 'training_pack_scalar_public_privileges'; END IF;

  -- Existing legacy shape is an exclusive seal, not a curriculum review.
  v_legacy_version:=hub.current_training_unit_version(v_policy,'U10','el','all',1);
  -- An early legacy seal must roll back if existing strict learner
  -- validation rejects the assignment. No learner is provisioned.
  IF EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes WHERE unit_version_id=v_legacy_version)
    THEN RAISE EXCEPTION 'training_pack_legacy_fixture_already_sealed'; END IF;
  IF hub.training_scalar_unit_permitted(v_legacy_version) IS DISTINCT FROM true
    THEN RAISE EXCEPTION 'training_pack_unsealed_legacy_helper_denied'; END IF;
  BEGIN
    INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
      VALUES(gen_random_uuid(),gen_random_uuid(),v_legacy_version,1,clock_timestamp());
    RAISE EXCEPTION 'training_pack_missing_learner_accepted';
  EXCEPTION WHEN no_data_found THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes WHERE unit_version_id=v_legacy_version)
    OR EXISTS(SELECT 1 FROM hub.training_learner_units WHERE unit_version_id=v_legacy_version)
    THEN RAISE EXCEPTION 'training_pack_failed_legacy_insert_left_evidence'; END IF;
  INSERT INTO hub.training_unit_delivery_shapes(unit_version_id,policy_version,age_band,locale,delivery_mode,item_count)
    VALUES(v_legacy_version,v_policy,'U10','el','legacy',0);
  IF hub.training_scalar_unit_permitted(v_legacy_version) IS DISTINCT FROM true
    THEN RAISE EXCEPTION 'training_pack_legacy_helper_denied'; END IF;
  BEGIN
    INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
      VALUES(gen_random_uuid(),v_legacy_version,clock_timestamp());
    RAISE EXCEPTION 'training_pack_scalar_missing_legacy_assignment_accepted';
  EXCEPTION WHEN foreign_key_violation THEN NULL; END;
  RAISE NOTICE 'Scalar pack hold: prepared helper and completion denied, unsealed and sealed legacy permitted';
  BEGIN
    PERFORM hub.admin_prepare_training_unit_pack(v_writer_digest,v_legacy_version,v_pack_items,v_reason,true);
    RAISE EXCEPTION 'training_pack_legacy_shape_repurposed';
  EXCEPTION WHEN SQLSTATE '55000' THEN NULL; END;
  IF EXISTS(SELECT 1 FROM hub.training_unit_pack_items WHERE unit_version_id=v_legacy_version)
    THEN RAISE EXCEPTION 'training_pack_legacy_membership_modified'; END IF;
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_all,'training_pack_legacy_pilot_changed');
  -- Immutable evidence must survive statement-level TRUNCATE, which
  -- does not fire DELETE triggers. This is a rollback-only database.
  SELECT count(*) INTO v_header_count FROM hub.training_unit_delivery_shapes;
  SELECT count(*) INTO v_item_count FROM hub.training_unit_pack_items;
  SELECT count(*) INTO v_assignment_count FROM hub.training_learner_units;
  BEGIN
    TRUNCATE hub.training_unit_pack_items,hub.training_pack_item_starts,hub.training_pack_item_completions;
    RAISE EXCEPTION 'training_pack_item_truncate_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    TRUNCATE hub.training_unit_pack_items,hub.training_pack_item_starts,hub.training_pack_item_completions,hub.training_pack_capstone_reviews,hub.training_unit_delivery_shapes;
    RAISE EXCEPTION 'training_pack_joint_truncate_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF (SELECT count(*) FROM hub.training_unit_delivery_shapes)<>v_header_count
    OR (SELECT count(*) FROM hub.training_unit_pack_items)<>v_item_count
    OR (SELECT count(*) FROM hub.training_learner_units)<>v_assignment_count
    OR NOT EXISTS(SELECT 1 FROM hub.training_unit_delivery_shapes
      WHERE unit_version_id=v_pack_version AND delivery_mode='pack_prepared' AND item_count=4)
    OR (SELECT array_agg(lesson_content_id ORDER BY sequence) FROM hub.training_unit_pack_items
      WHERE unit_version_id=v_pack_version) IS DISTINCT FROM v_pack_order
    THEN RAISE EXCEPTION 'training_pack_truncate_changed_evidence'; END IF;

  -- Effective restricted role grants are checked by the post-provision identity
  -- integration suite; this owner fixture runs before those roles exist.
  -- Neither the new tables nor the private writer grant PUBLIC access.
  IF EXISTS(SELECT 1 FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname='hub' AND c.relname IN ('training_unit_delivery_shapes','training_unit_pack_items','training_pack_capstone_reviews')
        AND (NOT c.relrowsecurity OR EXISTS(SELECT 1 FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a WHERE a.grantee=0)))
    OR EXISTS(SELECT 1 FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid=p.pronamespace
      WHERE n.nspname='hub' AND p.proname IN ('admin_prepare_training_unit_pack','current_prepared_training_pack',
        'guard_training_pack_capstone_review','admin_review_training_pack_capstone','training_pack_capstone_current')
        AND EXISTS(SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a WHERE a.grantee=0))
    THEN RAISE EXCEPTION 'training_pack_public_privileges'; END IF;
  RAISE NOTICE 'Prepared weekly pack: ordered exact membership, rejected invalid/revoked/duplicate inputs, immutable seal, blocked scalar delivery and legacy compatibility passed';

  PERFORM hub.admin_manage_training_age_policy(v_writer_digest,'disable',v_policy,v_policy,
    NULL,NULL,NULL,NULL,NULL,NULL,NULL,true);
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_none,'training_pilot_disabled_policy');
END $fixture$;
ROLLBACK;
