namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FootVersAdFunds
{
    private const string Delivery = """
      CREATE FUNCTION footvers.placement_eligible(_campaign footvers.footvers_campaigns,_viewer uuid)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT (_campaign).state='active' AND (_campaign).starts_at<=clock_timestamp()
          AND (_campaign).expires_at>clock_timestamp() AND NOT (_campaign).owner_paused
          AND footvers.valid_campaign(_campaign,_viewer) AND
          CASE WHEN (_campaign).cap_cents IS NOT NULL THEN
            club.footvers_enabled((_campaign).club_id,'ads')
            AND NOT (SELECT held FROM footvers.ad_wallet((_campaign).business_id))
            AND (NOT footvers.ad_personalized((_campaign).audience) OR footvers.ad_floor(_campaign))
          ELSE EXISTS(
            SELECT 1 FROM club.footvers_settlements s JOIN footvers.footvers_controls t ON t.club_id=s.club_id
            WHERE s.campaign_id=(_campaign).id AND s.club_id=(_campaign).club_id AND s.currency='EUR'
              AND s.amount_cents=(_campaign).amount_cents AND club.footvers_credit_matches(_campaign,s.invoice_digest)
              AND (t.settings->>CASE WHEN (_campaign).kind='ad' THEN 'ads' ELSE 'paid_listings' END)::boolean)
          END
      $f$;

      CREATE OR REPLACE FUNCTION footvers.placement_live(_campaign footvers.footvers_campaigns,_viewer uuid)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT ((_campaign).cap_cents IS NULL OR (_campaign).funded_cents>(_campaign).spent_cents)
          AND footvers.placement_eligible(_campaign,_viewer)
      $f$;

      -- A click can arrive just after its view used the last funded cent.
      -- Keep the receipt valid for that viewer, without offering another view.
      CREATE FUNCTION footvers.paid_view(_campaign footvers.footvers_campaigns,_viewer uuid,_ticket uuid)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT footvers.placement_eligible(_campaign,_viewer) AND EXISTS(
          SELECT 1 FROM footvers.ad_debits d JOIN footvers.business_events e ON e.id=d.offer_id
            WHERE e.id=_ticket AND d.campaign_id=(_campaign).id AND e.viewer=_viewer
              AND e.action='served' AND e.detail=(_campaign).delivery_cycle)
      $f$;

      -- Both surfaces and click-first opens use the same receipt. An AFTER
      -- INSERT trigger runs only if deduplication actually accepted the view.
      -- Locking and the final conditional UPDATE protect the last funded cent.
      CREATE FUNCTION footvers.charge_impression() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE ad footvers.footvers_campaigns%ROWTYPE;
      BEGIN
        SELECT * INTO STRICT ad FROM footvers.footvers_campaigns
          WHERE id=NEW.campaign_id AND business_id=NEW.business_id FOR UPDATE;
        IF ad.cap_cents IS NULL THEN RETURN NULL; END IF;
        IF footvers.placement_live(ad,NEW.viewer) IS NOT TRUE OR NOT EXISTS(
          SELECT 1 FROM footvers.business_events e JOIN footvers.footvers_businesses b ON b.id=e.business_id
          WHERE e.id=NEW.detail AND e.viewer=NEW.viewer AND e.viewer<>b.owner_id AND e.business_id=ad.business_id
            AND e.campaign_id=ad.id AND e.action='served' AND e.surface=NEW.surface
            AND e.detail=ad.delivery_cycle AND e.valid_until>clock_timestamp())
          THEN RAISE EXCEPTION 'expired' USING ERRCODE='40001'; END IF;
        INSERT INTO footvers.ad_debits(offer_id,business_id,campaign_id,happened_at,amount_cents)
          VALUES(NEW.detail,ad.business_id,ad.id,NEW.happened_at,1) ON CONFLICT DO NOTHING;
        IF NOT FOUND THEN RAISE EXCEPTION 'duplicate view' USING ERRCODE='40001'; END IF;
        UPDATE footvers.footvers_campaigns SET spent_cents=spent_cents+1 WHERE id=ad.id
          AND state='active' AND NOT owner_paused AND expires_at>clock_timestamp() AND spent_cents<funded_cents;
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_charge_impression AFTER INSERT ON footvers.business_events FOR EACH ROW
        WHEN (NEW.action='impression' AND NEW.campaign_id IS NOT NULL AND NEW.surface IN ('feed','world'))
        EXECUTE FUNCTION footvers.charge_impression();

      DO $delivery$
      DECLARE src text; anchor text;
      BEGIN
        src:=pg_get_functiondef('footvers.interaction(uuid,uuid,jsonb)'::regprocedure);
        anchor:='IF cid IS NOT NULL THEN';
        IF strpos(src,anchor)=0 OR strpos(src,'FOR SHARE OF c;')=0 OR strpos(src,'e.detail IS NOT DISTINCT FROM c.delivery_cycle')=0
          THEN RAISE EXCEPTION 'ad_receipt_changed'; END IF;
        src:=replace(src,anchor,anchor||$patch$
          IF current_setting('transaction_isolation')<>'read committed' THEN
            RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id='lefteria_fc' FOR SHARE;
          PERFORM 1 FROM footvers.footvers_businesses WHERE id=_page AND club_id='lefteria_fc' FOR UPDATE;
        $patch$);
        src:=replace(src,'footvers.placement_live(c,_viewer)',$patch$(footvers.placement_live(c,_viewer)
            OR (requested='click' AND footvers.paid_view(c,_viewer,e.id)))$patch$);
        EXECUTE replace(src,'FOR SHARE OF c;','FOR UPDATE OF c;');

        src:=pg_get_functiondef('footvers.last_placement(uuid,uuid,uuid)'::regprocedure);
        anchor:='footvers.placement_live(c,_viewer)';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_attribution_changed'; END IF;
        EXECUTE replace(src,anchor,'('||anchor||' OR footvers.paid_view(c,_viewer,offer.id))');

        src:=pg_get_functiondef('footvers.page_visible(uuid,uuid)'::regprocedure);
        anchor:='(EXISTS(SELECT 1 FROM footvers.directory_opt_ins';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_page_changed'; END IF;
        EXECUTE replace(src,anchor,'(footvers.last_placement(_viewer,_page,NULL) IS NOT NULL OR EXISTS('
          ||'SELECT 1 FROM footvers.directory_opt_ins');

        src:=pg_get_functiondef('footvers.stamp_offer()'::regprocedure);
        anchor:='IF source.kind=''ad'' THEN';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_offer_changed'; END IF;
        EXECUTE replace(src,anchor,anchor||$patch$
          IF footvers.placement_live(source,NEW.viewer) IS NOT TRUE THEN
            RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        $patch$);

        -- Only funded budget can affect priority or competition estimates.
        src:=pg_get_functiondef('footvers.sponsored(uuid,timestamptz)'::regprocedure);
        anchor:='JOIN club.footvers_settlements s ON s.club_id=c.club_id AND s.campaign_id=c.id AND s.amount_cents=c.amount_cents';
        IF strpos(src,anchor)=0 OR strpos(src,'c.days/s.amount_cents')=0 OR strpos(src,'footvers.placement_live(c,_viewer)')=0
          THEN RAISE EXCEPTION 'ad_feed_changed'; END IF;
        EXECUTE replace(replace(src,anchor,''),'c.days/s.amount_cents','c.days/nullif(c.funded_cents,0)');
      END $delivery$;
      """;

    private const string Reports = """
      -- Private owner and reviewer data only. Do not expose deposits, wallet
      -- state, staff, billing references or targeting details to viewers.
      CREATE FUNCTION footvers.ad_money(_ad footvers.footvers_campaigns) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('available_cents',w.available,'funds_held',w.held,
          'unit_cost_cents',CASE WHEN (_ad).cap_cents IS NOT NULL THEN 1 END) ||
          CASE WHEN (_ad).cap_cents IS NULL THEN '{}'::jsonb ELSE
            jsonb_build_object('budget_cents',(_ad).cap_cents,'spend_cents',(_ad).spent_cents,
              'reserved_cents',footvers.ad_reserved(_ad),'funding_received',payment.received IS NOT NULL,
              'funding_due_cents',coalesce(payment.received,CASE
                WHEN (_ad).state='pending' THEN greatest(0,(_ad).cap_cents-w.available)
                WHEN (_ad).state='quoted' OR ((_ad).state='active' AND (_ad).expires_at>clock_timestamp())
                  THEN (_ad).cap_cents-(_ad).funded_cents ELSE 0 END)) END
          FROM footvers.ad_wallet((_ad).business_id) w
            CROSS JOIN LATERAL (SELECT footvers.ad_received((_ad).id) AS received) payment
      $f$;

      DO $projection$
      DECLARE src text; anchor text;
      BEGIN
        src:=pg_get_functiondef('club.footvers_pages(text,uuid,boolean,boolean)'::regprocedure);
        anchor:='s.campaign_id IS NOT NULL';
        IF strpos(src,anchor)=0 OR strpos(src,'club.footvers_credit_matches(p,s.invoice_digest)')=0
          OR strpos(src,'''sponsored'',c.live) ORDER BY')=0 OR strpos(src,'''campaigns'',items) ORDER BY')=0
          THEN RAISE EXCEPTION 'ad_catalog_changed'; END IF;
        IF strpos(src,'WHERE p.business_id=b.id AND p.club_id=_club')<=strpos(src,anchor)
          THEN RAISE EXCEPTION 'ad_catalog_scope_changed'; END IF;
        src:=left(src,strpos(src,anchor)-1)||$patch$footvers.placement_live(p,_viewer)
            AND CASE p.kind WHEN 'ad' THEN _ads ELSE _listings END,false) live
            FROM footvers.footvers_campaigns p
          $patch$||substr(src,strpos(src,'WHERE p.business_id=b.id AND p.club_id=_club'));
        src:=replace(src,'SELECT p.*,coalesce(b.state=', $patch$SELECT p.*,CASE WHEN b.managing AND p.cap_cents IS NOT NULL
            THEN footvers.ad_money(p)-ARRAY['available_cents','funds_held','unit_cost_cents'] ELSE '{}'::jsonb END AS money,
            coalesce(b.state=$patch$);
        src:=replace(src,'''sponsored'',c.live) ORDER BY','''sponsored'',c.live)||c.money ORDER BY');
        EXECUTE replace(src,'''campaigns'',items) ORDER BY',$patch$'campaigns',items) ||
          CASE WHEN managing THEN (SELECT jsonb_build_object('available_cents',w.available,'funds_held',w.held)
            FROM footvers.ad_wallet(cards.id) w) ELSE '{}'::jsonb END ORDER BY$patch$);

        src:=pg_get_functiondef('footvers.ad_results(footvers.footvers_campaigns)'::regprocedure);
        anchor:='),0) AS spend';
        IF strpos(src,anchor)=0 OR strpos(src,'SELECT coalesce((')=0 THEN RAISE EXCEPTION 'ad_results_changed'; END IF;
        src:=replace(src,'SELECT coalesce((','SELECT CASE WHEN (_ad).cap_cents IS NOT NULL THEN (_ad).spent_cents ELSE coalesce((');
        EXECUTE replace(src,anchor,'),0) END AS spend');

        src:=pg_get_functiondef('footvers.ad_report(uuid,footvers.footvers_campaigns)'::regprocedure);
        anchor:='||footvers.ad_results(_ad)';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_report_changed'; END IF;
        EXECUTE replace(src,anchor,anchor||'||footvers.ad_money(_ad)');

        -- Historical fixed settlement spend plus actual metered delivery in
        -- the selected window, once per page, source post or campaign.
        src:=pg_get_functiondef('footvers.metrics(uuid,uuid,uuid,timestamptz)'::regprocedure);
        anchor:='''spend_cents'',coalesce((';
        IF strpos(src,anchor)=0 OR strpos(src,'s.verified_at>=_since')=0 THEN RAISE EXCEPTION 'ad_metrics_changed'; END IF;
        EXECUTE replace(src,anchor,$patch$'spend_cents',coalesce((
          SELECT sum(d.amount_cents) FROM footvers.ad_debits d
            JOIN footvers.footvers_campaigns c ON c.id=d.campaign_id AND c.business_id=d.business_id
            WHERE d.business_id=_page AND d.happened_at>=_since AND (_post IS NULL OR c.boost_post=_post)
              AND (_ad IS NULL OR d.campaign_id=_ad)),0)+coalesce(($patch$);
      END $projection$;
      """;
}
