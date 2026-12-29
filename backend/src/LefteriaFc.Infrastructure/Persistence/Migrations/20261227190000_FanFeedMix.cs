using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227190000_FanFeedMix")]
public sealed class FanFeedMix : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION marketing.fan_feed_mix_valid(value jsonb) RETURNS boolean
      LANGUAGE plpgsql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE field text; fields text[]:=ARRAY['reels','stories','photos','events','products','fixtures','polls',
                                              'freshness','variety','club_share','ad_gap'];
      BEGIN
        IF jsonb_typeof(value)<>'object' OR jsonb_typeof(value->'ads_enabled') IS DISTINCT FROM 'boolean'
          OR (value - fields - 'ads_enabled')<>'{}'::jsonb THEN RETURN false; END IF;
        FOREACH field IN ARRAY fields LOOP
          IF jsonb_typeof(value->field) IS DISTINCT FROM 'number' OR (value->>field) !~ '^(0|[1-9][0-9]?)$'
            THEN RETURN false; END IF;
          IF field='ad_gap' THEN
            IF (value->>field)::int NOT BETWEEN 3 AND 20 THEN RETURN false; END IF;
          ELSIF (value->>field)::int NOT BETWEEN 0 AND 10 THEN RETURN false;
          END IF;
        END LOOP;
        RETURN true;
      END $f$;
      CREATE TABLE marketing.fan_feed_mix (
        organization_id text PRIMARY KEY REFERENCES club.organizations(id) ON DELETE RESTRICT
          CHECK (organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        revision integer NOT NULL CHECK (revision>0),
        draft jsonb NOT NULL CHECK (marketing.fan_feed_mix_valid(draft)),
        published jsonb CHECK (marketing.fan_feed_mix_valid(published)),
        published_revision integer CHECK (published_revision BETWEEN 1 AND revision),
        published_at timestamptz,
        CHECK ((published IS NULL)=(published_revision IS NULL) AND (published IS NULL)=(published_at IS NULL))
      );
      REVOKE ALL ON marketing.fan_feed_mix FROM PUBLIC;

      CREATE FUNCTION marketing.fan_feed_mix_admin(_digest text,_owner text,_action text,_expected integer,_draft jsonb)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid;admin_role text;session_id uuid;policy marketing.fan_feed_mix%ROWTYPE;
      BEGIN
        IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _action IS NULL OR _action NOT IN ('read','save','publish','withdraw')
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        actor:=marketing.require_campaign_admin(_digest,_owner,_action<>'read');
        SELECT a.role,s.id INTO admin_role,session_id FROM identity.admin_accounts a JOIN identity.admin_sessions s ON s.admin_account_id=a.id
          WHERE a.id=actor AND s.token_digest=_digest;
        IF _action IN ('publish','withdraw') AND (admin_role IS NULL OR admin_role NOT IN ('super_admin','manager'))
          THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        IF _action='read' THEN
          SELECT * INTO policy FROM marketing.fan_feed_mix WHERE organization_id=_owner;
        ELSE
          IF _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483646
            THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-feed-mix:'||_owner,0));
          SELECT * INTO policy FROM marketing.fan_feed_mix WHERE organization_id=_owner FOR UPDATE;
          IF coalesce(policy.revision,0)<>_expected THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF _action='save' THEN
            IF marketing.fan_feed_mix_valid(_draft) IS NOT TRUE THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
            INSERT INTO marketing.fan_feed_mix(organization_id,revision,draft) VALUES(_owner,_expected+1,_draft)
              ON CONFLICT(organization_id) DO UPDATE SET revision=excluded.revision,draft=excluded.draft RETURNING * INTO policy;
          ELSIF policy.revision IS NULL OR (_action='withdraw' AND policy.published IS NULL) THEN
            RAISE EXCEPTION 'no publication' USING ERRCODE='22023';
          ELSE
            UPDATE marketing.fan_feed_mix SET revision=revision+1,
              published=CASE WHEN _action='publish' THEN draft END,
              published_revision=CASE WHEN _action='publish' THEN revision+1 END,
              published_at=CASE WHEN _action='publish' THEN clock_timestamp() END
              WHERE organization_id=_owner RETURNING * INTO policy;
          END IF;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,organization_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,session_id,_owner,'admin.fan_feed.'||_action,'succeeded','fan_feed_mix');
        END IF;
        RETURN jsonb_build_object('organization_id',_owner,'revision',coalesce(policy.revision,0),
          'draft',policy.draft,'published',policy.published,'published_revision',policy.published_revision,'published_at',policy.published_at);
      END $f$;

      CREATE FUNCTION club.fan_feed_mix() RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('server_time',statement_timestamp(),'items',coalesce(jsonb_agg(
          jsonb_build_object('organization_id',organization_id,'rules',published,'revision',published_revision)
          ORDER BY organization_id),'[]'::jsonb))
        FROM marketing.fan_feed_mix WHERE published IS NOT NULL;
      $f$;
      REVOKE ALL ON FUNCTION marketing.fan_feed_mix_admin(text,text,text,integer,jsonb),
        marketing.fan_feed_mix_valid(jsonb),club.fan_feed_mix() FROM PUBLIC;

      -- Apply the stricter spacing and publication switch to both the lease and the image lookup.
      CREATE OR REPLACE FUNCTION marketing.fan_ad_public(_row marketing.fan_ad_placements,_now timestamptz) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('id',_row.id,'organization_id',_row.organization_id,'revision',_row.published_revision,
          'starts_at',_row.published->'starts_at','ends_at',_row.published->'ends_at',
          'every_n',greatest((_row.published->>'every_n')::integer,coalesce((policy.published->>'ad_gap')::integer,3)),'priority',_row.published->'priority',
          'creative',CASE WHEN _row.published_image IS NOT NULL THEN source.value||jsonb_build_object(
            'image_url','/api/mobile/fan-community/social/advertisements/'||_row.id||'/image?revision='||_row.published_revision)
            ELSE source.value END)
        FROM (SELECT marketing.fan_ad_source(_row.organization_id,_row.published->>'source_kind',_row.published->>'source_id') value) source
        LEFT JOIN marketing.fan_feed_mix policy ON policy.organization_id=_row.organization_id
        WHERE coalesce((policy.published->>'ads_enabled')::boolean,true) AND _row.published IS NOT NULL AND (_row.published->>'starts_at')::timestamptz<=_now
          AND (_row.published->>'ends_at')::timestamptz>_now AND source.value IS NOT NULL;
      $f$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        RAISE EXCEPTION 'Fan feed policies and ad delivery are forward-only. Restore a coordinated backup or roll forward.';
      END $protect$;
      """);
}
