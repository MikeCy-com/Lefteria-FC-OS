using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228121000_FootVersAdDelivery")]
public sealed class FootVersAdDelivery : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Delivery);
        builder.Sql(Receipts);
        builder.Sql(Projection);
    }

    private const string Delivery = """
      -- Shared by the feed, World, paid-only pages, audience planner,
      -- delayed signals and attribution. Do not change the credit ledger.
      CREATE OR REPLACE FUNCTION club.footvers_credit_matches(_placement footvers.footvers_campaigns,_invoice bytea)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $match$
        SELECT NOT (_placement).owner_paused AND EXISTS(
          SELECT 1 FROM club.footvers_payment_window((_placement).club_id) WHERE paid_delivery_until IS NOT NULL)
          AND club.footvers_unreversed_credit(_placement,_invoice)
          AND footvers.valid_campaign(_placement,NULL)
          AND CASE WHEN (_placement).state='active' AND footvers.ad_personalized((_placement).audience)
            THEN footvers.ad_floor(_placement) ELSE true END
      $match$;

      -- On a served row, detail is a private delivery cycle. On a view/click
      -- row, detail is the corresponding offer id. Existing offers use NULL
      -- until the first manual resume. Keep past events and frequency caps.
      CREATE FUNCTION footvers.stamp_offer() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE source footvers.footvers_campaigns%ROWTYPE;
      BEGIN
        SELECT * INTO source FROM footvers.footvers_campaigns
          WHERE id=NEW.campaign_id AND business_id=NEW.business_id AND club_id='lefteria_fc' FOR SHARE;
        IF NOT FOUND OR source.state<>'active' OR source.owner_paused OR source.expires_at<=clock_timestamp()
          THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        IF source.kind='ad' THEN NEW.detail:=source.delivery_cycle; END IF;
        RETURN NEW;
      END $f$;
      CREATE TRIGGER footvers_offer_cycle BEFORE INSERT ON footvers.business_events
        FOR EACH ROW WHEN (NEW.action='served') EXECUTE FUNCTION footvers.stamp_offer();

      CREATE OR REPLACE FUNCTION footvers.last_placement(_viewer uuid,_page uuid,_post uuid) RETURNS uuid
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT e.campaign_id FROM footvers.business_events e
          JOIN footvers.footvers_campaigns c ON c.id=e.campaign_id AND c.business_id=e.business_id
          JOIN footvers.business_events offer ON offer.id=e.detail AND offer.action='served'
            AND offer.viewer=e.viewer AND offer.business_id=e.business_id AND offer.campaign_id=e.campaign_id
            AND offer.detail IS NOT DISTINCT FROM c.delivery_cycle
          WHERE e.business_id=_page AND e.viewer=_viewer AND e.campaign_id IS NOT NULL
            AND e.action IN ('impression','click') AND e.surface IN ('feed','world')
            AND e.happened_at>=clock_timestamp()-interval '30 minutes'
            AND (_post IS NULL OR c.boost_post=_post) AND footvers.placement_live(c,_viewer)
          ORDER BY e.happened_at DESC,e.id LIMIT 1
      $f$;
      """;

    private const string Receipts = """
      -- The same viewer and five-minute World bucket can straddle a pause.
      -- A resumed ad must issue a different receipt even in the same bucket.
      -- Only the actual viewer gets their own short-lived offer id.
      CREATE FUNCTION footvers.world_tickets(_viewer uuid,_cards jsonb) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT coalesce(jsonb_agg(CASE WHEN page->>'mine'='true' THEN page ELSE
          jsonb_set(page,'{campaigns}',(
            SELECT coalesce(jsonb_agg(CASE WHEN ad->>'kind'='ad' AND ad->>'sponsored'='true'
              THEN ad||jsonb_build_object('delivery_id',(
                SELECT e.id FROM footvers.business_events e
                  JOIN footvers.footvers_campaigns c ON c.id=e.campaign_id AND c.business_id=e.business_id
                  WHERE e.viewer=_viewer AND e.business_id=(page->>'id')::uuid AND e.campaign_id=(ad->>'id')::uuid
                    AND e.surface='world' AND e.action='served' AND e.valid_until>clock_timestamp()
                    AND e.detail IS NOT DISTINCT FROM c.delivery_cycle AND NOT c.owner_paused
                  ORDER BY e.happened_at DESC,e.id LIMIT 1))
              ELSE ad END ORDER BY ad_pos),'[]'::jsonb)
            FROM jsonb_array_elements(page->'campaigns') WITH ORDINALITY AS a(ad,ad_pos)
          )) END ORDER BY page_pos),'[]'::jsonb)
          FROM jsonb_array_elements(_cards) WITH ORDINALITY AS b(page,page_pos)
      $f$;

      DO $delivery$
      DECLARE src text;
        old_ticket text:=$a$((ticket IS NULL AND e.surface='world') OR (e.id=ticket AND e.surface='feed'))$a$;
        snapshot_key text:=$a$PERFORM footvers.world_offers(_id,content->'businesses',deadline);$a$;
        projected text:=$a$'audience',CASE WHEN b.managing THEN c.audience END,$a$;
      BEGIN
        src:=pg_get_functiondef('footvers.interaction(uuid,uuid,jsonb)'::regprocedure);
        IF strpos(src,old_ticket)=0 OR strpos(src,'footvers.placement_live(c,_viewer)')=0
          OR strpos(src,'ORDER BY e.happened_at DESC LIMIT 1;')=0
          THEN RAISE EXCEPTION 'ad_receipt_changed'; END IF;
        -- A legacy World beacon without a ticket cannot identify its cycle
        -- after a resume. A feed signal always needs the actual offer id.
        src:=replace(src,old_ticket,$patch$e.detail IS NOT DISTINCT FROM c.delivery_cycle
              AND ((ticket IS NULL AND e.surface='world' AND c.delivery_cycle IS NULL)
                OR (e.id=ticket AND e.surface IN ('feed','world')))$patch$);
        EXECUTE replace(src,'ORDER BY e.happened_at DESC LIMIT 1;','ORDER BY e.happened_at DESC LIMIT 1 FOR SHARE OF c;');

        src:=pg_get_functiondef('club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean)'::regprocedure);
        IF strpos(src,snapshot_key)=0 THEN RAISE EXCEPTION 'ad_snapshot_changed'; END IF;
        EXECUTE replace(src,snapshot_key,snapshot_key||$patch$
          IF _ads AND deadline IS NOT NULL THEN
            content:=jsonb_set(content,'{businesses}',footvers.world_tickets(_id,content->'businesses'));
          END IF;$patch$);

        src:=pg_get_functiondef('club.footvers_pages(text,uuid,boolean,boolean)'::regprocedure);
        IF strpos(src,projected)=0 OR strpos(src,'club.footvers_credit_matches(p,s.invoice_digest)')=0
          THEN RAISE EXCEPTION 'ad_catalog_changed'; END IF;
        EXECUTE replace(src,projected,projected||$patch$
          'owner_paused',b.managing AND c.state='active' AND c.owner_paused,$patch$);
      END $delivery$;
      """;

    private const string Projection = """
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $check$ BEGIN
        IF NOT EXISTS(SELECT 1 FROM pg_trigger WHERE tgrelid='footvers.business_events'::regclass
          AND tgname='footvers_offer_cycle' AND tgenabled IN ('O','A') AND NOT tgisinternal)
          OR strpos(pg_get_functiondef('footvers.interaction(uuid,uuid,jsonb)'::regprocedure),'c.delivery_cycle IS NULL')=0
          THEN RAISE EXCEPTION 'ad_delivery_unavailable'; END IF;
      END $check$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'ad_delivery_requires_forward_recovery'; END $protect$;
      """);
}
