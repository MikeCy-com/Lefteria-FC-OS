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
  v_writer_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_reviewer_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_bands CONSTANT jsonb:='["U6","U8","U8","U10","U10","U12","U12","U14","U14","U16","U16","U18","U18"]';
  v_all CONSTANT boolean[]:=ARRAY[true,true,true,true];
  v_none CONSTANT boolean[]:=ARRAY[false,false,false,false];
  v_reason CONSTANT text:='Synthetic reviewed curriculum for isolated readiness tests';
  v_previous integer;v_policy integer;v_other_policy integer;v_week integer;
  v_lesson uuid;v_revision uuid;v_quiz uuid;v_position text;
  v_lessons uuid[]:=ARRAY[]::uuid[];v_quizzes uuid[]:=ARRAY[]::uuid[];
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(v_writer,'ci-pilot-writer-'||v_writer,'Synthetic curriculum reviewer','super_admin',true,'fixture_only'),
          (v_reviewer,'ci-pilot-review-'||v_reviewer,'Synthetic policy reviewer','super_admin',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_writer,'lefteria_fc_academy'),(v_reviewer,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_writer_digest,v_writer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
          (gen_random_uuid(),v_reviewer_digest,v_reviewer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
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
      VALUES(v_revision,v_lesson,1,'Synthetic lesson text','passed','passed');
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
        SELECT gen_random_uuid(),v_quiz,n,'Synthetic question '||n,'["One","Two","Three","Four"]'::jsonb,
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
  PERFORM hub.admin_manage_training_age_policy(v_writer_digest,'disable',v_policy,v_policy,
    NULL,NULL,NULL,NULL,NULL,NULL,NULL,true);
  PERFORM pg_temp.assert_pilot_slots(v_policy,'U10','el','all','academy_player',v_none,'training_pilot_disabled_policy');
END $fixture$;
ROLLBACK;
