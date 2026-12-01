\set ON_ERROR_STOP on
-- Only disposable migrated PostgreSQL; zero real sales, credentials or ledger writes.
BEGIN;
DO $vat_checks$
DECLARE f oid;
BEGIN
  IF NOT EXISTS(
    SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    WHERE n.nspname='pos_cashier' AND c.relname='vat_classification_proposals'
      AND c.relrowsecurity)
  THEN RAISE EXCEPTION 'pos_vat_proposal_rls_missing'; END IF;

  IF EXISTS(SELECT 1 FROM pos_cashier.vat_classification_proposals)
    OR EXISTS(SELECT 1 FROM pos_cashier.vat_treatments WHERE enabled)
  THEN RAISE EXCEPTION 'pos_vat_policy_or_proposal_auto_enabled'; END IF;

  IF NOT EXISTS(
    SELECT 1 FROM pg_trigger
    WHERE tgrelid='pos_cashier.vat_classification_proposals'::regclass
      AND tgname='pos_vat_proposal_immutable' AND NOT tgisinternal)
  THEN RAISE EXCEPTION 'pos_vat_proposals_mutable'; END IF;
  IF NOT EXISTS(
    SELECT 1 FROM pg_class c
    WHERE c.oid='pos_cashier.vat_classification_reviews'::regclass
      AND c.relrowsecurity)
    OR NOT EXISTS(
      SELECT 1 FROM pg_trigger
      WHERE tgrelid='pos_cashier.vat_classification_reviews'::regclass
        AND tgname='pos_vat_review_immutable' AND NOT tgisinternal)
  THEN RAISE EXCEPTION 'pos_vat_reviews_not_immutable_or_private'; END IF;
  IF EXISTS(SELECT 1 FROM pos_cashier.vat_classification_reviews)
  THEN RAISE EXCEPTION 'vat_reviews_automatically_created'; END IF;

  IF EXISTS(
    SELECT 1 FROM pg_class c
    CROSS JOIN LATERAL aclexplode(
      coalesce(c.relacl,acldefault('r',c.relowner))) acl
    WHERE c.oid='pos_cashier.vat_classification_proposals'::regclass
      AND acl.grantee=0 AND acl.privilege_type IN ('SELECT','INSERT','UPDATE','DELETE'))
  THEN RAISE EXCEPTION 'pos_vat_public_table_access'; END IF;

  FOREACH f IN ARRAY ARRAY[
    'pos_cashier.read_admin_vat_proposals(text,text)'::regprocedure::oid,
    'pos_cashier.propose_admin_variant_vat(text,text,uuid,text,text,text,date,text,text)'::regprocedure::oid,
    'pos_cashier.read_admin_vat_reviews(text,text)'::regprocedure::oid,
    'pos_cashier.read_admin_vat_assignments(text,text)'::regprocedure::oid,
    'pos_cashier.review_admin_variant_vat(text,text,uuid,boolean,text)'::regprocedure::oid
  ] LOOP
    IF NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_language l ON l.oid=p.prolang
      WHERE p.oid=f AND p.prosecdef AND l.lanname='plpgsql'
      AND NOT EXISTS(
        SELECT 1 FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) acl
        WHERE acl.grantee=0 AND acl.privilege_type='EXECUTE'))
    THEN RAISE EXCEPTION 'pos_vat_public_function_access_or_unsafe_definer'; END IF;
  END LOOP;

  BEGIN
    PERFORM pos_cashier.read_admin_vat_proposals(
      repeat('0',64),'lefteria_fc');
    RAISE EXCEPTION 'unauthenticated_vat_read_allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM pos_cashier.read_admin_vat_assignments(
      repeat('0',64),'lefteria_fc');
    RAISE EXCEPTION 'unauthenticated_vat_assignments_allowed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM pos_cashier.propose_admin_variant_vat(
      repeat('0',64),'lefteria_fc',gen_random_uuid(),
      'no_such_product','no_such_variant','standard_19',
      DATE '2026-11-22','Synthetic authority test only',
      'Synthetic justification test only');
    RAISE EXCEPTION 'unauthenticated_vat_write_allowed';
  EXCEPTION
    WHEN insufficient_privilege THEN NULL;
    WHEN raise_exception THEN
      IF SQLERRM <> 'admin_club_session_lock_missing' THEN RAISE; END IF;
  END;

  BEGIN
    PERFORM pos_cashier.review_admin_variant_vat(
      repeat('0',64),'lefteria_fc',gen_random_uuid(),true,
      'Synthetic review denial check');
    RAISE EXCEPTION 'unauthenticated_vat_review_allowed';
  EXCEPTION
    WHEN insufficient_privilege THEN NULL;
    WHEN raise_exception THEN
      IF SQLERRM <> 'admin_club_session_lock_missing' THEN RAISE; END IF;
  END;

  IF EXISTS(SELECT 1 FROM pos_cashier.vat_classification_proposals)
  THEN RAISE EXCEPTION 'vat_negative_test_mutated_data'; END IF;
  -- Pure arithmetic is not an approval or activation. Gross is VAT-inclusive.
  IF pos_cashier.vat_inclusive_tax_cents(11900,'standard_19',1900)<>1900
    OR pos_cashier.vat_inclusive_tax_cents(10900,'reduced_9',900)<>900
    OR pos_cashier.vat_inclusive_tax_cents(10500,'reduced_5',500)<>500
    OR pos_cashier.vat_inclusive_tax_cents(10300,'reduced_3',300)<>300
    OR pos_cashier.vat_inclusive_tax_cents(10000,'zero_0',0)<>0
    OR pos_cashier.vat_inclusive_tax_cents(10000,'exempt',NULL)<>0
    OR pos_cashier.vat_inclusive_tax_cents(7,'standard_19',1900)<>1
    OR pos_cashier.vat_inclusive_tax_cents(100000000,'standard_19',1900)<>15966387
  THEN RAISE EXCEPTION 'vat_inclusive_rounding_incorrect'; END IF;
  BEGIN
    PERFORM pos_cashier.vat_inclusive_tax_cents(10000,'exempt',0);
    RAISE EXCEPTION 'zero_rate_confused_with_exemption';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM pos_cashier.vat_inclusive_tax_cents(10000,'standard_19',500);
    RAISE EXCEPTION 'vat_code_rate_mismatch_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM pos_cashier.vat_inclusive_tax_cents(-1,'standard_19',1900);
    RAISE EXCEPTION 'negative_sale_gross_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM pos_cashier.vat_inclusive_tax_cents(100000001,'standard_19',1900);
    RAISE EXCEPTION 'unbounded_sale_gross_accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  -- Actual independent reviews on synthetic products, not a live VAT policy.
  -- All generated proposals, assignments, treatments and audit rows roll back.
END $vat_checks$;
DO $vat_order$
DECLARE
  v_requester uuid:=gen_random_uuid();
  v_reviewer uuid:=gen_random_uuid();
  v_request_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_review_token text:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
  v_old uuid:=gen_random_uuid();
  v_new uuid:=gen_random_uuid();
  v_fresh uuid:=gen_random_uuid();
  v_category text:='ci-vat-category-'||left(md5(v_requester::text),12);
  v_product text:='ci-vat-product-'||left(md5(v_requester::text),12);
  v_result jsonb;
  v_revision integer;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,
    password_hash,invite_pending,otp2fa_enabled) VALUES
    (v_requester,'ci-vat-accountant-'||left(md5(v_requester::text),8),
      'CI VAT Accountant','accountant',true,'ci-fixture-hash',false,false),
    (v_reviewer,'ci-vat-reviewer-'||left(md5(v_reviewer::text),8),
      'CI VAT Reviewer','super_admin',true,'ci-fixture-hash',false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_requester,'lefteria_fc_academy'),(v_reviewer,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),v_request_token,v_requester,repeat('a',64),clock_timestamp(),clock_timestamp()+interval '1 hour'),
      (gen_random_uuid(),v_review_token,v_reviewer,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
  INSERT INTO pos.categories(organization_id,id,name)
    VALUES('lefteria_fc_academy',v_category,'CI VAT category');
  INSERT INTO pos.products(organization_id,id,category_id,name)
    VALUES('lefteria_fc_academy',v_product,v_category,'CI VAT product');
  INSERT INTO pos.product_variants(organization_id,product_id,id,name,price_cents,cost_cents)
    VALUES('lefteria_fc_academy',v_product,'unit','One',250,100);
  PERFORM pos_cashier.propose_admin_variant_vat(v_request_token,'lefteria_fc_academy',v_old,
    v_product,'unit','standard_19',DATE '2026-12-01','Synthetic authority only','Synthetic older classification');
  PERFORM pos_cashier.propose_admin_variant_vat(v_request_token,'lefteria_fc_academy',v_new,
    v_product,'unit','reduced_5',DATE '2026-12-01','Synthetic authority only','Synthetic newer classification');
  v_result:=pos_cashier.review_admin_variant_vat(v_review_token,'lefteria_fc_academy',v_new,true,'Synthetic independent approval');
  v_revision:=(v_result->>'treatment_revision')::int;
  BEGIN
    PERFORM pos_cashier.review_admin_variant_vat(v_review_token,'lefteria_fc_academy',v_old,true,'Synthetic stale approval');
    RAISE EXCEPTION 'stale_vat_review_was_accepted';
  EXCEPTION WHEN raise_exception THEN
    IF SQLERRM<>'pos_vat_stale_proposal' THEN RAISE; END IF;
  END;
  IF EXISTS(SELECT 1 FROM pos_cashier.vat_classification_reviews WHERE proposal_id=v_old)
    OR NOT EXISTS(SELECT 1 FROM pos_cashier.variant_vat_assignments
      WHERE organization_id='lefteria_fc_academy' AND product_id=v_product AND variant_id='unit'
        AND treatment_code='reduced_5' AND treatment_revision=v_revision)
    THEN RAISE EXCEPTION 'stale_review_mutated_assignment'; END IF;
  v_result:=pos_cashier.review_admin_variant_vat(v_review_token,'lefteria_fc_academy',v_new,true,'Synthetic independent approval');
  IF (v_result->>'treatment_revision')::int IS DISTINCT FROM v_revision
    THEN RAISE EXCEPTION 'vat_review_replay_changed_revision'; END IF;
  v_result:=pos_cashier.review_admin_variant_vat(v_review_token,'lefteria_fc_academy',v_old,false,'Synthetic stale rejection');
  IF v_result->>'approved' IS DISTINCT FROM 'false' THEN RAISE EXCEPTION 'stale_vat_rejection_denied'; END IF;
  PERFORM pos_cashier.propose_admin_variant_vat(v_request_token,'lefteria_fc_academy',v_fresh,
    v_product,'unit','standard_19',DATE '2026-12-01','Synthetic authority only','Synthetic fresh classification');
  v_result:=pos_cashier.review_admin_variant_vat(v_review_token,'lefteria_fc_academy',v_fresh,true,'Synthetic fresh approval');
  IF v_result->>'approved' IS DISTINCT FROM 'true'
    OR v_result->>'checkout_enabled' IS DISTINCT FROM 'false'
    OR EXISTS(SELECT 1 FROM pos_cashier.vat_treatments WHERE enabled)
    OR NOT EXISTS(SELECT 1 FROM pos_cashier.variant_vat_assignments
      WHERE organization_id='lefteria_fc_academy' AND product_id=v_product AND variant_id='unit'
        AND treatment_code='standard_19')
    THEN RAISE EXCEPTION 'fresh_review_failed_or_enabled_fiscal_policy'; END IF;
END $vat_order$;
ROLLBACK;
