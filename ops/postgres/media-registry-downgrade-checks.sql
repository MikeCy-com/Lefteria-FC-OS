\set ON_ERROR_STOP on
-- Persistent synthetic rows exist only in the dedicated migration probe DB,
-- which the CI job drops after proving the populated Down guard refuses.
DO $media_down$
DECLARE
  actor uuid:=gen_random_uuid();
  owner_id text:='ci_media_downgrade_probe';
  live_id uuid;
  tombstone_id uuid;
  deleted boolean;
  jpeg bytea:=decode('/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAUDBAQEAwUEBAQFBQUGBwwIBwcHBw8LCwkMEQ8SEhEPERETFhwXExQaFRERGCEYGh0dHx8fExciJCIeJBweHx7/2wBDAQUFBQcGBw4ICA4eFBEUHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh7/wAARCAABAAIDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAj/xAAbEAEAAAcAAAAAAAAAAAAAAAAAAgQGBzd1s//EABUBAQEAAAAAAAAAAAAAAAAAAAME/8QAGxEAAQQDAAAAAAAAAAAAAAAAAAECM3EDBLH/2gAMAwEAAhEDEQA/AJjupk+q91Od4wE+pAyk4Jmkdan/2Q==','base64');
  png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  IF current_database()<>'lefteria_identity_forward_probe'
    OR EXISTS(SELECT 1 FROM media.assets)
    OR EXISTS(SELECT 1 FROM media.asset_objects)
  THEN RAISE EXCEPTION 'media_downgrade_probe_must_start_empty'; END IF;

  -- Assert the independent known-good fixture digests before touching the registry.
  IF octet_length(jpeg)<>316 OR encode(sha256(jpeg),'hex')<>'fce034d84ddfcd6287b1d56e2b6d4cf1cf72eb819baa3fdb198089ac0f300ef8'
    OR octet_length(png)<>74 OR encode(sha256(png),'hex')<>'42d0b260bfe65e39c5d324b947248c2fcaafc26193f0df6e841ca19953461c8b'
  THEN RAISE EXCEPTION 'media_downgrade_fixture_bytes_invalid'; END IF;

  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled)
    VALUES(actor,'ci_media_down_'||left(replace(actor::text,'-',''),14),
      'Synthetic media downgrade manager','manager',true,false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(actor,'lefteria_fc');

  live_id:=media.stage_asset('lefteria_fc','club',owner_id,actor,gen_random_uuid(),'draft',
    'Synthetic live media','live.png',ARRAY['original','small'],ARRAY['image/jpeg','image/png'],
    ARRAY[2,2],ARRAY[1,1],ARRAY[jpeg,png]);
  tombstone_id:=media.stage_asset('lefteria_fc','club',owner_id,actor,gen_random_uuid(),'draft',
    'Synthetic tombstone','removed.jpg',ARRAY['original'],ARRAY['image/jpeg'],
    ARRAY[2],ARRAY[1],ARRAY[jpeg]);
  deleted:=media.tombstone_asset('lefteria_fc','club',owner_id,actor,tombstone_id,1);

  IF deleted IS DISTINCT FROM true
  THEN RAISE EXCEPTION 'media_downgrade_tombstone_write_failed'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.assets WHERE id=live_id AND lifecycle='ready' AND visibility='draft')
  THEN RAISE EXCEPTION 'media_downgrade_live_asset_missing'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.asset_objects WHERE asset_id=live_id AND variant='original'
      AND payload=jpeg AND byte_count=316 AND sha256='fce034d84ddfcd6287b1d56e2b6d4cf1cf72eb819baa3fdb198089ac0f300ef8')
  THEN RAISE EXCEPTION 'media_downgrade_live_jpeg_mismatch'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.asset_objects WHERE asset_id=live_id AND variant='small'
      AND payload=png AND byte_count=74 AND sha256='42d0b260bfe65e39c5d324b947248c2fcaafc26193f0df6e841ca19953461c8b')
  THEN RAISE EXCEPTION 'media_downgrade_live_png_mismatch'; END IF;
  IF NOT EXISTS(SELECT 1 FROM media.assets WHERE id=tombstone_id AND lifecycle='tombstoned'
      AND version=2 AND deleted_at IS NOT NULL)
    OR EXISTS(SELECT 1 FROM media.asset_objects WHERE asset_id=tombstone_id)
  THEN RAISE EXCEPTION 'media_downgrade_tombstone_not_preserved'; END IF;
  IF (SELECT stored_bytes FROM media.organization_usage WHERE organization_id='lefteria_fc') IS DISTINCT FROM 390::bigint
  THEN RAISE EXCEPTION 'media_downgrade_usage_mismatch'; END IF;

  RAISE NOTICE 'PASS: media downgrade fixture includes live JPEG/transparent PNG bytes and a retained tombstone';
END $media_down$;
