using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228112000_FootVersAdAudiences")]
public sealed class FootVersAdAudiences : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Choices);
        builder.Sql(Consent);
        builder.Sql(Delivery);
    }

    private const string Choices = """
      -- All three selectors use finite vocabularies. No free text, coordinates,
      -- contact lists, arbitrary hashtags or single-year birth date searches.
      CREATE FUNCTION footvers.ad_codes(_value jsonb,_allowed text[]) RETURNS boolean
      LANGUAGE sql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT CASE WHEN jsonb_typeof(_value) IS DISTINCT FROM 'array' THEN false
          WHEN jsonb_array_length(_value)>cardinality(_allowed) THEN false
          ELSE (SELECT count(DISTINCT value) FILTER (WHERE value=ANY(_allowed))=jsonb_array_length(_value)
                FROM jsonb_array_elements_text(_value)) END
      $f$;
      CREATE FUNCTION footvers.ad_filter_valid(_filter jsonb) RETURNS boolean
      LANGUAGE sql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT CASE WHEN jsonb_typeof(_filter) IS DISTINCT FROM 'object' THEN false ELSE
          _filter-ARRAY['districts','age_bands','interests']::text[]='{}'::jsonb
          AND footvers.ad_codes(_filter->'districts',ARRAY['nicosia','limassol','larnaca','paphos','famagusta','kyrenia'])
          AND footvers.ad_codes(_filter->'age_bands',ARRAY['18_24','25_34','35_44','45_54','55_plus'])
          AND footvers.ad_codes(_filter->'interests',
            ARRAY['matches','local','international','transfers','training','tactics','goalkeeping','equipment']) END
      $f$;
      CREATE FUNCTION footvers.ad_personalized(_filter jsonb) RETURNS boolean
      LANGUAGE sql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT _filter IS NOT NULL AND _filter<>'{"districts":[],"age_bands":[],"interests":[]}'::jsonb
      $f$;

      ALTER TABLE footvers.footvers_campaigns ADD COLUMN audience jsonb,
        ADD CONSTRAINT footvers_ad_only_filter CHECK(audience IS NULL OR
          (kind='ad' AND budget_cents IS NOT NULL AND footvers.ad_filter_valid(audience)));
      CREATE FUNCTION footvers.keep_ad_audience() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        RAISE EXCEPTION 'new campaign required' USING ERRCODE='40001';
      END $f$;
      CREATE TRIGGER footvers_fixed_ad_audience BEFORE UPDATE OF audience ON footvers.footvers_campaigns
        FOR EACH ROW WHEN (OLD.audience IS DISTINCT FROM NEW.audience) EXECUTE FUNCTION footvers.keep_ad_audience();

      CREATE TABLE footvers.ad_preferences(
        fan_id uuid PRIMARY KEY REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        revision integer NOT NULL CHECK(revision>0), enabled boolean NOT NULL,
        district text, interests text[] NOT NULL DEFAULT '{}', changed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CHECK(enabled OR (district IS NULL AND cardinality(interests)=0)),
        CHECK(footvers.ad_filter_valid(jsonb_build_object(
          'districts',CASE WHEN district IS NULL THEN '[]'::jsonb ELSE jsonb_build_array(district) END,
          'age_bands','[]'::jsonb,'interests',to_jsonb(interests))))
      );
      CREATE INDEX footvers_interested_members ON footvers.ad_preferences(district,fan_id) WHERE enabled;
      CREATE INDEX footvers_selected_interests ON footvers.ad_preferences USING gin(interests) WHERE enabled;
      ALTER TABLE footvers.ad_preferences ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.ad_preferences FROM PUBLIC;
      """;

    private const string Consent = """
      -- Use the fan's own birthday only after the existing staff and adult checks.
      -- Contradictory registration data disqualifies personalization. Never store
      -- a birth date or band in the preferences table or return it to businesses.
      CREATE FUNCTION footvers.ad_band(_fan uuid) RETURNS text
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT CASE WHEN years>=55 THEN '55_plus' WHEN years>=45 THEN '45_54'
          WHEN years>=35 THEN '35_44' WHEN years>=25 THEN '25_34' WHEN years>=18 THEN '18_24' END
        FROM (
          SELECT extract(year FROM age((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date,f.birthday)) AS years
          FROM identity.mobile_identities f WHERE f.id=_fan AND f.is_active AND f.role='fan'
            AND f.birthday IS NOT NULL AND isfinite(f.birthday) AND club.fan_network_active(_fan)
            AND NOT EXISTS(SELECT 1 FROM identity.fan_registration_evidence e WHERE e.normalized_phone=f.normalized_phone
              AND (NOT e.is_active OR e.birthday IS DISTINCT FROM f.birthday))
        ) verified
      $f$;

      CREATE FUNCTION footvers.reset_ad_preferences() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE target uuid;
      BEGIN
        IF TG_TABLE_NAME='mobile_identities' THEN target:=OLD.id;
        ELSE target:=OLD.identity_id; END IF;
        UPDATE footvers.ad_preferences SET enabled=false,district=NULL,interests='{}',revision=revision+1,
          changed_at=clock_timestamp() WHERE fan_id=target;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_ad_identity_changed AFTER UPDATE ON identity.mobile_identities FOR EACH ROW
        WHEN (OLD.normalized_phone IS DISTINCT FROM NEW.normalized_phone OR OLD.birthday IS DISTINCT FROM NEW.birthday
          OR OLD.is_active IS DISTINCT FROM NEW.is_active OR OLD.role IS DISTINCT FROM NEW.role)
        EXECUTE FUNCTION footvers.reset_ad_preferences();
      CREATE TRIGGER footvers_ad_member_changed AFTER UPDATE ON club.fan_network_members FOR EACH ROW
        WHEN (OLD.state IS DISTINCT FROM NEW.state OR OLD.reviewed_adult IS DISTINCT FROM NEW.reviewed_adult
          OR OLD.submitted_profile_revision IS DISTINCT FROM NEW.submitted_profile_revision)
        EXECUTE FUNCTION footvers.reset_ad_preferences();
      CREATE TRIGGER footvers_ad_member_removed AFTER DELETE ON club.fan_network_members FOR EACH ROW
        EXECUTE FUNCTION footvers.reset_ad_preferences();

      CREATE FUNCTION footvers.ad_settings(_fan uuid,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE pref footvers.ad_preferences%ROWTYPE; ok boolean; opt boolean;
        keys text[]:=ARRAY['revision','enabled','district','interests'];
      BEGIN
        IF _edit IS NOT NULL THEN
          IF jsonb_typeof(_edit) IS DISTINCT FROM 'object' OR NOT (_edit ?& keys) OR _edit-keys<>'{}'::jsonb
            OR jsonb_typeof(_edit->'enabled')<>'boolean' OR jsonb_typeof(_edit->'revision')<>'number'
            OR jsonb_typeof(_edit->'district') NOT IN ('string','null')
            OR jsonb_typeof(_edit->'interests')<>'array' OR (_edit->>'revision')::int<0
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          opt:=(_edit->>'enabled')::boolean;
          -- Take locks in the same order as identity and membership changes.
          PERFORM 1 FROM identity.mobile_identities WHERE id=_fan FOR SHARE;
          PERFORM 1 FROM club.fan_network_members WHERE identity_id=_fan FOR SHARE;
          PERFORM pg_advisory_xact_lock(hashtextextended('footvers/ad-setting/'||_fan::text,0));
        END IF;
        ok:=footvers.ad_band(_fan) IS NOT NULL;
        SELECT * INTO pref FROM footvers.ad_preferences WHERE fan_id=_fan;
        IF _edit IS NOT NULL THEN
          IF opt AND NOT ok THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          IF coalesce(pref.revision,0)<>(_edit->>'revision')::int
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          INSERT INTO footvers.ad_preferences AS a(fan_id,revision,enabled,district,interests)
            VALUES(_fan,1,opt,_edit->>'district',ARRAY(SELECT jsonb_array_elements_text(_edit->'interests')))
          ON CONFLICT(fan_id) DO UPDATE SET revision=a.revision+1,enabled=excluded.enabled,
            district=excluded.district,interests=excluded.interests,changed_at=clock_timestamp()
          RETURNING * INTO pref;
        END IF;
        RETURN jsonb_build_object('revision',coalesce(pref.revision,0),'eligible',ok,
          'enabled',coalesce(pref.enabled,false),'district',pref.district,'interests',coalesce(pref.interests,'{}'::text[]));
      END $f$;
      """;

    private const string Delivery = """
      -- NULL means a legacy broad placement. An empty set in one dimension
      -- means any value. A narrow choice in any dimension always needs consent.
      CREATE FUNCTION footvers.ad_matches(_filter jsonb,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT CASE WHEN _viewer IS NULL THEN false
          WHEN NOT footvers.ad_personalized(_filter) THEN club.fan_network_active(_viewer)
          ELSE EXISTS(
            SELECT 1 FROM footvers.ad_preferences a
              CROSS JOIN LATERAL (SELECT footvers.ad_band(a.fan_id) AS band) v
              WHERE a.fan_id=_viewer AND a.enabled AND v.band IS NOT NULL
              AND (_filter->'districts'='[]'::jsonb OR (_filter->'districts') ? a.district)
              AND (_filter->'age_bands'='[]'::jsonb OR (_filter->'age_bands') ? v.band)
              AND (_filter->'interests'='[]'::jsonb OR (_filter->'interests') ?| a.interests)
          ) END
      $f$;

      -- This predicate also governs the map, unlisted page access, impression
      -- receipts and later attribution. NULL is structural staff/finance review.
      CREATE OR REPLACE FUNCTION footvers.valid_campaign(_campaign footvers.footvers_campaigns,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(SELECT 1 FROM footvers.footvers_businesses b WHERE b.id=(_campaign).business_id
          AND b.club_id=(_campaign).club_id AND b.state='approved' AND footvers.business_until(b.owner_id) IS NOT NULL
          AND (_viewer IS NULL OR b.owner_id=_viewer OR (NOT club.fan_network_hidden(_viewer,b.owner_id)
            AND ((_campaign).kind<>'ad' OR (footvers.ad_matches((_campaign).audience,_viewer)
              AND ((_campaign).boost_revision IS NOT NULL
                OR club.fan_social_topic_allowed(_viewer,(_campaign).copy))))))
          AND ((_campaign).boost_revision IS NULL OR (
            (SELECT (settings->>'posts')::boolean FROM footvers.footvers_controls WHERE club_id=b.club_id)
            AND footvers.page_source(b.id,(_campaign).boost_post,(_campaign).boost_revision,_viewer))))
      $f$;

      DO $project$
      DECLARE src text:=pg_get_functiondef('club.footvers_pages(text,uuid,boolean,boolean)'::regprocedure);
        anchor text:='''budget_cents'',CASE WHEN b.managing THEN c.budget_cents END,';
      BEGIN
        IF strpos(src,anchor)=0 OR strpos(src,'footvers.valid_campaign(p,_viewer)')=0
          THEN RAISE EXCEPTION 'audience_projection_changed'; END IF;
        EXECUTE replace(src,anchor,anchor||'''audience'',CASE WHEN b.managing THEN c.audience END,');
      END $project$;
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $initial$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.ad_preferences) OR EXISTS(
          SELECT 1 FROM footvers.footvers_campaigns WHERE audience IS NOT NULL)
          THEN RAISE EXCEPTION 'unexpected_audience'; END IF;
      END $initial$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'ad_consent_requires_forward_recovery'; END $protect$;
      """);
}
