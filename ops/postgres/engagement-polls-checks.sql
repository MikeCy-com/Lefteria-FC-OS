\set ON_ERROR_STOP on
\if :{?app_role}
\else
  \echo 'app_role required'
  \quit 1
\endif
BEGIN;
SELECT set_config('lefteria.poll_app_role', :'app_role', true);
DO $polls$
DECLARE
  v_admin uuid := '61111111-1111-4111-8111-111111111111';
  v_poll uuid;
  v_doc jsonb;
BEGIN
  IF NOT (SELECT relrowsecurity FROM pg_class WHERE oid='engagement.polls'::regclass)
    OR NOT (SELECT relrowsecurity FROM pg_class WHERE oid='engagement.poll_votes'::regclass)
    OR has_table_privilege(current_setting('lefteria.poll_app_role'),'engagement.polls','SELECT,INSERT,UPDATE,DELETE')
    OR has_table_privilege(current_setting('lefteria.poll_app_role'),'engagement.poll_votes','SELECT,INSERT,UPDATE,DELETE')
    OR NOT has_function_privilege(current_setting('lefteria.poll_app_role'),'engagement.read_public_polls(text)','EXECUTE')
    OR NOT has_function_privilege(current_setting('lefteria.poll_app_role'),'engagement.vote_mobile_poll(uuid,text,text,timestamptz,text,uuid,uuid[])','EXECUTE')
    OR has_function_privilege(current_setting('lefteria.poll_app_role'),'engagement.admin_create_poll(text,text,jsonb)','EXECUTE')
    OR has_function_privilege(current_setting('lefteria.poll_app_role'),'engagement.poll_document(uuid,uuid)','EXECUTE')
  THEN RAISE EXCEPTION 'poll_runtime_boundary_unsafe'; END IF;

  IF jsonb_typeof(engagement.read_public_polls('lefteria_fc'))<>'array'
  THEN RAISE EXCEPTION 'public_polls_shape'; END IF;
  BEGIN
    PERFORM engagement.read_public_polls('other');
    RAISE EXCEPTION 'public_polls_accepted_unknown_owner';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  BEGIN
    PERFORM engagement.vote_mobile_poll(
      '62222222-2222-4222-8222-222222222222','35799111222','fan',
      clock_timestamp()+interval '5 minutes','lefteria_fc',
      '63333333-3333-4333-8333-333333333333',
      ARRAY['64444444-4444-4444-8444-444444444444']::uuid[]);
    RAISE EXCEPTION 'vote_without_identity_succeeded';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM engagement.admin_list_polls(repeat('ab',32),'lefteria_fc');
    RAISE EXCEPTION 'admin_without_session_succeeded';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM<>'admin_club_session_lock_missing' THEN RAISE; END IF;
  END;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled)
  VALUES(v_admin,'poll-check-admin','Poll check','manager',true,false,false);
  v_poll := gen_random_uuid();
  INSERT INTO engagement.polls(
    id,organization_id,question,audience,allowed_roles,is_active,multi_choice,created_by)
  VALUES(v_poll,'lefteria_fc','Ποια φανέλα προτιμάτε;','all','{}',true,false,v_admin);
  INSERT INTO engagement.poll_options(id,poll_id,label,sort_order) VALUES
    (gen_random_uuid(),v_poll,'Χρυσή',0),(gen_random_uuid(),v_poll,'Μαύρη',1);
  v_doc := engagement.read_public_polls('lefteria_fc');
  IF jsonb_array_length(v_doc)<1
    OR v_doc->0->>'question'<>'Ποια φανέλα προτιμάτε;'
    OR jsonb_array_length(v_doc->0->'options')<>2
    OR v_doc->0->>'user_vote' IS NOT NULL AND v_doc->0->'user_vote'<>'null'::jsonb
  THEN RAISE EXCEPTION 'public_poll_projection'; END IF;

  UPDATE engagement.polls SET is_active=false WHERE id=v_poll;
  IF EXISTS(
    SELECT 1 FROM jsonb_array_elements(engagement.read_public_polls('lefteria_fc')) row
    WHERE row->>'id'=v_poll::text)
  THEN RAISE EXCEPTION 'inactive_poll_was_public'; END IF;
END $polls$;
ROLLBACK;
