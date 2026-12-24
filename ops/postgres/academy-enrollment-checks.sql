\set ON_ERROR_STOP on
-- All synthetic Academy minors, admins, consents and roster rows are rolled
-- back. Uses direct schema-owner setup; function calls use the actual digest.
BEGIN;
DO $checks$
DECLARE
  admin_id uuid:=gen_random_uuid();
  manager_id uuid:=gen_random_uuid();
  admin_digest text:=repeat('f',64);
  manager_digest text:=repeat('b',64);
  city uuid:=gen_random_uuid();
  location uuid:=gen_random_uuid();
  scope uuid:=gen_random_uuid();
  fixture_group_id text:='grp_'||replace(gen_random_uuid()::text,'-','');
  application uuid:=gen_random_uuid();
  request_id uuid:=gen_random_uuid();
  alternate_request uuid:=gen_random_uuid();
  proof_request uuid:=gen_random_uuid();
  otp_challenge uuid:=gen_random_uuid();
  original_parent_id uuid:=gen_random_uuid();
  share_parent_sid uuid:=gen_random_uuid();
  share_delegate_sid uuid:=gen_random_uuid();
  share_exp timestamptz:=date_trunc('second',clock_timestamp())+interval '1 hour';
  share_grant_request uuid:=gen_random_uuid();
  share_withdraw_request uuid:=gen_random_uuid();
  share_learner uuid:=gen_random_uuid();
  share_content uuid:=gen_random_uuid();
  share_revision uuid:=gen_random_uuid();
  share_quiz uuid:=gen_random_uuid();
  share_unit uuid:=gen_random_uuid();
  share_assignment uuid:=gen_random_uuid();
  share_policy integer:=2147483600;

  second_guardian_id uuid:=gen_random_uuid();
  root_guardian_grant uuid:=gen_random_uuid();
  nested_guardian_grant uuid:=gen_random_uuid();
  renewed_guardian_grant uuid:=gen_random_uuid();
  unrelated_parent_id uuid:=gen_random_uuid();
  fee_for_child uuid:=gen_random_uuid();
  verified_fee_issue uuid:=gen_random_uuid();
  denied_fee_issue uuid:=gen_random_uuid();
  fee_for_other_child uuid:=gen_random_uuid();
  unrelated_player_id text:='ply_other_'||replace(gen_random_uuid()::text,'-','');
  otp_digest bytea:=decode(repeat('a',64),'hex');
  otp_issued_at timestamptz;
  confirmed int;
  children_count int;
  proof_body jsonb;
  sibling_registration uuid;
  sibling_escrow uuid;
  sibling_request uuid;
  sibling_result jsonb;
  sibling_player text;
  sibling_index integer;
  sibling_ids uuid[]:=ARRAY[]::uuid[];
  primary_escrow uuid:=gen_random_uuid();
  primary_id_front uuid:=gen_random_uuid();
  primary_id_back uuid:=gen_random_uuid();
  second_city uuid:=gen_random_uuid();
  second_location uuid:=gen_random_uuid();
  second_scope uuid:=gen_random_uuid();
  second_group text:='grp_other_'||replace(gen_random_uuid()::text,'-','');
  second_player text;
  document_status text;
  primary_photo uuid:=gen_random_uuid();
  processed integer:=1;
  fixture_player_id text:='ply_'||replace(request_id::text,'-','');
  payload jsonb;
  result jsonb;
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
    VALUES(admin_id,'crm_enroll_super_fixture','Fixture Super Admin','super_admin',true,'fixture_only'),
      (manager_id,'crm_enroll_manager_fixture','Fixture Manager','manager',true,'fixture_only');
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(admin_id,'lefteria_fc_academy'),(manager_id,'lefteria_fc_academy');
  INSERT INTO identity.admin_sessions(
    id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
    VALUES(gen_random_uuid(),admin_digest,admin_id,repeat('a',64),
      clock_timestamp(),clock_timestamp()+interval '1 hour'),
      (gen_random_uuid(),manager_digest,manager_id,repeat('a',64),
      clock_timestamp(),clock_timestamp()+interval '1 hour');

  -- Fixture has a canonical imported roster (required before operational write).
  INSERT INTO club.roster_import_state(id,digest,source_repository,source_commit,
    environment,teams_count,academy_groups_count,players_count,memberships_count,applied_at)
    VALUES('initial',repeat('a',64),'MikeCy-com/Lefteria-FC',repeat('a',40),
      'staging',0,0,0,0,clock_timestamp()) ON CONFLICT(id) DO NOTHING;
  INSERT INTO club.football_cities(id,name,slug)
    VALUES(city,'Fixture City','crm-enrollment-fixture-city');
  INSERT INTO club.football_locations(id,city_id,name,slug)
    VALUES(location,city,'Fixture Location','crm-enrollment-fixture-site');
  INSERT INTO club.football_operational_scopes(id,organization_id,academy_city_id)
    VALUES(scope,'lefteria_fc_academy',city);
  INSERT INTO club.academy_groups(id,organization_id,name)
    VALUES(fixture_group_id,'lefteria_fc_academy','Fixture U12');
  INSERT INTO club.academy_group_location_assignments(
    organization_id,group_id,city_id,location_id,scope_id)
    VALUES('lefteria_fc_academy',fixture_group_id,city,location,scope);
  INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role)
    VALUES(manager_id,location,'location_manager');

  INSERT INTO academy_intake.registrations(
    id,organization_id,applicant_first_name,applicant_last_name,
    applicant_birth_date,guardian_name,guardian_relationship,guardian_phone,
    guardian_email)
    VALUES(application,'lefteria_fc_academy','Synthetic','Enrollee',
      DATE '2016-01-01','Fixture Parent','Parent',
      '99 123 456','parent-fixture@example.invalid');
  INSERT INTO academy_intake.registration_sealed_evidence(
    registration_id,encryption_key_id,evidence_ciphertext,evidence_sha256)
    VALUES(application,'fixture-only',convert_to(repeat('e',64),'UTF8'),
      repeat('c',64));
  INSERT INTO academy_intake.registration_consents(
    registration_id,consent_kind,revision,granted,policy_version,evidence_digest)
    SELECT application,k,1,
      CASE WHEN k='media' THEN false ELSE true END,
      'fixture-policy',repeat('a',64)
    FROM unnest(ARRAY['participation','medical_authorization',
      'privacy_notice','media','communications','liability','financial']) AS k;

  -- Private parent evidence fixture: one child may supply identity front
  -- and back; each sibling has its own independent birth certificate.
  -- The test data is synthetic ciphertext with the correct format, not
  -- customer documents. No public upload grant is activated by the schema.
  INSERT INTO academy_intake.registration_document_escrow(
    id,registration_id,organization_id,document_slot,document_type,
    expiry_date,mime_type,size_bytes,encryption_key_id,sha256,
    ciphertext,nonce,auth_tag)
  VALUES
    (primary_id_front,application,'lefteria_fc_academy','id_front',
      'id_passport',DATE '2032-01-01','image/png',32,'fixture-vault',
      repeat('a',64),decode(repeat('ab',32),'hex'),
      decode(repeat('11',12),'hex'),decode(repeat('22',16),'hex')),
    (primary_id_back,application,'lefteria_fc_academy','id_back',
      'id_passport',DATE '2032-01-01','image/png',32,'fixture-vault',
      repeat('b',64),decode(repeat('cd',32),'hex'),
      decode(repeat('33',12),'hex'),decode(repeat('44',16),'hex'));
  -- Parent-upload grant is unique per child and never grants access to
  -- another sibling. The server supplies the 256-bit token digest and an
  -- AES-GCM sealed file; SQL never stores the raw bearer secret.
  INSERT INTO academy_intake.registration_upload_capabilities(
    registration_id,token_digest,expires_at)
  VALUES(application,repeat('7',64),clock_timestamp()+interval '30 minutes');
  BEGIN
    PERFORM academy_intake.store_public_registration_document(
      application,repeat('8',64),primary_photo,'passport_photo',
      NULL,'image/png',32,'fixture-vault',repeat('f',64),
      decode(repeat('ed',32),'hex'),decode(repeat('aa',12),'hex'),
      decode(repeat('bb',16),'hex'));
    RAISE EXCEPTION 'Wrong document token accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  document_status:=academy_intake.store_public_registration_document(
    application,repeat('7',64),primary_photo,'passport_photo',
    NULL,'image/png',32,'fixture-vault',repeat('f',64),
    decode(repeat('ed',32),'hex'),decode(repeat('aa',12),'hex'),
    decode(repeat('bb',16),'hex'));
  IF document_status<>'stored' THEN
    RAISE EXCEPTION 'Valid private document capability did not store'; END IF;
  -- Server-generated registration form uses the same exact-child vault but
  -- is not one of the browser upload slots. Synthetic encrypted fixture only.
  document_status:=academy_intake.store_public_registration_document(
    application,repeat('7',64),gen_random_uuid(),'registration_form',
    NULL,'application/pdf',32,'fixture-vault',repeat('c',64),
    decode(repeat('ce',32),'hex'),decode(repeat('aa',12),'hex'),
    decode(repeat('bb',16),'hex'));
  IF document_status<>'stored' THEN
    RAISE EXCEPTION 'Generated registration PDF did not store'; END IF;
  BEGIN
    PERFORM academy_intake.store_public_registration_document(
      application,repeat('7',64),gen_random_uuid(),'registration_form',
      NULL,'image/png',32,'fixture-vault',repeat('c',64),
      decode(repeat('ce',32),'hex'),decode(repeat('aa',12),'hex'),
      decode(repeat('bb',16),'hex'));
    RAISE EXCEPTION 'Non-PDF accepted into registration form slot';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  document_status:=academy_intake.store_public_registration_document(
    application,repeat('7',64),gen_random_uuid(),'passport_photo',
    NULL,'image/png',32,'fixture-vault',repeat('f',64),
    decode(repeat('ed',32),'hex'),decode(repeat('aa',12),'hex'),
    decode(repeat('bb',16),'hex'));
  IF document_status<>'replay' THEN
    RAISE EXCEPTION 'Private document retry was not idempotent'; END IF;
  BEGIN
    PERFORM academy_intake.store_public_registration_document(
      application,repeat('7',64),gen_random_uuid(),'passport_photo',
      NULL,'image/png',32,'fixture-vault',repeat('0',64),
      decode(repeat('ed',32),'hex'),decode(repeat('aa',12),'hex'),
      decode(repeat('bb',16),'hex'));
    RAISE EXCEPTION 'Conflicting private document slot accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;

  -- Siblings 2-5 each have separate registration ownership. Neither a
  -- common guardian phone nor the same season can mix document storage.
  FOR sibling_index IN 2..5 LOOP
    sibling_registration:=gen_random_uuid();
    sibling_escrow:=gen_random_uuid();
    sibling_ids:=array_append(sibling_ids,sibling_registration);
    INSERT INTO academy_intake.registrations(
      id,organization_id,applicant_first_name,applicant_last_name,
      applicant_birth_date,guardian_name,guardian_relationship,guardian_phone,
      guardian_email)
    VALUES(sibling_registration,'lefteria_fc_academy','Child'||sibling_index,
      'Private',DATE '2016-01-01','Fixture Parent','Parent',
      '+35799123456','parent-fixture@example.invalid');
    INSERT INTO academy_intake.registration_sealed_evidence(
      registration_id,encryption_key_id,evidence_ciphertext,evidence_sha256)
    VALUES(sibling_registration,'fixture-only',
      convert_to(repeat('f',64),'UTF8'),repeat('c',64));
    INSERT INTO academy_intake.registration_consents(
      registration_id,consent_kind,revision,granted,policy_version,evidence_digest)
    SELECT sibling_registration,k,1,
      CASE WHEN k='media' THEN false ELSE true END,
      'fixture-policy',repeat('a',64)
    FROM unnest(ARRAY['participation','medical_authorization',
      'privacy_notice','media','communications','liability','financial']) AS k;
    INSERT INTO academy_intake.registration_document_escrow(
      id,registration_id,document_slot,document_type,mime_type,size_bytes,
      encryption_key_id,sha256,ciphertext,nonce,auth_tag)
    VALUES(sibling_escrow,sibling_registration,'birth_certificate',
      'birth_certificate','image/png',32,'fixture-vault',
      repeat('a',64),decode(repeat('ef',32),'hex'),
      decode(repeat('55',12),'hex'),decode(repeat('66',16),'hex'));
    PERFORM identity.admin_academy_office(admin_digest,'review',
      jsonb_build_object('id',sibling_registration,'status','under_review',
        'version',1));
  END LOOP;

  BEGIN
    PERFORM academy_intake.store_public_registration_document(
      sibling_ids[1],repeat('7',64),gen_random_uuid(),'passport_photo',
      NULL,'image/png',32,'fixture-vault',repeat('f',64),
      decode(repeat('ef',32),'hex'),decode(repeat('ab',12),'hex'),
      decode(repeat('bc',16),'hex'));
    RAISE EXCEPTION 'Child 1 document token accessed child 2';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Alternate location deliberately has no manager grant for original city.
  INSERT INTO club.football_cities(id,name,slug)
    VALUES(second_city,'Alternate Fixture City','crm-enrollment-alt-city');
  INSERT INTO club.football_locations(id,city_id,name,slug)
    VALUES(second_location,second_city,'Alternate Fixture Location',
      'crm-enrollment-alt-site');
  INSERT INTO club.football_operational_scopes(
    id,organization_id,academy_city_id)
    VALUES(second_scope,'lefteria_fc_academy',second_city);
  INSERT INTO club.academy_groups(id,organization_id,name)
    VALUES(second_group,'lefteria_fc_academy','Fixture Alternate U12');
  INSERT INTO club.academy_group_location_assignments(
    organization_id,group_id,city_id,location_id,scope_id)
    VALUES('lefteria_fc_academy',second_group,second_city,
      second_location,second_scope);

  -- Super Admin can move public application to "under review".
  PERFORM identity.admin_academy_office(admin_digest,'review',
    jsonb_build_object('id',application,'status','under_review','version',1));
  -- The old status-only endpoint is not allowed to approve a public
  -- application without a verified roster placement.
  BEGIN
    PERFORM identity.admin_academy_office(admin_digest,'review',
      jsonb_build_object('id',application,'status','approved','version',2));
    RAISE EXCEPTION 'Status-only public approval bypassed roster enrollment';
  EXCEPTION WHEN check_violation THEN NULL; END;

  -- A pending/under-review public application is not enough to begin
  -- attesting guardian identity: it must first be added to the roster.
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(admin_digest,'read',
      jsonb_build_object('registration_id',application));
    RAISE EXCEPTION 'Unenrolled child admitted to guardian proof review';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  payload:=jsonb_build_object('id',application,'version',2,
    'request_id',request_id,'city_id',city,'location_id',location,
    'group_id',fixture_group_id,'position','Defender','number',14);

  -- Manager is scoped to the correct location but not the unassigned public
  -- application's guardian data. The SQL function must still deny enrollment.
  BEGIN
    PERFORM identity.enroll_admin_academy_registration(manager_digest,payload);
    RAISE EXCEPTION 'Manager enrolled unassigned public registration';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Invalid location must not create a player, audit or membership.
  BEGIN
    PERFORM identity.enroll_admin_academy_registration(admin_digest,
      jsonb_set(payload,'{location_id}',to_jsonb(gen_random_uuid()::text)));
    RAISE EXCEPTION 'Foreign location accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF EXISTS(SELECT 1 FROM club.players WHERE id=fixture_player_id) THEN
    RAISE EXCEPTION 'Failed enrollment created player'; END IF;

  IF EXISTS(SELECT 1 FROM academy_intake.placement_workflow_outbox
      WHERE registration_id=application) THEN
    RAISE EXCEPTION 'Denied enrollment reserved an outbound event';
  END IF;
  result:=identity.enroll_admin_academy_registration(admin_digest,payload);
  SET CONSTRAINTS ALL IMMEDIATE;
  IF (SELECT count(*) FROM academy_intake.placement_workflow_outbox
      WHERE registration_id=application AND player_id=fixture_player_id
        AND group_id=fixture_group_id AND stage='welcome'
        AND delivery_state='blocked_verification'
        AND consent_verified=false AND provider_enabled=false)<>1 THEN
    RAISE EXCEPTION 'Approved placement did not reserve exactly one blocked welcome event';
  END IF;
  IF result->>'player_id'<>fixture_player_id OR result->>'group_id'<>fixture_group_id
      OR result->>'status'<>'approved'
      OR NOT EXISTS(SELECT 1 FROM club.players p WHERE p.id=fixture_player_id
        AND p.primary_academy_group_id=fixture_group_id AND p.position='Defender'
        AND p.number=14)
      OR NOT EXISTS(SELECT 1 FROM club.player_academy_groups m
        WHERE m.player_id=fixture_player_id AND m.academy_group_id=fixture_group_id)
      OR NOT EXISTS(SELECT 1 FROM academy_intake.registration_placements rp
        WHERE rp.registration_id=application AND rp.city_id=city
          AND rp.location_id=location AND rp.group_id=fixture_group_id
          AND rp.player_id=fixture_player_id)
      OR NOT EXISTS(SELECT 1 FROM academy_intake.registrations a
        WHERE a.id=application AND a.status='approved'
          AND a.status_version=3 AND a.onboarded_player_id=fixture_player_id)
  THEN RAISE EXCEPTION 'Atomic approval and roster placement failed'; END IF;

  -- Two identity-card sides for child 1 are promoted to that real
  -- player's encrypted Documents in the enrollment transaction.
  IF (SELECT count(*) FROM academy_private.player_documents
      WHERE organization_id='lefteria_fc_academy'
        AND player_id=fixture_player_id)<>4
    OR EXISTS(
      SELECT 1 FROM academy_intake.registration_document_escrow
      WHERE registration_id=application AND
        (promoted_player_id IS DISTINCT FROM fixture_player_id OR
         promoted_document_id IS NULL OR ciphertext IS NOT NULL OR
         nonce IS NOT NULL OR auth_tag IS NOT NULL))
    OR (SELECT count(*) FROM academy_intake.registration_document_promotions
      WHERE registration_id=application AND player_id=fixture_player_id)<>4
    OR EXISTS(SELECT 1 FROM academy_intake.registration_document_escrow
      WHERE registration_id=ANY(sibling_ids) AND promoted_at IS NOT NULL)
  THEN RAISE EXCEPTION 'Child 1 document promotion leaked sibling evidence'; END IF;
  IF NOT EXISTS(SELECT 1 FROM academy_private.player_documents d
    JOIN academy_private.encrypted_document_objects o ON o.id=d.storage_object_id
    JOIN academy_intake.registration_document_promotions t ON t.player_document_id=d.id
    WHERE d.player_id=fixture_player_id AND d.document_type='registration_form'
      AND d.mime_type='application/pdf' AND o.scan_status='quarantined'
      AND t.registration_id=application)
  THEN RAISE EXCEPTION 'Generated form did not reach the exact child vault'; END IF;
  -- The pending sibling documents are NOT in child 1's folder.
  IF EXISTS(SELECT 1 FROM academy_private.player_documents d
    JOIN academy_intake.registration_document_escrow e
      ON e.id=d.storage_object_id
    WHERE e.registration_id=ANY(sibling_ids) AND d.player_id=fixture_player_id)
  THEN RAISE EXCEPTION 'Unapproved sibling evidence attached to child 1'; END IF;

  -- Enroll siblings 2-5; verify after counts 2, 4 and 5, not just 3.
  -- Child 2 is assigned to a separate Academy CITY/LOCATION.
  -- Enrollment writes its audit event after the status update. Restore the
  -- deferrable audit constraint after the first fixture used IMMEDIATE.
  SET CONSTRAINTS ALL DEFERRED;
  FOR sibling_index IN 2..5 LOOP
    sibling_registration:=sibling_ids[sibling_index-1];
    sibling_request:=gen_random_uuid();
    sibling_result:=identity.enroll_admin_academy_registration(admin_digest,
      jsonb_build_object('id',sibling_registration,'version',2,
        'request_id',sibling_request,
        'city_id',CASE WHEN sibling_index=2 THEN second_city ELSE city END,
        'location_id',CASE WHEN sibling_index=2 THEN second_location ELSE location END,
        'group_id',CASE WHEN sibling_index=2 THEN second_group ELSE fixture_group_id END,
        'position','Defender','number',30+sibling_index));
    sibling_player:=sibling_result->>'player_id';
    IF sibling_index=2 THEN second_player:=sibling_player; END IF;
    processed:=processed+1;
    IF sibling_result->>'status'<>'approved'
      OR (SELECT count(*) FROM academy_private.player_documents
        WHERE organization_id='lefteria_fc_academy'
          AND player_id=sibling_player)<>1
      OR NOT EXISTS(SELECT 1 FROM academy_intake.registration_document_promotions t
        JOIN academy_intake.registration_document_escrow e ON e.id=t.escrow_id
        JOIN academy_private.player_documents d ON d.id=t.player_document_id
        JOIN academy_private.encrypted_document_objects o
          ON o.id=d.storage_object_id
        WHERE t.registration_id=sibling_registration
          AND t.player_id=sibling_player AND e.promoted_player_id=sibling_player
          AND e.ciphertext IS NULL AND e.nonce IS NULL
          AND d.player_id=sibling_player AND o.player_id=sibling_player
          AND o.scan_status='quarantined')
      OR EXISTS(SELECT 1 FROM academy_private.player_documents d
        JOIN academy_intake.registration_document_escrow e
          ON e.id=d.storage_object_id
        WHERE d.player_id=sibling_player
          AND e.registration_id<>sibling_registration)
    THEN RAISE EXCEPTION 'Sibling % document promotion or ownership failed',
       sibling_index; END IF;
    IF processed IN (2,4,5)
      AND (SELECT count(*) FROM academy_intake.registration_document_promotions
        WHERE registration_id=application OR registration_id=ANY(sibling_ids))<>processed+3
    THEN RAISE EXCEPTION 'Family % child documents count wrong',processed; END IF;
  END LOOP;
  SET CONSTRAINTS ALL IMMEDIATE;
  BEGIN
    PERFORM academy_private.read_admin_player_document_metadata(
      manager_digest,'lefteria_fc_academy',second_player);
    RAISE EXCEPTION 'Original location manager read another city child Documents';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF (SELECT count(DISTINCT registration_id)
      FROM academy_intake.registration_document_promotions)<>5 THEN
    RAISE EXCEPTION '1-5 child family documents not isolated'; END IF;

  -- Player 360 uses the original approved application, not name or phone
  -- matching. Confirm the local manager's allowed view and cross-city denial.
  result:=club.read_admin_academy_player_profile(admin_digest,fixture_player_id);
  IF result->>'player_id' IS DISTINCT FROM fixture_player_id
    OR result#>>'{registration,id}' IS DISTINCT FROM application::text
    OR result#>>'{registration,applicant_birth_date}' IS DISTINCT FROM '2016-01-01'
    OR result#>>'{registration,guardian_name}' IS DISTINCT FROM 'Fixture Parent'
    OR result#>>'{registration,guardian_phone}' IS DISTINCT FROM '99 123 456'
    OR NOT coalesce((result->'academy_group_ids') ? fixture_group_id,false)
    OR (result->'registration') ? 'evidence_ciphertext'
  THEN RAISE EXCEPTION 'Player 360 original registration source mismatch'; END IF;
  result:=club.read_admin_academy_player_profile(manager_digest,fixture_player_id);
  IF result#>>'{registration,id}' IS DISTINCT FROM application::text THEN
    RAISE EXCEPTION 'Assigned manager cannot access exact player registration'; END IF;
  BEGIN
    PERFORM club.read_admin_academy_player_profile(manager_digest,second_player);
    RAISE EXCEPTION 'Original location manager read another city child registration';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Operational contact corrections must not rewrite signed registration data
  -- or grant the contact app access. Only the exact authorized player can be edited.
  result:=club.write_admin_academy_player_contact(manager_digest,fixture_player_id,0,
    'Updated Contact','Parent','+35799000099','updated-contact@example.invalid');
  IF result->>'revision' IS DISTINCT FROM '1' THEN
    RAISE EXCEPTION 'Contact initial save was not versioned'; END IF;
  result:=club.read_admin_academy_player_profile(admin_digest,fixture_player_id);
  IF result#>>'{current_contact,phone}' IS DISTINCT FROM '+35799000099'
    OR result#>>'{registration,guardian_phone}' IS DISTINCT FROM '99 123 456'
    OR result#>>'{registration,guardian_name}' IS DISTINCT FROM 'Fixture Parent'
    OR NOT EXISTS(SELECT 1 FROM academy_intake.registrations
      WHERE id=application AND guardian_phone='99 123 456')
  THEN RAISE EXCEPTION 'Operational contact correction changed original application'; END IF;
  BEGIN
    PERFORM club.write_admin_academy_player_contact(manager_digest,fixture_player_id,0,
      'Stale Contact','Parent','+35799000100','stale@example.invalid');
    RAISE EXCEPTION 'Stale contact update accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_academy_player_contact(manager_digest,second_player,0,
      'Denied Contact','Parent','+35799000100','denied@example.invalid');
    RAISE EXCEPTION 'Cross-city contact write accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=club.write_admin_academy_player_contact(admin_digest,fixture_player_id,1,
    'Updated Contact','Parent','+35799000098','updated-contact@example.invalid');
  IF result->>'revision' IS DISTINCT FROM '2' THEN
    RAISE EXCEPTION 'Contact revision did not increment'; END IF;

  -- Canonical name corrections preserve the immutable application, player ID
  -- and membership. Test conflict, territorial denial and restore the fixture.
  result:=club.rename_admin_academy_player(manager_digest,fixture_player_id,
    'Synthetic Enrollee','Synthetic Corrected');
  IF result->>'official_name' IS DISTINCT FROM 'Synthetic Corrected'
    OR result->>'player_id' IS DISTINCT FROM fixture_player_id
    OR NOT EXISTS(SELECT 1 FROM club.players WHERE id=fixture_player_id
      AND primary_academy_group_id=fixture_group_id AND position='Defender' AND number=14)
    OR NOT EXISTS(SELECT 1 FROM academy_intake.registrations WHERE id=application
      AND applicant_first_name='Synthetic' AND applicant_last_name='Enrollee')
  THEN RAISE EXCEPTION 'Canonical name correction rewrote enrollment identity'; END IF;
  BEGIN
    PERFORM club.rename_admin_academy_player(manager_digest,fixture_player_id,
      'Synthetic Enrollee','Stale Name');
    RAISE EXCEPTION 'Stale canonical name correction accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.rename_admin_academy_player(manager_digest,second_player,
      'Unknown','Denied Name');
    RAISE EXCEPTION 'Cross-city canonical name correction accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=club.rename_admin_academy_player(admin_digest,fixture_player_id,
    'Synthetic Corrected','Synthetic Enrollee');

  -- Search before paging: even a one-row page must find an exact player
  -- without exposing a different city or the rest of a child's memberships.
  result:=club.search_admin_roster_players(manager_digest,'lefteria_fc_academy',
    0,1,fixture_player_id,NULL);
  IF result->>'total' IS DISTINCT FROM '1'
    OR result#>>'{players,0,id}' IS DISTINCT FROM fixture_player_id
  THEN RAISE EXCEPTION 'Full authorized roster search failed'; END IF;
  result:=club.search_admin_roster_players(manager_digest,'lefteria_fc_academy',
    0,1,second_player,NULL);
  IF result->>'total' IS DISTINCT FROM '0' THEN
    RAISE EXCEPTION 'Roster search disclosed a sibling city'; END IF;
  result:=club.search_admin_roster_players(admin_digest,'lefteria_fc_academy',
    0,1,fixture_player_id,second_group);
  IF result->>'total' IS DISTINCT FROM '0' THEN
    RAISE EXCEPTION 'Roster search ignored group filter'; END IF;
  result:=club.search_admin_group_roster(manager_digest,'lefteria_fc_academy',
    fixture_group_id,0,1,fixture_player_id);
  IF result->>'total' IS DISTINCT FROM '1'
    OR result#>>'{players,0,id}' IS DISTINCT FROM fixture_player_id
    OR result#>'{players,0,academy_group_ids}' IS DISTINCT FROM jsonb_build_array(fixture_group_id)
  THEN RAISE EXCEPTION 'Exact group search returned incorrect membership'; END IF;
  BEGIN
    PERFORM club.search_admin_group_roster(manager_digest,'lefteria_fc_academy',
      second_group,0,1,second_player);
    RAISE EXCEPTION 'Roster search accessed another city group';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- A previously authorized session must fail closed immediately after
  -- revocation, including search counts and exact-group reads.
  UPDATE identity.admin_sessions SET revoked_at=clock_timestamp()
    WHERE token_digest=manager_digest;
  BEGIN
    PERFORM club.search_admin_roster_players(manager_digest,'lefteria_fc_academy',
      0,1,fixture_player_id,NULL);
    RAISE EXCEPTION 'Revoked session retained roster search access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.search_admin_group_roster(manager_digest,'lefteria_fc_academy',
      fixture_group_id,0,1,fixture_player_id);
    RAISE EXCEPTION 'Revoked session retained exact group search access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_admin_academy_player_profile(manager_digest,fixture_player_id);
    RAISE EXCEPTION 'Revoked session retained Player 360 access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM academy_private.read_admin_player_document_metadata(
      manager_digest,'lefteria_fc_academy',fixture_player_id);
    RAISE EXCEPTION 'Revoked session retained document metadata access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_academy_player_contact(manager_digest,fixture_player_id,2,
      'Denied Contact','Parent','+35799000100','denied@example.invalid');
    RAISE EXCEPTION 'Revoked session retained contact write access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  -- Restore the synthetic session for subsequent independent fixture checks.
  UPDATE identity.admin_sessions SET revoked_at=NULL
    WHERE token_digest=manager_digest;
  result:=club.search_admin_roster_players(manager_digest,'lefteria_fc_academy',
    0,1,fixture_player_id,NULL);
  IF result->>'total' IS DISTINCT FROM '1' THEN
    RAISE EXCEPTION 'Restored fixture session cannot search authorized roster'; END IF;

  -- A valid session and organization grant alone do not retain access
  -- when the exact physical location grant is removed.
  DELETE FROM club.football_location_admin_grants
    WHERE admin_account_id=manager_id AND location_id=location;
  result:=club.search_admin_roster_players(manager_digest,'lefteria_fc_academy',
    0,1,fixture_player_id,NULL);
  IF result->>'total' IS DISTINCT FROM '0'
    OR result->'players' IS DISTINCT FROM '[]'::jsonb THEN
    RAISE EXCEPTION 'Removed location grant disclosed directory records or counts'; END IF;
  BEGIN
    PERFORM club.search_admin_group_roster(manager_digest,'lefteria_fc_academy',
      fixture_group_id,0,1,fixture_player_id);
    RAISE EXCEPTION 'Removed location grant retained group roster access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.read_admin_academy_player_profile(manager_digest,fixture_player_id);
    RAISE EXCEPTION 'Removed location grant retained Player 360 access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM academy_private.read_admin_player_document_metadata(
      manager_digest,'lefteria_fc_academy',fixture_player_id);
    RAISE EXCEPTION 'Removed location grant retained document access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_academy_player_contact(manager_digest,fixture_player_id,2,
      'Denied Contact','Parent','+35799000100','denied@example.invalid');
    RAISE EXCEPTION 'Removed location grant retained contact write access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role)
    VALUES(manager_id,location,'location_manager');
  result:=club.search_admin_roster_players(manager_digest,'lefteria_fc_academy',
    0,1,fixture_player_id,NULL);
  IF result->>'total' IS DISTINCT FROM '1' THEN
    RAISE EXCEPTION 'Restored location grant did not restore authorized search'; END IF;
  result:=club.read_admin_academy_player_profile(admin_digest,fixture_player_id);
  IF result#>>'{current_contact,phone}' IS DISTINCT FROM '+35799000098' THEN
    RAISE EXCEPTION 'Revoked authority changed player contact'; END IF;

  -- Lost-response retry with exact request and fields must be idempotent.
  result:=identity.enroll_admin_academy_registration(admin_digest,payload);
  IF result->>'player_id'<>fixture_player_id OR (SELECT count(*) FROM club.players
      WHERE id=fixture_player_id)<>1 THEN
    RAISE EXCEPTION 'Enrollment replay was not idempotent'; END IF;
  IF (SELECT count(*) FROM academy_intake.placement_workflow_outbox
      WHERE registration_id=application)<>1 THEN
    RAISE EXCEPTION 'Replay duplicated the post-enrollment welcome event'; END IF;
  BEGIN
    PERFORM identity.enroll_admin_academy_registration(admin_digest,
      jsonb_set(payload,'{request_id}',to_jsonb(alternate_request::text)));
    RAISE EXCEPTION 'Conflicting enrollment request was accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;

  -- A current sporting correction must not invalidate an enrollment retry.
  result:=club.write_admin_academy_player_sporting(manager_digest,fixture_player_id,
    'Defender',14,'Forward',19);
  IF result->>'official_position' IS DISTINCT FROM 'Forward'
    OR result->>'official_number' IS DISTINCT FROM '19'
    OR NOT EXISTS(SELECT 1 FROM club.players WHERE id=fixture_player_id
      AND position='Forward' AND number=19 AND primary_academy_group_id=fixture_group_id)
    OR NOT EXISTS(SELECT 1 FROM academy_intake.registration_sporting_baselines
      WHERE registration_id=application AND position='Defender' AND number=14)
  THEN RAISE EXCEPTION 'Sporting correction changed placement or failed to preserve replay values'; END IF;
  result:=identity.enroll_admin_academy_registration(admin_digest,payload);
  IF result->>'player_id' IS DISTINCT FROM fixture_player_id THEN
    RAISE EXCEPTION 'Sporting correction broke original enrollment replay'; END IF;
  BEGIN
    PERFORM identity.enroll_admin_academy_registration(admin_digest,
      jsonb_set(jsonb_set(payload,'{position}','"Forward"'::jsonb),'{number}','19'::jsonb));
    RAISE EXCEPTION 'Changed sporting fields were accepted as original enrollment replay';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_academy_player_sporting(manager_digest,fixture_player_id,
      'Defender',14,'Midfielder',9);
    RAISE EXCEPTION 'Stale sporting correction accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_academy_player_sporting(manager_digest,second_player,
      'Defender',14,'Forward',19);
    RAISE EXCEPTION 'Cross-city sporting correction accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM club.write_admin_academy_player_sporting(admin_digest,fixture_player_id,
      'Forward',19,'Forward',100);
    RAISE EXCEPTION 'Invalid shirt number accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  result:=club.write_admin_academy_player_sporting(admin_digest,fixture_player_id,
    'Forward',19,'Defender',14);
  IF NOT EXISTS(SELECT 1 FROM academy_intake.registration_sporting_baselines
    WHERE registration_id=application AND position='Defender' AND number=14)
  THEN RAISE EXCEPTION 'Second correction rewrote enrollment baseline'; END IF;

  -- Local, international and formatted inputs resolve identically to OTP.
  IF identity.canonical_academy_guardian_phone('99 123 456') IS DISTINCT FROM '35799123456'
    OR identity.canonical_academy_guardian_phone('+357 (99) 123-456') IS DISTINCT FROM '35799123456'
    OR identity.canonical_academy_guardian_phone('0035799123456') IS DISTINCT FROM '35799123456'
    OR identity.canonical_academy_guardian_phone('+0035799123456') IS NOT NULL
    OR identity.canonical_academy_guardian_phone('99x123456') IS NOT NULL
    OR identity.canonical_academy_guardian_phone('000') IS NOT NULL
  THEN RAISE EXCEPTION 'Guardian phone canonicalization differs from OTP'; END IF;

  -- Independent guardian proof review is a human attestation ledger,
  -- NOT an OTP login or an app entitlement. The source phone is compared
  -- with the already approved public Academy application.
  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',application));
  IF result->>'status'<>'not_verified'
    OR result->>'app_access_enabled'<>'false' THEN
    RAISE EXCEPTION 'Unreviewed guardian received access'; END IF;
  proof_body:=jsonb_build_object(
    'registration_id',application,'phone','35799123456',
    'proof_method','in_person_document','case_reference','CASE-2026-0001',
    'request_id',proof_request,'attested',true);

  BEGIN
    PERFORM identity.admin_academy_guardian_proof(manager_digest,'verify',proof_body);
    RAISE EXCEPTION 'Location manager could attest guardian identity';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(admin_digest,'verify',
      jsonb_set(proof_body,'{phone}',to_jsonb('35799123457'::text)));
    RAISE EXCEPTION 'Wrong telephone was accepted as original guardian';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(admin_digest,'verify',
      jsonb_set(proof_body,'{attested}','false'::jsonb));
    RAISE EXCEPTION 'No human confirmation was accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  result:=identity.admin_academy_guardian_proof(admin_digest,'verify',proof_body);
  IF result->>'status'<>'verified_proof'
    OR result->>'app_access_enabled'<>'false'
    OR result->>'player_id'<>fixture_player_id THEN
    RAISE EXCEPTION 'Guardian proof review not verified'; END IF;
  result:=identity.admin_academy_guardian_proof(admin_digest,'verify',proof_body);
  IF result->>'replay'<>'true' THEN
    RAISE EXCEPTION 'Guardian proof retry not idempotent'; END IF;
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(admin_digest,'verify',
      jsonb_set(proof_body,'{request_id}',to_jsonb(gen_random_uuid()::text)));
    RAISE EXCEPTION 'Second guardian review overwrote first';
  EXCEPTION WHEN unique_violation THEN NULL; END;

  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',application));
  IF result->>'status'<>'verified_proof'
     OR result->>'phone_hint'<>'••••3456'
     OR result ? 'normalized_phone'
     OR result ? 'case_reference'
     OR result->>'app_access_enabled'<>'false'
     OR EXISTS(SELECT 1 FROM identity.mobile_record_links
       WHERE record_id=fixture_player_id)
     OR identity.has_current_guardian_phone_grant('35799123456')
  THEN RAISE EXCEPTION 'Proof review exposed guardian data or app rights'; END IF;

  -- Public-form guardian phone and human proof alone grant no role.
  -- The OTP must have been issued after that human proof and must be
  -- cryptographically verified (not merely marked consumed by a caller).
  otp_issued_at:=clock_timestamp();
  INSERT INTO identity.otp_challenges(
    id,normalized_phone,code_digest,created_at,expires_at,
    verification_calls,is_consumed)
  VALUES(otp_challenge,'35799123456',otp_digest,otp_issued_at,
    otp_issued_at+interval '5 minutes',0,false);
  IF NOT identity.has_pending_academy_guardian_proof('35799123456',otp_challenge)
  THEN RAISE EXCEPTION 'Reviewed Academy guardian not eligible for OTP'; END IF;
  IF identity.has_pending_academy_guardian_proof('35799123457',otp_challenge)
  THEN RAISE EXCEPTION 'Different guardian phone accepted original OTP'; END IF;
  BEGIN
    PERFORM identity.confirm_academy_guardian_otp('35799123456',otp_challenge,
      decode(repeat('b',64),'hex'));
    RAISE EXCEPTION 'Invalid OTP HMAC created guardian claim';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF EXISTS(SELECT 1 FROM identity.academy_guardian_otp_claims
      WHERE registration_id=application)
    OR identity.has_current_guardian_phone_grant('35799123456')
  THEN RAISE EXCEPTION 'Unverified OTP created family access'; END IF;

  confirmed:=identity.confirm_academy_guardian_otp(
    '35799123456',otp_challenge,otp_digest);
  IF confirmed<>1
    OR NOT identity.has_current_guardian_phone_grant('35799123456')
  THEN RAISE EXCEPTION 'Correct OTP did not establish one scoped original guardian'; END IF;
  confirmed:=identity.confirm_academy_guardian_otp(
    '35799123456',otp_challenge,otp_digest);
  IF confirmed<>0 OR (SELECT count(*) FROM identity.academy_guardian_otp_claims
      WHERE registration_id=application)<>1
  THEN RAISE EXCEPTION 'OTP replay duplicated guardian claim'; END IF;

  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',application));
  IF result->>'app_access_enabled' IS DISTINCT FROM 'false' THEN
    RAISE EXCEPTION 'OTP without active Parent reported active app access'; END IF;

  INSERT INTO identity.mobile_identities(
    id,normalized_phone,role,display_name,is_active,platform,created_at,
    guardian_derived_parent)
  VALUES(original_parent_id,'35799123456','parent','Verified Parent',true,
    'ios',clock_timestamp(),true);
  SELECT count(*) INTO children_count
    FROM identity.current_phone_granted_children(
      original_parent_id,'35799123456','parent',
      clock_timestamp()+interval '1 hour')
    WHERE player_id=fixture_player_id
      AND organization_id='lefteria_fc_academy';
  IF children_count<>1 THEN
    RAISE EXCEPTION 'New original Parent cannot see exact authorized child'; END IF;
  IF EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
      original_parent_id,'35799123457','parent',
      clock_timestamp()+interval '1 hour'))
  THEN RAISE EXCEPTION 'Guardian could change signed phone to steal children'; END IF;

  -- Explicit, separate Training Hub sharing consent. No export or
  -- child self-sharing permission is created by this private operation.
  PERFORM identity.register_training_mobile_session(share_parent_sid,original_parent_id,
    '35799123456','parent',share_exp);
  result:=hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL);
  IF result IS DISTINCT FROM '{"status":"not_granted","revision":0,"policy_version":1}'::jsonb
  THEN RAISE EXCEPTION 'Guardian sharing must start with no consent'; END IF;
  BEGIN
    PERFORM hub.mobile_training_guardian_earned_badges(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id);
    RAISE EXCEPTION 'Guardian earned badge list bypassed consent';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  result:=hub.mobile_training_guardian_share_consent(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL);
  IF result IS DISTINCT FROM '{"status":"not_granted","revision":0,"policy_version":1}'::jsonb
  THEN RAISE EXCEPTION 'Mobile consent boundary projection differs'; END IF;
  BEGIN
    PERFORM hub.mobile_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'first_lesson','story');
    RAISE EXCEPTION 'Mobile guardian export bypassed consent';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM hub.authorize_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'first_lesson','story');
    RAISE EXCEPTION 'Guardian export without consent succeeded';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'grant',0,share_grant_request);
  IF result IS DISTINCT FROM '{"status":"granted","revision":1,"policy_version":1}'::jsonb
  THEN RAISE EXCEPTION 'Explicit verified guardian opt-in failed'; END IF;
  BEGIN
    PERFORM hub.authorize_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'first_lesson','story');
    RAISE EXCEPTION 'Guardian export bypassed default-off release';
  EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
  -- Positive path against genuine relational learning evidence. All fixture
  -- rows and the temporary release decision are inside this rolled-back test.
  INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled)
    VALUES(share_policy,current_date-30,current_date+100,current_date,admin_id,false);
  INSERT INTO hub.content(id,organization_id,kind,status,title,audience_player,age_min,age_max,
    provenance,approved_by,approved_at,published_at)
    VALUES(share_content,'lefteria_fc_academy','article','published','Synthetic sharing lesson',
      true,10,12,'human',admin_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day');
  INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review)
    VALUES(share_revision,share_content,1,'Synthetic lesson evidence','passed','passed');
  INSERT INTO hub.player_quizzes(id,organization_id,week_number,topic,position,title,status,
    reviewed_by,reviewed_at,published_at,created_by)
    VALUES(share_quiz,'lefteria_fc_academy',520,'passing','all','Synthetic sharing assessment','published',
      admin_id,clock_timestamp()-interval '2 days',clock_timestamp()-interval '1 day',admin_id);
  INSERT INTO hub.training_lesson_band_events(content_id,policy_version,age_band,locale,decision_version,
    revision_id,content_version,topic,action,reviewed_by,reason)
    VALUES(share_content,share_policy,'U12','el',1,share_revision,1,'passing','approved',admin_id,'Synthetic sharing fixture');
  INSERT INTO hub.training_unit_versions(id,policy_version,age_band,locale,position,unit_number,version,action,
    lesson_content_id,lesson_decision_version,quiz_id,quiz_fingerprint,objective,estimated_minutes,reviewed_by,review_reason)
    VALUES(share_unit,share_policy,'U12','el','all',1,1,'approved',share_content,1,share_quiz,
      repeat('a',64),'Synthetic learning objective',10,admin_id,'Synthetic sharing fixture');
  INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id)
    VALUES(share_learner,'lefteria_fc_academy','academy_player',fixture_player_id);
  INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position)
    VALUES(share_learner,share_policy,'U12','all');
  -- Expiry must work without an active age policy or scheduling approval.
  -- Use separate SQL statements so reads observe the mutation reliably.
  DECLARE v_week date:=date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
  BEGIN
    INSERT INTO hub.training_cohort_demand_signals(learner_id,week_start,policy_version,age_band,locale,focus)
      VALUES(share_learner,v_week-7,share_policy,'U12','el','passing_decisions'),
            (share_learner,v_week,share_policy,'U12','el','passing_execution');
    IF hub.expire_training_cohort_demand() IS DISTINCT FROM true
      THEN RAISE EXCEPTION 'Independent cohort retention acknowledgement failed'; END IF;
    IF EXISTS(SELECT 1 FROM hub.training_cohort_demand_signals WHERE learner_id=share_learner AND week_start<v_week)
      OR NOT EXISTS(SELECT 1 FROM hub.training_cohort_demand_signals WHERE learner_id=share_learner AND week_start=v_week)
      THEN RAISE EXCEPTION 'Independent cohort retention failed'; END IF;
    PERFORM hub.expire_training_cohort_demand();
    IF (SELECT count(*) FROM hub.training_cohort_demand_signals WHERE learner_id=share_learner)<>1
      THEN RAISE EXCEPTION 'Cohort retention repeat altered current week'; END IF;
    DELETE FROM hub.training_cohort_demand_signals WHERE learner_id=share_learner;
  END;
  INSERT INTO hub.training_delivery_release(singleton,approved_by,enabled,guardian_educational_sharing_enabled)
    VALUES(true,admin_id,true,false)
    ON CONFLICT(singleton) DO UPDATE SET approved_by=excluded.approved_by,approved_at=clock_timestamp(),
      enabled=true,guardian_educational_sharing_enabled=false,educational_sharing_enabled=false;
  result:=hub.admin_manage_training_educational_release(admin_digest,'read',NULL,NULL,NULL,NULL,NULL);
  IF result IS DISTINCT FROM '{"status":"available","revision":0,"adult_enabled":false,"guardian_enabled":false}'::jsonb
  THEN RAISE EXCEPTION 'Educational release must default off'; END IF;
  BEGIN
    PERFORM hub.admin_manage_training_educational_release(manager_digest,'update',0,false,true,gen_random_uuid(),true);
    RAISE EXCEPTION 'Manager changed educational release';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  INSERT INTO hub.training_review_release(singleton,approved_by,enabled) VALUES(true,admin_id,false)
    ON CONFLICT(singleton) DO UPDATE SET approved_by=excluded.approved_by,enabled=false;
  BEGIN
    PERFORM hub.admin_manage_training_educational_release(admin_digest,'update',0,false,true,gen_random_uuid(),true);
    RAISE EXCEPTION 'Sharing activated without safeguarding release';
  EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
  UPDATE hub.training_review_release SET enabled=true,approved_at=clock_timestamp() WHERE singleton;
  BEGIN
    PERFORM hub.admin_manage_training_educational_release(admin_digest,'update',0,false,true,gen_random_uuid(),false);
    RAISE EXCEPTION 'Unattested release decision accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  result:=hub.admin_manage_training_educational_release(admin_digest,'update',0,false,true,gen_random_uuid(),true);
  IF result IS DISTINCT FROM '{"status":"available","revision":1,"adult_enabled":false,"guardian_enabled":true}'::jsonb
  THEN RAISE EXCEPTION 'Guardian release transition failed'; END IF;
  BEGIN
    PERFORM hub.admin_manage_training_educational_release(admin_digest,'update',0,true,true,gen_random_uuid(),true);
    RAISE EXCEPTION 'Stale release revision accepted';
  EXCEPTION WHEN serialization_failure THEN NULL; END;
  result:=hub.mobile_training_guardian_earned_badges(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id);
  IF result IS DISTINCT FROM '{"status":"available","catalog_version":1,"earned":[]}'::jsonb
  THEN RAISE EXCEPTION 'Uncompleted learner received earned badge'; END IF;
  INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
    VALUES(share_assignment,share_learner,share_unit,1,clock_timestamp()-interval '1 minute');
  IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units u WHERE u.id=share_assignment
    AND u.origin_scope_id=scope AND u.origin_city_id=city AND u.origin_location_id=location
    AND u.origin_group_id=fixture_group_id AND u.origin_recorded_at IS NOT NULL)
    THEN RAISE EXCEPTION 'Training assignment origin missing'; END IF;
  BEGIN
    UPDATE hub.training_learner_units SET origin_group_id=NULL WHERE id=share_assignment;
    RAISE EXCEPTION 'Training assignment origin could be changed';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at,
      origin_scope_id,origin_city_id,origin_location_id,origin_group_id,origin_recorded_at)
      VALUES(gen_random_uuid(),share_learner,share_unit,2,clock_timestamp(),
        second_scope,second_city,second_location,second_group,clock_timestamp());
    RAISE EXCEPTION 'Caller forged training origin';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id)
      VALUES('lefteria_fc_academy',fixture_player_id,second_group);
    INSERT INTO hub.training_learner_units(id,learner_id,unit_version_id,unit_number,released_at)
      VALUES(gen_random_uuid(),share_learner,share_unit,2,clock_timestamp());
    IF EXISTS(SELECT 1 FROM hub.training_learner_units u WHERE u.learner_id=share_learner AND u.unit_number=2
      AND u.origin_recorded_at IS NOT NULL)
      THEN RAISE EXCEPTION 'Ambiguous cross-location learning origin was inferred'; END IF;
    IF NOT EXISTS(SELECT 1 FROM hub.training_learner_units u WHERE u.id=share_assignment
      AND u.origin_location_id=location AND u.origin_group_id=fixture_group_id)
      THEN RAISE EXCEPTION 'Membership change altered historical learning origin'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback synthetic ambiguous membership';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;

  INSERT INTO hub.training_unit_lesson_completions(assignment_id,unit_version_id,completed_at)
    VALUES(share_assignment,share_unit,clock_timestamp());
  result:=hub.mobile_training_guardian_earned_badges(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id);
  IF result IS DISTINCT FROM '{"status":"available","catalog_version":1,"earned":["first_lesson"]}'::jsonb
  THEN RAISE EXCEPTION 'Guardian did not receive exact earned-only projection'; END IF;
  -- Scoped staff summary never returns the learner's global badges.
  DECLARE
    coach_id uuid:=gen_random_uuid();
    coach_digest text:=repeat('d',64);
    coach_staff text:='ci_coach_'||replace(gen_random_uuid()::text,'-','');
    expected jsonb;
  BEGIN
    BEGIN
      PERFORM hub.read_admin_scoped_training_progress(manager_digest,fixture_group_id,fixture_player_id);
      RAISE EXCEPTION 'Delegated progress defaulted on';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    IF hub.admin_manage_training_staff_release(admin_digest,'read',NULL,NULL,NULL,NULL)
      IS DISTINCT FROM '{"status":"available","revision":0,"enabled":false}'::jsonb
      THEN RAISE EXCEPTION 'Staff release must default off'; END IF;
    BEGIN
      PERFORM hub.admin_manage_training_staff_release(manager_digest,'update',0,true,gen_random_uuid(),true);
      RAISE EXCEPTION 'Manager changed staff release';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      UPDATE hub.training_review_release SET enabled=false WHERE singleton;
      BEGIN
        PERFORM hub.admin_manage_training_staff_release(admin_digest,'update',0,true,gen_random_uuid(),true);
        RAISE EXCEPTION 'Staff enabled without safeguarding approval';
      EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback safeguard fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
    BEGIN
      PERFORM hub.admin_manage_training_staff_release(admin_digest,'update',0,true,gen_random_uuid(),false);
      RAISE EXCEPTION 'Unattested staff release accepted';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    IF hub.admin_manage_training_staff_release(admin_digest,'update',0,true,gen_random_uuid(),true)
      IS DISTINCT FROM '{"status":"available","revision":1,"enabled":true}'::jsonb
      THEN RAISE EXCEPTION 'Staff release transition failed'; END IF;
    BEGIN
      PERFORM hub.admin_manage_training_staff_release(admin_digest,'update',0,false,gen_random_uuid(),true);
      RAISE EXCEPTION 'Stale staff revision accepted';
    EXCEPTION WHEN serialization_failure THEN NULL; END;
    expected:=jsonb_build_object('organization_id','lefteria_fc_academy','player_id',fixture_player_id,
      'group_id',fixture_group_id,'status','available','scope','location',
      'released_units',1,'completed_lessons',1,'assessed_units',0,'practice_units',0);
    IF hub.read_admin_scoped_training_progress(manager_digest,fixture_group_id,fixture_player_id) IS DISTINCT FROM expected
      THEN RAISE EXCEPTION 'Manager progress projection invalid'; END IF;
    INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash)
      VALUES(coach_id,'ci-scoped-progress-coach','CI coach','coach',true,'fixture_only');
    INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
      VALUES(coach_id,'lefteria_fc_academy');
    INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
      VALUES(gen_random_uuid(),coach_digest,coach_id,repeat('b',64),clock_timestamp(),clock_timestamp()+interval '1 hour');
    INSERT INTO club.staff(id,name,job_role,team_type,is_active,is_archived,has_explicit_active,has_explicit_archived)
      VALUES(coach_staff,'CI scoped coach','Youth Coach','Academy',true,false,true,true);
    INSERT INTO identity.admin_staff_links(admin_account_id,staff_id) VALUES(coach_id,coach_staff);
    INSERT INTO club.staff_academy_groups(staff_id,academy_group_id,organization_id,from_plural,from_singular,from_group_coach,from_admin)
      VALUES(coach_staff,fixture_group_id,'lefteria_fc_academy',false,false,false,true);
    IF hub.read_admin_scoped_training_progress(coach_digest,fixture_group_id,fixture_player_id)
      IS DISTINCT FROM jsonb_set(expected,'{scope}','"group"'::jsonb)
      THEN RAISE EXCEPTION 'Coach progress projection invalid'; END IF;
    BEGIN
      PERFORM hub.read_admin_scoped_training_progress(coach_digest,second_group,fixture_player_id);
      RAISE EXCEPTION 'Unassigned coach group accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM hub.read_admin_scoped_training_progress(manager_digest,second_group,fixture_player_id);
      RAISE EXCEPTION 'Unassigned manager location accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      DELETE FROM club.staff_academy_groups WHERE staff_id=coach_staff AND academy_group_id=fixture_group_id;
      BEGIN
        PERFORM hub.read_admin_scoped_training_progress(coach_digest,fixture_group_id,fixture_player_id);
        RAISE EXCEPTION 'Revoked coach assignment accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback coach revocation';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
    BEGIN
      DELETE FROM club.football_location_admin_grants WHERE admin_account_id=manager_id AND location_id=location;
      BEGIN
        PERFORM hub.read_admin_scoped_training_progress(manager_digest,fixture_group_id,fixture_player_id);
        RAISE EXCEPTION 'Revoked manager grant accepted';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback manager revocation';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
    BEGIN
      DELETE FROM club.player_academy_groups WHERE organization_id='lefteria_fc_academy' AND player_id=fixture_player_id;
      UPDATE club.players SET primary_academy_group_id=second_group WHERE id=fixture_player_id;
      INSERT INTO club.player_academy_groups(organization_id,player_id,academy_group_id)
        VALUES('lefteria_fc_academy',fixture_player_id,second_group);
      INSERT INTO club.football_location_admin_grants(admin_account_id,location_id,role)
        VALUES(manager_id,second_location,'location_manager') ON CONFLICT DO NOTHING;
      BEGIN
        PERFORM hub.read_admin_scoped_training_progress(manager_digest,fixture_group_id,fixture_player_id);
        RAISE EXCEPTION 'Old membership retained access';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      result:=hub.read_admin_scoped_training_progress(manager_digest,second_group,fixture_player_id);
      IF result->>'released_units' IS DISTINCT FROM '0' OR result->>'completed_lessons' IS DISTINCT FROM '0'
        OR result->>'assessed_units' IS DISTINCT FROM '0' OR result->>'practice_units' IS DISTINCT FROM '0'
        THEN RAISE EXCEPTION 'Transfer leaked historical site evidence'; END IF;
      RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback synthetic transfer';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
    UPDATE hub.training_review_release SET enabled=false WHERE singleton;
    BEGIN
      PERFORM hub.read_admin_scoped_training_progress(manager_digest,fixture_group_id,fixture_player_id);
      RAISE EXCEPTION 'Staff read survived safeguarding withdrawal';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    IF hub.admin_manage_training_staff_release(admin_digest,'update',1,false,gen_random_uuid(),true)
      IS DISTINCT FROM '{"status":"available","revision":2,"enabled":false}'::jsonb
      THEN RAISE EXCEPTION 'Staff emergency stop failed'; END IF;
    IF (SELECT count(*) FROM hub.training_staff_release_events)<>2
      THEN RAISE EXCEPTION 'Staff release audit missing'; END IF;
    BEGIN
      UPDATE hub.training_staff_release_events SET enabled=false WHERE revision=1;
      RAISE EXCEPTION 'Staff release history mutable';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM hub.read_admin_scoped_training_progress(coach_digest,fixture_group_id,fixture_player_id);
      RAISE EXCEPTION 'Coach read survived stop';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback scoped staff fixtures';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
  -- Player 360 consumes verified digital evidence only; no learner identifier,
  -- guardian consent or sporting award is returned.
  result:=hub.read_admin_player_training_progress(admin_digest,'lefteria_fc_academy',fixture_player_id);
  IF result->>'status' IS DISTINCT FROM 'available'
    OR result->>'player_id' IS DISTINCT FROM fixture_player_id
    OR result->>'organization_id' IS DISTINCT FROM 'lefteria_fc_academy'
    OR result->>'catalog_version' IS DISTINCT FROM '1'
    OR jsonb_array_length(result->'items')<>7
    OR (SELECT count(*) FROM jsonb_object_keys(result))<>5
    OR result->'items'->0 IS DISTINCT FROM '{"code":"first_lesson","target":1,"progress":1,"earned":true}'::jsonb
    OR result->'items'->1 IS DISTINCT FROM '{"code":"first_assessment","target":1,"progress":0,"earned":false}'::jsonb
  THEN RAISE EXCEPTION 'Player 360 digital progress projection invalid'; END IF;
  BEGIN
    PERFORM hub.read_admin_player_training_progress(manager_digest,'lefteria_fc_academy',fixture_player_id);
    RAISE EXCEPTION 'Unapproved manager digital progress read';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.read_admin_player_training_progress(admin_digest,'lefteria_fc',fixture_player_id);
    RAISE EXCEPTION 'First Team digital progress scope accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    PERFORM hub.read_admin_player_training_progress(admin_digest,'lefteria_fc_academy','missing-player-fixture');
    RAISE EXCEPTION 'Missing player digital progress accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    UPDATE identity.admin_sessions SET revoked_at=clock_timestamp() WHERE token_digest=admin_digest;
    BEGIN
      PERFORM hub.read_admin_player_training_progress(admin_digest,'lefteria_fc_academy',fixture_player_id);
      RAISE EXCEPTION 'Revoked session digital progress accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback synthetic session revocation';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;
  BEGIN
    UPDATE hub.training_delivery_release SET enabled=false WHERE singleton;
    BEGIN
      PERFORM hub.read_admin_player_training_progress(admin_digest,'lefteria_fc_academy',fixture_player_id);
      RAISE EXCEPTION 'Disabled delivery digital progress accepted';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    RAISE EXCEPTION USING ERRCODE='P7777', MESSAGE='rollback synthetic release disabling';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN NULL; END;

  result:=hub.mobile_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'first_lesson','story');
  IF result IS DISTINCT FROM '{"status":"authorized","catalog_version":1,"code":"first_lesson","format":"story"}'::jsonb
  THEN RAISE EXCEPTION 'Earned guardian Story export denied'; END IF;
  result:=hub.mobile_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'first_lesson','square');
  IF result IS DISTINCT FROM '{"status":"authorized","catalog_version":1,"code":"first_lesson","format":"square"}'::jsonb
  THEN RAISE EXCEPTION 'Earned guardian square export denied'; END IF;
  UPDATE hub.training_review_release SET enabled=false WHERE singleton;
  result:=hub.admin_manage_training_educational_release(admin_digest,'update',1,false,false,gen_random_uuid(),true);
  IF result IS DISTINCT FROM '{"status":"available","revision":2,"adult_enabled":false,"guardian_enabled":false}'::jsonb
  THEN RAISE EXCEPTION 'Emergency stop failed after review withdrawal'; END IF;
  BEGIN
    PERFORM hub.mobile_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'first_lesson','story');
    RAISE EXCEPTION 'Export survived release stop';
  EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
  UPDATE hub.training_review_release SET enabled=true WHERE singleton;
  PERFORM hub.admin_manage_training_educational_release(admin_digest,'update',2,false,true,gen_random_uuid(),true);
  IF (SELECT count(*) FROM hub.training_educational_release_events WHERE actor_id=admin_id)<>3
  THEN RAISE EXCEPTION 'Educational release decisions not recorded'; END IF;

  BEGIN
    PERFORM hub.mobile_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'first_assessment','story');
    RAISE EXCEPTION 'Locked badge export authorized';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.mobile_training_guardian_earned_badges(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,unrelated_player_id);
    RAISE EXCEPTION 'Guardian list crossed child scope';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,unrelated_player_id,'read',NULL,NULL);
    RAISE EXCEPTION 'Guardian sharing accepted unrelated child';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM hub.training_guardian_share_consent(share_parent_sid,2,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL);
    RAISE EXCEPTION 'Guardian sharing accepted wrong session generation';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'withdraw',1,share_withdraw_request);
  IF result IS DISTINCT FROM '{"status":"not_granted","revision":2,"policy_version":1}'::jsonb
  THEN RAISE EXCEPTION 'Guardian sharing withdrawal failed'; END IF;
  BEGIN
    PERFORM hub.mobile_training_guardian_earned_badges(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id);
    RAISE EXCEPTION 'Guardian list survived consent withdrawal';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM hub.authorize_training_guardian_educational_share(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'first_lesson','story');
    RAISE EXCEPTION 'Guardian export succeeded after withdrawal';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'grant',0,share_grant_request);
  IF result IS DISTINCT FROM '{"status":"not_granted","revision":2,"policy_version":1}'::jsonb
  THEN RAISE EXCEPTION 'Old grant replay undid guardian withdrawal'; END IF;
  BEGIN
    PERFORM hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'grant',0,gen_random_uuid());
    RAISE EXCEPTION 'Stale guardian consent revision accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  result:=hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
    '35799123456','parent',share_exp,fixture_player_id,'grant',2,gen_random_uuid());
  IF result IS DISTINCT FROM '{"status":"granted","revision":3,"policy_version":1}'::jsonb
  THEN RAISE EXCEPTION 'New explicit consent after withdrawal failed'; END IF;

  -- A read reports actual exact-child access, never mere proof or OTP.
  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',application));
  IF result->>'app_access_enabled' IS DISTINCT FROM 'true'
    OR result->>'player_id' IS DISTINCT FROM fixture_player_id THEN
    RAISE EXCEPTION 'Verified original guardian access not reported'; END IF;
  UPDATE identity.mobile_identities SET is_active=false WHERE id=original_parent_id;
  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',application));
  IF result->>'app_access_enabled' IS DISTINCT FROM 'false' THEN
    RAISE EXCEPTION 'Disabled guardian reported active app access'; END IF;
  UPDATE identity.mobile_identities SET is_active=true WHERE id=original_parent_id;
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(manager_digest,'read',
      jsonb_build_object('registration_id',application));
    RAISE EXCEPTION 'Manager read restricted guardian activation status';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Sporting statistics require their own original-guardian permission,
  -- even when the guardian has already opted into educational sharing.
  DECLARE
    sporting_grant uuid:=gen_random_uuid();sporting_withdraw uuid:=gen_random_uuid();
    sporting_regrant uuid:=gen_random_uuid();sporting_review uuid:=gen_random_uuid();
    sporting_reply jsonb;snapshot_digest text;fixture_snapshot integer:=99552;
  BEGIN
    sporting_reply:=club.academy_sporting_guardian_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
    IF sporting_reply IS DISTINCT FROM '{"status":"not_granted","revision":0,"policy_version":1}'::jsonb
      OR club.current_academy_sporting_consent(fixture_player_id) IS NOT NULL
      OR club.read_approved_academy_official_statistics(fixture_player_id,NULL) IS NOT NULL
      THEN RAISE EXCEPTION 'sporting_publication_default_off'; END IF;
    -- Exercise the same narrow facade used by the authenticated Parent API.
    sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
    IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
      'status','not_granted','revision',0,'policy_version',1,'can_grant',false)
      THEN RAISE EXCEPTION 'sporting_controls_disabled_read'; END IF;
    sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'read',NULL,NULL,NULL);
    IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
      'organization_id','lefteria_fc_academy','policy_version',1,'revision',0,'consent_revision',NULL,
      'approved',false,'has_recorded_approval',false,'can_approve',false,'publication_eligible',false)
      THEN RAISE EXCEPTION 'sporting_staff_default_off'; END IF;
    BEGIN
      PERFORM club.webadmin_academy_sporting_publication(manager_digest,fixture_player_id,'read',NULL,NULL,NULL);
      RAISE EXCEPTION 'sporting_staff_closed_gate_manager_read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.webadmin_academy_sporting_publication(admin_digest,unrelated_player_id,'read',NULL,NULL,NULL);
      RAISE EXCEPTION 'sporting_staff_unlisted_player_read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'grant',1,0,gen_random_uuid());
      RAISE EXCEPTION 'sporting_controls_disabled_grant';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    BEGIN
      PERFORM club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,unrelated_player_id,'read',NULL,NULL,NULL);
      RAISE EXCEPTION 'sporting_controls_other_child';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.mobile_academy_sporting_consent(share_parent_sid,2,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
      RAISE EXCEPTION 'sporting_controls_stale_session';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    -- The configured reviewer must have the current Super Admin authority.
    UPDATE club.academy_sporting_control_release SET enabled=true,reviewed_by=manager_id,reviewed_at=statement_timestamp()
      WHERE id='guardian_staff';
    sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
    IF sporting_reply->>'can_grant' IS DISTINCT FROM 'false'
      THEN RAISE EXCEPTION 'sporting_controls_unqualified_reviewer'; END IF;
    UPDATE club.academy_sporting_control_release SET reviewed_by=admin_id WHERE id='guardian_staff';
    sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
    IF sporting_reply->>'can_grant' IS DISTINCT FROM 'true'
      THEN RAISE EXCEPTION 'sporting_controls_reviewed_gate'; END IF;
    BEGIN
      PERFORM club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',0,gen_random_uuid(),gen_random_uuid());
      RAISE EXCEPTION 'sporting_publication_staff_invented_guardian_permission';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.academy_sporting_guardian_consent(share_parent_sid,2,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'grant',1,0,gen_random_uuid());
      RAISE EXCEPTION 'sporting_publication_stale_session';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.academy_sporting_guardian_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,unrelated_player_id,'grant',1,0,gen_random_uuid());
      RAISE EXCEPTION 'sporting_publication_unrelated_child';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM club.academy_sporting_guardian_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'grant',2,0,gen_random_uuid());
      RAISE EXCEPTION 'sporting_publication_unknown_policy';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'grant',1,0,sporting_grant);
    IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
      'status','granted','revision',1,'policy_version',1,'can_grant',true)
      OR club.current_academy_sporting_consent(fixture_player_id) IS DISTINCT FROM sporting_grant
      OR club.academy_sporting_publication_allowed(fixture_player_id)
      THEN RAISE EXCEPTION 'sporting_publication_guardian_grant_without_staff_review'; END IF;
    BEGIN
      PERFORM club.webadmin_academy_sporting_publication(manager_digest,fixture_player_id,'approve',0,sporting_grant,gen_random_uuid());
      RAISE EXCEPTION 'sporting_publication_manager_exceeded_authority';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    UPDATE club.academy_sporting_control_release SET enabled=false,reviewed_by=NULL,reviewed_at=NULL
      WHERE id='guardian_staff';
    sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'read',NULL,NULL,NULL);
    IF sporting_reply->>'can_approve' IS DISTINCT FROM 'false' OR sporting_reply->>'consent_revision' IS DISTINCT FROM sporting_grant::text
      THEN RAISE EXCEPTION 'sporting_staff_closed_gate_permission'; END IF;
    BEGIN
      PERFORM club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',0,sporting_grant,sporting_review);
      RAISE EXCEPTION 'sporting_staff_closed_gate_approval';
    EXCEPTION WHEN object_not_in_prerequisite_state THEN NULL; END;
    UPDATE club.academy_sporting_control_release SET enabled=true,reviewed_by=admin_id,reviewed_at=statement_timestamp()
      WHERE id='guardian_staff';
    sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'read',NULL,NULL,NULL);
    IF sporting_reply->>'can_approve' IS DISTINCT FROM 'true' OR sporting_reply->>'approved' IS DISTINCT FROM 'false'
      THEN RAISE EXCEPTION 'sporting_staff_current_permission_not_reviewable'; END IF;
    sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',0,sporting_grant,sporting_review);
    IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
      'organization_id','lefteria_fc_academy','policy_version',1,'revision',1,'approved',true,
      'consent_revision',sporting_grant,'has_recorded_approval',true,'can_approve',false,'publication_eligible',false)
      OR club.academy_sporting_publication_allowed(fixture_player_id)
      OR club.read_approved_academy_official_statistics(fixture_player_id,NULL) IS NOT NULL
      THEN RAISE EXCEPTION 'sporting_publication_unlisted_player_exposed'; END IF;
    sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',0,sporting_grant,sporting_review);
    IF sporting_reply->>'revision' IS DISTINCT FROM '1'
      OR sporting_reply->>'approved' IS DISTINCT FROM 'true'
      THEN RAISE EXCEPTION 'sporting_staff_review_replay'; END IF;
    BEGIN
      PERFORM club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',0,sporting_grant,gen_random_uuid());
      RAISE EXCEPTION 'sporting_staff_stale_revision';
    EXCEPTION WHEN unique_violation THEN NULL; END;

    -- Prove the publication predicate using the real roster projection and
    -- readiness tables. Isolate this temporary snapshot from the other tests.
    BEGIN
      SELECT digest INTO snapshot_digest FROM public_content.import_state WHERE id='initial';
      IF snapshot_digest IS NULL THEN
        snapshot_digest:=md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text);
        INSERT INTO public_content.import_state(id,digest,source_repository,source_commit,environment,documents_count,sources_count,applied_at)
          VALUES('initial',snapshot_digest,'MikeCy-com/Lefteria-FC',repeat('a',40),'development',0,0,clock_timestamp());
      END IF;
      INSERT INTO public_sections.snapshots(version,digest,base_public_digest,source_repository,source_commit,
        environment,exported_at,applied_at,documents_count,sources_count,issues_count)
        VALUES(fixture_snapshot,md5(gen_random_uuid()::text)||md5(gen_random_uuid()::text),snapshot_digest,
          'MikeCy-com/Lefteria-FC',repeat('a',40),'development',clock_timestamp(),clock_timestamp(),1,0,0);
      INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
        VALUES(fixture_snapshot,'player','lefteria_fc_academy',fixture_player_id,
          jsonb_build_object('id',fixture_player_id,'organization_id','lefteria_fc_academy','team_type','Academy',
            'name','Synthetic S.','academy_group_ids',jsonb_build_array(fixture_group_id)),0);
      INSERT INTO public_sections.current(id,snapshot_version) VALUES('current',fixture_snapshot)
        ON CONFLICT(id) DO UPDATE SET snapshot_version=excluded.snapshot_version;
      INSERT INTO club.academy_group_profiles(organization_id,group_id,is_public,updated_by,season)
        VALUES('lefteria_fc_academy',fixture_group_id,true,admin_id,'2026/27')
        ON CONFLICT(organization_id,group_id) DO UPDATE SET is_public=true;

      IF club.academy_sporting_publication_allowed(fixture_player_id) IS DISTINCT FROM true
        OR club.academy_sporting_publication_allowed(unrelated_player_id)
        THEN RAISE EXCEPTION 'sporting_publication_verified_roster_scope'; END IF;
      UPDATE club.academy_group_profiles SET is_public=false WHERE group_id=fixture_group_id;
      IF club.academy_sporting_publication_allowed(fixture_player_id)
        THEN RAISE EXCEPTION 'sporting_publication_hidden_group'; END IF;
      UPDATE club.academy_group_profiles SET is_public=true WHERE group_id=fixture_group_id;
      UPDATE identity.mobile_identities SET is_active=false WHERE id=original_parent_id;
      IF club.academy_sporting_publication_allowed(fixture_player_id)
        THEN RAISE EXCEPTION 'sporting_publication_disabled_guardian'; END IF;
      UPDATE identity.mobile_identities SET is_active=true WHERE id=original_parent_id;
      IF club.academy_sporting_publication_allowed(fixture_player_id) IS DISTINCT FROM true
        THEN RAISE EXCEPTION 'sporting_publication_eligible_record_missing'; END IF;
      sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'read',NULL,NULL,NULL);
      IF sporting_reply->>'publication_eligible' IS DISTINCT FROM 'true'
        OR sporting_reply->>'approved' IS DISTINCT FROM 'true'
        THEN RAISE EXCEPTION 'sporting_staff_roster_eligibility'; END IF;
      -- Even with both individual decisions, the global read release is
      -- disabled until the operator explicitly reviews it.
      IF public_content.read_academy_sporting_profile(fixture_player_id) IS NOT NULL
        THEN RAISE EXCEPTION 'sporting_profile_release_default_off'; END IF;
      INSERT INTO club.calendar_import_state(id,digest,roster_digest,source_commit,environment,time_zone,is_complete,
        exported_at,applied_at,counts_json,manifest_bytes)
        VALUES('initial',repeat('c',64),repeat('a',64),repeat('a',40),'development','Asia/Nicosia',true,
          statement_timestamp(),clock_timestamp(),'{"quarantined_rows":0}'::jsonb,decode('7b7d','hex'))
        ON CONFLICT(id) DO NOTHING;
      INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
        VALUES(fixture_snapshot,'season','lefteria_fc_academy','sporting-current-season',
          '{"id":"sporting-current-season","organization_id":"lefteria_fc_academy","name":"2026/27","is_current":true,"is_archived":false,"competitions":[]}'::jsonb,1);
      UPDATE public_sections.snapshots SET documents_count=2 WHERE version=fixture_snapshot;
      UPDATE public_content.academy_sporting_profile_release SET enabled=true,reviewed_by=admin_id,reviewed_at=statement_timestamp()
        WHERE id='public';
      sporting_reply:=public_content.read_academy_sporting_profile(fixture_player_id);
      IF sporting_reply IS NULL OR sporting_reply->>'player_id' IS DISTINCT FROM fixture_player_id
        OR (sporting_reply @> '{"organization_id":"lefteria_fc_academy","coverage":"verified_native_official_only",
          "all_verified":{"observed_matches":0,"verified_matches":0,"statistics_incomplete":true,"appearances":null,"goals":null,"player_of_the_game":null},
          "current_season":{"id":"sporting-current-season","name":"2026/27","statistics":{"appearances":null,"minutes_played":null}}}') IS DISTINCT FROM true
        OR (SELECT count(*) FROM jsonb_object_keys(sporting_reply))<>5
        OR (SELECT count(*) FROM jsonb_object_keys(sporting_reply->'all_verified'))<>11
        OR public_content.read_academy_sporting_profile(unrelated_player_id) IS NOT NULL
        THEN RAISE EXCEPTION 'sporting_profile_verified_envelope'; END IF;

      INSERT INTO public_sections.documents(snapshot_version,kind,organization_id,id,data_json,display_order)
        VALUES(fixture_snapshot,'season','lefteria_fc_academy','sporting-conflicting-season',
          '{"id":"sporting-conflicting-season","organization_id":"lefteria_fc_academy","name":"2027/28","is_current":true,"is_archived":false,"competitions":[]}'::jsonb,2);
      UPDATE public_sections.snapshots SET documents_count=3 WHERE version=fixture_snapshot;
      sporting_reply:=public_content.read_academy_sporting_profile(fixture_player_id);
      IF sporting_reply IS NULL OR sporting_reply->'current_season' IS DISTINCT FROM 'null'::jsonb
        THEN RAISE EXCEPTION 'sporting_profile_ambiguous_current_season'; END IF;
      DELETE FROM public_sections.documents WHERE snapshot_version=fixture_snapshot AND id='sporting-conflicting-season'
        AND kind='season' AND organization_id='lefteria_fc_academy';
      UPDATE public_sections.snapshots SET documents_count=2 WHERE version=fixture_snapshot;
      UPDATE club.academy_group_profiles SET is_public=false WHERE group_id=fixture_group_id;
      IF public_content.read_academy_sporting_profile(fixture_player_id) IS NOT NULL
        THEN RAISE EXCEPTION 'sporting_profile_hidden_group_exposed'; END IF;
      UPDATE club.academy_group_profiles SET is_public=true WHERE group_id=fixture_group_id;
      UPDATE public_content.academy_sporting_profile_release SET enabled=false,reviewed_by=NULL,reviewed_at=NULL WHERE id='public';
      IF public_content.read_academy_sporting_profile(fixture_player_id) IS NOT NULL
        THEN RAISE EXCEPTION 'sporting_profile_release_withdrawal_failed'; END IF;
      UPDATE public_content.academy_sporting_profile_release SET enabled=true,reviewed_by=admin_id,reviewed_at=statement_timestamp()
        WHERE id='public';

      UPDATE club.academy_sporting_control_release SET enabled=false,reviewed_by=NULL,reviewed_at=NULL
        WHERE id='guardian_staff';
      sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
      IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
        'status','granted','revision',1,'policy_version',1,'can_grant',false)
        THEN RAISE EXCEPTION 'sporting_controls_closed_gate_existing_permission'; END IF;
      -- Intake is closed but publication is still enabled. Withdrawal must
      -- immediately invalidate the existing publication, not just hide UI.
      sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'withdraw',1,1,sporting_withdraw);
      IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
        'status','not_granted','revision',2,'policy_version',1,'can_grant',false)
        OR club.academy_sporting_publication_allowed(fixture_player_id)
        OR club.read_approved_academy_official_statistics(fixture_player_id,NULL) IS NOT NULL
        OR public_content.read_academy_sporting_profile(fixture_player_id) IS NOT NULL
        THEN RAISE EXCEPTION 'sporting_publication_withdrawal_failed'; END IF;
      sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'read',NULL,NULL,NULL);
      IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
        'organization_id','lefteria_fc_academy','policy_version',1,'revision',1,'consent_revision',NULL,
        'approved',false,'has_recorded_approval',true,'can_approve',false,'publication_eligible',false)
        THEN RAISE EXCEPTION 'sporting_staff_revoked_guardian_review'; END IF;
      UPDATE club.academy_sporting_control_release SET enabled=true,reviewed_by=admin_id,reviewed_at=statement_timestamp()
        WHERE id='guardian_staff';
      sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'grant',1,0,sporting_grant);
      IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
        'status','not_granted','revision',2,'policy_version',1,'can_grant',true)
        OR club.academy_sporting_publication_allowed(fixture_player_id)
        THEN RAISE EXCEPTION 'sporting_publication_old_consent_replay'; END IF;
      sporting_reply:=club.mobile_academy_sporting_consent(share_parent_sid,1,original_parent_id,
        '35799123456','parent',share_exp,fixture_player_id,'grant',1,2,sporting_regrant);
      IF sporting_reply IS DISTINCT FROM jsonb_build_object('player_id',fixture_player_id,
        'status','granted','revision',3,'policy_version',1,'can_grant',true)
        OR club.academy_sporting_publication_allowed(fixture_player_id)
        THEN RAISE EXCEPTION 'sporting_publication_regrant_reused_old_review'; END IF;
      sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',0,sporting_grant,sporting_review);
      IF sporting_reply->>'approved' IS DISTINCT FROM 'false'
        OR club.academy_sporting_publication_allowed(fixture_player_id)
        THEN RAISE EXCEPTION 'sporting_publication_old_review_replay'; END IF;
      BEGIN
        PERFORM club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',1,sporting_grant,gen_random_uuid());
        RAISE EXCEPTION 'sporting_staff_old_guardian_revision';
      EXCEPTION WHEN insufficient_privilege THEN NULL; END;
      sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'approve',1,sporting_regrant,gen_random_uuid());
      IF sporting_reply->>'approved' IS DISTINCT FROM 'true'
        OR club.academy_sporting_publication_allowed(fixture_player_id) IS DISTINCT FROM true
        THEN RAISE EXCEPTION 'sporting_publication_new_review_required'; END IF;
      UPDATE club.academy_sporting_control_release SET enabled=false,reviewed_by=NULL,reviewed_at=NULL
        WHERE id='guardian_staff';
      sporting_reply:=club.webadmin_academy_sporting_publication(admin_digest,fixture_player_id,'withdraw',2,NULL,gen_random_uuid());
      IF sporting_reply->>'approved' IS DISTINCT FROM 'false'
        OR sporting_reply->>'has_recorded_approval' IS DISTINCT FROM 'false'
        OR sporting_reply->>'can_approve' IS DISTINCT FROM 'false'
        OR sporting_reply->>'revision' IS DISTINCT FROM '3'
        OR club.academy_sporting_publication_allowed(fixture_player_id)
        OR public_content.read_academy_sporting_profile(fixture_player_id) IS NOT NULL
        THEN RAISE EXCEPTION 'sporting_publication_staff_withdrawal'; END IF;
      -- Revoke the temporary setup, including all test-only revisions in it,
      -- without altering the durable fixture used by the remaining assertions.
      RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback sporting public snapshot fixture';
    EXCEPTION WHEN SQLSTATE 'P7777' THEN
      IF SQLERRM<>'rollback sporting public snapshot fixture' THEN RAISE; END IF;
    END;
    IF club.current_academy_sporting_consent(fixture_player_id) IS DISTINCT FROM sporting_grant
      THEN RAISE EXCEPTION 'sporting_publication_fixture_rollback'; END IF;
    UPDATE club.academy_sporting_control_release SET enabled=false,reviewed_by=NULL,reviewed_at=NULL
      WHERE id='guardian_staff';
  END;

  -- A parent's invoice is visible only if BOTH the payer identity and the
  -- currently verified exact child match. A payer reference alone must not
  -- expose a second active Academy player's private charge.
  -- Authorized zero-fee child is distinct from an unauthorized selection.
  result:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour',fixture_player_id,100,NULL,NULL);
  IF (result->'summary'->>'fee_count')::integer IS DISTINCT FROM 0
    OR (result->'summary'->>'due_cents')::bigint IS DISTINCT FROM 0::bigint
    OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(result->'children') c
      WHERE c->>'player_id'=fixture_player_id)
  THEN RAISE EXCEPTION 'Verified zero-fee ledger selection failed'; END IF;
  INSERT INTO club.players(
    id,organization_id,name,number,position,team_type,
    is_active,is_archived,is_transferred,has_explicit_picker_fields)
  VALUES(unrelated_player_id,'lefteria_fc_academy','Other private child',
    27,'Defender','Academy',true,false,false,true);
  INSERT INTO finance.training_fee_issues(
    id,organization_id,player_id,payer_identity_id,fee_month,
    amount_cents,payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
  VALUES
    (fee_for_child,'lefteria_fc_academy',fixture_player_id,original_parent_id,
      DATE '2026-11-01',4500,'+35799123456',
      'original-fixture@example.invalid','First','Guardian',admin_id),
    (fee_for_other_child,'lefteria_fc_academy',unrelated_player_id,original_parent_id,
      DATE '2026-11-01',6500,'+35799123456',
      'other-fixture@example.invalid','First','Guardian',admin_id);
  INSERT INTO identity.mobile_identities(
    id,normalized_phone,role,display_name,is_active,platform,created_at)
  VALUES(unrelated_parent_id,'35799123457','parent','Other Parent',true,
    'ios',clock_timestamp());

  -- Owner-only uncapped ledger foundation; retain the legacy reader.
  -- Reuse the actual verified OTP child and roll back all added history.
  DECLARE
    v_day date:=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
    v_old_month date:=(date_trunc('month',v_day)-interval '240 months')::date;
    v_new_month date:=(date_trunc('month',v_day)+interval '24 months')::date;
    v_old_id uuid:=gen_random_uuid();
    v_paid_id uuid:=gen_random_uuid();
    v_wrong_purpose_ready uuid:=gen_random_uuid();
    v_wrong_purpose_paid uuid:=gen_random_uuid();
    v_page jsonb;
    v_next jsonb;
    v_original_due bigint;
    v_n integer;
    v_status text;
    v_request uuid;
    v_index integer:=0;
  BEGIN
    IF EXISTS(
      SELECT 1 FROM pg_proc p
      CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
      WHERE p.oid='finance.read_parent_training_fee_page(uuid,text,text,timestamptz,text,integer,date,uuid)'::regprocedure
        AND a.grantee<>p.proowner AND a.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'parent ledger foundation must be owner-only'; END IF;
    SELECT CASE WHEN invoice_due_date<=v_day THEN amount_cents ELSE 0 END
      INTO STRICT v_original_due FROM finance.training_fee_issues WHERE id=fee_for_child;
    INSERT INTO finance.training_fee_issues(
      id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
      payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
    VALUES
      (v_old_id,'lefteria_fc_academy',fixture_player_id,original_parent_id,v_old_month,
        6500,'+35799123456','ledger-fixture@example.invalid','Fixture','Parent',admin_id),
      (v_paid_id,'lefteria_fc_academy',fixture_player_id,original_parent_id,
        (v_old_month+interval '1 month')::date,
        3100,'+35799123456','ledger-fixture@example.invalid','Fixture','Parent',admin_id),
      (gen_random_uuid(),'lefteria_fc_academy',fixture_player_id,unrelated_parent_id,
        (v_old_month+interval '2 months')::date,
        5555,'+35799123457','other-fixture@example.invalid','Other','Parent',admin_id);
    PERFORM finance.record_admin_training_fee_cash(admin_digest,'lefteria_fc_academy',
      v_paid_id,gen_random_uuid(),'synthetic ledger fixture');
    INSERT INTO finance.training_fee_issues(
      id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
      payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
    SELECT gen_random_uuid(),'lefteria_fc_academy',fixture_player_id,original_parent_id,
      (v_new_month+n*interval '1 month')::date,100,
      '+35799123456','ledger-fixture@example.invalid','Fixture','Parent',admin_id
    FROM generate_series(0,95) n;

    -- 96 future charges + original + old due + paid = 99.
    FOR v_n IN 99..101 LOOP
      IF v_n>99 THEN
        INSERT INTO finance.training_fee_issues(
          id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
          payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
        VALUES(gen_random_uuid(),'lefteria_fc_academy',fixture_player_id,original_parent_id,
          (v_new_month+(v_n-4)*interval '1 month')::date,100,
          '+35799123456','ledger-fixture@example.invalid','Fixture','Parent',admin_id);
      END IF;
      v_page:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
        'parent',clock_timestamp()+interval '1 hour',fixture_player_id,100,NULL,NULL);
      IF (v_page->'summary'->>'fee_count')::integer IS DISTINCT FROM v_n
        OR (v_page->'summary'->>'due_cents')::bigint IS DISTINCT FROM (6500+v_original_due)
        OR (v_page->'summary'->>'paid_cents')::bigint IS DISTINCT FROM 3100::bigint
        OR jsonb_array_length(v_page->'fees') IS DISTINCT FROM least(v_n,100)
        OR (v_page->>'has_more')::boolean IS DISTINCT FROM (v_n>100)
        OR (v_page->>'as_of_date')::date IS DISTINCT FROM v_day
        OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_page->'children') c
          WHERE c->>'player_id'=fixture_player_id)
        OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_page->'fees') f
          WHERE f->>'player_id' IS DISTINCT FROM fixture_player_id)
      THEN RAISE EXCEPTION 'uncapped parent ledger summary or page boundary %',v_n; END IF;
    END LOOP;
    IF EXISTS(SELECT 1 FROM jsonb_array_elements(v_page->'fees') f
      WHERE f->>'id'=v_old_id::text)
    THEN RAISE EXCEPTION 'oldest due should be on second page'; END IF;
    v_next:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',fixture_player_id,100,
      (v_page->'next_cursor'->>'fee_month')::date,
      (v_page->'next_cursor'->>'id')::uuid);
    IF v_next->'summary' IS DISTINCT FROM v_page->'summary'
      OR jsonb_array_length(v_next->'fees') IS DISTINCT FROM 1
      OR v_next->'fees'->0->>'id' IS DISTINCT FROM v_old_id::text
      OR v_next->'fees'->0->>'bucket' IS DISTINCT FROM 'due'
      OR v_next->>'has_more' IS DISTINCT FROM 'false'
      OR v_next->'next_cursor' IS DISTINCT FROM 'null'::jsonb
    THEN RAISE EXCEPTION 'ledger exclusive cursor or independent total failed'; END IF;
    IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_page->'fees') f
      WHERE f->>'id'=v_paid_id::text AND f->>'bucket'='paid'
        AND f->>'payment_method'='cash' AND f->>'paid_at' IS NOT NULL)
    THEN RAISE EXCEPTION 'canonical cash history evidence missing'; END IF;
    v_next:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',NULL,1,NULL,NULL);
    IF v_next->'summary' IS DISTINCT FROM v_page->'summary'
      OR jsonb_array_length(v_next->'fees') IS DISTINCT FROM 1
      OR v_next->>'has_more' IS DISTINCT FROM 'true'
    THEN RAISE EXCEPTION 'all-children ledger summary not page independent'; END IF;
    v_next:=finance.read_parent_training_fee_page(unrelated_parent_id,'35799123457',
      'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
    IF (v_next->'summary'->>'fee_count')::integer IS DISTINCT FROM 0
      OR jsonb_array_length(v_next->'children') IS DISTINCT FROM 0
    THEN RAISE EXCEPTION 'ledger grant required independently of payer'; END IF;
    BEGIN
      PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123456',
        'parent',clock_timestamp()+interval '1 hour',unrelated_player_id,100,NULL,NULL);
      RAISE EXCEPTION 'unauthorized exact ledger child selection';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123457',
        'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
      RAISE EXCEPTION 'wrong phone ledger read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123456',
        'player',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
      RAISE EXCEPTION 'wrong role ledger read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123456',
        'parent',NULL,NULL,100,NULL,NULL);
      RAISE EXCEPTION 'null expiry ledger read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123456',
        'parent',clock_timestamp()-interval '1 hour',NULL,100,NULL,NULL);
      RAISE EXCEPTION 'expired ledger read';
    EXCEPTION WHEN insufficient_privilege THEN NULL; END;
    BEGIN
      PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123456',
        'parent',clock_timestamp()+interval '1 hour',NULL,100,v_old_month,NULL);
      RAISE EXCEPTION 'half cursor ledger read';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    BEGIN
      PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123456',
        'parent',clock_timestamp()+interval '1 hour',NULL,101,NULL,NULL);
      RAISE EXCEPTION 'oversized ledger page';
    EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
    -- Synthetic owner setup only. No provider requests or callback dispatch;
    -- a paid provider state without a canonical paid fee is a review conflict.
    FOREACH v_status IN ARRAY ARRAY['initiating','awaiting_settlement','review_required',
      'paid','ready','failed'] LOOP
      v_index:=v_index+1;
      v_request:=gen_random_uuid();
      INSERT INTO finance.payment_requests(
        id,organization_id,actor_id,client_request_id,order_id,purpose,amount_cents,
        payer_email,payer_first_name,payer_last_name,callback_digest,status)
      VALUES(v_request,'lefteria_fc_academy',original_parent_id,gen_random_uuid(),
        replace(v_request::text,'-',''),
        'Academy training '||to_char((v_old_month+(v_index+10)*interval '1 month')::date,'YYYY-MM'),200,
        'ledger-fixture@example.invalid','Fixture','Parent',
        replace(gen_random_uuid()::text,'-','')||replace(gen_random_uuid()::text,'-',''),v_status);
      INSERT INTO finance.training_fee_issues(
        id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
        payer_phone,payer_email,payer_first_name,payer_last_name,issued_by,payment_request_id)
      VALUES(gen_random_uuid(),'lefteria_fc_academy',fixture_player_id,original_parent_id,
        (v_old_month+(v_index+10)*interval '1 month')::date,200,
        '+35799123456','ledger-fixture@example.invalid','Fixture','Parent',admin_id,v_request);
    END LOOP;
    v_next:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',fixture_player_id,100,NULL,NULL);
    IF (v_next->'summary'->>'fee_count')::bigint IS DISTINCT FROM 107::bigint
      OR (v_next->'summary'->>'due_cents')::bigint IS DISTINCT FROM (6900+v_original_due)
      OR (v_next->'summary'->>'pending_cents')::bigint IS DISTINCT FROM 400::bigint
      OR (v_next->'summary'->>'review_cents')::bigint IS DISTINCT FROM 400::bigint
      OR (v_next->'summary'->>'paid_cents')::bigint IS DISTINCT FROM 3100::bigint
    THEN RAISE EXCEPTION 'ledger payment state separation failed'; END IF;
    -- A mismatched purpose is not exact payment evidence even if all
    -- remaining request fields match. A canonical paid fee stays paid, but
    -- must not claim card as its verified method from a conflicting request.
    FOREACH v_status IN ARRAY ARRAY['ready','paid'] LOOP
      v_index:=v_index+1;
      v_request:=gen_random_uuid();
      INSERT INTO finance.payment_requests(
        id,organization_id,actor_id,client_request_id,order_id,purpose,amount_cents,
        payer_email,payer_first_name,payer_last_name,callback_digest,status,captured_transaction_id)
      VALUES(v_request,'lefteria_fc_academy',original_parent_id,gen_random_uuid(),
        replace(v_request::text,'-',''),'Synthetic wrong month purpose',200,
        'ledger-fixture@example.invalid','Fixture','Parent',
        replace(gen_random_uuid()::text,'-','')||replace(gen_random_uuid()::text,'-',''),
        v_status,CASE WHEN v_status='paid' THEN replace(gen_random_uuid()::text,'-','') ELSE NULL END);
      INSERT INTO finance.training_fee_issues(
        id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
        payer_phone,payer_email,payer_first_name,payer_last_name,issued_by,payment_request_id,status,paid_at)
      VALUES(CASE WHEN v_status='paid' THEN v_wrong_purpose_paid ELSE v_wrong_purpose_ready END,
        'lefteria_fc_academy',fixture_player_id,original_parent_id,
        (v_old_month+(v_index+10)*interval '1 month')::date,200,
        '+35799123456','ledger-fixture@example.invalid','Fixture','Parent',admin_id,v_request,
        CASE WHEN v_status='paid' THEN 'paid' ELSE 'issued' END,
        CASE WHEN v_status='paid' THEN clock_timestamp() ELSE NULL END);
    END LOOP;
    v_next:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',fixture_player_id,100,
      v_new_month,'00000000-0000-0000-0000-000000000000'::uuid);
    IF (v_next->'summary'->>'fee_count')::bigint IS DISTINCT FROM 109::bigint
      OR (v_next->'summary'->>'due_cents')::bigint IS DISTINCT FROM (6900+v_original_due)
      OR (v_next->'summary'->>'review_cents')::bigint IS DISTINCT FROM 600::bigint
      OR (v_next->'summary'->>'paid_cents')::bigint IS DISTINCT FROM 3300::bigint
      OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_next->'fees') f
        WHERE f->>'id'=v_wrong_purpose_ready::text AND f->>'bucket'='review')
      OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_next->'fees') f
        WHERE f->>'id'=v_wrong_purpose_paid::text AND f->>'bucket'='paid'
          AND f->'payment_method'='null'::jsonb)
    THEN RAISE EXCEPTION 'ledger canonical payment purpose evidence failed'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback parent ledger fixture';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN
    IF SQLERRM<>'rollback parent ledger fixture' THEN RAISE; END IF;
  END;

  -- A real second approved registration receives human proof and its own
  -- post-review OTP. 100 newer settled sibling B rows hide older A row
  -- 101 in the legacy capped wallet, but never in the ledger summary.
  DECLARE
    v_sibling_registration uuid:=sibling_ids[1];
    v_sibling text;
    v_otp uuid:=gen_random_uuid();
    v_otp_digest bytea:=decode(repeat('5',64),'hex');
    v_otp_issued timestamptz;
    v_proof jsonb;
    v_day date:=(statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
    v_old_month date:=(date_trunc('month',v_day)-interval '240 months')::date;
    v_old_id uuid:=gen_random_uuid();
    v_other_payer_id uuid:=gen_random_uuid();
    v_fee uuid;
    v_request uuid;
    v_month date;
    v_b_ids uuid[]:=ARRAY[]::uuid[];
    v_expected_ids uuid[];
    v_all jsonb;
    v_page jsonb;
    v_next jsonb;
    v_n integer;
    v_confirmed integer;
  BEGIN
    SELECT player_id INTO STRICT v_sibling FROM academy_intake.registration_placements
      WHERE registration_id=v_sibling_registration;
    IF v_sibling IS DISTINCT FROM second_player OR v_sibling=fixture_player_id
      OR EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
        original_parent_id,'35799123456','parent',clock_timestamp()+interval '1 hour')
        WHERE player_id=v_sibling)
    THEN RAISE EXCEPTION 'sibling ledger requires independent unclaimed registration'; END IF;
    v_proof:=identity.admin_academy_guardian_proof(admin_digest,'verify',
      jsonb_build_object('registration_id',v_sibling_registration,'phone','35799123456',
        'proof_method','in_person_document','case_reference','CASE-LEDGER-SIBLING',
        'request_id',gen_random_uuid(),'attested',true));
    IF v_proof->>'status' IS DISTINCT FROM 'verified_proof'
      OR v_proof->>'player_id' IS DISTINCT FROM v_sibling
      OR EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
        original_parent_id,'35799123456','parent',clock_timestamp()+interval '1 hour')
        WHERE player_id=v_sibling)
    THEN RAISE EXCEPTION 'sibling ledger proof granted access before fresh OTP'; END IF;
    -- One disposable challenge per phone; the prior verified claim is preserved.
    DELETE FROM identity.otp_challenges WHERE normalized_phone='35799123456';
    v_otp_issued:=clock_timestamp();
    INSERT INTO identity.otp_challenges(
      id,normalized_phone,code_digest,created_at,expires_at,verification_calls,is_consumed)
    VALUES(v_otp,'35799123456',v_otp_digest,v_otp_issued,
      v_otp_issued+interval '5 minutes',0,false);
    IF NOT identity.has_pending_academy_guardian_proof('35799123456',v_otp)
      THEN RAISE EXCEPTION 'sibling ledger requires fresh pending OTP'; END IF;
    v_confirmed:=identity.confirm_academy_guardian_otp('35799123456',v_otp,v_otp_digest);
    IF v_confirmed<>1
      OR NOT EXISTS(SELECT 1 FROM identity.current_academy_guardian_claims('35799123456') c
        WHERE c.registration_id=v_sibling_registration AND c.player_id=v_sibling)
    THEN RAISE EXCEPTION 'sibling ledger fresh OTP did not create exact claim'; END IF;
    IF (SELECT count(*) FROM identity.current_phone_granted_children(
          original_parent_id,'35799123456','parent',clock_timestamp()+interval '1 hour'))<>2
      OR (SELECT count(*) FROM identity.current_phone_granted_children(
          original_parent_id,'35799123456','parent',clock_timestamp()+interval '1 hour')
        WHERE organization_id='lefteria_fc_academy' AND player_id IN (fixture_player_id,v_sibling))<>2
    THEN RAISE EXCEPTION 'sibling ledger family scope must be precisely A and B'; END IF;

    -- Replace only the previous disposable unpaid A fee inside this
    -- rollback subtransaction. No production fee or evidence is changed.
    DELETE FROM finance.training_fee_issues WHERE id=fee_for_child
      AND payer_identity_id=original_parent_id AND player_id=fixture_player_id
      AND status='issued' AND payment_request_id IS NULL;
    IF NOT FOUND THEN RAISE EXCEPTION 'sibling ledger original A fixture missing'; END IF;
    INSERT INTO finance.training_fee_issues(
      id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
      payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
    VALUES(v_old_id,'lefteria_fc_academy',fixture_player_id,original_parent_id,v_old_month,
      6500,'+35799123456','siblings-ledger@example.invalid','Fixture','Parent',admin_id);
    FOR v_n IN 1..100 LOOP
      v_fee:=gen_random_uuid();
      v_b_ids:=array_append(v_b_ids,v_fee);
      v_month:=(v_old_month+v_n*interval '1 month')::date;
      IF v_n=100 THEN
        -- Exact synthetic settled provider evidence; never contact provider.
        v_request:=gen_random_uuid();
        INSERT INTO finance.payment_requests(
          id,organization_id,actor_id,client_request_id,order_id,purpose,amount_cents,
          payer_email,payer_first_name,payer_last_name,callback_digest,status,captured_transaction_id)
        VALUES(v_request,'lefteria_fc_academy',admin_id,gen_random_uuid(),
          replace(v_request::text,'-',''),'Academy training '||to_char(v_month,'YYYY-MM'),6500,
          'siblings-ledger@example.invalid','Fixture','Parent',
          replace(gen_random_uuid()::text,'-','')||replace(gen_random_uuid()::text,'-',''),
          'paid',replace(gen_random_uuid()::text,'-',''));
        INSERT INTO finance.training_fee_issues(
          id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
          payer_phone,payer_email,payer_first_name,payer_last_name,issued_by,
          payment_request_id,status,paid_at)
        VALUES(v_fee,'lefteria_fc_academy',v_sibling,original_parent_id,v_month,6500,
          '+35799123456','siblings-ledger@example.invalid','Fixture','Parent',admin_id,
          v_request,'paid',clock_timestamp());
      ELSE
        INSERT INTO finance.training_fee_issues(
          id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
          payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
        VALUES(v_fee,'lefteria_fc_academy',v_sibling,original_parent_id,v_month,6500,
          '+35799123456','siblings-ledger@example.invalid','Fixture','Parent',admin_id);
        PERFORM finance.record_admin_training_fee_cash(admin_digest,'lefteria_fc_academy',
          v_fee,gen_random_uuid(),'synthetic sibling ledger fixture');
      END IF;
    END LOOP;
    INSERT INTO finance.training_fee_issues(
      id,organization_id,player_id,payer_identity_id,fee_month,amount_cents,
      payer_phone,payer_email,payer_first_name,payer_last_name,issued_by)
    VALUES(v_other_payer_id,'lefteria_fc_academy',v_sibling,unrelated_parent_id,
      (v_old_month+interval '101 months')::date,5555,
      '+35799123457','other-fixture@example.invalid','Other','Parent',admin_id);
    SELECT array_agg(v_b_ids[i] ORDER BY i DESC) INTO v_expected_ids FROM generate_series(1,100) i;

    -- Reproduce the actual pre-cap failure with the unchanged legacy reader.
    v_page:=finance.read_parent_training_fees(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour');
    IF ARRAY(SELECT (f->>'id')::uuid FROM jsonb_array_elements(v_page->'fees') WITH ORDINALITY e(f,ord)
        ORDER BY ord) IS DISTINCT FROM v_expected_ids
    THEN RAISE EXCEPTION 'sibling ledger legacy capped source did not reproduce row101'; END IF;
    v_all:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
    -- Exercise the new owner-only wrapper with the genuine two-OTP sibling
    -- fixture. No runtime EXECUTE, no endpoint and no live gate changes.
    IF NOT EXISTS(SELECT 1 FROM finance.parent_training_fee_ledger_release
        WHERE singleton AND NOT enabled)
      OR EXISTS(SELECT 1 FROM pg_proc p
        CROSS JOIN LATERAL aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) e
        WHERE p.oid='finance.mobile_parent_training_fee_page(uuid,text,text,timestamptz,text,integer,date,uuid)'::regprocedure
          AND e.grantee<>p.proowner AND e.privilege_type='EXECUTE')
    THEN RAISE EXCEPTION 'parent ledger boundary must be owner-only and default closed'; END IF;
    BEGIN
      PERFORM finance.mobile_parent_training_fee_page(original_parent_id,'35799123456',
        'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
      RAISE EXCEPTION 'disabled parent ledger wrapper accepted read';
    EXCEPTION WHEN SQLSTATE '55000' THEN
      IF SQLERRM<>'parent_fee_page_disabled' THEN RAISE; END IF;
    END;
    UPDATE finance.parent_training_fee_ledger_release SET enabled=true WHERE singleton;
    v_page:=finance.mobile_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
    IF v_page IS DISTINCT FROM v_all THEN
      RAISE EXCEPTION 'enabled owner wrapper changed exact sibling ledger projection';
    END IF;
    BEGIN
      PERFORM finance.mobile_parent_training_fee_page(original_parent_id,'35799123457',
        'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
      RAISE EXCEPTION 'parent ledger wrapper accepted mismatched phone';
    EXCEPTION WHEN insufficient_privilege THEN
      IF SQLERRM<>'parent_fee_access_denied' THEN RAISE; END IF;
    END;
    UPDATE finance.parent_training_fee_ledger_release SET enabled=false WHERE singleton;
    RAISE NOTICE 'owner_parent_ledger_wrapper_gate_and_exact_siblings_pass';
    IF v_all->'summary' IS DISTINCT FROM jsonb_build_object(
        'fee_count',101,'due_cents',6500,'upcoming_cents',0,'pending_cents',0,
        'review_cents',0,'paid_cents',650000,'open_cents',6500)
      OR jsonb_array_length(v_all->'children') IS DISTINCT FROM 2
      OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_all->'children') c WHERE c->>'player_id'=fixture_player_id)
      OR NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_all->'children') c WHERE c->>'player_id'=v_sibling)
      OR ARRAY(SELECT (f->>'id')::uuid FROM jsonb_array_elements(v_all->'fees') WITH ORDINALITY e(f,ord)
          ORDER BY ord) IS DISTINCT FROM v_expected_ids
      OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_all->'fees') f WHERE
          f->>'player_id' IS DISTINCT FROM v_sibling OR f->>'bucket' IS DISTINCT FROM 'paid'
          OR f->>'paid_at' IS NULL OR f->>'payment_method' IS DISTINCT FROM
             (CASE WHEN f->>'id'=v_b_ids[100]::text THEN 'card' ELSE 'cash' END))
      OR v_all->>'has_more' IS DISTINCT FROM 'true'
      OR v_all#>>'{next_cursor,id}' IS DISTINCT FROM v_b_ids[1]::text
      OR (v_all->>'as_of_date')::date IS DISTINCT FROM v_day
    THEN RAISE EXCEPTION 'sibling ledger uncapped all-summary, exact page or paid evidence failed'; END IF;
    v_next:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',NULL,100,
      (v_all#>>'{next_cursor,fee_month}')::date,(v_all#>>'{next_cursor,id}')::uuid);
    IF v_next->'summary' IS DISTINCT FROM v_all->'summary'
      OR jsonb_array_length(v_next->'fees') IS DISTINCT FROM 1
      OR v_next#>>'{fees,0,id}' IS DISTINCT FROM v_old_id::text
      OR v_next#>>'{fees,0,player_id}' IS DISTINCT FROM fixture_player_id
      OR v_next#>>'{fees,0,bucket}' IS DISTINCT FROM 'due'
      OR v_next->>'has_more' IS DISTINCT FROM 'false'
      OR v_next->'next_cursor' IS DISTINCT FROM 'null'::jsonb
    THEN RAISE EXCEPTION 'sibling ledger oldest A not exact second page'; END IF;
    v_page:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',fixture_player_id,1,NULL,NULL);
    IF v_page->>'selected_player_id' IS DISTINCT FROM fixture_player_id
      OR v_page->'summary' IS DISTINCT FROM jsonb_build_object(
        'fee_count',1,'due_cents',6500,'upcoming_cents',0,'pending_cents',0,
        'review_cents',0,'paid_cents',0,'open_cents',6500)
      OR jsonb_array_length(v_page->'fees') IS DISTINCT FROM 1
      OR v_page#>>'{fees,0,id}' IS DISTINCT FROM v_old_id::text
      OR v_page->>'has_more' IS DISTINCT FROM 'false'
    THEN RAISE EXCEPTION 'sibling ledger selected A lost older due'; END IF;
    v_page:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',v_sibling,1,NULL,NULL);
    IF v_page->>'selected_player_id' IS DISTINCT FROM v_sibling
      OR v_page->'summary' IS DISTINCT FROM jsonb_build_object(
        'fee_count',100,'due_cents',0,'upcoming_cents',0,'pending_cents',0,
        'review_cents',0,'paid_cents',650000,'open_cents',0)
      OR jsonb_array_length(v_page->'fees') IS DISTINCT FROM 1
      OR v_page#>>'{fees,0,id}' IS DISTINCT FROM v_b_ids[100]::text
      OR v_page->>'has_more' IS DISTINCT FROM 'true'
    THEN RAISE EXCEPTION 'sibling ledger selected B or cross-payer isolation failed'; END IF;
    v_page:=finance.read_parent_training_fee_page(unrelated_parent_id,'35799123457',
      'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
    IF (v_page->'summary'->>'fee_count')::integer IS DISTINCT FROM 0
      OR jsonb_array_length(v_page->'children') IS DISTINCT FROM 0
      OR jsonb_array_length(v_page->'fees') IS DISTINCT FROM 0
    THEN RAISE EXCEPTION 'sibling ledger payer without guardian grant retained access'; END IF;
    RAISE EXCEPTION USING ERRCODE='P7777',MESSAGE='rollback two verified sibling ledger fixture';
  EXCEPTION WHEN SQLSTATE 'P7777' THEN
    IF SQLERRM<>'rollback two verified sibling ledger fixture' THEN RAISE; END IF;
  END;
  IF NOT EXISTS(SELECT 1 FROM finance.training_fee_issues WHERE id=fee_for_child)
    OR EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
      original_parent_id,'35799123456','parent',clock_timestamp()+interval '1 hour')
      WHERE player_id=second_player)
  THEN RAISE EXCEPTION 'sibling ledger rollback failed to restore original fixture'; END IF;
  RAISE NOTICE 'two_verified_sibling_ledger_row101_checks_pass';


  result:=finance.read_parent_training_fees(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour');
  IF jsonb_array_length(result->'fees')<>1
    OR result->'fees'->0->>'id'<>fee_for_child::text
    OR result->'fees'->0->>'player_id'<>fixture_player_id
  THEN RAISE EXCEPTION 'Scoped parent wallet includes an unrelated player fee'; END IF;
  result:=finance.read_parent_invoice_pdf(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour',ARRAY[fee_for_child]);
  IF jsonb_array_length(result->'items')<>1
    OR result->'items'->0->>'player_id'<>fixture_player_id
    OR result->'items'->0->>'payer_identity_id'<>original_parent_id::text
  THEN RAISE EXCEPTION 'Verified original guardian invoice PDF scope failed'; END IF;

  -- All-or-nothing PDF retrieval: one unauthorized item rejects the entire
  -- mixed batch even if a permitted child's invoice was also requested.
  BEGIN
    PERFORM finance.read_parent_invoice_pdf(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',
      ARRAY[fee_for_child,fee_for_other_child]);
    RAISE EXCEPTION 'Mixed child PDF batch exposed unrelated payer data';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM finance.read_parent_invoice_pdf(original_parent_id,'35799123457',
      'parent',clock_timestamp()+interval '1 hour',ARRAY[fee_for_child]);
    RAISE EXCEPTION 'Wrong signed parent phone exposed invoice';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=finance.read_parent_training_fees(unrelated_parent_id,'35799123457',
    'parent',clock_timestamp()+interval '1 hour');
  IF jsonb_array_length(result->'fees')<>0
  THEN RAISE EXCEPTION 'Other parent received original guardian wallet'; END IF;
  BEGIN
    PERFORM finance.read_parent_invoice_pdf(unrelated_parent_id,'35799123457',
      'parent',clock_timestamp()+interval '1 hour',ARRAY[fee_for_child]);
    RAISE EXCEPTION 'Other parent received original guardian invoice';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Production-critical Academy billing: a new enrolled child has no
  -- legacy imported guardian link. The Super Admin can deliberately issue
  -- ONE selected month only after original proof+post-review phone OTP.
  -- A delegated adult is not automatically made the financial payer.
  result:=finance.issue_admin_training_fee(admin_digest,
    'lefteria_fc_academy',verified_fee_issue,fixture_player_id,
    DATE '2027-03-01',5000,'parent-fixture@example.invalid',
    'Fixture','Parent');
  IF result->>'created'<>'true'
    OR result->>'player_id'<>fixture_player_id
    OR (SELECT payer_identity_id FROM finance.training_fee_issues
        WHERE id=verified_fee_issue)<>original_parent_id
    OR (SELECT payer_phone FROM finance.training_fee_issues
        WHERE id=verified_fee_issue)<>'+35799123456'
    OR (SELECT count(*) FROM finance.training_fee_issues
        WHERE player_id=fixture_player_id)<>2 THEN
    RAISE EXCEPTION 'New Academy original guardian could not receive an exact month fee';
  END IF;
  result:=finance.issue_admin_training_fee(admin_digest,
    'lefteria_fc_academy',verified_fee_issue,fixture_player_id,
    DATE '2027-03-01',5000,'parent-fixture@example.invalid',
    'Fixture','Parent');
  IF result->>'created'<>'false' THEN
    RAISE EXCEPTION 'Original guardian training fee replay created a duplicate';
  END IF;
  result:=finance.read_parent_training_fees(original_parent_id,
    '35799123456','parent',clock_timestamp()+interval '1 hour');
  IF jsonb_array_length(result->'fees')<>2
    OR NOT EXISTS(
      SELECT 1 FROM jsonb_array_elements(result->'fees') fee(value)
      WHERE fee.value->>'id'=verified_fee_issue::text
        AND fee.value->>'fee_month'='2027-03-01') THEN
    RAISE EXCEPTION 'Issued new Academy fee not visible to its exact verified payer';
  END IF;
  result:=finance.read_parent_invoice_pdf(original_parent_id,
    '35799123456','parent',clock_timestamp()+interval '1 hour',
    ARRAY[verified_fee_issue]);
  IF result->'items'->0->>'payer_identity_id'<>original_parent_id::text
    OR result->'items'->0->>'fee_month'<>'2027-03-01' THEN
    RAISE EXCEPTION 'New Academy payer invoice PDF verification failed';
  END IF;
  -- Removing the disposable fee here preserves previous wallet fixture counts.
  DELETE FROM finance.training_fee_issues WHERE id=verified_fee_issue;

  -- A new original guardian can now share ONE explicitly verified child
  -- with a second adult by phone; the phone alone is not a login.
  -- Existing OTP sign-in is required separately before Parent creation.
  IF identity.has_current_guardian_phone_grant('35799123459') THEN
    RAISE EXCEPTION 'Unissued second-guardian phone already had child access'; END IF;
  result:=identity.issue_guardian_permission(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour',gen_random_uuid(),
    fixture_player_id,'35799123459',root_guardian_grant);
  IF result->>'status'<>'granted' OR result->>'id'<>root_guardian_grant::text
    OR result->>'organization_id'<>'lefteria_fc_academy'
    OR NOT identity.has_current_guardian_phone_grant('35799123459')
  THEN RAISE EXCEPTION 'Verified Academy original guardian could not grant second parent'; END IF;
  IF (SELECT source_permission_id FROM identity.family_guardian_permissions
      WHERE id=root_guardian_grant) IS NOT NULL THEN
    RAISE EXCEPTION 'Original guardian shared through an invented ancestor'; END IF;
  result:=identity.issue_guardian_permission(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour',gen_random_uuid(),
    fixture_player_id,'35799123459',root_guardian_grant);
  IF result->>'replay'<>'true'
    OR (SELECT count(*) FROM identity.family_guardian_permissions
       WHERE id=root_guardian_grant)<>1 THEN
    RAISE EXCEPTION 'Original guardian grant replay is not idempotent'; END IF;
  IF EXISTS(
    SELECT 1 FROM identity.current_phone_granted_children(
      gen_random_uuid(),'35799123459','parent',
      clock_timestamp()+interval '1 hour'))
  THEN RAISE EXCEPTION 'An unverified phone became a logged-in parent'; END IF;
  INSERT INTO identity.mobile_identities(
    id,normalized_phone,role,display_name,is_active,platform,created_at,
    guardian_derived_parent)
  VALUES(second_guardian_id,'35799123459','parent','Second verified guardian',
    true,'ios',clock_timestamp(),true);
  IF (SELECT count(*) FROM identity.current_phone_granted_children(
      second_guardian_id,'35799123459','parent',
      clock_timestamp()+interval '1 hour')
      WHERE player_id=fixture_player_id AND organization_id='lefteria_fc_academy')<>1
  THEN RAISE EXCEPTION 'Second verified parent not linked to exact child'; END IF;

  PERFORM identity.register_training_mobile_session(share_delegate_sid,second_guardian_id,
    '35799123459','parent',share_exp);
  BEGIN
    PERFORM hub.training_guardian_share_consent(share_delegate_sid,1,second_guardian_id,
      '35799123459','parent',share_exp,fixture_player_id,'grant',0,gen_random_uuid());
    RAISE EXCEPTION 'Delegated family access became social sharing consent';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM club.academy_sporting_guardian_consent(share_delegate_sid,1,second_guardian_id,
      '35799123459','parent',share_exp,fixture_player_id,'grant',1,0,gen_random_uuid());
    RAISE EXCEPTION 'sporting_publication_delegated_guardian';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  BEGIN
    PERFORM club.mobile_academy_sporting_consent(share_delegate_sid,1,second_guardian_id,
      '35799123459','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
    RAISE EXCEPTION 'sporting_controls_delegated_guardian_read';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- A phone-delegated parent must reference their own permission ID. No
  -- caller, even the DB owner, may silently manufacture another root.
  BEGIN
    INSERT INTO identity.family_guardian_permissions(
      id,organization_id,player_id,issuer_identity_id,
      source_permission_id,target_phone,status)
    VALUES(gen_random_uuid(),'lefteria_fc_academy',fixture_player_id,
      second_guardian_id,NULL,'35799123461','granted');
    RAISE EXCEPTION 'Delegated guardian fabricated an unanchored root';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  result:=identity.issue_guardian_permission(second_guardian_id,'35799123459',
    'parent',clock_timestamp()+interval '1 hour',gen_random_uuid(),
    fixture_player_id,'35799123460',nested_guardian_grant);
  IF result->>'status'<>'granted'
    OR (SELECT source_permission_id FROM identity.family_guardian_permissions
      WHERE id=nested_guardian_grant)<>root_guardian_grant
    OR NOT identity.has_current_guardian_phone_grant('35799123460')
  THEN RAISE EXCEPTION 'Nested second guardian lost revocation lineage'; END IF;

  -- Parent can remove only a grant they issued; removal cascades through
  -- all descendants for this child, never across unrelated family scopes.
  IF NOT identity.revoke_issued_guardian_permission(original_parent_id,
      '35799123456','parent',clock_timestamp()+interval '1 hour',
      gen_random_uuid(),root_guardian_grant) THEN
    RAISE EXCEPTION 'Original guardian failed to revoke second parent'; END IF;
  IF EXISTS(SELECT 1 FROM identity.family_guardian_permissions
      WHERE id IN (root_guardian_grant,nested_guardian_grant)
        AND status='granted')
    OR identity.has_current_guardian_phone_grant('35799123459')
    OR identity.has_current_guardian_phone_grant('35799123460')
    OR EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
      second_guardian_id,'35799123459','parent',
      clock_timestamp()+interval '1 hour'))
  THEN RAISE EXCEPTION 'Revoked second-guardian lineage remained authorized'; END IF;
  -- A deliberate regrant produces a NEW auditable lineage, not a replay
  -- of the old revoked grant. This one must die with the original proof.
  result:=identity.issue_guardian_permission(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour',gen_random_uuid(),
    fixture_player_id,'35799123459',renewed_guardian_grant);
  IF result->>'status'<>'granted'
    OR NOT identity.has_current_guardian_phone_grant('35799123459') THEN
    RAISE EXCEPTION 'Explicit second-guardian regrant failed'; END IF;
  IF EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
      second_guardian_id,'35799123459','parent',
      clock_timestamp()+interval '1 hour')
      WHERE player_id=unrelated_player_id)
  THEN RAISE EXCEPTION 'Second guardian gained a child outside this claim'; END IF;

  result:=identity.admin_academy_guardian_proof(admin_digest,'revoke',
    jsonb_build_object('registration_id',application,'version',1));
  IF result->>'status'<>'revoked' OR result->>'version'<>'2'
    OR result->>'app_access_enabled'<>'false'
    OR (SELECT count(*) FROM academy_intake.guardian_proof_review_events
      WHERE registration_id=application)<>2 THEN
    RAISE EXCEPTION 'Guardian proof revoke failed'; END IF;
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(admin_digest,'verify',proof_body);
    RAISE EXCEPTION 'Revoked guardian proof was silently reopened';
  EXCEPTION WHEN unique_violation THEN NULL; END;

  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',application));
  IF result->>'app_access_enabled' IS DISTINCT FROM 'false'
    OR result->>'status' IS DISTINCT FROM 'revoked' THEN
    RAISE EXCEPTION 'Revoked guardian reported active app access'; END IF;

  -- Revoking the human attestation immediately removes the OTP claim's
  -- effective scope, without relying on login expiry or an app token.
  IF EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
      original_parent_id,'35799123456','parent',
      clock_timestamp()+interval '1 hour'))
    OR identity.has_current_guardian_phone_grant('35799123456')
  THEN RAISE EXCEPTION 'Revoked original guardian retained child scope'; END IF;
  BEGIN
    PERFORM hub.training_guardian_share_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL);
    RAISE EXCEPTION 'Revoked original proof retained sharing consent access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF club.current_academy_sporting_consent(fixture_player_id) IS NOT NULL
    OR club.academy_sporting_publication_allowed(fixture_player_id)
    OR club.read_approved_academy_official_statistics(fixture_player_id,NULL) IS NOT NULL
    THEN RAISE EXCEPTION 'sporting_publication_revoked_original_proof'; END IF;
  BEGIN
    PERFORM club.academy_sporting_guardian_consent(share_parent_sid,1,original_parent_id,
      '35799123456','parent',share_exp,fixture_player_id,'read',NULL,NULL,NULL);
    RAISE EXCEPTION 'sporting_publication_revoked_guardian_read';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  -- Original proof revocation also kills a freshly reissued grant:
  -- no stale mobile token or surviving delegated Parent identity can revive it.
  IF identity.has_current_guardian_phone_grant('35799123459')
    OR EXISTS(SELECT 1 FROM identity.valid_guardian_phone_grants()
      WHERE permission_id=renewed_guardian_grant)
    OR EXISTS(SELECT 1 FROM identity.current_phone_granted_children(
      second_guardian_id,'35799123459','parent',
      clock_timestamp()+interval '1 hour'))
  THEN RAISE EXCEPTION 'Original proof revoked but second guardian retained access'; END IF;
  BEGIN
    PERFORM identity.issue_guardian_permission(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',gen_random_uuid(),
      fixture_player_id,'35799123458',gen_random_uuid());
    RAISE EXCEPTION 'Revoked original guardian could issue a new grant';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  IF (SELECT count(*) FROM identity.academy_guardian_otp_claims
      WHERE registration_id=application)<>1 THEN
    RAISE EXCEPTION 'Revocation erased immutable OTP proof'; END IF;

  -- Even an already authenticated and designated payer loses wallet and
  -- PDF visibility the moment human guardianship proof is revoked.
  result:=finance.read_parent_training_fees(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour');
  IF jsonb_array_length(result->'fees')<>0
  THEN RAISE EXCEPTION 'Revoked guardian retained a private fee wallet'; END IF;
  result:=finance.read_parent_training_fee_page(original_parent_id,'35799123456',
    'parent',clock_timestamp()+interval '1 hour',NULL,100,NULL,NULL);
  IF (result->'summary'->>'fee_count')::integer IS DISTINCT FROM 0
    OR jsonb_array_length(result->'children') IS DISTINCT FROM 0
    OR jsonb_array_length(result->'fees') IS DISTINCT FROM 0
  THEN RAISE EXCEPTION 'Revoked guardian retained uncapped finance ledger'; END IF;
  BEGIN
    PERFORM finance.read_parent_training_fee_page(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',fixture_player_id,100,NULL,NULL);
    RAISE EXCEPTION 'Revoked guardian retained exact child ledger';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  RAISE NOTICE 'parent_training_fee_ledger_page_checks_pass';
  BEGIN
    PERFORM finance.read_parent_invoice_pdf(original_parent_id,'35799123456',
      'parent',clock_timestamp()+interval '1 hour',ARRAY[fee_for_child]);
    RAISE EXCEPTION 'Revoked guardian retained private PDF access';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Revoked guardianship proof blocks NEW billing as well as private reads;
  -- an old payer identity or existing phone claim is never sufficient.
  BEGIN
    PERFORM finance.issue_admin_training_fee(admin_digest,
      'lefteria_fc_academy',denied_fee_issue,fixture_player_id,
      DATE '2027-04-01',5000,'parent-fixture@example.invalid',
      'Fixture','Parent');
    RAISE EXCEPTION 'Revoked original guardian was assigned a new Academy fee';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  IF EXISTS(SELECT 1 FROM finance.training_fee_issues
      WHERE id=denied_fee_issue) THEN
    RAISE EXCEPTION 'Denied Academy fee issuance wrote a private record';
  END IF;

  -- Restricted renewal: synthetic expired, historically misnormalized proof
  -- for a separate approved sibling, with no prior OTP claim.
  sibling_registration:=sibling_ids[1];
  SELECT player_id INTO STRICT sibling_player FROM academy_intake.registration_placements
    WHERE registration_id=sibling_registration;
  INSERT INTO academy_intake.guardian_proof_reviews(
    registration_id,player_id,normalized_phone,proof_method,case_reference,
    request_id,reviewed_by,reviewed_at)
  VALUES(sibling_registration,sibling_player,'99123456','in_person_document',
    'FIXTURE-OLD-REVIEW',gen_random_uuid(),admin_id,clock_timestamp()-interval '91 days');
  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',sibling_registration));
  IF result->>'renewal_allowed' IS DISTINCT FROM 'true'
    OR result->>'app_access_enabled' IS DISTINCT FROM 'false'
  THEN RAISE EXCEPTION 'Expired unclaimed guardian renewal not offered'; END IF;
  proof_body:=jsonb_build_object('registration_id',sibling_registration,
    'phone','35799123456','proof_method','in_person_document',
    'case_reference','FIXTURE-NEW-REVIEW','request_id',gen_random_uuid(),
    'attested',true,'renewal_version',1);
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(manager_digest,'verify',proof_body);
    RAISE EXCEPTION 'Manager could renew guardian review';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(admin_digest,'verify',
      jsonb_set(proof_body,'{renewal_version}','2'::jsonb));
    RAISE EXCEPTION 'Stale renewal version accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  result:=identity.admin_academy_guardian_proof(admin_digest,'verify',proof_body);
  IF result->>'version' IS DISTINCT FROM '2'
    OR result->>'app_access_enabled' IS DISTINCT FROM 'false'
    OR NOT EXISTS(SELECT 1 FROM academy_intake.guardian_proof_review_history h
      WHERE h.registration_id=sibling_registration AND h.version=1
        AND h.snapshot->>'normalized_phone'='99123456'
        AND h.snapshot->>'case_reference'='FIXTURE-OLD-REVIEW')
  THEN RAISE EXCEPTION 'Renewal did not preserve original proof or stayed active'; END IF;
  result:=identity.admin_academy_guardian_proof(admin_digest,'verify',proof_body);
  IF result->>'replay' IS DISTINCT FROM 'true'
    OR (SELECT count(*) FROM academy_intake.guardian_proof_review_history
      WHERE registration_id=sibling_registration)<>1
  THEN RAISE EXCEPTION 'Renewal retry duplicated history'; END IF;
  IF identity.has_pending_academy_guardian_proof('35799123456',otp_challenge)
    OR EXISTS(SELECT 1 FROM identity.current_academy_guardian_claims('35799123456'))
  THEN RAISE EXCEPTION 'Renewal accepted OTP from before renewed review'; END IF;
  -- OTP storage permits one challenge per phone; simulate issue-or-replace.
  DELETE FROM identity.otp_challenges WHERE normalized_phone='35799123456';
  otp_challenge:=gen_random_uuid();
  otp_issued_at:=clock_timestamp();
  INSERT INTO identity.otp_challenges(
    id,normalized_phone,code_digest,created_at,expires_at,verification_calls,is_consumed)
  VALUES(otp_challenge,'35799123456',otp_digest,otp_issued_at,
    otp_issued_at+interval '5 minutes',0,false);
  IF NOT identity.has_pending_academy_guardian_proof('35799123456',otp_challenge)
  THEN RAISE EXCEPTION 'Fresh OTP not eligible for renewed proof'; END IF;
  confirmed:=identity.confirm_academy_guardian_otp('35799123456',otp_challenge,otp_digest);
  IF confirmed<>1 OR NOT EXISTS(SELECT 1 FROM identity.current_academy_guardian_claims('35799123456') c
    WHERE c.registration_id=sibling_registration AND c.player_id=sibling_player)
    OR EXISTS(SELECT 1 FROM identity.valid_guardian_phone_grants()
      WHERE permission_id=renewed_guardian_grant)
  THEN RAISE EXCEPTION 'Renewed guardian lost exact scope or revived old delegation'; END IF;
  -- A previously claimed expired case must remain ineligible, even if its
  -- prior claim is no longer effective. Revoked proof is also never reopened.
  sibling_registration:=sibling_ids[2];
  SELECT player_id INTO STRICT sibling_player FROM academy_intake.registration_placements
    WHERE registration_id=sibling_registration;
  INSERT INTO academy_intake.guardian_proof_reviews(
    registration_id,player_id,normalized_phone,proof_method,case_reference,
    request_id,reviewed_by,reviewed_at)
  VALUES(sibling_registration,sibling_player,'35799123456','in_person_document',
    'FIXTURE-CLAIMED-REVIEW',gen_random_uuid(),admin_id,clock_timestamp()-interval '92 days');
  INSERT INTO identity.academy_guardian_otp_claims(
    registration_id,normalized_phone,challenge_id,confirmed_at,expires_at)
  VALUES(sibling_registration,'35799123456',gen_random_uuid(),
    clock_timestamp()-interval '91 days',clock_timestamp()-interval '2 days');
  result:=identity.admin_academy_guardian_proof(admin_digest,'read',
    jsonb_build_object('registration_id',sibling_registration));
  IF result->>'renewal_allowed' IS DISTINCT FROM 'false'
    OR result->>'app_access_enabled' IS DISTINCT FROM 'false'
  THEN RAISE EXCEPTION 'Previously claimed expired guardian offered renewal'; END IF;
  BEGIN
    PERFORM identity.admin_academy_guardian_proof(admin_digest,'verify',
      jsonb_build_object('registration_id',sibling_registration,
        'phone','35799123456','proof_method','in_person_document',
        'case_reference','FIXTURE-CLAIMED-NEW','request_id',gen_random_uuid(),
        'attested',true,'renewal_version',1));
    RAISE EXCEPTION 'Previously claimed guardian proof renewed unsafely';
  EXCEPTION WHEN unique_violation THEN NULL; END;

  -- A still-fresh historical proof with the wrong phone must not produce
  -- a claim, even with a matching challenge and digest for that wrong phone.
  sibling_registration:=sibling_ids[3];
  SELECT player_id INTO STRICT sibling_player FROM academy_intake.registration_placements
    WHERE registration_id=sibling_registration;
  INSERT INTO academy_intake.guardian_proof_reviews(
    registration_id,player_id,normalized_phone,proof_method,case_reference,
    request_id,reviewed_by,reviewed_at)
  VALUES(sibling_registration,sibling_player,'99123456','in_person_document',
    'FIXTURE-MISMATCH-REVIEW',gen_random_uuid(),admin_id,clock_timestamp()-interval '1 day');
  otp_challenge:=gen_random_uuid();
  otp_issued_at:=clock_timestamp();
  INSERT INTO identity.otp_challenges(
    id,normalized_phone,code_digest,created_at,expires_at,verification_calls,is_consumed)
  VALUES(otp_challenge,'99123456',otp_digest,otp_issued_at,
    otp_issued_at+interval '5 minutes',0,false);
  IF identity.has_pending_academy_guardian_proof('99123456',otp_challenge)
    OR identity.confirm_academy_guardian_otp('99123456',otp_challenge,otp_digest)<>0
  THEN RAISE EXCEPTION 'Historically misnormalized phone accepted OTP'; END IF;
  -- Synthetic legacy claim: current reads must also fail closed.
  INSERT INTO identity.academy_guardian_otp_claims(
    registration_id,normalized_phone,challenge_id,confirmed_at,expires_at)
  VALUES(sibling_registration,'99123456',otp_challenge,clock_timestamp(),
    clock_timestamp()+interval '1 day');
  IF EXISTS(SELECT 1 FROM identity.current_academy_guardian_claims('99123456'))
  THEN RAISE EXCEPTION 'Historic mismatched claim retained child access'; END IF;
  BEGIN
    UPDATE academy_intake.guardian_proof_review_history SET snapshot='{}'::jsonb
      WHERE registration_id=sibling_ids[1];
    RAISE EXCEPTION 'Prior guardian proof history mutated';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- Loss of Academy grant after success prevents idempotent response replay.
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=admin_id;
  BEGIN
    PERFORM identity.enroll_admin_academy_registration(admin_digest,payload);
    RAISE EXCEPTION 'Revoked administrator retained enrollment';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
END $checks$;
ROLLBACK;
