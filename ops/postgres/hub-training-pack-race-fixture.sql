DO $guard$
BEGIN
 IF current_database() <> 'lefteria_identity_pack_race_probe'
 OR current_user <> 'lefteria_tests' OR session_user <> 'lefteria_tests'
 OR (SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname=current_database()) <> 'lefteria_tests'
 OR current_setting('port') <> '54329'
 OR host(inet_server_addr()) IS DISTINCT FROM '127.0.0.1'
 THEN RAISE EXCEPTION 'pack_race_wrong_database'; END IF;
END $guard$;
BEGIN;
CREATE TABLE public.ci_pack_race_fixture(
 n integer PRIMARY KEY, digest text NOT NULL, learner uuid NOT NULL,
 version uuid NOT NULL, assignment uuid NOT NULL, items jsonb NOT NULL,
 released timestamptz NOT NULL
);
DO $fixture$
DECLARE
 v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
 v_writer uuid:=gen_random_uuid();v_reviewer uuid:=gen_random_uuid();
 v_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
 v_review_digest text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
 v_bands CONSTANT jsonb:='["U6","U8","U8","U10","U10","U12","U12","U14","U14","U16","U16","U18","U18"]';
 v_reason CONSTANT text:='Synthetic reviewed curriculum for isolated pack race tests';
 v_previous integer;v_policy integer;v_week integer;v_i integer;
 v_band text;v_age_min integer;v_age_max integer;
 v_city uuid:=gen_random_uuid();v_site uuid:=gen_random_uuid();v_scope uuid:=gen_random_uuid();
 v_group text:='ci-pack-race-'||gen_random_uuid()::text;
 v_player text;v_learner uuid;v_lesson uuid;v_rev uuid;v_lessons uuid[];v_quiz uuid;v_unit uuid;
BEGIN
 INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
 VALUES(v_writer,'ci-pack-writer-'||v_writer,'Synthetic curriculum reviewer','super_admin',true,'fixture_only'),
       (v_reviewer,'ci-pack-review-'||v_reviewer,'Synthetic policy reviewer','super_admin',true,'fixture_only');
 INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
 VALUES(v_writer,'lefteria_fc_academy'),(v_reviewer,'lefteria_fc_academy');
 INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
 VALUES(gen_random_uuid(),v_digest,v_writer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
       (gen_random_uuid(),v_review_digest,v_reviewer,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
 INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,v_writer,true);
 INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled) VALUES(true,v_writer,true);
 SELECT coalesce(max(version),0) INTO v_previous FROM hub.training_age_policies WHERE enabled;
 v_policy:=(hub.admin_manage_training_age_policy(v_digest,'prepare',NULL,v_previous,v_today-30,
   v_today+100,v_today,v_bands,true,NULL,NULL,NULL)->>'version')::integer;
 PERFORM hub.admin_manage_training_age_policy(v_review_digest,'activate',v_policy,v_previous,NULL,NULL,
   NULL,NULL,NULL,gen_random_uuid(),gen_random_uuid(),true);
 INSERT INTO club.football_cities(id,name,slug) VALUES(v_city,'Synthetic pack race city','ci-'||v_city);
 INSERT INTO club.football_locations(id,city_id,name,slug) VALUES(v_site,v_city,'Synthetic pack race site','ci-'||v_site);
 INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id)
 VALUES(v_scope,'lefteria_fc_academy',v_city);
 INSERT INTO club.academy_groups(id,organization_id,name)
 VALUES(v_group,'lefteria_fc_academy','Synthetic pack race group');
 INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
 VALUES('lefteria_fc_academy',v_group,v_city,v_site,v_scope);
 -- One reviewed week-1/all quiz is shared across the four test age scopes;
 -- the legacy quiz table has a unique owner/week/position index.
 v_quiz:=gen_random_uuid();
 INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
   reviewed_by,reviewed_at,published_at,created_by)
 VALUES(v_quiz,'lefteria_fc_academy',1,'passing','all','Synthetic race capstone',
   'published',v_writer,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',v_writer);
 INSERT INTO hub.player_quiz_questions(id,quiz_id,sequence,prompt,choices,correct_index,explanation)
 SELECT gen_random_uuid(),v_quiz,n,'Synthetic question '||n,'["One","Two","Three","Four"]'::jsonb,
   0,'Synthetic explanation' FROM generate_series(1,3) n;
 FOR v_week IN 1..4 LOOP
   v_band:=(ARRAY['U8','U10','U12','U14'])[v_week];
   v_age_min:=5+2*v_week;v_age_max:=6+2*v_week;
   v_player:='ci-pack-race-player-'||gen_random_uuid()::text;
   v_learner:=gen_random_uuid();
   INSERT INTO club.players(id,organization_id,name,number,position,team_type,team_id,
     primary_academy_group_id,image_url,is_active,is_archived,is_transferred,has_explicit_picker_fields)
   VALUES(v_player,'lefteria_fc_academy','Synthetic race player',10,'Forward','Academy',NULL,
     v_group,NULL,true,false,false,true);
   INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
   VALUES(v_learner,'lefteria_fc_academy','academy_player',v_player);
   INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
   VALUES(v_learner,v_policy,v_band,'all');
   v_lessons:=ARRAY[]::uuid[];
   FOR v_i IN 1..2 LOOP
     v_lesson:=gen_random_uuid();v_rev:=gen_random_uuid();
     INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
       provenance,approved_by,approved_at,published_at)
     VALUES(v_lesson,'lefteria_fc_academy','article','published','Synthetic race lesson',true,v_age_min,v_age_max,
       'human',v_writer,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
     INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
     VALUES(v_rev,v_lesson,1,'Synthetic race lesson body','passed','passed');
     PERFORM hub.admin_manage_training_lesson_band(v_digest,'approve',v_lesson,v_policy,v_band,'el',
       v_rev,1,0,'passing',v_reason,true);
     v_lessons:=array_append(v_lessons,v_lesson);
   END LOOP;
   PERFORM hub.admin_review_training_unit(v_digest,'approve',v_policy,v_band,'el','all',1,0,
     v_lessons[1],1,v_quiz,hub.training_quiz_fingerprint(v_quiz),'Synthetic weekly objective',10,v_reason,true);
   v_unit:=hub.current_training_unit_version(v_policy,v_band,'el','all',1);
   INSERT INTO public.ci_pack_race_fixture VALUES(v_week,v_digest,v_learner,v_unit,gen_random_uuid(),
     jsonb_build_array(
       jsonb_build_object('lesson_content_id',v_lessons[1],'lesson_decision_version',1,'discipline','technical'),
       jsonb_build_object('lesson_content_id',v_lessons[2],'lesson_decision_version',1,'discipline','tactical')),
     clock_timestamp());
 END LOOP;
 IF EXISTS(SELECT 1 FROM public.ci_pack_race_fixture f
   JOIN hub.training_unit_delivery_shapes s ON s.unit_version_id=f.version)
   THEN RAISE EXCEPTION 'pack_race_seed_already_sealed'; END IF;
END $fixture$;
COMMIT;
