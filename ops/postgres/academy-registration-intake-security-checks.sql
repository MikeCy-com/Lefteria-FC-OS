\set ON_ERROR_STOP on
-- Exercise private Academy intake migration structures and default-deny policy
-- after EF apply/rollback/reapply in the disposable PostgreSQL container.
BEGIN;
DO $checks$
DECLARE
  tbl text;
  role_name text;
  tg text;
BEGIN
  IF to_regnamespace('academy_intake') IS NULL THEN
    RAISE EXCEPTION 'private registration schema missing';
  END IF;
  FOREACH tbl IN ARRAY ARRAY['registrations','registration_consents',
                              'registration_sealed_evidence','registration_review_events',
                              'registration_upload_capabilities',
                              'registration_document_escrow',
                              'registration_document_promotions']
  LOOP
    IF NOT EXISTS (
      SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname='academy_intake' AND c.relname=tbl AND c.relrowsecurity
    ) THEN RAISE EXCEPTION 'RLS disabled on %', tbl; END IF;
    FOR role_name IN SELECT rolname FROM pg_roles
      WHERE rolname IN ('lefteria_identity_tests_app', 'lefteria_admin_auth_tests')
    LOOP
      IF has_table_privilege(role_name,'academy_intake.'||tbl,'SELECT')
        OR has_table_privilege(role_name,'academy_intake.'||tbl,'INSERT')
        OR has_table_privilege(role_name,'academy_intake.'||tbl,'UPDATE')
        OR has_table_privilege(role_name,'academy_intake.'||tbl,'DELETE')
      THEN RAISE EXCEPTION 'Unexpected runtime data privilege on % for %',tbl,role_name;
      END IF;
    END LOOP;
  END LOOP;
  FOR role_name IN SELECT rolname FROM pg_roles WHERE rolname IN ('lefteria_identity_tests_app', 'lefteria_admin_auth_tests')
  LOOP
    IF has_schema_privilege(role_name,'academy_intake','USAGE') THEN
      RAISE EXCEPTION 'Unexpected runtime schema access for %',role_name;
    END IF;
  END LOOP;
  -- New public intake endpoints must remain deny-by-default until an
  -- operator separately authorizes the *isolated staging* runtime role.
  FOR role_name IN SELECT rolname FROM pg_roles
    WHERE rolname IN ('lefteria_identity_tests_app','lefteria_admin_auth_tests')
  LOOP
    IF has_function_privilege(role_name,
       'academy_intake.submit_public_registration_with_upload(uuid,jsonb,bytea,text,text,text,text,text)',
       'EXECUTE')
      OR has_function_privilege(role_name,
       'academy_intake.store_public_registration_document(uuid,text,uuid,text,date,text,bigint,text,text,bytea,bytea,bytea)',
       'EXECUTE')
    THEN RAISE EXCEPTION 'Unapproved public registration upload grant for %',role_name;
    END IF;
  END LOOP;
  IF NOT EXISTS (
    SELECT 1 FROM pg_trigger
    WHERE tgname='promote_registration_documents_at_placement'
      AND tgenabled='O'
  ) THEN RAISE EXCEPTION 'Player document promotion trigger missing'; END IF;
  FOREACH tg IN ARRAY ARRAY['consent_history_append_only',
                             'review_events_append_only',
                             'registration_status_audit',
                             'consent_revision_sequence']
  LOOP
    IF NOT EXISTS (
      SELECT 1 FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid
      JOIN pg_namespace n ON n.oid=c.relnamespace
      WHERE n.nspname='academy_intake' AND t.tgname=tg AND t.tgenabled='O'
    ) THEN RAISE EXCEPTION 'Missing or disabled evidence trigger %',tg; END IF;
  END LOOP;
  IF NOT EXISTS (
    SELECT 1 FROM pg_trigger
    WHERE tgname='registration_status_audit' AND tgdeferrable AND tginitdeferred
  ) THEN RAISE EXCEPTION 'Registration status audit must defer to commit'; END IF;
  IF NOT EXISTS (
    SELECT 1 FROM pg_trigger
    WHERE tgname='consent_revision_sequence' AND tgdeferrable AND tginitdeferred
  ) THEN RAISE EXCEPTION 'Consent revisions must be checked at commit'; END IF;
  IF NOT EXISTS (
    SELECT 1 FROM pg_constraint
    WHERE conrelid='academy_intake.registration_consents'::regclass
      AND contype='p' AND array_length(conkey,1)=3
  ) THEN RAISE EXCEPTION 'Versioned consent primary key missing'; END IF;
END
$checks$;

-- Execute the actual accepted-write boundary, not just catalog metadata.
-- All evidence here is synthetic, and the whole test is rolled back.
DO $functional$
DECLARE
  v_id uuid:=gen_random_uuid();
  v_object uuid:=gen_random_uuid();
  v_token text:=repeat('1',64);
  v_fp text:=encode(pg_catalog.sha256(convert_to(gen_random_uuid()::text,'UTF8')),'hex');
  v_sealed bytea:=decode(repeat('ab',64),'hex');
  v_pdf bytea:=convert_to('%PDF-1.7 disposable fixture','UTF8');
  v_projection jsonb;
  v_result text;
BEGIN
  IF current_database()<>'lefteria_rewrite_identity_tests' THEN
    RAISE EXCEPTION 'Registration functional check requires the disposable identity fixture';
  END IF;
  v_projection:=jsonb_build_object(
    'applicant_first_name','Fixture','applicant_last_name','Player',
    'applicant_birth_date','2016-05-01','guardian_name','Fixture Guardian',
    'guardian_relationship','Κηδεμόνας','guardian_phone','+35799000000',
    'guardian_email','fixture@example.invalid',
    'consent_participation',true,'consent_medical_auth',true,
    'consent_gdpr',true,'consent_media',false,'consent_communications',false,
    'consent_liability',true,'consent_financial',true);
  v_result:=academy_intake.submit_public_registration_with_upload(
    v_id,v_projection,v_sealed,encode(pg_catalog.sha256(v_sealed),'hex'),
    'fixture-only',v_fp,'fixture-policy',v_token);
  IF v_result IS DISTINCT FROM 'stored' THEN RAISE EXCEPTION 'Registration was not stored'; END IF;
  IF NOT EXISTS(SELECT 1 FROM academy_intake.registrations WHERE id=v_id AND status='pending')
     OR NOT EXISTS(SELECT 1 FROM academy_intake.registration_sealed_evidence WHERE registration_id=v_id AND evidence_ciphertext=v_sealed)
     OR (SELECT count(*) FROM academy_intake.registration_consents WHERE registration_id=v_id)<>7
     OR NOT EXISTS(SELECT 1 FROM academy_intake.registration_upload_capabilities WHERE registration_id=v_id AND token_digest=v_token)
  THEN RAISE EXCEPTION 'Incomplete atomic registration evidence'; END IF;
  v_result:=academy_intake.store_public_registration_document(
    v_id,v_token,v_object,'registration_form',NULL::date,'application/pdf',
    octet_length(v_pdf)::bigint,'fixture-only',encode(pg_catalog.sha256(v_pdf),'hex'),
    v_pdf,decode(repeat('01',12),'hex'),decode(repeat('02',16),'hex'));
  IF v_result IS DISTINCT FROM 'stored' THEN RAISE EXCEPTION 'Registration PDF escrow failed'; END IF;
  BEGIN
    PERFORM academy_intake.store_public_registration_document(
      v_id,repeat('2',64),gen_random_uuid(),'birth_certificate',NULL::date,'application/pdf',
      octet_length(v_pdf)::bigint,'fixture-only',encode(pg_catalog.sha256(v_pdf),'hex'),
      v_pdf,decode(repeat('01',12),'hex'),decode(repeat('02',16),'hex'));
    RAISE EXCEPTION 'Foreign upload token accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL;
  END;
  v_result:=academy_intake.store_public_registration_document(
    v_id,v_token,v_object,'registration_form',NULL::date,'application/pdf',
    octet_length(v_pdf)::bigint,'fixture-only',encode(pg_catalog.sha256(v_pdf),'hex'),
    v_pdf,decode(repeat('01',12),'hex'),decode(repeat('02',16),'hex'));
  IF v_result IS DISTINCT FROM 'replay' THEN RAISE EXCEPTION 'Exact PDF replay failed'; END IF;
END $functional$;
SET CONSTRAINTS ALL IMMEDIATE;

ROLLBACK;
