namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanFeedAdvertising
{
    private const string Administration = """
      CREATE FUNCTION marketing.fan_ad_admin(_digest text,_owner text,_action text,_id uuid,_expected integer,_draft jsonb,_image bytea)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid;admin_role text;session_id uuid;placement marketing.fan_ad_placements%ROWTYPE;result jsonb;
      BEGIN
        IF _action IS NULL OR _action NOT IN ('list','sources','save','publish','withdraw','authorize_image','image_set','image_remove')
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        actor:=marketing.require_campaign_admin(_digest,_owner,_action NOT IN ('list','sources'));
        SELECT a.role,s.id INTO admin_role,session_id FROM identity.admin_accounts a JOIN identity.admin_sessions s ON s.admin_account_id=a.id
          WHERE a.id=actor AND s.token_digest=_digest;
        IF _action IN ('publish','withdraw') AND (admin_role IS NULL OR admin_role NOT IN ('super_admin','manager'))
          THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        IF _action='list' THEN
          SELECT coalesce(jsonb_agg(marketing.fan_ad_admin_card(p) ORDER BY p.updated_at DESC,p.id),'[]'::jsonb) INTO result
            FROM marketing.fan_ad_placements p WHERE p.organization_id=_owner;
          RETURN jsonb_build_object('items',result);
        END IF;
        IF _action='sources' THEN
          WITH candidates AS (
            (SELECT 'sponsor' kind,p.item_id id FROM public_content.sponsorship_editorial p
              WHERE p.organization_id=_owner AND p.kind='sponsor' AND p.published_json IS NOT NULL ORDER BY p.item_id LIMIT 200)
            UNION ALL
            (SELECT 'product',d.id FROM public_sections.documents d JOIN public_sections.current c ON c.snapshot_version=d.snapshot_version
              WHERE c.id='current' AND d.organization_id=_owner AND d.kind='product' AND d.data_json->'in_stock'='true'::jsonb ORDER BY d.id LIMIT 200)
            UNION ALL
            (SELECT 'reel',r.id::text FROM club.official_fan_reels r WHERE r.organization_id=_owner AND r.published IS NOT NULL ORDER BY r.published_at DESC,r.id LIMIT 200)
          ), entries AS (SELECT marketing.fan_ad_source(_owner,c.kind,c.id) value FROM candidates c)
          SELECT coalesce(jsonb_agg(e.value ORDER BY e.value->>'source_kind',e.value->>'title',e.value->>'source_id')
            FILTER(WHERE e.value IS NOT NULL),'[]'::jsonb) INTO result FROM entries e;
          RETURN jsonb_build_object('items',result);
        END IF;
        IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000'::uuid OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483646
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-ad-placement:'||_owner,0));
        SELECT * INTO placement FROM marketing.fan_ad_placements WHERE id=_id AND organization_id=_owner FOR UPDATE;
        IF _action='save' THEN
          IF marketing.fan_ad_valid_draft(_draft) IS NOT TRUE OR marketing.fan_ad_source(_owner,_draft->>'source_kind',_draft->>'source_id') IS NULL
            THEN RAISE EXCEPTION 'unavailable_creative' USING ERRCODE='22023'; END IF;
          IF placement.id IS NULL THEN
            IF _expected<>0 OR EXISTS(SELECT 1 FROM marketing.fan_ad_placements WHERE id=_id) THEN RETURN NULL; END IF;
            IF (SELECT count(*) FROM marketing.fan_ad_placements WHERE organization_id=_owner)>=100
              THEN RAISE EXCEPTION 'placement_limit' USING ERRCODE='54000'; END IF;
            INSERT INTO marketing.fan_ad_placements(id,organization_id,draft) VALUES(_id,_owner,_draft);
          ELSE
            IF _expected<>placement.revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
            UPDATE marketing.fan_ad_placements SET draft=_draft,revision=revision+1,updated_at=clock_timestamp() WHERE id=_id;
          END IF;
        ELSE
          IF placement.id IS NULL THEN RETURN NULL; END IF;
          IF _expected<>placement.revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF _action='authorize_image' THEN RETURN marketing.fan_ad_admin_card(placement);
          ELSIF _action='publish' THEN
            IF marketing.fan_ad_source(_owner,placement.draft->>'source_kind',placement.draft->>'source_id') IS NULL
              OR (placement.draft->>'ends_at')::timestamptz<=clock_timestamp()
              THEN RAISE EXCEPTION 'unavailable_creative_or_window' USING ERRCODE='22023'; END IF;
            UPDATE marketing.fan_ad_placements SET published=draft,published_image=draft_image,published_revision=revision+1,
              published_at=clock_timestamp(),updated_at=clock_timestamp(),revision=revision+1 WHERE id=_id;
          ELSIF _action='withdraw' THEN
            UPDATE marketing.fan_ad_placements SET published=NULL,published_image=NULL,published_revision=NULL,
              published_at=NULL,updated_at=clock_timestamp(),revision=revision+1 WHERE id=_id;
          ELSIF _action='image_set' THEN
            IF _image IS NULL OR octet_length(_image) NOT BETWEEN 4 AND 1048576 OR
              substring(_image FROM 1 FOR 2)<>decode('ffd8','hex') OR substring(_image FROM octet_length(_image)-1 FOR 2)<>decode('ffd9','hex')
              THEN RAISE EXCEPTION 'invalid_image' USING ERRCODE='22023'; END IF;
            UPDATE marketing.fan_ad_placements SET draft_image=_image,updated_at=clock_timestamp(),revision=revision+1 WHERE id=_id;
          ELSIF _action='image_remove' THEN
            UPDATE marketing.fan_ad_placements SET draft_image=NULL,updated_at=clock_timestamp(),revision=revision+1 WHERE id=_id;
          END IF;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,organization_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,session_id,_owner,'admin.fan_ad.'||_action,'succeeded','fan_feed_placement');
        SELECT marketing.fan_ad_admin_card(p) INTO result FROM marketing.fan_ad_placements p WHERE p.id=_id AND p.organization_id=_owner;
        RETURN result;
      END $f$;
      CREATE FUNCTION marketing.fan_ad_admin_image(_digest text,_owner text,_id uuid,_version integer) RETURNS bytea
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result bytea;
      BEGIN
        PERFORM marketing.require_campaign_admin(_digest,_owner,false);
        SELECT p.draft_image INTO result FROM marketing.fan_ad_placements p
          WHERE p.id=_id AND p.organization_id=_owner AND p.revision=_version;
        RETURN result;
      END $f$;
      """;
}
