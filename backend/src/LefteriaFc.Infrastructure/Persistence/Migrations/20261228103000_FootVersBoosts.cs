using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228103000_FootVersBoosts")]
public sealed class FootVersBoosts : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Sources);
        builder.Sql(Commerce);
        builder.Sql(Catalog);
        builder.Sql(Publishing);
    }

    private const string Sources = """
      -- A member deliberately associates one already published revision with a page.
      -- Revocation preserves historical aggregates. No new media or publication path.
      CREATE TABLE footvers.page_posts(
        business_id uuid NOT NULL REFERENCES footvers.footvers_businesses(id) ON DELETE CASCADE,
        post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        post_revision integer NOT NULL CHECK(post_revision>0),
        added_at timestamptz NOT NULL DEFAULT clock_timestamp(), detached_at timestamptz,
        PRIMARY KEY(business_id,post_id)
      );
      CREATE UNIQUE INDEX footvers_single_current_page ON footvers.page_posts(post_id) WHERE detached_at IS NULL;
      CREATE INDEX footvers_post_history ON footvers.page_posts(business_id,added_at DESC,post_id);
      ALTER TABLE footvers.page_posts ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.page_posts FROM PUBLIC;
      ALTER TABLE footvers.footvers_campaigns
        ADD COLUMN budget_cents integer CHECK(budget_cents BETWEEN 1 AND 10000000),
        ADD COLUMN boost_post uuid REFERENCES club.fan_community_posts(id) ON DELETE SET NULL,
        ADD COLUMN boost_revision integer CHECK(boost_revision>0),
        ADD CONSTRAINT footvers_approved_budget CHECK(budget_cents IS NULL OR
          (kind='ad' AND (amount_cents IS NULL OR amount_cents=budget_cents))),
        ADD CONSTRAINT footvers_boost_source CHECK((boost_revision IS NULL AND boost_post IS NULL)
          OR (boost_revision IS NOT NULL AND budget_cents IS NOT NULL AND kind='ad'));
      CREATE INDEX footvers_post_campaigns ON footvers.footvers_campaigns(boost_post,boost_revision)
        WHERE boost_revision IS NOT NULL;
      CREATE INDEX footvers_promotion_candidates ON footvers.footvers_campaigns(expires_at,business_id)
        WHERE state='active' AND kind='ad';
      CREATE INDEX footvers_campaign_history ON footvers.footvers_campaigns(business_id,created_at DESC,id);

      CREATE FUNCTION footvers.page_source(_page uuid,_post uuid,_revision integer,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(SELECT 1 FROM footvers.page_posts a JOIN footvers.footvers_businesses b ON b.id=a.business_id
          JOIN club.fan_community_posts p ON p.id=a.post_id AND p.author_id=b.owner_id
          WHERE a.business_id=_page AND a.post_id=_post AND a.detached_at IS NULL AND a.post_revision=_revision
            AND b.state='approved' AND p.revision=_revision AND NOT p.is_story AND p.published_at<=statement_timestamp()
            AND club.fan_social_open_source(coalesce(_viewer,b.owner_id),p)
            AND (_viewer IS NULL OR _viewer=b.owner_id OR club.fan_social_topic_allowed(_viewer,p.body)))
      $f$;
      -- A removed or edited source cannot silently become a plain ad. Check both
      -- ownership and the exact published revision even on legacy World endpoints.
      CREATE FUNCTION footvers.valid_campaign(_campaign footvers.footvers_campaigns,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(SELECT 1 FROM footvers.footvers_businesses b WHERE b.id=(_campaign).business_id
          AND b.club_id=(_campaign).club_id AND b.state='approved' AND footvers.business_until(b.owner_id) IS NOT NULL
          AND (_viewer IS NULL OR NOT club.fan_network_hidden(_viewer,b.owner_id))
          AND ((_campaign).boost_revision IS NULL OR (
            (SELECT (settings->>'posts')::boolean FROM footvers.footvers_controls WHERE club_id=b.club_id)
            AND footvers.page_source(b.id,(_campaign).boost_post,(_campaign).boost_revision,_viewer))))
      $f$;
      CREATE OR REPLACE FUNCTION club.footvers_credit_matches(_placement footvers.footvers_campaigns,_invoice bytea)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $match$
        SELECT EXISTS(SELECT 1 FROM club.footvers_payment_window((_placement).club_id)
          WHERE paid_delivery_until IS NOT NULL) AND club.footvers_unreversed_credit(_placement,_invoice)
          AND footvers.valid_campaign(_placement,NULL)
      $match$;

      CREATE FUNCTION footvers.guard_campaign() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF NEW.state IN ('pending','quoted','active') AND (footvers.valid_campaign(NEW,NULL) IS NOT TRUE
          OR (TG_OP='INSERT' AND NEW.kind='ad' AND NEW.budget_cents IS NULL))
          THEN RAISE EXCEPTION 'ineligible' USING ERRCODE='42501'; END IF;
        IF NEW.budget_cents IS NOT NULL AND NEW.amount_cents IS NOT NULL AND NEW.budget_cents<>NEW.amount_cents
          THEN RAISE EXCEPTION 'budget changed' USING ERRCODE='40001'; END IF;
        RETURN NEW;
      END $f$;
      CREATE TRIGGER footvers_campaign_required BEFORE INSERT OR UPDATE OF state,amount_cents
        ON footvers.footvers_campaigns FOR EACH ROW EXECUTE FUNCTION footvers.guard_campaign();

      -- Record signed payment evidence independently. A batch can include
      -- multiple credits before its next checkpoint. Settlement and delivery
      -- still require both a complete checkpoint and current owner eligibility.

      -- Give advertisers a clean slot after withdrawing a post. Removing only
      -- the page association leaves the original personal post untouched.
      CREATE FUNCTION footvers.detach_source() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        UPDATE footvers.page_posts SET detached_at=clock_timestamp()
          WHERE post_id=OLD.id AND detached_at IS NULL;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_remove_page_post AFTER UPDATE ON club.fan_community_posts FOR EACH ROW
        WHEN (OLD.revision IS DISTINCT FROM NEW.revision OR NEW.deleted_at IS NOT NULL
          OR NEW.publication_state<>'published' OR NEW.audience<>'public' OR NEW.published_revision IS DISTINCT FROM NEW.revision)
        EXECUTE FUNCTION footvers.detach_source();
      CREATE FUNCTION footvers.stop_boost() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        UPDATE footvers.footvers_campaigns SET state='revoked',revision=revision+1,updated_at=clock_timestamp()
          WHERE business_id=OLD.business_id AND boost_post=OLD.post_id AND boost_revision=OLD.post_revision
            AND (state IN ('pending','quoted') OR (state='active' AND expires_at>clock_timestamp()));
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_end_boost AFTER UPDATE OF detached_at ON footvers.page_posts
        FOR EACH ROW WHEN (OLD.detached_at IS NULL AND NEW.detached_at IS NOT NULL) EXECUTE FUNCTION footvers.stop_boost();
      """;

    private const string Commerce = """
      CREATE OR REPLACE FUNCTION club.footvers_request_page(_club text,_owner uuid,_action text,_body jsonb,
        _listings boolean,_ads boolean) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $create$
      DECLARE key_id uuid:=(_body->>'id')::uuid; page footvers.footvers_businesses%ROWTYPE;
        campaign footvers.footvers_campaigns%ROWTYPE; kind_name text:=_body->>'kind';
      BEGIN
        IF footvers.business_until(_owner) IS NULL THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _action IS DISTINCT FROM 'business' AND NOT (_listings OR _ads) THEN RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
        IF _action='business' THEN
          SELECT * INTO page FROM footvers.footvers_businesses WHERE club_id=_club AND id=key_id FOR UPDATE;
          IF FOUND THEN
            IF page.owner_id=_owner AND page.name=_body->>'name' AND page.address=_body->>'address'
              AND page.description=_body->>'description' AND page.category=_body->>'category'
              AND page.latitude=(_body->>'latitude')::double precision AND page.longitude=(_body->>'longitude')::double precision
            THEN RETURN false; END IF;
            RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
          END IF;
          IF (SELECT count(*) FROM footvers.footvers_businesses WHERE club_id=_club AND owner_id=_owner
            AND (state IN ('pending','approved') OR created_at>clock_timestamp()-interval '24 hours'))>=3
          THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
          INSERT INTO footvers.footvers_businesses(id,club_id,owner_id,name,address,description,category,latitude,longitude)
            VALUES(key_id,_club,_owner,_body->>'name',_body->>'address',_body->>'description',_body->>'category',
              (_body->>'latitude')::double precision,(_body->>'longitude')::double precision);
          RETURN true;
        END IF;
        IF _action IS DISTINCT FROM 'campaign'
          OR (kind_name='ad' AND coalesce((_body->>'budget_cents')::integer,0) NOT BETWEEN 1 AND 10000000)
          OR (kind_name='listing' AND _body->>'budget_cents' IS NOT NULL)
          OR ((_body->>'post_id' IS NULL)<>(_body->>'post_revision' IS NULL)) OR
          (CASE kind_name WHEN 'ad' THEN _ads WHEN 'listing' THEN _listings ELSE false END) IS NOT TRUE
          THEN RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
        SELECT * INTO page FROM footvers.footvers_businesses
          WHERE club_id=_club AND id=(_body->>'business_id')::uuid AND owner_id=_owner AND state='approved' FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO campaign FROM footvers.footvers_campaigns WHERE club_id=_club AND id=key_id FOR UPDATE;
        IF FOUND THEN
          IF campaign.business_id=page.id AND campaign.kind=kind_name AND campaign.copy=_body->>'copy'
            AND campaign.budget_cents IS NOT DISTINCT FROM (_body->>'budget_cents')::integer
            AND campaign.boost_post IS NOT DISTINCT FROM (_body->>'post_id')::uuid
            AND campaign.boost_revision IS NOT DISTINCT FROM (_body->>'post_revision')::integer
            AND campaign.days=(_body->>'days')::integer THEN RETURN false; END IF;
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        IF EXISTS(SELECT 1 FROM footvers.footvers_campaigns WHERE club_id=_club AND business_id=page.id AND kind=kind_name
           AND (state IN ('pending','quoted') OR (state='active' AND expires_at>clock_timestamp())))
          THEN RAISE EXCEPTION 'existing placement' USING ERRCODE='40001'; END IF;
        IF (SELECT count(*) FROM footvers.footvers_campaigns WHERE club_id=_club AND business_id=page.id
             AND created_at>=clock_timestamp()-interval '24 hours')>=8
          THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
        INSERT INTO footvers.footvers_campaigns(id,club_id,business_id,kind,copy,days,budget_cents,boost_post,boost_revision)
          VALUES(key_id,_club,page.id,kind_name,_body->>'copy',(_body->>'days')::integer,
            (_body->>'budget_cents')::integer,(_body->>'post_id')::uuid,(_body->>'post_revision')::integer);
        RETURN true;
      END $create$;
      """;

    private const string Catalog = """
      CREATE OR REPLACE FUNCTION club.footvers_pages(_club text,_viewer uuid,_listings boolean,_ads boolean)
      RETURNS jsonb LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $pages$
        WITH catalog AS (
          SELECT b.*,coalesce(b.owner_id=_viewer,false) mine,coalesce(_viewer IS NULL OR b.owner_id=_viewer,false) managing
          FROM footvers.footvers_businesses b WHERE b.club_id=_club AND
            (_viewer IS NULL OR b.owner_id=_viewer OR (b.state='approved' AND club.fan_network_active(b.owner_id)
              AND NOT club.fan_network_hidden(_viewer,b.owner_id)))
        ), cards AS (
          SELECT b.*,shown.items,shown.awaiting,shown.modified FROM catalog b
          CROSS JOIN LATERAL (
            SELECT coalesce(jsonb_agg(jsonb_build_object('id',c.id,'kind',c.kind,'copy',
              CASE WHEN c.boost_revision IS NOT NULL AND footvers.page_source(b.id,c.boost_post,c.boost_revision,_viewer)
                THEN coalesce((SELECT nullif(left(btrim(regexp_replace(p.body,'[[:cntrl:]]+',' ','g')),200),'')
                  FROM club.fan_community_posts p WHERE p.id=c.boost_post AND p.author_id=b.owner_id
                    AND p.revision=c.boost_revision),c.copy) ELSE c.copy END,'days',c.days,
              'state',CASE WHEN c.state='active' AND c.expires_at<=clock_timestamp() THEN 'expired' ELSE c.state END,
              'revision',c.revision,'amount_cents',CASE WHEN b.managing THEN c.amount_cents END,
              'budget_cents',CASE WHEN b.managing THEN c.budget_cents END,
              'post_id',CASE WHEN b.managing THEN c.boost_post END,
              'post_revision',CASE WHEN b.managing THEN c.boost_revision END,
              'expires_at',c.expires_at,'sponsored',c.live) ORDER BY c.updated_at DESC,c.id),'[]'::jsonb) items,
              bool_or(c.state IN ('pending','quoted')) awaiting,max(c.updated_at) modified
            FROM (
              SELECT p.*,coalesce(b.state='approved' AND p.state='active' AND s.campaign_id IS NOT NULL
                AND club.footvers_credit_matches(p,s.invoice_digest) AND footvers.valid_campaign(p,_viewer)
                AND p.starts_at<=clock_timestamp() AND p.expires_at>clock_timestamp()
                AND CASE p.kind WHEN 'ad' THEN _ads ELSE _listings END,false) live
              FROM footvers.footvers_campaigns p LEFT JOIN club.footvers_settlements s
                ON s.club_id=p.club_id AND s.campaign_id=p.id AND s.amount_cents=p.amount_cents
              WHERE p.business_id=b.id AND p.club_id=_club
              -- One open campaign per kind. Keep these before recent history
              -- so that old records cannot crowd out revocation or settlement.
              ORDER BY (p.state IN ('pending','quoted') OR
                p.state='active' AND p.expires_at>statement_timestamp()) DESC,p.updated_at DESC,p.id LIMIT 30
            ) c WHERE b.managing OR c.live
          ) shown WHERE b.managing OR jsonb_array_length(shown.items)>0
          ORDER BY b.mine DESC,(b.state='pending' OR coalesce(shown.awaiting,false)) DESC,
            greatest(b.updated_at,shown.modified) DESC,b.id LIMIT 200
        )
        SELECT coalesce(jsonb_agg(jsonb_build_object('id',id,'name',name,'address',address,'description',description,
          'category',category,'latitude',latitude,'longitude',longitude,'state',state,'revision',revision,
          'mine',mine,'campaigns',items) ORDER BY mine DESC,(state='pending' OR coalesce(awaiting,false)) DESC,
          greatest(updated_at,modified) DESC,id),'[]'::jsonb) FROM cards
      $pages$;
      """;

    private const string Publishing = """
      CREATE FUNCTION footvers.placement_live(_campaign footvers.footvers_campaigns,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT (_campaign).state='active' AND (_campaign).starts_at<=clock_timestamp()
          AND (_campaign).expires_at>clock_timestamp() AND EXISTS(
            SELECT 1 FROM club.footvers_settlements s JOIN footvers.footvers_controls t ON t.club_id=s.club_id
            WHERE s.campaign_id=(_campaign).id AND s.club_id=(_campaign).club_id AND s.currency='EUR'
              AND s.amount_cents=(_campaign).amount_cents AND club.footvers_credit_matches(_campaign,s.invoice_digest)
              AND (t.settings->>CASE WHEN (_campaign).kind='ad' THEN 'ads' ELSE 'paid_listings' END)::boolean)
          AND footvers.valid_campaign(_campaign,_viewer)
      $f$;
      CREATE FUNCTION footvers.page_visible(_page uuid,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT club.fan_network_active(_viewer) AND EXISTS(SELECT 1 FROM footvers.footvers_businesses b
          WHERE b.id=_page AND b.state='approved' AND b.club_id='lefteria_fc' AND b.owner_id<>_viewer
          AND footvers.business_until(b.owner_id) IS NOT NULL AND NOT club.fan_network_hidden(_viewer,b.owner_id)
          AND (EXISTS(SELECT 1 FROM footvers.directory_opt_ins o WHERE o.business_id=b.id)
            OR EXISTS(SELECT 1 FROM footvers.footvers_campaigns c WHERE c.business_id=b.id AND c.state='active'
              AND footvers.placement_live(c,_viewer))))
      $f$;
      CREATE FUNCTION footvers.page_feed(_viewer uuid,_page uuid,_available boolean,_offset integer) RETURNS jsonb
      LANGUAGE plpgsql STABLE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE b footvers.footvers_businesses%ROWTYPE; own boolean; can_manage boolean;
      BEGIN
        SELECT * INTO b FROM footvers.footvers_businesses WHERE id=_page AND club_id='lefteria_fc' AND state='approved';
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        own:=b.owner_id=_viewer;
        can_manage:=own AND footvers.business_until(_viewer) IS NOT NULL;
        IF (_available AND NOT can_manage) OR (NOT own AND NOT footvers.page_visible(_page,_viewer))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        RETURN (
          WITH batch AS MATERIALIZED (
            SELECT p.id,p.published_at FROM club.fan_community_posts p
              LEFT JOIN footvers.page_posts a ON a.post_id=p.id AND a.detached_at IS NULL
              WHERE p.author_id=b.owner_id AND NOT p.is_story AND p.published_at<=statement_timestamp()
                AND p.deleted_at IS NULL AND p.audience='public' AND p.publication_state='published'
                AND (CASE WHEN _available THEN a.post_id IS NULL
                  ELSE a.business_id=b.id AND a.post_revision=p.revision END)
                AND club.fan_social_open_source(_viewer,p)
                AND (own OR club.fan_social_topic_allowed(_viewer,p.body))
              ORDER BY p.published_at DESC,p.id OFFSET _offset LIMIT 21
          ), shown AS (SELECT * FROM batch ORDER BY published_at DESC,id LIMIT 20)
          SELECT jsonb_build_object('business_id',b.id,'name',b.name,'owned',own,'eligible',can_manage,
            'listed',EXISTS(SELECT 1 FROM footvers.directory_opt_ins WHERE business_id=b.id),
            'items',coalesce(jsonb_agg(club.fan_social_post_view(p,_viewer) ORDER BY s.published_at DESC,s.id),'[]'::jsonb),
            'next_offset',CASE WHEN (SELECT count(*) FROM batch)>20 THEN _offset+20 END)
            FROM shown s JOIN club.fan_community_posts p ON p.id=s.id
        );
      END $f$;
      CREATE FUNCTION footvers.publish(_owner uuid,_page uuid,_body jsonb,_boost boolean) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE pid uuid:=(_body->>'post_id')::uuid; rev integer:=(_body->>'revision')::int;
        want boolean:=(_body->>'attach')::boolean; source club.fan_community_posts%ROWTYPE;
      BEGIN
        PERFORM 1 FROM footvers.footvers_businesses WHERE id=_page AND club_id='lefteria_fc' AND owner_id=_owner FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF NOT _boost AND want IS FALSE THEN
          UPDATE footvers.page_posts SET detached_at=clock_timestamp()
            WHERE business_id=_page AND post_id=pid AND post_revision=rev AND detached_at IS NULL;
          IF NOT FOUND THEN RAISE EXCEPTION 'stale' USING ERRCODE='40001'; END IF;
          RETURN true;
        END IF;
        IF (NOT _boost AND want IS NOT TRUE) OR NOT EXISTS(
          SELECT 1 FROM footvers.footvers_businesses WHERE id=_page AND state='approved')
          OR footvers.business_until(_owner) IS NULL OR NOT club.footvers_enabled('lefteria_fc','posts')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO source FROM club.fan_community_posts p WHERE p.id=pid AND p.author_id=_owner AND NOT p.is_story
          AND p.revision=rev AND p.published_at<=statement_timestamp() AND club.fan_social_open_source(_owner,p) FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'stale' USING ERRCODE='40001'; END IF;
        IF _boost THEN
          IF NOT footvers.page_source(_page,pid,rev,_owner) OR NOT club.footvers_enabled('lefteria_fc','ads')
            OR (_body->>'days')::int NOT BETWEEN 1 AND 90 OR (_body->>'budget_cents')::int NOT BETWEEN 1 AND 10000000
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          -- Generate copy only from the moderated revision. Never accept extra
          -- copy, pricing, activation, timestamps or a beneficiary on this path.
          RETURN club.footvers_request_page('lefteria_fc',_owner,'campaign',
            jsonb_build_object('id',_body->>'id','business_id',_page,'kind','ad','days',(_body->>'days')::int,
              'copy','Προωθημένη δημοσίευση','post_id',pid,'post_revision',rev,
              'budget_cents',(_body->>'budget_cents')::int),false,true);
        END IF;
        INSERT INTO footvers.page_posts AS a(business_id,post_id,post_revision) VALUES(_page,pid,rev)
          ON CONFLICT(business_id,post_id) DO UPDATE SET post_revision=excluded.post_revision,detached_at=NULL,
            added_at=clock_timestamp() WHERE a.detached_at IS NOT NULL;
        RETURN FOUND;
      END $f$;
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_boosts_require_forward_recovery'; END $protect$;
      """);
}
