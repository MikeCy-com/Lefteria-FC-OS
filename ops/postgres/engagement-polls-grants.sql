\set ON_ERROR_STOP on
\if :{?admin_auth_role}
\else
  \echo 'admin_auth_role required'
  \quit 1
\endif
\if :{?app_role}
\else
  \echo 'app_role required'
  \quit 1
\endif
BEGIN;
GRANT USAGE ON SCHEMA engagement TO :"admin_auth_role";
REVOKE ALL ON TABLE engagement.polls,engagement.poll_options,engagement.poll_votes
  FROM PUBLIC, :"admin_auth_role", :"app_role";
REVOKE ALL ON FUNCTION engagement.admin_list_polls(text,text),
  engagement.admin_read_poll(text,text,uuid),
  engagement.admin_create_poll(text,text,jsonb),
  engagement.admin_update_poll(text,text,uuid,jsonb),
  engagement.admin_delete_poll(text,text,uuid),
  engagement.replace_poll_options(uuid,jsonb),
  engagement.assert_poll_admin(text,text),
  engagement.poll_document(uuid,uuid),
  engagement.lock_poll_voter(uuid,text,text,timestamptz)
  FROM PUBLIC, :"admin_auth_role", :"app_role";
GRANT EXECUTE ON FUNCTION engagement.admin_list_polls(text,text),
  engagement.admin_read_poll(text,text,uuid),
  engagement.admin_create_poll(text,text,jsonb),
  engagement.admin_update_poll(text,text,uuid,jsonb),
  engagement.admin_delete_poll(text,text,uuid)
  TO :"admin_auth_role";
COMMIT;
