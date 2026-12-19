namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanFeedAdvertising
{
    private const string Delivery = """
      CREATE FUNCTION marketing.fan_ad_public(_row marketing.fan_ad_placements,_now timestamptz) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('id',_row.id,'organization_id',_row.organization_id,'revision',_row.published_revision,
          'starts_at',_row.published->'starts_at','ends_at',_row.published->'ends_at',
          'every_n',_row.published->'every_n','priority',_row.published->'priority',
          'creative',CASE WHEN _row.published_image IS NOT NULL THEN source.value||jsonb_build_object(
            'image_url','/api/mobile/fan-community/social/advertisements/'||_row.id||'/image?revision='||_row.published_revision)
            ELSE source.value END)
        FROM (SELECT marketing.fan_ad_source(_row.organization_id,_row.published->>'source_kind',_row.published->>'source_id') value) source
        WHERE _row.published IS NOT NULL AND (_row.published->>'starts_at')::timestamptz<=_now
          AND (_row.published->>'ends_at')::timestamptz>_now AND source.value IS NOT NULL;
      $f$;
      CREATE FUNCTION club.fan_ad_feed(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;stamp timestamptz;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        stamp:=clock_timestamp();
        SELECT coalesce(jsonb_agg(page.value ORDER BY (page.value->>'priority')::integer DESC,page.value->>'starts_at',page.value->>'id'),'[]'::jsonb)
          INTO result FROM (
            SELECT marketing.fan_ad_public(p,stamp) value FROM marketing.fan_ad_placements p
            WHERE p.published IS NOT NULL AND marketing.fan_ad_public(p,stamp) IS NOT NULL
            -- Admission remains100 per organization. Return both bounded pools
            -- so client rotation cannot permanently starve the second hundred.
            ORDER BY (p.published->>'priority')::integer DESC,(p.published->>'starts_at')::timestamptz,p.id LIMIT 200
          ) page;
        RETURN jsonb_build_object('items',result,'server_time',stamp,'refresh_after_seconds',30);
      END $f$;
      CREATE FUNCTION club.fan_ad_image(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _placement uuid,_revision integer) RETURNS bytea
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result bytea;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        -- Window, source publication, exact public revision and bytes are read
        -- in one snapshot. A private replacement can never cross this boundary.
        SELECT p.published_image INTO result FROM marketing.fan_ad_placements p
          WHERE p.id=_placement AND p.published_revision=_revision
            AND marketing.fan_ad_public(p,clock_timestamp()) IS NOT NULL;
        RETURN result;
      END $f$;
      """;
}
