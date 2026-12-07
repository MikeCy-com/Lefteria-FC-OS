\set ON_ERROR_STOP on
BEGIN;
DO $test$
DECLARE
  admin_id uuid:=gen_random_uuid(); actor uuid:=gen_random_uuid(); sid uuid:=gen_random_uuid();
  town uuid:=gen_random_uuid(); site uuid:=gen_random_uuid(); other_site uuid:=gen_random_uuid(); operating_scope uuid:=gen_random_uuid();
  phone text:='35799008267'; expires timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  poll_owner text; poll_id uuid:=gen_random_uuid(); option_id uuid:=gen_random_uuid(); poll_result jsonb;
  academy text:='lefteria_fc_academy'; club_id text:='lefteria_fc'; rooms jsonb;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,normalized_phone,password_hash)
    VALUES(admin_id,'test-mobile-territory','Test Manager','super_admin',true,phone,'test');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(admin_id,academy),(admin_id,club_id);
  INSERT INTO identity.mobile_identities(id,normalized_phone,role,display_name,is_active,platform,created_at,management_admin_id)
    VALUES(actor,phone,'management','Test Manager',true,'mobile',clock_timestamp(),admin_id);
  IF (SELECT count(*) FROM club.mobile_management_territory(actor,phone,expires))<>2 THEN RAISE EXCEPTION 'Both granted organizations required'; END IF;
  IF NOT club.mobile_management_session_current(sid,0,actor,phone,expires) THEN RAISE EXCEPTION 'Legacy session unavailable'; END IF;
  PERFORM identity.register_training_mobile_session(sid,actor,phone,'management',expires);
  IF NOT club.mobile_management_session_current(sid,1,actor,phone,expires) OR club.mobile_management_session_current(sid,0,actor,phone,expires)
    THEN RAISE EXCEPTION 'Tracked generation check failed'; END IF;
  INSERT INTO engagement.polls(id,organization_id,question,audience,allowed_roles,is_active,multi_choice,created_by)
    VALUES(poll_id,academy,'Fixture poll','academy',ARRAY['management'],true,false,admin_id);
  INSERT INTO engagement.poll_options(id,poll_id,label,sort_order) VALUES(option_id,poll_id,'One',0),(gen_random_uuid(),poll_id,'Two',1);
  FOREACH poll_owner IN ARRAY ARRAY[club_id,academy] LOOP
    SELECT engagement.read_mobile_polls(actor,phone,'management',expires,poll_owner) INTO poll_result
      WHERE EXISTS(SELECT 1 FROM club.mobile_management_territory(actor,phone,expires) g
        WHERE g.scope_mode='super_admin' AND g.organization_id=poll_owner);
    IF NOT FOUND OR jsonb_typeof(poll_result)<>'array' THEN RAISE EXCEPTION 'Missing granted poll organization'; END IF;
  END LOOP;
  SELECT engagement.vote_mobile_poll(actor,phone,'management',expires,academy,poll_id,ARRAY[option_id]) INTO poll_result
    WHERE EXISTS(SELECT 1 FROM club.mobile_management_territory(actor,phone,expires) g
      WHERE g.scope_mode='super_admin' AND g.organization_id=academy);
  IF NOT FOUND OR poll_result->'user_vote'<>to_jsonb(ARRAY[option_id]) THEN RAISE EXCEPTION 'Valid owner poll vote lost'; END IF;
  UPDATE identity.training_mobile_sessions SET revoked_at=clock_timestamp() WHERE device_session_id=sid;
  IF club.mobile_management_session_current(sid,1,actor,phone,expires) THEN RAISE EXCEPTION 'Revoked management session was accepted'; END IF;
  UPDATE identity.admin_accounts SET role='manager' WHERE id=admin_id;
  IF EXISTS(SELECT FROM club.mobile_management_territory(actor,phone,expires)) THEN RAISE EXCEPTION 'Manager had no location grant'; END IF;
  INSERT INTO club.football_cities(id,name,slug) VALUES(town,'Test city','test-mobile-territory');
  INSERT INTO club.football_locations(id,city_id,name,slug) VALUES(site,town,'Assigned site','test-mobile-site'),(other_site,town,'Other site','test-other-site');
  INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id) VALUES(operating_scope,academy,town);
  INSERT INTO club.academy_groups(id,organization_id,name) VALUES('test-mobile-g1',academy,'Test A'),('test-mobile-g2',academy,'Test B');
  INSERT INTO club.academy_group_location_assignments(organization_id,group_id,city_id,location_id,scope_id)
    VALUES(academy,'test-mobile-g1',town,site,operating_scope),(academy,'test-mobile-g2',town,other_site,operating_scope);
  INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role) VALUES(admin_id,site,'location_manager');
  IF (SELECT count(*) FROM club.mobile_management_territory(actor,phone,expires))<>1 OR NOT EXISTS(
    SELECT FROM club.mobile_management_territory(actor,phone,expires) WHERE organization_id=academy AND location_id=site AND group_id='test-mobile-g1')
    THEN RAISE EXCEPTION 'Wrong Academy territory'; END IF;
  FOREACH poll_owner IN ARRAY ARRAY[club_id,academy] LOOP
    SELECT engagement.read_mobile_polls(actor,phone,'management',expires,poll_owner) INTO poll_result
      WHERE EXISTS(SELECT 1 FROM club.mobile_management_territory(actor,phone,expires) g
        WHERE g.scope_mode='super_admin' AND g.organization_id=poll_owner);
    IF FOUND THEN RAISE EXCEPTION 'Location-only accounts must not read organization-wide mobile polls'; END IF;
    -- An unknown poll would throw if this unauthorized write actually executed.
    SELECT engagement.vote_mobile_poll(actor,phone,'management',expires,poll_owner,gen_random_uuid(),ARRAY[option_id]) INTO poll_result
      WHERE EXISTS(SELECT 1 FROM club.mobile_management_territory(actor,phone,expires) g
        WHERE g.scope_mode='super_admin' AND g.organization_id=poll_owner);
    IF FOUND THEN RAISE EXCEPTION 'Location-only account attempted organization-wide poll vote'; END IF;
  END LOOP;
  UPDATE club.football_locations SET is_active=false WHERE id=site;
  IF EXISTS(SELECT FROM club.mobile_management_territory(actor,phone,expires)) THEN RAISE EXCEPTION 'Inactive site exposed'; END IF;
END $test$;
ROLLBACK;
