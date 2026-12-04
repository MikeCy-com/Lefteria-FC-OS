\set ON_ERROR_STOP on
-- Restricted mobile application role, disposable database first.
-- Never auto-run on a production database or grant raw table privileges.
\if :{?app_role}
\else
  \echo 'app_role must be supplied by an operator'
  \quit 2
\endif
BEGIN;
SELECT set_config('lefteria.guardian_permission_role', :'app_role', true);
DO $guard$
DECLARE role_name text:=current_setting('lefteria.guardian_permission_role');
BEGIN
  IF current_database() IN ('postgres','template0','template1')
    OR role_name=current_user
    OR NOT EXISTS(SELECT 1 FROM pg_roles
      WHERE rolname=role_name AND rolcanlogin
        AND NOT rolsuper AND NOT rolbypassrls)
    OR has_table_privilege(role_name,'identity.family_guardian_permissions',
        'SELECT,INSERT,UPDATE,DELETE')
  THEN RAISE EXCEPTION 'guardian_permission_runtime_role_invalid'; END IF;
  IF EXISTS(
    SELECT 1 FROM pg_proc p,
      LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) x
      WHERE p.oid IN(
        'identity.issue_guardian_permission(uuid,text,text,timestamptz,uuid,text,text,uuid)'::regprocedure,
        'identity.issue_many_guardian_permissions(uuid,text,text,timestamptz,uuid,text,jsonb)'::regprocedure,
        'identity.read_issued_guardian_permissions(uuid,text,text,timestamptz)'::regprocedure,
        'identity.revoke_issued_guardian_permission(uuid,text,text,timestamptz,uuid,uuid)'::regprocedure,
        'identity.has_current_guardian_phone_grant(text)'::regprocedure,
        'identity.has_pending_academy_guardian_proof(text,uuid)'::regprocedure,
        'identity.confirm_academy_guardian_otp(text,uuid,bytea)'::regprocedure,
        'identity.current_academy_guardian_claims(text)'::regprocedure,
        'identity.current_phone_granted_children(uuid,text,text,timestamptz)'::regprocedure,
        'hub.training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid)'::regprocedure)
        AND x.grantee=0 AND x.privilege_type='EXECUTE'
  ) THEN RAISE EXCEPTION 'guardian_permission_public_execute_detected'; END IF;
END $guard$;
GRANT USAGE ON SCHEMA identity TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.issue_guardian_permission(
    uuid,text,text,timestamptz,uuid,text,text,uuid) TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.issue_many_guardian_permissions(
    uuid,text,text,timestamptz,uuid,text,jsonb) TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.read_issued_guardian_permissions(
    uuid,text,text,timestamptz) TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.revoke_issued_guardian_permission(
    uuid,text,text,timestamptz,uuid,uuid) TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.has_current_guardian_phone_grant(text)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.has_pending_academy_guardian_proof(text,uuid)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.confirm_academy_guardian_otp(text,uuid,bytea)
  TO :"app_role";
GRANT EXECUTE ON FUNCTION identity.current_phone_granted_children(
  uuid,text,text,timestamptz) TO :"app_role";
-- Preserve the fan-only boundary for all other identities. A derived parent
-- also needs a live grant and remains distinguishable from a native parent.
ALTER POLICY mobile_runtime_insert_fan_only ON identity.mobile_identities
  WITH CHECK (
    role = 'fan' OR (role = 'parent' AND guardian_derived_parent AND
      identity.has_current_guardian_phone_grant(normalized_phone)));
DO $verify$
DECLARE role_name text:=current_setting('lefteria.guardian_permission_role');
BEGIN
  IF NOT has_function_privilege(role_name,
      'identity.issue_guardian_permission(uuid,text,text,timestamptz,uuid,text,text,uuid)','EXECUTE')
    OR NOT has_function_privilege(role_name,
      'identity.issue_many_guardian_permissions(uuid,text,text,timestamptz,uuid,text,jsonb)','EXECUTE')
    OR NOT has_function_privilege(role_name,
      'identity.read_issued_guardian_permissions(uuid,text,text,timestamptz)','EXECUTE')
    OR NOT has_function_privilege(role_name,
      'identity.revoke_issued_guardian_permission(uuid,text,text,timestamptz,uuid,uuid)','EXECUTE')
    OR NOT has_function_privilege(role_name,
      'identity.has_pending_academy_guardian_proof(text,uuid)','EXECUTE')
    OR NOT has_function_privilege(role_name,
      'identity.confirm_academy_guardian_otp(text,uuid,bytea)','EXECUTE')
    OR has_function_privilege(role_name,
      'identity.current_academy_guardian_claims(text)','EXECUTE')
    OR NOT has_function_privilege(role_name,
      'identity.has_current_guardian_phone_grant(text)','EXECUTE')
    OR NOT has_function_privilege(role_name,
      'identity.current_phone_granted_children(uuid,text,text,timestamptz)','EXECUTE')
    OR has_table_privilege(role_name,'identity.family_guardian_permissions',
      'SELECT,INSERT,UPDATE,DELETE')
    OR has_table_privilege(role_name,'identity.academy_guardian_otp_claims',
      'SELECT,INSERT,UPDATE,DELETE')
    OR has_function_privilege(role_name,
      'hub.training_guardian_share_consent(uuid,bigint,uuid,text,text,timestamptz,text,text,integer,uuid)','EXECUTE')
    OR has_table_privilege(role_name,'hub.training_guardian_share_decisions',
      'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
    OR has_any_column_privilege(role_name,'hub.training_guardian_share_decisions','SELECT,INSERT,UPDATE,REFERENCES')
  THEN RAISE EXCEPTION 'guardian_permission_scope_invalid'; END IF;
END $verify$;
COMMIT;
