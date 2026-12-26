\set ON_ERROR_STOP on
-- Disposable migration-owner fixture only; no real media or runtime grants.
BEGIN;
DO $media_test$
DECLARE
  org constant text:='lefteria_fc';
  other_org constant text:='lefteria_fc_academy';
  actor uuid:=gen_random_uuid();
  outsider uuid:=gen_random_uuid();
  request_id uuid:=gen_random_uuid();
  asset uuid;
  replay uuid;
  deleted boolean;
  jpeg bytea:=decode('/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAUDBAQEAwUEBAQFBQUGBwwIBwcHBw8LCwkMEQ8SEhEPERETFhwXExQaFRERGCEYGh0dHx8fExciJCIeJBweHx7/2wBDAQUFBQcGBw4ICA4eFBEUHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh7/wAARCAABAAIDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAj/xAAbEAEAAAcAAAAAAAAAAAAAAAAAAgQGBzd1s//EABUBAQEAAAAAAAAAAAAAAAAAAAME/8QAGxEAAQQDAAAAAAAAAAAAAAAAAAECM3EDBLH/2gAMAwEAAhEDEQA/AJjupk+q91Od4wE+pAyk4Jmkdan/2Q==','base64');
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
  prior_bytes bigint;
  total_bytes bigint:=octet_length(jpeg)+octet_length(png);
BEGIN
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled)
    VALUES(actor,'ci_media_'||left(replace(actor::text,'-',''),16),'Synthetic media manager','manager',true,false,false),
      (outsider,'ci_media_'||left(replace(outsider::text,'-',''),16),'Synthetic other manager','manager',true,false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(actor,org),(outsider,other_org);

  SELECT coalesce((SELECT stored_bytes FROM media.organization_usage WHERE organization_id=org),0) INTO prior_bytes;
  asset:=media.stage_asset(org,'club','ci-media',actor,request_id,'draft','Fixture',NULL,
    ARRAY['original','small'],ARRAY['image/jpeg','image/png'],ARRAY[2,2],ARRAY[1,1],ARRAY[jpeg,png]);
  IF (SELECT count(*) FROM media.asset_objects o WHERE o.asset_id=asset)<>2
    OR NOT EXISTS(SELECT 1 FROM media.assets a WHERE a.id=asset AND a.lifecycle='ready' AND a.visibility='draft')
    OR NOT EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=asset AND o.variant='original'
        AND o.payload=jpeg AND o.byte_count=316 AND o.sha256='fce034d84ddfcd6287b1d56e2b6d4cf1cf72eb819baa3fdb198089ac0f300ef8')
    OR NOT EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=asset AND o.variant='small'
        AND o.payload=png AND o.byte_count=74 AND o.sha256='42d0b260bfe65e39c5d324b947248c2fcaafc26193f0df6e841ca19953461c8b')
    OR (SELECT stored_bytes FROM media.organization_usage WHERE organization_id=org)<>prior_bytes+total_bytes
  THEN RAISE EXCEPTION 'Actual image bytes, metadata or quota did not persist atomically'; END IF;

  replay:=media.stage_asset(org,'club','ci-media',actor,request_id,'draft','Fixture',NULL,
    ARRAY['small','original'],ARRAY['image/png','image/jpeg'],ARRAY[2,2],ARRAY[1,1],ARRAY[png,jpeg]);
  IF replay IS DISTINCT FROM asset
    OR (SELECT stored_bytes FROM media.organization_usage WHERE organization_id=org)<>prior_bytes+total_bytes
  THEN RAISE EXCEPTION 'Idempotent retry duplicated stored image bytes'; END IF;
  BEGIN
    PERFORM media.stage_asset(org,'club','ci-media',actor,request_id,'draft','Changed',NULL,
      ARRAY['original'],ARRAY['image/jpeg'],ARRAY[2],ARRAY[1],ARRAY[jpeg]);
    RAISE EXCEPTION 'Conflicting retry accepted';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM media.stage_asset(org,'club','ci-media',actor,request_id,'draft','Fixture',NULL,
      ARRAY['original','small'],ARRAY['image/jpeg','image/png'],ARRAY[2,2],ARRAY[1,1],
      ARRAY[set_byte(jpeg,20,(get_byte(jpeg,20)+1)%256),png]);
    RAISE EXCEPTION 'Conflicting binary payload accepted under same request';
  EXCEPTION WHEN unique_violation THEN NULL; END;
  BEGIN
    PERFORM media.stage_asset(org,'club','other-owner',actor,request_id,'draft','Fixture',NULL,
      ARRAY['original'],ARRAY['image/jpeg'],ARRAY[2],ARRAY[1],ARRAY[jpeg]);
    RAISE EXCEPTION 'Different owner accepted same request';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM media.stage_asset(org,'club','ci-media',outsider,gen_random_uuid(),'draft',NULL,NULL,
      ARRAY['original'],ARRAY['image/jpeg'],ARRAY[2],ARRAY[1],ARRAY[jpeg]);
    RAISE EXCEPTION 'Cross-organization actor accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM media.stage_asset(org,'club','ci-media',actor,gen_random_uuid(),'public',NULL,NULL,
      ARRAY['original'],ARRAY['image/jpeg'],ARRAY[2],ARRAY[1],ARRAY[jpeg]);
    RAISE EXCEPTION 'Direct public staging accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;

  -- First object and reservation are rolled back when the second payload
  -- violates the storage-level container check.
  BEGIN
    PERFORM media.stage_asset(org,'club','rollback',actor,gen_random_uuid(),'draft',NULL,NULL,
      ARRAY['original','small'],ARRAY['image/jpeg','image/png'],ARRAY[2,2],ARRAY[1,1],ARRAY[jpeg,decode('deadbeef','hex')]);
    RAISE EXCEPTION 'Invalid second variant accepted';
  EXCEPTION WHEN check_violation THEN NULL; END;
  IF EXISTS(SELECT 1 FROM media.assets WHERE owner_id='rollback' AND created_by_admin_id=actor)
    OR (SELECT stored_bytes FROM media.organization_usage WHERE organization_id=org)<>prior_bytes+total_bytes
  THEN RAISE EXCEPTION 'Failed variant left metadata or quota reservation'; END IF;
  BEGIN
    PERFORM media.stage_asset(org,'club','oversize',actor,gen_random_uuid(),'draft',NULL,NULL,
      ARRAY['original'],ARRAY['image/jpeg'],ARRAY[2],ARRAY[1],ARRAY[decode(repeat('00',10485761),'hex')]);
    RAISE EXCEPTION 'Oversized image accepted';
  EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
  BEGIN
    UPDATE media.organization_usage SET max_bytes=stored_bytes WHERE organization_id=org;
    PERFORM media.stage_asset(org,'club','quota',actor,gen_random_uuid(),'draft',NULL,NULL,
      ARRAY['original'],ARRAY['image/jpeg'],ARRAY[2],ARRAY[1],ARRAY[jpeg]);
    RAISE EXCEPTION 'Quota exceeded without rejection';
  EXCEPTION WHEN program_limit_exceeded THEN NULL; END;

  BEGIN
    PERFORM media.tombstone_asset(org,'club','wrong-record',actor,asset,1);
    RAISE EXCEPTION 'Wrong record deletion accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    PERFORM media.tombstone_asset(other_org,'club','ci-media',outsider,asset,1);
    RAISE EXCEPTION 'Wrong organization deletion accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;
  BEGIN
    DELETE FROM identity.admin_organization_grants WHERE admin_account_id=actor AND organization_id=org;
    PERFORM media.tombstone_asset(org,'club','ci-media',actor,asset,1);
    RAISE EXCEPTION 'Revoked actor deletion accepted';
  EXCEPTION WHEN insufficient_privilege THEN NULL; END;

  -- A volatile write and reads in the same SQL expression can use different
  -- command snapshots. Observe each write in a separate PL/pgSQL statement.
  deleted:=media.tombstone_asset(org,'club','ci-media',actor,asset,1);
  IF deleted IS DISTINCT FROM true THEN RAISE EXCEPTION 'Initial tombstone did not succeed'; END IF;
  IF EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=asset)
  THEN RAISE EXCEPTION 'Initial tombstone left stored bytes'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.assets a WHERE a.id=asset AND a.lifecycle='tombstoned'
    AND a.version=2 AND a.deleted_at IS NOT NULL)
  THEN RAISE EXCEPTION 'Initial tombstone did not advance lifecycle/version'; END IF;
  IF (SELECT stored_bytes FROM media.organization_usage WHERE organization_id=org) IS DISTINCT FROM prior_bytes
  THEN RAISE EXCEPTION 'Initial tombstone did not release exact usage'; END IF;

  deleted:=media.tombstone_asset(org,'club','ci-media',actor,asset,1);
  IF deleted IS DISTINCT FROM true
    OR EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=asset)
    OR NOT EXISTS(SELECT 1 FROM media.assets a WHERE a.id=asset AND a.lifecycle='tombstoned' AND a.version=2)
    OR (SELECT stored_bytes FROM media.organization_usage WHERE organization_id=org) IS DISTINCT FROM prior_bytes
  THEN RAISE EXCEPTION 'Tombstone retry changed stored bytes, usage or version'; END IF;
  BEGIN
    PERFORM media.stage_asset(org,'club','ci-media',actor,request_id,'draft','Fixture',NULL,
      ARRAY['original','small'],ARRAY['image/jpeg','image/png'],ARRAY[2,2],ARRAY[1,1],ARRAY[jpeg,png]);
    RAISE EXCEPTION 'Tombstoned upload resurrected on retry';
  EXCEPTION WHEN unique_violation THEN NULL; END;
END $media_test$;
ROLLBACK;
\echo PASS: PostgreSQL image byte round-trip, hash, quota, atomic failure, replay, scope, revocation and tombstone checks.
