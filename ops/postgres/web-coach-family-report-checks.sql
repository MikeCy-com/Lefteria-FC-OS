-- Registered inside the disposable linked-guardian/team transaction.
CREATE FUNCTION pg_temp.verify_web_family_reports(guardian uuid,guardian_sid uuid,guardian_phone text,expires timestamptz,
  athlete text,sibling text,group_id text,staff_id text) RETURNS void LANGUAGE plpgsql AS $test$
DECLARE
  coach uuid:=gen_random_uuid(); session_id uuid:=gen_random_uuid(); town uuid:=gen_random_uuid();
  site uuid:=gen_random_uuid(); scope uuid:=gen_random_uuid(); request_id uuid:=gen_random_uuid();
  digest text:=repeat('9',64); owner text:='lefteria_fc_academy'; response jsonb; receipt jsonb;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(coach,'ci_web_family_coach','Web coach','coach',true,'ci-substitute-hash');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(coach,owner),(coach,'lefteria_fc');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(session_id,digest,coach,repeat('8',64),clock_timestamp(),expires);
  INSERT INTO identity.admin_staff_links(admin_account_id,staff_id) VALUES(coach,staff_id);
  INSERT INTO club.football_cities(id,name,slug) VALUES(town,'Test town','ci-test-web-report-town');
  INSERT INTO club.football_locations(id,city_id,name,slug) VALUES(site,town,'Test site','ci-test-web-report-site');
  INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id) VALUES(scope,owner,town);
  INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
    VALUES(owner,group_id,town,site,scope);
  response:=academy_private.read_web_family_report_players(digest,owner);
  IF NOT response->'players' @> jsonb_build_array(jsonb_build_object('id',athlete))
    OR response->'players' @> jsonb_build_array(jsonb_build_object('id','ci-team-outsider'))
    THEN RAISE EXCEPTION 'Web coach candidates mismatch %',response; END IF;
  IF EXISTS(SELECT 1 FROM club.family_coach_reports) THEN RAISE EXCEPTION 'Reading created a family report'; END IF;
  BEGIN
    PERFORM academy_private.publish_web_family_coach_report(digest,owner,'ci-team-outsider',gen_random_uuid(),'Outside');
    RAISE EXCEPTION 'Wrote family report outside coach team';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM academy_private.publish_web_family_coach_report(digest,'lefteria_fc',athlete,gen_random_uuid(),'Wrong club');
    RAISE EXCEPTION 'Cross-owner family report allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  receipt:=academy_private.publish_web_family_coach_report(digest,owner,athlete,request_id,'Written specifically for the family');
  IF academy_private.publish_web_family_coach_report(digest,owner,athlete,request_id,'Written specifically for the family')<>receipt
    THEN RAISE EXCEPTION 'Web family report replay failed'; END IF;
  BEGIN
    PERFORM academy_private.publish_web_family_coach_report(digest,owner,athlete,request_id,'Different message');
    RAISE EXCEPTION 'Request reused for another report';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=coach AND action='admin.family_report.published')<>1
    OR NOT EXISTS(SELECT 1 FROM club.family_coach_reports WHERE id=(receipt->>'id')::uuid AND coach_identity_id IS NULL AND coach_admin_id=coach)
    THEN RAISE EXCEPTION 'Missing web author or duplicate publication'; END IF;
  response:=club.read_mobile_family_child_progress(guardian_sid,1,guardian,guardian_phone,'parent',expires,athlete);
  IF jsonb_array_length(response->'coach_reports')<>1 OR response->'coach_reports'->0->>'text'<>'Written specifically for the family'
    OR (response->'coach_reports'->0)-'id'-'text'-'published_at'<>'{}'::jsonb
    THEN RAISE EXCEPTION 'Wrong parent-visible content %',response; END IF;
  response:=club.read_mobile_family_child_progress(guardian_sid,1,guardian,guardian_phone,'parent',expires,sibling);
  IF response->'coach_reports'<>'[]'::jsonb THEN RAISE EXCEPTION 'Report leaked to sibling'; END IF;
  response:=academy_private.read_web_family_report_players(digest,'lefteria_fc');
  IF NOT response->'players' @> '[{"id":"ci-team-first-player"}]'::jsonb THEN RAISE EXCEPTION 'Missing assigned First Team player'; END IF;
  PERFORM academy_private.publish_web_family_coach_report(digest,'lefteria_fc','ci-team-first-player',gen_random_uuid(),'First Team family report');
  UPDATE club.football_locations SET is_active=false WHERE id=site;
  BEGIN
    PERFORM academy_private.publish_web_family_coach_report(digest,owner,athlete,gen_random_uuid(),'Revoked location');
    RAISE EXCEPTION 'Inactive location kept publication authority';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE club.football_locations SET is_active=true WHERE id=site;
  DELETE FROM club.staff_academy_groups a WHERE a.staff_id=verify_web_family_reports.staff_id AND a.academy_group_id=group_id;
  BEGIN
    PERFORM academy_private.publish_web_family_coach_report(digest,owner,athlete,gen_random_uuid(),'Revoked assignment');
    RAISE EXCEPTION 'Removed assignment kept publication authority';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE id=session_id;
  BEGIN
    PERFORM academy_private.read_web_family_report_players(digest,'lefteria_fc');
    RAISE EXCEPTION 'Revoked web session could read candidates';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $test$;
