namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FootVersAdPricing
{
    private const string Statements = """
      -- Daily spend is derived from immutable, successfully billed offers.
      -- It survives deletion of analytics and never stores a viewer identity.
      CREATE TABLE footvers.ad_daily(
        business_id uuid NOT NULL,campaign_id uuid NOT NULL,day date NOT NULL,
        unit_cost_cents integer NOT NULL, impressions integer NOT NULL CHECK(impressions>0),
        amount_cents integer NOT NULL CHECK(amount_cents=impressions*unit_cost_cents),
        PRIMARY KEY(campaign_id,day),
        FOREIGN KEY(business_id,campaign_id) REFERENCES footvers.footvers_campaigns(business_id,id),
        FOREIGN KEY(campaign_id,unit_cost_cents) REFERENCES footvers.footvers_campaigns(id,unit_cost_cents)
      );
      ALTER TABLE footvers.ad_daily ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.ad_daily FROM PUBLIC;
      CREATE INDEX footvers_daily_page ON footvers.ad_daily(business_id,day DESC,campaign_id);
      INSERT INTO footvers.ad_daily
        SELECT business_id,campaign_id,(happened_at AT TIME ZONE 'Asia/Nicosia')::date,amount_cents,
          count(*)::int,sum(amount_cents)::int FROM footvers.ad_debits GROUP BY 1,2,3,4;
      CREATE FUNCTION footvers.add_daily_spend() RETURNS trigger LANGUAGE plpgsql
      SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        INSERT INTO footvers.ad_daily AS d(business_id,campaign_id,day,unit_cost_cents,impressions,amount_cents)
          VALUES(NEW.business_id,NEW.campaign_id,(NEW.happened_at AT TIME ZONE 'Asia/Nicosia')::date,
            NEW.amount_cents,1,NEW.amount_cents)
          ON CONFLICT(campaign_id,day) DO UPDATE SET impressions=d.impressions+1,
            amount_cents=d.amount_cents+excluded.amount_cents;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_day_spend AFTER INSERT ON footvers.ad_debits
        FOR EACH ROW EXECUTE FUNCTION footvers.add_daily_spend();

      CREATE FUNCTION footvers.deposit_item(_request uuid) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('request_id',t.id,'business_id',t.business_id,'business_name',b.name,
          'amount_cents',t.amount_cents,'method',t.method,'status',t.status,
          'requested_at',t.requested_at,'paid_at',r.occurred_at)
        FROM footvers.deposit_requests t JOIN footvers.footvers_businesses b ON b.id=t.business_id
          LEFT JOIN footvers.deposit_credits r ON r.request_id=t.id WHERE t.id=_request
      $f$;

      -- Historical fixed-price ads count only with matching, unreversed
      -- cash evidence. Apply the same rules as the campaign report.
      CREATE FUNCTION footvers.legacy_ad_expenses(_page uuid)
      RETURNS TABLE(campaign_id uuid,amount_cents integer,verified_at timestamptz)
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT s.campaign_id,s.amount_cents,s.verified_at FROM club.footvers_settlements s
          JOIN footvers.footvers_campaigns c ON c.id=s.campaign_id AND c.club_id=s.club_id
          JOIN club.footvers_payment_credits r ON r.campaign_id=c.id AND r.club_id=c.club_id
            AND r.business_id=c.business_id AND r.invoice_digest=s.invoice_digest AND r.days=c.days
            AND r.kind=c.kind AND r.amount_cents=s.amount_cents AND r.currency=s.currency
          WHERE c.business_id=_page AND c.cap_cents IS NULL AND c.kind='ad' AND s.amount_cents=c.amount_cents
            AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals v
              WHERE v.club_id=r.club_id AND v.payment_digest=r.payment_digest)
      $f$;

      -- Separate cash movements from spend. A reservation, a release or a
      -- move from available to reserved is neither a payment nor an expense.
      CREATE FUNCTION footvers.ad_statement(_page uuid,_filter text,_before text) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH receipts AS (
          SELECT 'top_up'::text AS kind,t.status,t.amount_cents,coalesce(r.occurred_at,t.requested_at) AS occurred_at,
            t.method,NULL::uuid AS campaign_id,t.id AS request_id,NULL::integer AS quote_revision,
            t.verified_at,r.payment_digest,t.club_id
          FROM footvers.deposit_requests t LEFT JOIN footvers.deposit_credits r ON r.request_id=t.id
          WHERE t.business_id=_page
          UNION ALL
          SELECT 'campaign_payment',CASE WHEN coalesce(f.verified_at,s.verified_at) IS NULL
              THEN 'received' ELSE 'verified' END,r.amount_cents,r.occurred_at,'unknown',r.campaign_id,
            NULL,r.quote_revision,coalesce(f.verified_at,s.verified_at),r.payment_digest,r.club_id
          FROM club.footvers_payment_credits r LEFT JOIN footvers.ad_funding f
            ON f.campaign_id=r.campaign_id AND f.quote_revision=r.funding_revision
          LEFT JOIN club.footvers_settlements s ON s.campaign_id=r.campaign_id AND s.invoice_digest=r.invoice_digest
          WHERE r.business_id=_page AND r.kind='ad'
        ), payments AS (
          SELECT r.kind,CASE WHEN v.occurred_at IS NULL THEN r.status ELSE 'reversed' END AS status,
            r.amount_cents,r.occurred_at,r.method,r.campaign_id,r.request_id,r.quote_revision,r.verified_at,
            v.occurred_at AS reversed_at
          FROM receipts r LEFT JOIN club.footvers_payment_reversals v
            ON v.club_id=r.club_id AND v.payment_digest=r.payment_digest
        ), history AS (
          SELECT kind,status,amount_cents,occurred_at,method,campaign_id,request_id,quote_revision,verified_at,
            NULL::integer AS impressions,NULL::integer AS unit_cost_cents FROM payments WHERE _filter<>'spending'
          UNION ALL
          SELECT 'reversal','reversed',amount_cents,reversed_at,method,campaign_id,request_id,quote_revision,
            NULL,NULL,NULL FROM payments WHERE reversed_at IS NOT NULL AND _filter<>'spending'
          UNION ALL
          SELECT 'spend','spent',amount_cents,day::timestamp AT TIME ZONE 'Asia/Nicosia','unknown',
            campaign_id,NULL,NULL,NULL,impressions,unit_cost_cents FROM footvers.ad_daily
            WHERE business_id=_page AND _filter<>'payments'
          UNION ALL
          SELECT 'legacy_spend','spent',s.amount_cents,s.verified_at,'unknown',s.campaign_id,NULL,NULL,
            s.verified_at,NULL,NULL FROM footvers.legacy_ad_expenses(_page) s WHERE _filter<>'payments'
        ), keyed AS (
          SELECT h.*,(to_char(occurred_at AT TIME ZONE 'UTC','YYYYMMDDHH24MISSUS')||'.'||kind||'.'||
            coalesce(campaign_id,request_id)::text||'.'||coalesce(quote_revision,0)::text) COLLATE "C" AS cursor
            FROM history h
        ), batch AS (
          SELECT * FROM keyed WHERE _before IS NULL OR cursor<_before ORDER BY cursor DESC LIMIT 26
        ), display AS (SELECT * FROM batch ORDER BY cursor DESC LIMIT 25)
        SELECT jsonb_build_object('entries',coalesce(jsonb_agg(to_jsonb(d)-'cursor' ORDER BY cursor DESC),'[]'::jsonb),
          'next_before',CASE WHEN (SELECT count(*) FROM batch)>25 THEN min(cursor) END) FROM display d
      $f$;

      CREATE FUNCTION footvers.wallet_details(_page uuid,_owner uuid,_filter text,_before text) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH totals AS (
          SELECT coalesce(sum(footvers.ad_reserved(c)),0) AS reserved,
            coalesce(sum(CASE WHEN c.cap_cents IS NOT NULL THEN c.spent_cents ELSE s.amount_cents END),0) AS spent
          FROM footvers.footvers_campaigns c LEFT JOIN footvers.legacy_ad_expenses(_page) s ON s.campaign_id=c.id
          WHERE c.business_id=_page AND c.kind='ad'
        )
        SELECT jsonb_build_object('business_id',b.id,'available_cents',w.available,'reserved_cents',t.reserved,
          'spend_cents',t.spent,'funds_held',w.held,'shortfall_cents',w.shortfall,'unit_cost_cents',p.unit_cost_cents,
          'bank_transfer',m.bank_transfer,'card',m.card,'pending',footvers.deposit_item(d.id),
          'can_top_up',coalesce(d.id IS NULL AND b.state='approved' AND (m.bank_transfer OR m.card)
            AND club.footvers_enabled(b.club_id,'ads') AND footvers.business_until(_owner) IS NOT NULL,false))
          ||footvers.ad_statement(b.id,_filter,_before)
        FROM footvers.footvers_businesses b JOIN club.footvers_method_policy m ON m.club_id=b.club_id
          JOIN footvers.ad_tariff p ON p.club_id=b.club_id
          LEFT JOIN footvers.deposit_requests d ON d.business_id=b.id AND d.status IN ('awaiting','received')
          CROSS JOIN LATERAL footvers.ad_position(b.id) w CROSS JOIN totals t WHERE b.id=_page AND b.owner_id=_owner
      $f$;
      """;

    private const string Members = """
      CREATE FUNCTION club.footvers_wallet(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE page uuid; ref uuid; fields text[]; cents int; method_name text; approved boolean;
        prior footvers.deposit_requests%ROWTYPE;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
            AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        fields:=CASE _kind
          WHEN 'ad-wallet' THEN ARRAY['business_id','filter','before']
          WHEN 'ad-top-up' THEN ARRAY['business_id','request_id','amount_cents','method']
          WHEN 'ad-top-up-cancel' THEN ARRAY['business_id','request_id'] END;
        IF fields IS NULL OR jsonb_typeof(_body) IS DISTINCT FROM 'object' OR octet_length(_body::text)>1024
          OR NOT (_body ?& fields) OR _body-fields<>'{}'::jsonb OR EXISTS(
            SELECT 1 FROM jsonb_each(_body) e WHERE jsonb_typeof(e.value)<>CASE
              WHEN e.key='amount_cents' THEN 'number' WHEN e.key='before' AND e.value='null'::jsonb THEN 'null'
              ELSE 'string' END)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        page:=(_body->>'business_id')::uuid;
        IF _kind='ad-wallet' THEN
          IF (_body->>'filter') NOT IN ('all','payments','spending')
            OR (_body->>'before') COLLATE "C" !~ '^[A-Za-z0-9._-]{1,120}$'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          IF club.fan_network_active(_id) IS NOT TRUE OR NOT EXISTS(SELECT 1 FROM footvers.footvers_businesses
            WHERE id=page AND club_id=_club AND owner_id=_id)
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          RETURN footvers.wallet_details(page,_id,_body->>'filter',_body->>'before');
        END IF;
        ref:=(_body->>'request_id')::uuid;
        IF ref='00000000-0000-0000-0000-000000000000' OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/commerce/'||_id::text,0));
        IF _kind='ad-top-up' THEN
          method_name:=_body->>'method';
          IF method_name NOT IN ('bank_transfer','card') OR (_body->>'amount_cents') COLLATE "C" !~ '^[1-9][0-9]{0,7}$'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          cents:=(_body->>'amount_cents')::integer;
          IF cents>10000000 THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||_id::text,0));
          PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=_club FOR SHARE;
          PERFORM 1 FROM club.footvers_method_policy WHERE club_id=_club FOR SHARE;
        END IF;
        SELECT state='approved' INTO approved FROM footvers.footvers_businesses
          WHERE id=page AND club_id=_club AND owner_id=_id FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO prior FROM footvers.deposit_requests WHERE id=ref AND business_id=page FOR UPDATE;
        IF _kind='ad-top-up-cancel' THEN
          IF prior.status='cancelled' THEN RETURN jsonb_build_object('updated',true); END IF;
          UPDATE footvers.deposit_requests SET status='cancelled'
            WHERE id=ref AND business_id=page AND status='awaiting';
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        ELSE
          IF prior.id IS NOT NULL THEN
            IF prior.method=method_name AND prior.amount_cents=cents AND prior.status IN ('awaiting','received','verified')
              THEN RETURN jsonb_build_object('updated',true); END IF;
            RAISE EXCEPTION 'refresh' USING ERRCODE='40001';
          END IF;
          -- Current paid eligibility includes a fresh checkpoint. A page
          -- with a deficit can restore coverage while delivery stays held.
          IF NOT approved OR club.fan_network_active(_id) IS NOT TRUE OR footvers.business_until(_id) IS NULL
            OR club.footvers_enabled(_club,'ads') IS NOT TRUE
            OR NOT EXISTS(SELECT 1 FROM club.footvers_method_policy WHERE club_id=_club
              AND CASE method_name WHEN 'bank_transfer' THEN bank_transfer ELSE card END)
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          IF (SELECT count(*) FROM footvers.deposit_requests WHERE business_id=page
              AND requested_at>clock_timestamp()-interval '1 hour')>=10
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          INSERT INTO footvers.deposit_requests(id,club_id,business_id,method,amount_cents)
            VALUES(ref,_club,page,method_name,cents) ON CONFLICT DO NOTHING;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,
          occurred_at,action,outcome,reason_code,subject_digest)
          VALUES(gen_random_uuid(),'mobile',_id,_sid,_club,clock_timestamp(),'mobile.footvers.deposit',
            'succeeded',_kind,encode(sha256(convert_to(ref::text,'UTF8')),'hex'));
        RETURN jsonb_build_object('updated',true);
      END $f$;
      """;
}
