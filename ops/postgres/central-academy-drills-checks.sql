\set ON_ERROR_STOP on
\set ECHO none
-- Synthetic, rollback-only test: no catalogue or account is retained.
BEGIN;
DO $verify$
DECLARE
  actors uuid[]:=ARRAY[gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid()];
  tokens text[]:=ARRAY[]::text[];
  roles text[]:=ARRAY['super_admin','manager','manager','coach','manager','accountant'];
  city_a uuid:=gen_random_uuid();city_b uuid:=gen_random_uuid();
  loc_b uuid:=gen_random_uuid();drill uuid:=gen_random_uuid();
  title text:='CI Drill '||drill::text;
  i integer;result jsonb;shared jsonb;structured uuid:=gen_random_uuid();
  content jsonb:='{"summary":"Pass and move","min_players":4,"max_players":8,"recommended_players":6,"steps":[{"title":"Level 1","difficulty":"beginner","instructions":"Pass","image_url":"https://example.invalid/drill.png"}]}'::jsonb;
  coach_content constant jsonb:='{"animation":{"version":1,"objects":["player","ball"],"frames":[{"seconds":2,"positions":[{"x":10,"y":20},{"x":12,"y":20}]},{"seconds":3,"positions":[{"x":50,"y":20},{"x":60,"y":20}]}]}}'::jsonb;
  coach_revision_content constant jsonb:='{"summary":"Coach revised diagram","animation":{"version":1,"objects":["player","ball"],"frames":[{"seconds":2,"positions":[{"x":20,"y":30},{"x":22,"y":30}]},{"seconds":3,"positions":[{"x":50,"y":20},{"x":60,"y":20}]}]}}'::jsonb;
  revision uuid:=gen_random_uuid();variant uuid:=gen_random_uuid();stale_revision uuid:=gen_random_uuid();
  proposed uuid:=gen_random_uuid();other_coach uuid:=gen_random_uuid();other_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  staff_a text:='ci_propose_'||substr(md5(gen_random_uuid()::text),1,12);staff_b text:='ci_propose_'||substr(md5(gen_random_uuid()::text),1,12);
BEGIN
  FOR i IN 1..6 LOOP
    tokens:=array_append(tokens,md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text));
    INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
      VALUES(actors[i],'ci-drill-'||substr(md5(actors[i]::text),1,16),'CI Drill',roles[i],true,'$2b$12$'||repeat('A',53),false,false);
    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
      VALUES(actors[i],CASE WHEN i=5 THEN 'lefteria_fc' ELSE 'lefteria_fc_academy' END);
    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
      VALUES(gen_random_uuid(),tokens[i],actors[i],repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 day');
  END LOOP;
  INSERT INTO club.football_cities(id,name,slug)
    VALUES(city_a,'CI Drill A','drill-a-'||substr(md5(city_a::text),1,12)),
      (city_b,'CI Drill B','drill-b-'||substr(md5(city_b::text),1,12));
  INSERT INTO club.football_locations(id,city_id,name,slug) VALUES(loc_b,city_b,'CI Drill Location','drill-location');
  INSERT INTO club.football_city_admin_grants(admin_account_id,city_id,role) VALUES(actors[2],city_a,'city_manager');
  INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role) VALUES(actors[3],loc_b,'location_manager');

  result:=club.write_central_academy_drill(tokens[1],drill,0,'create',title,'technical','u9-u11',15,'Passing',E'First step\nSecond step');
  IF result->>'status'<>'draft' OR (result->>'version')::int<>1 THEN RAISE EXCEPTION 'drill_create_failed'; END IF;
  FOR i IN 2..4 LOOP
    result:=club.read_central_academy_drills(tokens[i],title,'all','any','approved',0);
    IF jsonb_array_length(result->'drills')<>0 THEN RAISE EXCEPTION 'draft_visible_to_staff'; END IF;
    BEGIN
      PERFORM club.read_central_academy_drills(tokens[i],title,'all','any','draft',0);
      RAISE EXCEPTION 'staff_draft_read_allowed';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.write_central_academy_drill(tokens[i],drill,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
      RAISE EXCEPTION 'staff_central_write_allowed';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  result:=club.write_central_academy_drill(tokens[1],drill,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->>'status'<>'approved' OR (result->>'version')::int<>2 THEN RAISE EXCEPTION 'drill_approval_failed'; END IF;
  shared:=club.read_central_academy_drills(tokens[1],title,'technical','u9-u11','approved',0);
  IF jsonb_array_length(shared->'drills')<>1 OR shared->'drills'->0->>'id'<>drill::text THEN RAISE EXCEPTION 'approved_drill_missing'; END IF;
  FOR i IN 2..4 LOOP
    result:=club.read_central_academy_drills(tokens[i],title,'technical','u9-u11','approved',0);
    IF result IS DISTINCT FROM shared THEN RAISE EXCEPTION 'cross_city_catalogue_differs'; END IF;
  END LOOP;
  FOR i IN 5..6 LOOP
    BEGIN
      PERFORM club.read_central_academy_drills(tokens[i],title,'all','any','approved',0);
      RAISE EXCEPTION 'foreign_role_catalogue_read_allowed';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM club.write_central_academy_drill(tokens[1],drill,1,'archive',NULL,NULL,NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'stale_drill_write_allowed';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  result:=club.write_central_academy_drill(tokens[1],drill,2,'edit',title,'technical','u9-u11',20,'Passing revised','New instruction');
  IF result->>'status'<>'draft' OR (result->>'version')::int<>3 THEN RAISE EXCEPTION 'edit_skipped_reapproval'; END IF;
  result:=club.read_central_academy_drills(tokens[3],title,'all','any','approved',0);
  IF jsonb_array_length(result->'drills')<>0 THEN RAISE EXCEPTION 'unreviewed_edit_visible'; END IF;
  PERFORM club.write_central_academy_drill(tokens[1],drill,3,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  PERFORM club.write_central_academy_drill(tokens[1],drill,4,'archive',NULL,NULL,NULL,NULL,NULL,NULL);
  result:=club.write_central_academy_drill(tokens[1],drill,5,'restore',NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->>'status'<>'draft' OR (result->>'version')::int<>6 THEN RAISE EXCEPTION 'restore_skipped_reapproval'; END IF;
  IF (SELECT count(*) FROM club.academy_coaching_drill_versions WHERE drill_id=drill)<>6
    OR NOT EXISTS(SELECT 1 FROM club.academy_coaching_drill_versions WHERE drill_id=drill AND version=2 AND snapshot->>'status'='approved' AND snapshot->>'duration_minutes'='15')
    THEN RAISE EXCEPTION 'drill_history_missing'; END IF;
  INSERT INTO club.staff(id,name,job_role,team_type,is_active,is_archived,has_explicit_active,has_explicit_archived) VALUES
    (staff_a,'CI Proposal Coach','Youth Coach','Academy',true,false,true,true),
    (staff_b,'CI Other Coach','Youth Coach','Academy',true,false,true,true);
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(other_coach,'ci_proposal_'||left(other_coach::text,8),'CI Other Coach','coach',true,'ci_not_real');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(other_coach,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),other_token,other_coach,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO identity.admin_staff_links(admin_account_id,staff_id) VALUES(actors[4],staff_a),(other_coach,staff_b);
  BEGIN
    PERFORM club.submit_coach_drill_proposal_content(tokens[2],gen_random_uuid(),'CI manager blocked','technical','all',15,'Passing','Pass',coach_content);
    RAISE EXCEPTION 'structured_proposal_wrong_role_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.submit_coach_drill_proposal_content(tokens[4],gen_random_uuid(),'CI bad animation','technical','all',15,'Passing','Pass','{"animation":{"version":1,"objects":["ball"],"frames":[{"seconds":1,"positions":[{"x":101,"y":0}]}]}}'::jsonb);
    RAISE EXCEPTION 'structured_proposal_bad_animation_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  result:=club.submit_coach_drill_proposal_content(tokens[4],proposed,'CI Proposal '||proposed::text,'technical','all',15,'Passing','Pass then run',coach_content);
  IF result->'coaching_content' IS DISTINCT FROM coach_content OR NOT EXISTS(
    SELECT 1 FROM club.academy_coaching_drill_versions WHERE drill_id=proposed AND version=1 AND snapshot->'coaching_content'=coach_content)
    THEN RAISE EXCEPTION 'structured_proposal_history_missing'; END IF;
  IF result->>'status'<>'draft' OR (result->>'version')::integer<>1 THEN RAISE EXCEPTION 'coach_proposal_not_private'; END IF;
  IF jsonb_array_length(club.read_coach_drill_proposals(tokens[4],0)->'drills')<>1
    OR jsonb_array_length(club.read_coach_drill_proposals(other_token,0)->'drills')<>0
    THEN RAISE EXCEPTION 'proposal_owner_isolation_failed'; END IF;
  IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(club.read_coach_drill_proposals(tokens[1],0)->'drills') x WHERE x->>'id'=proposed::text)
    THEN RAISE EXCEPTION 'central_review_queue_missing'; END IF;
  IF jsonb_array_length(club.read_central_academy_drills(other_token,'CI Proposal '||proposed::text,'all','any','approved',0)->'drills')<>0
    THEN RAISE EXCEPTION 'unreviewed_proposal_visible'; END IF;
  BEGIN
    PERFORM club.write_central_academy_drill(tokens[4],proposed,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'coach_proposal_self_approved';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.submit_coach_drill_proposal(tokens[2],gen_random_uuid(),'CI wrong role','technical','all',10,'Passing','Pass');
    RAISE EXCEPTION 'manager_used_coach_proposal_route';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=club.write_central_academy_drill(tokens[1],proposed,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->'coaching_content' IS DISTINCT FROM coach_content THEN RAISE EXCEPTION 'coach_animation_lost_on_approval'; END IF;
  IF jsonb_array_length(club.read_central_academy_drills(other_token,'CI Proposal '||proposed::text,'all','any','approved',0)->'drills')<>1
    OR club.read_coach_drill_proposals(tokens[4],0)->'drills'->0->>'status'<>'approved'
    OR EXISTS(SELECT 1 FROM jsonb_array_elements(club.read_coach_drill_proposals(tokens[1],0)->'drills') x WHERE x->>'id'=proposed::text)
    THEN RAISE EXCEPTION 'proposal_approval_not_propagated'; END IF;
  -- Approved base is version 2. Proposals do not remove it from the library.
  result:=club.submit_linked_coach_drill_proposal_content(tokens[4],revision,proposed,2,'revision','intermediate',
    'CI Proposal '||proposed::text,'technical','all',20,'Revised passing','Pass then move',coach_revision_content);
  IF result->'coaching_content' IS DISTINCT FROM coach_revision_content THEN RAISE EXCEPTION 'coach_revision_content_missing'; END IF;
  IF result->>'proposal_kind'<>'revision' OR result->>'status'<>'draft' OR (result->>'base_version')::int<>2
    THEN RAISE EXCEPTION 'linked_revision_invalid'; END IF;
  result:=club.submit_linked_coach_drill_proposal(tokens[4],variant,proposed,2,'variant','advanced',
    'CI Advanced '||variant::text,'technical','u15-u18',25,'Advanced passing','Pass under pressure');
  IF result->>'variant_of'<>proposed::text OR result->>'difficulty'<>'advanced' OR result->>'status'<>'draft'
    THEN RAISE EXCEPTION 'linked_variant_invalid'; END IF;
  PERFORM club.submit_linked_coach_drill_proposal(tokens[4],stale_revision,proposed,2,'revision','beginner',
    'CI Stale','technical','all',10,'Other proposal','Pass');
  IF NOT EXISTS(SELECT 1 FROM club.academy_coaching_drills WHERE id=proposed AND version=2 AND status='approved')
    THEN RAISE EXCEPTION 'pending_revision_mutated_approved_base'; END IF;
  IF jsonb_array_length(club.read_central_academy_drills(other_token,'CI Advanced '||variant::text,'all','any','approved',0)->'drills')<>0
    THEN RAISE EXCEPTION 'unreviewed_variant_visible'; END IF;
  BEGIN
    PERFORM club.apply_coach_drill_revision(tokens[4],revision,1,2);
    RAISE EXCEPTION 'coach_applied_own_revision';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_central_academy_drill(tokens[1],revision,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
    RAISE EXCEPTION 'revision_published_as_duplicate';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  result:=club.apply_coach_drill_revision(tokens[1],revision,1,2);
  IF result->>'applied_version'<>'3' OR result->>'status'<>'archived'
    OR NOT EXISTS(SELECT 1 FROM club.academy_coaching_drills WHERE id=proposed AND version=3 AND status='approved' AND difficulty='intermediate')
    OR NOT EXISTS(SELECT 1 FROM club.academy_coaching_drill_versions WHERE drill_id=proposed AND version=2 AND snapshot->>'duration_minutes'='15')
    THEN RAISE EXCEPTION 'revision_application_history_failed'; END IF;
  IF NOT EXISTS(SELECT 1 FROM club.academy_coaching_drills WHERE id=proposed AND version=3 AND coaching_content=coach_revision_content)
    OR NOT EXISTS(SELECT 1 FROM club.academy_coaching_drill_versions WHERE drill_id=proposed AND version=2 AND snapshot->'coaching_content'=coach_content)
    THEN RAISE EXCEPTION 'coach_revision_animation_history_failed'; END IF;
  BEGIN
    PERFORM club.apply_coach_drill_revision(tokens[1],stale_revision,1,2);
    RAISE EXCEPTION 'stale_base_revision_applied';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.submit_linked_coach_drill_proposal(tokens[4],gen_random_uuid(),proposed,2,'variant','advanced','CI stale','technical','all',10,'Pass','Pass');
    RAISE EXCEPTION 'stale_base_variant_submitted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  PERFORM club.write_central_academy_drill(tokens[1],variant,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  result:=club.read_central_academy_drills(other_token,'CI Advanced '||variant::text,'all','any','approved',0);
  IF jsonb_array_length(result->'drills')<>1 OR result->'drills'->0->>'variant_of'<>proposed::text
    OR result->'drills'->0->>'difficulty'<>'advanced' OR (result->'drills'->0->>'variant_base_version')::int<>2
    THEN RAISE EXCEPTION 'approved_variant_lineage_missing'; END IF;
  IF EXISTS(SELECT 1 FROM jsonb_array_elements(club.read_central_academy_drills(tokens[1],'','all','any','all',0)->'drills') x WHERE x->>'id'=revision::text)
    THEN RAISE EXCEPTION 'revision_candidate_leaked_to_catalogue'; END IF;
  content:=content||'{"animation":{"version":1,"objects":["player","ball","cone"],"frames":[{"seconds":2,"positions":[{"x":10,"y":20},{"x":12,"y":20},{"x":70,"y":80}]},{"seconds":3,"positions":[{"x":50,"y":20},{"x":60,"y":20},{"x":70,"y":80}]}]}}'::jsonb;
  IF NOT club.valid_drill_coaching_content(content)
    OR club.valid_drill_animation('{"version":1,"objects":["player"],"frames":[{"seconds":0,"positions":[{"x":0,"y":0}]}]}'::jsonb)
    OR club.valid_drill_animation('{"version":1,"objects":["script"],"frames":[{"seconds":2,"positions":[{"x":0,"y":0}]}]}'::jsonb)
    OR club.valid_drill_animation('{"version":1,"objects":["ball"],"frames":[{"seconds":2,"positions":[{"x":101,"y":0}]}]}'::jsonb)
    OR club.valid_drill_animation('{"version":1,"objects":["ball","player"],"frames":[{"seconds":2,"positions":[{"x":0,"y":0}]}]}'::jsonb)
    THEN RAISE EXCEPTION 'drill_animation_validation_failed'; END IF;
  result:=club.write_central_academy_drill_content(tokens[1],structured,0,'create','CI Structured '||structured,'technical','all',15,'Passing','Pass then move',content);
  IF result->'coaching_content' IS DISTINCT FROM content OR result->>'version'<>'1' THEN RAISE EXCEPTION 'structured_drill_create_failed'; END IF;
  BEGIN
    PERFORM club.write_central_academy_drill_content(tokens[2],structured,1,'edit','CI denied','technical','all',15,'Passing','Pass',content);
    RAISE EXCEPTION 'structured_drill_manager_write_allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_central_academy_drill_content(tokens[1],structured,1,'edit','CI invalid','technical','all',15,'Passing','Pass','{"steps":[{"title":"Test","difficulty":"beginner","instructions":"Pass","video_url":"javascript:alert(1)"}]}'::jsonb);
    RAISE EXCEPTION 'structured_drill_bad_url_allowed';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  result:=club.write_central_academy_drill(tokens[1],structured,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  IF result->'coaching_content' IS DISTINCT FROM content THEN RAISE EXCEPTION 'structured_drill_approval_lost_content'; END IF;
  result:=club.write_central_academy_drill_content(tokens[1],structured,2,'edit','CI Structured revised','technical','all',20,'Passing','Pass',content||'{"summary":"Revised"}'::jsonb);
  IF result->>'status'<>'draft' OR result->'coaching_content'->>'summary'<>'Revised'
    OR NOT EXISTS(SELECT 1 FROM club.academy_coaching_drill_versions WHERE drill_id=structured AND version=2 AND snapshot->'coaching_content'=content)
  THEN RAISE EXCEPTION 'structured_drill_history_changed'; END IF;
  -- Explicit empty content clears the last diagram; legacy text-only
  -- revisions continue to preserve an approved drill's coaching content.
  DECLARE v_clear uuid:=gen_random_uuid();v_legacy uuid:=gen_random_uuid();
  BEGIN
    PERFORM club.submit_linked_coach_drill_proposal(tokens[4],v_legacy,proposed,3,'revision','intermediate','CI Legacy','technical','all',15,'Passing','Pass');
    PERFORM club.apply_coach_drill_revision(tokens[1],v_legacy,1,3);
    IF NOT EXISTS(SELECT 1 FROM club.academy_coaching_drills WHERE id=proposed AND version=4 AND coaching_content=coach_revision_content)
      THEN RAISE EXCEPTION 'legacy_revision_erased_structured_content'; END IF;
    PERFORM club.submit_linked_coach_drill_proposal_content(tokens[4],v_clear,proposed,4,'revision','intermediate','CI Clear','technical','all',15,'Passing','Pass','{}'::jsonb);
    PERFORM club.apply_coach_drill_revision(tokens[1],v_clear,1,4);
    IF NOT EXISTS(SELECT 1 FROM club.academy_coaching_drills WHERE id=proposed AND version=5 AND coaching_content='{}'::jsonb)
      OR NOT EXISTS(SELECT 1 FROM club.academy_coaching_drill_versions WHERE drill_id=proposed AND version=4 AND snapshot->'coaching_content'=coach_revision_content)
      THEN RAISE EXCEPTION 'explicit_structured_removal_failed'; END IF;
  END;
  UPDATE club.staff SET is_active=false WHERE id=staff_a;
  BEGIN
    PERFORM club.submit_coach_drill_proposal(tokens[4],gen_random_uuid(),'CI disabled coach','technical','all',10,'Passing','Pass');
    RAISE EXCEPTION 'inactive_coach_proposal_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.submit_coach_drill_proposal_content(tokens[4],gen_random_uuid(),'CI disabled coach diagram','technical','all',10,'Passing','Pass',coach_content);
    RAISE EXCEPTION 'inactive_coach_structured_proposal_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=tokens[4];
  BEGIN
    PERFORM club.read_central_academy_drills(tokens[4],title,'all','any','approved',0);
    RAISE EXCEPTION 'revoked_coach_catalogue_read_allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $verify$;


-- Independently exercise private video admission using synthetic bytes only.
DO $video_checks$
DECLARE
  actors uuid[]:=ARRAY[gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid()];
  tokens text[]:=ARRAY[]::text[];
  roles text[]:=ARRAY['super_admin','manager','coach','manager'];
  d uuid:=gen_random_uuid();other_drill uuid:=gen_random_uuid();job uuid:=gen_random_uuid();
  sample bytea:=decode('000000186674797069736f6d','hex');i integer;
BEGIN
  FOR i IN 1..4 LOOP
    tokens:=array_append(tokens,md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text));
    INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
      VALUES(actors[i],'ci-drill-video-'||substr(md5(actors[i]::text),1,16),'CI Drill Video',roles[i],true,'$2b$12
DO $image_checks$
DECLARE
  actors uuid[]:=ARRAY[gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid()];
  tokens text[]:=ARRAY[]::text[];
  roles text[]:=ARRAY['super_admin','manager','coach','manager','accountant'];
  d uuid:=gen_random_uuid();other_drill uuid:=gen_random_uuid();
  draft_image uuid:=gen_random_uuid();approved_image uuid:=gen_random_uuid();
  -- Synthetic envelope only: full image decoding belongs to application tests.
  jpeg_bytes bytea:=decode('ffd8ffd9','hex');
  i integer;
BEGIN
  FOR i IN 1..5 LOOP
    tokens:=array_append(tokens,md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text));
    INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
      VALUES(actors[i],'ci-drill-image-'||substr(md5(actors[i]::text),1,16),'CI Drill Image',roles[i],true,'$2b$12$'||repeat('A',53),false,false);
    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
      VALUES(actors[i],CASE WHEN i=4 THEN 'lefteria_fc' ELSE 'lefteria_fc_academy' END);
    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
      VALUES(gen_random_uuid(),tokens[i],actors[i],repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 day');
  END LOOP;
  PERFORM club.write_central_academy_drill(tokens[1],d,0,'create','CI Image','technical','all',15,'Passing','Pass');
  PERFORM club.write_central_academy_drill(tokens[1],other_drill,0,'create','CI Other Image','technical','all',15,'Passing','Pass');
  PERFORM club.authorize_drill_image_upload(tokens[1],d,1);
  IF club.write_drill_image(tokens[1],d,1,draft_image,jpeg_bytes) IS DISTINCT FROM draft_image
    THEN RAISE EXCEPTION 'drill_image_admin_upload_failed'; END IF;
  IF club.read_drill_image(tokens[1],d,1,draft_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'drill_image_admin_roundtrip_failed'; END IF;
  FOR i IN 2..5 LOOP
    BEGIN
      PERFORM club.authorize_drill_image_upload(tokens[i],d,1);
      RAISE EXCEPTION 'unauthorized_image_preflight';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.write_drill_image(tokens[i],d,1,gen_random_uuid(),jpeg_bytes);
      RAISE EXCEPTION 'unauthorized_image_upload';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.read_drill_image(tokens[i],d,1,draft_image);
      RAISE EXCEPTION 'unauthorized_draft_image_read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,1,gen_random_uuid(),decode('00000000','hex'));
    RAISE EXCEPTION 'invalid_image_envelope_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,1,gen_random_uuid(),decode('ffd8','hex')||decode(repeat('00',1048576),'hex')||decode('ffd9','hex'));
    RAISE EXCEPTION 'oversized_image_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  PERFORM club.write_central_academy_drill(tokens[1],d,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,1,gen_random_uuid(),jpeg_bytes);
    RAISE EXCEPTION 'stale_image_upload_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.authorize_drill_image_upload(tokens[1],d,1);
    RAISE EXCEPTION 'stale_image_preflight_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(tokens[1],d,1,draft_image);
    RAISE EXCEPTION 'stale_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF club.read_drill_image(tokens[2],d,2,draft_image) IS DISTINCT FROM jpeg_bytes
    OR club.list_drill_images(tokens[2],d,2,0)->'images' IS DISTINCT FROM jsonb_build_array(jsonb_build_object('image_id',draft_image))
    THEN RAISE EXCEPTION 'drill_image_approval_carry_failed'; END IF;
  -- A carried image is still private to the new exact version. A
  -- previous URL or a different drill cannot reveal the association.
  BEGIN
    PERFORM club.list_drill_images(tokens[2],d,1,0);
    RAISE EXCEPTION 'stale_image_list_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF club.list_drill_images(tokens[1],other_drill,1,0)->'images' IS DISTINCT FROM '[]'::jsonb
    THEN RAISE EXCEPTION 'carried_image_leaked_to_other_drill'; END IF;
  BEGIN
    PERFORM club.read_drill_image(tokens[2],other_drill,1,draft_image);
    RAISE EXCEPTION 'cross_drill_carried_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM club.write_drill_image(tokens[1],d,2,approved_image,jpeg_bytes);
  FOR i IN 1..3 LOOP
    IF club.read_drill_image(tokens[i],d,2,approved_image) IS DISTINCT FROM jpeg_bytes
      THEN RAISE EXCEPTION 'approved_image_read_failed'; END IF;
  END LOOP;
  FOR i IN 4..5 LOOP
    BEGIN
      PERFORM club.read_drill_image(tokens[i],d,2,approved_image);
      RAISE EXCEPTION 'foreign_image_read_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM club.read_drill_image(tokens[1],other_drill,1,approved_image);
    RAISE EXCEPTION 'mismatched_drill_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(tokens[2],d,2,gen_random_uuid());
    RAISE EXCEPTION 'unknown_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,2,approved_image,jpeg_bytes);
    RAISE EXCEPTION 'image_overwrite_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(repeat('0',64),d,2,approved_image);
    RAISE EXCEPTION 'unknown_session_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_accounts SET is_active=false WHERE id=actors[2];
  BEGIN
    PERFORM club.read_drill_image(tokens[2],d,2,approved_image);
    RAISE EXCEPTION 'inactive_account_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_accounts SET is_active=true WHERE id=actors[2];
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=actors[2] AND organization_id='lefteria_fc_academy';
  BEGIN
    PERFORM club.read_drill_image(tokens[2],d,2,approved_image);
    RAISE EXCEPTION 'removed_academy_grant_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=tokens[3];
  BEGIN
    PERFORM club.read_drill_image(tokens[3],d,2,approved_image);
    RAISE EXCEPTION 'revoked_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM club.write_central_academy_drill(tokens[1],d,2,'archive',NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,3,gen_random_uuid(),jpeg_bytes);
    RAISE EXCEPTION 'archived_image_upload_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  IF club.read_drill_image(tokens[1],d,3,draft_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'archived_image_history_not_preserved'; END IF;
  PERFORM club.write_central_academy_drill(tokens[1],d,3,'restore',NULL,NULL,NULL,NULL,NULL,NULL);
  IF club.read_drill_image(tokens[1],d,4,approved_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'restored_image_not_preserved'; END IF;
  PERFORM club.write_central_academy_drill(tokens[1],d,4,'edit','CI Image edited','technical','all',15,'Passing','Pass');
  IF club.read_drill_image(tokens[1],d,5,draft_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'edited_image_not_preserved'; END IF;
  BEGIN
    INSERT INTO club.academy_drill_image_versions(drill_id,drill_version,image_id)
      VALUES(other_drill,1,draft_image);
    RAISE EXCEPTION 'cross_drill_image_link_accepted';
  EXCEPTION WHEN foreign_key_violation THEN NULL; END;
  IF (SELECT count(*) FROM club.academy_drill_image_versions WHERE drill_id=d)<>9
    THEN RAISE EXCEPTION 'drill_image_version_links_incomplete'; END IF;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=tokens[1];
  BEGIN
    PERFORM club.write_drill_image(tokens[1],other_drill,1,gen_random_uuid(),jpeg_bytes);
    RAISE EXCEPTION 'revoked_admin_image_write_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(tokens[1],d,2,approved_image);
    RAISE EXCEPTION 'revoked_admin_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF (SELECT count(*) FROM club.academy_drill_images WHERE drill_id=d)<>2
    OR NOT EXISTS(SELECT 1 FROM club.academy_drill_images WHERE id=approved_image AND actor_id=actors[1] AND drill_version=2 AND jpeg=jpeg_bytes)
    OR (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=actors[1] AND action='admin.drill.image.upload' AND outcome='succeeded')<>2
    THEN RAISE EXCEPTION 'drill_image_history_or_audit_failed'; END IF;
END $image_checks$;
ROLLBACK;
||repeat('A',53),false,false);
    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
      VALUES(actors[i],CASE WHEN i=4 THEN 'lefteria_fc' ELSE 'lefteria_fc_academy' END);
    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
      VALUES(gen_random_uuid(),tokens[i],actors[i],repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 day');
  END LOOP;
  PERFORM club.write_central_academy_drill(tokens[1],d,0,'create','CI Video','technical','all',15,'Passing','Pass');
  PERFORM club.write_central_academy_drill(tokens[1],other_drill,0,'create','CI Other Video','technical','all',15,'Passing','Pass');
  FOR i IN 2..4 LOOP
    BEGIN
      PERFORM club.enqueue_drill_video(tokens[i],d,1,gen_random_uuid(),sample);
      RAISE EXCEPTION 'unauthorized_video_enqueue';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM club.enqueue_drill_video(tokens[1],d,1,gen_random_uuid(),''::bytea);
    RAISE EXCEPTION 'empty_video_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  IF club.enqueue_drill_video(tokens[1],d,1,job,sample) IS DISTINCT FROM job
    THEN RAISE EXCEPTION 'video_enqueue_failed'; END IF;
  IF NOT EXISTS(SELECT 1 FROM club.academy_drill_video_jobs j JOIN club.academy_drill_video_sources s ON s.job_id=j.id
    WHERE j.id=job AND j.drill_id=d AND j.drill_version=1 AND j.actor_id=actors[1] AND j.state='quarantined'
      AND j.source_size=octet_length(sample) AND j.source_sha256=sha256(sample) AND s.source_bytes=sample)
    THEN RAISE EXCEPTION 'video_quarantine_integrity_failed'; END IF;
  BEGIN
    PERFORM club.enqueue_drill_video(tokens[1],other_drill,1,job,sample);
    RAISE EXCEPTION 'duplicate_video_job_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  PERFORM club.write_central_academy_drill(tokens[1],d,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN
    PERFORM club.enqueue_drill_video(tokens[1],d,1,gen_random_uuid(),sample);
    RAISE EXCEPTION 'stale_video_enqueue';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  PERFORM club.enqueue_drill_video(tokens[1],d,2,gen_random_uuid(),sample);
  PERFORM club.enqueue_drill_video(tokens[1],d,2,gen_random_uuid(),sample);
  BEGIN
    PERFORM club.enqueue_drill_video(tokens[1],d,2,gen_random_uuid(),sample);
    RAISE EXCEPTION 'per_drill_video_quota_bypassed';
  EXCEPTION WHEN program_limit_exceeded THEN NULL; END;
  PERFORM club.write_central_academy_drill(tokens[1],other_drill,1,'archive',NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN
    PERFORM club.enqueue_drill_video(tokens[1],other_drill,2,gen_random_uuid(),sample);
    RAISE EXCEPTION 'archived_video_enqueue';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=tokens[1];
  BEGIN
    PERFORM club.enqueue_drill_video(tokens[1],d,2,gen_random_uuid(),sample);
    RAISE EXCEPTION 'revoked_video_enqueue';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF (SELECT count(*) FROM club.academy_drill_video_jobs WHERE drill_id=d)<>3
    OR (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=actors[1] AND action='admin.drill.video.quarantine' AND outcome='succeeded')<>3
    THEN RAISE EXCEPTION 'video_quarantine_audit_failed'; END IF;
END $video_checks$;

-- Exercise the database authority independently of the HTTP layer and decoder.
DO $image_checks$
DECLARE
  actors uuid[]:=ARRAY[gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),gen_random_uuid()];
  tokens text[]:=ARRAY[]::text[];
  roles text[]:=ARRAY['super_admin','manager','coach','manager','accountant'];
  d uuid:=gen_random_uuid();other_drill uuid:=gen_random_uuid();
  draft_image uuid:=gen_random_uuid();approved_image uuid:=gen_random_uuid();
  -- Synthetic envelope only: full image decoding belongs to application tests.
  jpeg_bytes bytea:=decode('ffd8ffd9','hex');
  i integer;
BEGIN
  FOR i IN 1..5 LOOP
    tokens:=array_append(tokens,md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text));
    INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
      VALUES(actors[i],'ci-drill-image-'||substr(md5(actors[i]::text),1,16),'CI Drill Image',roles[i],true,'$2b$12$'||repeat('A',53),false,false);
    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
      VALUES(actors[i],CASE WHEN i=4 THEN 'lefteria_fc' ELSE 'lefteria_fc_academy' END);
    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
      VALUES(gen_random_uuid(),tokens[i],actors[i],repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 day');
  END LOOP;
  PERFORM club.write_central_academy_drill(tokens[1],d,0,'create','CI Image','technical','all',15,'Passing','Pass');
  PERFORM club.write_central_academy_drill(tokens[1],other_drill,0,'create','CI Other Image','technical','all',15,'Passing','Pass');
  PERFORM club.authorize_drill_image_upload(tokens[1],d,1);
  IF club.write_drill_image(tokens[1],d,1,draft_image,jpeg_bytes) IS DISTINCT FROM draft_image
    THEN RAISE EXCEPTION 'drill_image_admin_upload_failed'; END IF;
  IF club.read_drill_image(tokens[1],d,1,draft_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'drill_image_admin_roundtrip_failed'; END IF;
  FOR i IN 2..5 LOOP
    BEGIN
      PERFORM club.authorize_drill_image_upload(tokens[i],d,1);
      RAISE EXCEPTION 'unauthorized_image_preflight';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.write_drill_image(tokens[i],d,1,gen_random_uuid(),jpeg_bytes);
      RAISE EXCEPTION 'unauthorized_image_upload';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.read_drill_image(tokens[i],d,1,draft_image);
      RAISE EXCEPTION 'unauthorized_draft_image_read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,1,gen_random_uuid(),decode('00000000','hex'));
    RAISE EXCEPTION 'invalid_image_envelope_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,1,gen_random_uuid(),decode('ffd8','hex')||decode(repeat('00',1048576),'hex')||decode('ffd9','hex'));
    RAISE EXCEPTION 'oversized_image_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  PERFORM club.write_central_academy_drill(tokens[1],d,1,'approve',NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,1,gen_random_uuid(),jpeg_bytes);
    RAISE EXCEPTION 'stale_image_upload_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.authorize_drill_image_upload(tokens[1],d,1);
    RAISE EXCEPTION 'stale_image_preflight_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(tokens[1],d,1,draft_image);
    RAISE EXCEPTION 'stale_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF club.read_drill_image(tokens[2],d,2,draft_image) IS DISTINCT FROM jpeg_bytes
    OR club.list_drill_images(tokens[2],d,2,0)->'images' IS DISTINCT FROM jsonb_build_array(jsonb_build_object('image_id',draft_image))
    THEN RAISE EXCEPTION 'drill_image_approval_carry_failed'; END IF;
  -- A carried image is still private to the new exact version. A
  -- previous URL or a different drill cannot reveal the association.
  BEGIN
    PERFORM club.list_drill_images(tokens[2],d,1,0);
    RAISE EXCEPTION 'stale_image_list_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF club.list_drill_images(tokens[1],other_drill,1,0)->'images' IS DISTINCT FROM '[]'::jsonb
    THEN RAISE EXCEPTION 'carried_image_leaked_to_other_drill'; END IF;
  BEGIN
    PERFORM club.read_drill_image(tokens[2],other_drill,1,draft_image);
    RAISE EXCEPTION 'cross_drill_carried_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM club.write_drill_image(tokens[1],d,2,approved_image,jpeg_bytes);
  FOR i IN 1..3 LOOP
    IF club.read_drill_image(tokens[i],d,2,approved_image) IS DISTINCT FROM jpeg_bytes
      THEN RAISE EXCEPTION 'approved_image_read_failed'; END IF;
  END LOOP;
  FOR i IN 4..5 LOOP
    BEGIN
      PERFORM club.read_drill_image(tokens[i],d,2,approved_image);
      RAISE EXCEPTION 'foreign_image_read_accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  END LOOP;
  BEGIN
    PERFORM club.read_drill_image(tokens[1],other_drill,1,approved_image);
    RAISE EXCEPTION 'mismatched_drill_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(tokens[2],d,2,gen_random_uuid());
    RAISE EXCEPTION 'unknown_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,2,approved_image,jpeg_bytes);
    RAISE EXCEPTION 'image_overwrite_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(repeat('0',64),d,2,approved_image);
    RAISE EXCEPTION 'unknown_session_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_accounts SET is_active=false WHERE id=actors[2];
  BEGIN
    PERFORM club.read_drill_image(tokens[2],d,2,approved_image);
    RAISE EXCEPTION 'inactive_account_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_accounts SET is_active=true WHERE id=actors[2];
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=actors[2] AND organization_id='lefteria_fc_academy';
  BEGIN
    PERFORM club.read_drill_image(tokens[2],d,2,approved_image);
    RAISE EXCEPTION 'removed_academy_grant_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=tokens[3];
  BEGIN
    PERFORM club.read_drill_image(tokens[3],d,2,approved_image);
    RAISE EXCEPTION 'revoked_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  PERFORM club.write_central_academy_drill(tokens[1],d,2,'archive',NULL,NULL,NULL,NULL,NULL,NULL);
  BEGIN
    PERFORM club.write_drill_image(tokens[1],d,3,gen_random_uuid(),jpeg_bytes);
    RAISE EXCEPTION 'archived_image_upload_accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  IF club.read_drill_image(tokens[1],d,3,draft_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'archived_image_history_not_preserved'; END IF;
  PERFORM club.write_central_academy_drill(tokens[1],d,3,'restore',NULL,NULL,NULL,NULL,NULL,NULL);
  IF club.read_drill_image(tokens[1],d,4,approved_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'restored_image_not_preserved'; END IF;
  PERFORM club.write_central_academy_drill(tokens[1],d,4,'edit','CI Image edited','technical','all',15,'Passing','Pass');
  IF club.read_drill_image(tokens[1],d,5,draft_image) IS DISTINCT FROM jpeg_bytes
    THEN RAISE EXCEPTION 'edited_image_not_preserved'; END IF;
  BEGIN
    INSERT INTO club.academy_drill_image_versions(drill_id,drill_version,image_id)
      VALUES(other_drill,1,draft_image);
    RAISE EXCEPTION 'cross_drill_image_link_accepted';
  EXCEPTION WHEN foreign_key_violation THEN NULL; END;
  IF (SELECT count(*) FROM club.academy_drill_image_versions WHERE drill_id=d)<>9
    THEN RAISE EXCEPTION 'drill_image_version_links_incomplete'; END IF;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=tokens[1];
  BEGIN
    PERFORM club.write_drill_image(tokens[1],other_drill,1,gen_random_uuid(),jpeg_bytes);
    RAISE EXCEPTION 'revoked_admin_image_write_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_drill_image(tokens[1],d,2,approved_image);
    RAISE EXCEPTION 'revoked_admin_image_read_accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF (SELECT count(*) FROM club.academy_drill_images WHERE drill_id=d)<>2
    OR NOT EXISTS(SELECT 1 FROM club.academy_drill_images WHERE id=approved_image AND actor_id=actors[1] AND drill_version=2 AND jpeg=jpeg_bytes)
    OR (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=actors[1] AND action='admin.drill.image.upload' AND outcome='succeeded')<>2
    THEN RAISE EXCEPTION 'drill_image_history_or_audit_failed'; END IF;
END $image_checks$;
ROLLBACK;
