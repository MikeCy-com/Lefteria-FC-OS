using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228130000_FootVersAdFunds")]
public sealed partial class FootVersAdFunds : Migration
{
    // One transaction. No intermediate release may accept a payment using the
    // old quote rules or serve a metered campaign without enforcing the cap.
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Ledger);
        builder.Sql(Funding);
        builder.Sql(Review);
        builder.Sql(Delivery);
        builder.Sql(Reports);
        builder.Sql(Preview);
        builder.Sql(Changes);
        builder.Sql(Validate);
    }

    private const string Ledger = """
      LOCK TABLE club.footvers_payment_credits,club.footvers_payment_reversals,
        club.footvers_payment_checkpoints,footvers.footvers_businesses,
        footvers.footvers_campaigns,footvers.business_events IN ACCESS EXCLUSIVE MODE;

      -- Never infer refundable funds from a historical fixed-price invoice.
      -- A live fixed contract needs an explicit cutover before this upgrade.
      DO $preflight$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.footvers_campaigns c WHERE c.kind='ad' AND
          ((c.state='active' AND c.expires_at>clock_timestamp()) OR
            (c.state IN ('pending','quoted') AND (c.budget_cents IS NULL OR EXISTS(
              SELECT 1 FROM club.footvers_payment_credits r WHERE r.campaign_id=c.id)))))
          THEN RAISE EXCEPTION 'reconcile_open_fixed_price_ads_first'; END IF;
      END $preflight$;

      -- Keep the submitted price, forecast and commercial evidence intact.
      -- The funded limit includes money already spent. An increase alone
      -- never buys more delivery. A pause does not change either limit.
      ALTER TABLE footvers.footvers_campaigns
        ADD COLUMN cap_cents integer, ADD COLUMN funded_cents integer NOT NULL DEFAULT 0,
        ADD COLUMN spent_cents integer NOT NULL DEFAULT 0,
        ADD CONSTRAINT footvers_ad_limits CHECK(
          (cap_cents IS NULL AND funded_cents=0 AND spent_cents=0) OR
          (kind='ad' AND cap_cents IS NOT NULL AND cap_cents BETWEEN 1 AND 10000000
            AND 0<=spent_cents AND spent_cents<=funded_cents AND funded_cents<=cap_cents)),
        ADD CONSTRAINT footvers_ad_duration UNIQUE(club_id,business_id,id,kind,days);
      CREATE FUNCTION footvers.start_meter() RETURNS trigger LANGUAGE plpgsql
      SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        NEW.cap_cents:=NEW.budget_cents;
        NEW.delivery_cycle:=gen_random_uuid();
        RETURN NEW;
      END $f$;
      CREATE TRIGGER footvers_start_meter BEFORE INSERT ON footvers.footvers_campaigns
        FOR EACH ROW WHEN (NEW.kind='ad') EXECUTE FUNCTION footvers.start_meter();
      UPDATE footvers.footvers_campaigns SET cap_cents=budget_cents,delivery_cycle=gen_random_uuid()
        WHERE kind='ad' AND state IN ('pending','quoted');

      -- A funding request is the incremental EUR invoice for this revision.
      -- Unlike a settlement, it is neither cash received nor spend.
      CREATE TABLE footvers.ad_funding(
        club_id text NOT NULL, business_id uuid NOT NULL, campaign_id uuid NOT NULL,
        kind text NOT NULL DEFAULT 'ad' CHECK(kind='ad'), days integer NOT NULL,
        quote_revision integer NOT NULL CHECK(quote_revision>0),
        amount_cents integer NOT NULL CHECK(amount_cents BETWEEN 1 AND 10000000),
        requested_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        verified_by uuid REFERENCES identity.admin_accounts(id), verified_at timestamptz,
        PRIMARY KEY(campaign_id,quote_revision),
        FOREIGN KEY(club_id,business_id,campaign_id,kind,days)
          REFERENCES footvers.footvers_campaigns(club_id,business_id,id,kind,days),
        UNIQUE(club_id,business_id,campaign_id,kind,days,quote_revision,amount_cents),
        CHECK((verified_by IS NULL)=(verified_at IS NULL) AND verified_at>=requested_at)
      );
      INSERT INTO footvers.ad_funding(club_id,business_id,campaign_id,days,quote_revision,amount_cents,requested_at)
        SELECT club_id,business_id,id,days,revision,amount_cents,updated_at
          FROM footvers.footvers_campaigns WHERE kind='ad' AND state='quoted';

      -- Exactly one of the two composite price FKs applies. Keep the existing
      -- single-use payment, invoice, cross-product, reversal, checkpoint and
      -- Finance paths. No second cash entry when a balance is used again.
      ALTER TABLE club.footvers_payment_credits
        DROP CONSTRAINT footvers_payment_credits_campaign_id_key,
        DROP CONSTRAINT footvers_payment_credits_club_id_business_id_campaign_id_k_fkey,
        ADD COLUMN funding_revision integer,
        ADD COLUMN fixed_campaign_id uuid GENERATED ALWAYS AS
          (CASE WHEN funding_revision IS NULL THEN campaign_id END) STORED,
        ADD CHECK(funding_revision IS NULL OR (funding_revision=quote_revision AND kind='ad')),
        ADD UNIQUE(fixed_campaign_id), ADD UNIQUE(campaign_id,quote_revision),
        ADD FOREIGN KEY(club_id,business_id,fixed_campaign_id,kind,days,amount_cents)
          REFERENCES footvers.footvers_campaigns(club_id,business_id,id,kind,days,amount_cents),
        ADD FOREIGN KEY(club_id,business_id,campaign_id,kind,days,funding_revision,amount_cents)
          REFERENCES footvers.ad_funding(club_id,business_id,campaign_id,kind,days,quote_revision,amount_cents);
      CREATE INDEX footvers_page_credits ON club.footvers_payment_credits(business_id,campaign_id,funding_revision)
        WHERE funding_revision IS NOT NULL;

      -- A unique offer debit outlives analytics erasure. No viewer or event
      -- cascade, billing identifier or client-supplied amount enters this table.
      CREATE TABLE footvers.ad_debits(
        offer_id uuid PRIMARY KEY, business_id uuid NOT NULL, campaign_id uuid NOT NULL,
        happened_at timestamptz NOT NULL, amount_cents integer NOT NULL CHECK(amount_cents=1),
        FOREIGN KEY(business_id,campaign_id) REFERENCES footvers.footvers_campaigns(business_id,id)
      );
      CREATE INDEX footvers_page_spend ON footvers.ad_debits(business_id,happened_at,campaign_id);
      CREATE INDEX footvers_ad_spend ON footvers.ad_debits(campaign_id,happened_at);
      ALTER TABLE footvers.ad_debits ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.ad_funding ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.ad_debits,footvers.ad_funding FROM PUBLIC;
      """;

    private const string Funding = """
      -- All operations that can commit funds take the page lock first, then
      -- the campaign. One open ad or boost per page. Closing a run removes
      -- its reservation by definition, even on expiry or staff withdrawal.
      CREATE FUNCTION footvers.ad_reserved(_ad footvers.footvers_campaigns) RETURNS integer
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT CASE WHEN (_ad).state='quoted' OR
          ((_ad).state='active' AND (_ad).expires_at>clock_timestamp())
          THEN (_ad).funded_cents-(_ad).spent_cents ELSE 0 END
      $f$;
      CREATE FUNCTION footvers.ad_wallet(_page uuid)
      RETURNS TABLE(available bigint,held boolean)
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH cleared AS (
          SELECT coalesce(sum(r.amount_cents),0) AS total FROM club.footvers_payment_credits r
            JOIN footvers.ad_funding f ON f.campaign_id=r.campaign_id AND f.quote_revision=r.funding_revision
            WHERE r.business_id=_page AND r.kind='ad' AND r.currency='EUR' AND f.verified_at IS NOT NULL
              AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals v
                WHERE v.club_id=r.club_id AND v.payment_digest=r.payment_digest)
        ), used AS (
          SELECT coalesce(sum(c.spent_cents+footvers.ad_reserved(c)),0) AS total
            FROM footvers.footvers_campaigns c WHERE c.business_id=_page AND c.cap_cents IS NOT NULL
        )
        SELECT greatest(0,cleared.total-used.total),cleared.total<used.total OR NOT EXISTS(
          SELECT 1 FROM footvers.footvers_businesses b
            CROSS JOIN LATERAL club.footvers_payment_window(b.club_id) w
            WHERE b.id=_page AND w.paid_delivery_until IS NOT NULL)
          FROM cleared,used
      $f$;

      -- Keep the existing issuer checks, strict event shape, idempotency,
      -- reversal-first handling, and original listing invoice path. A late
      -- reversal removes the origin credit from every downstream reservation.
      DO $evidence$
      DECLARE src text:=pg_get_functiondef('club.footvers_record_payment(jsonb)'::regprocedure);
        debit_key text:='SELECT * INTO placement FROM footvers.footvers_campaigns';
        reverse_key text:='IF placement.state IN (''active'',''quoted'') THEN';
      BEGIN
        IF strpos(src,debit_key)=0 OR strpos(src,reverse_key)=0 OR strpos(src,'IF credit.campaign_id IS NOT NULL THEN')=0
          THEN RAISE EXCEPTION 'ad_payment_intake_changed'; END IF;
        src:=replace(src,'SELECT * INTO reversal FROM club.footvers_payment_reversals',
          'PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=tenant FOR UPDATE;
           SELECT * INTO reversal FROM club.footvers_payment_reversals');
        src:=replace(src,reverse_key,$patch$
          IF credit.funding_revision IS NOT NULL THEN
            -- A reversed receipt awaiting review has consumed its quote.
            -- Issue a new revision for exactly the unpaid remainder, without
            -- disturbing any verified funds, pause or delivery dates.
            IF placement.revision=credit.funding_revision AND
              (placement.state='quoted' OR (placement.state='active' AND placement.expires_at>clock_timestamp()))
              AND EXISTS(SELECT 1 FROM footvers.ad_funding f WHERE f.campaign_id=placement.id
                AND f.quote_revision=credit.funding_revision AND f.verified_at IS NULL) THEN
              UPDATE footvers.footvers_campaigns SET revision=revision+1,updated_at=clock_timestamp()
                WHERE id=placement.id RETURNING * INTO STRICT placement;
              PERFORM footvers.request_funding(placement);
            END IF;
            RETURN true;
          END IF;
        $patch$||reverse_key);
        EXECUTE replace(src,debit_key,$patch$
          IF _event->>'kind'='ad' THEN
            SELECT c.* INTO placement FROM footvers.footvers_campaigns c JOIN footvers.ad_funding f
              ON f.campaign_id=c.id AND f.quote_revision=c.revision
              WHERE c.club_id=tenant AND c.business_id=page_id AND c.id=placement_id AND c.kind='ad'
                AND (c.state='quoted' OR (c.state='active' AND c.expires_at>clock_timestamp()))
                AND c.revision=(_event->>'quote_revision')::integer AND c.days=(_event->>'days')::integer
                AND f.amount_cents=(_event->>'amount_cents')::integer AND f.verified_at IS NULL
                AND date_trunc('second',f.requested_at)<=occurred FOR UPDATE OF c;
            IF NOT FOUND OR EXISTS(SELECT 1 FROM club.footvers_settlements WHERE invoice_digest=invoice)
              THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
            INSERT INTO club.footvers_payment_credits(payment_digest,invoice_digest,evidence_digest,key_digest,
              club_id,business_id,campaign_id,kind,days,amount_cents,currency,quote_revision,occurred_at,funding_revision)
              VALUES(payment,invoice,evidence,issuer,tenant,page_id,placement_id,'ad',placement.days,
                (_event->>'amount_cents')::integer,'EUR',placement.revision,occurred,placement.revision);
            RETURN true;
          END IF;
        $patch$||debit_key);
      END $evidence$;
      """;

    private const string Review = """
      CREATE FUNCTION footvers.ad_received(_id uuid) RETURNS integer
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT r.amount_cents FROM footvers.ad_funding f JOIN club.footvers_payment_credits r
          ON r.campaign_id=f.campaign_id AND r.funding_revision=f.quote_revision
          WHERE f.campaign_id=_id AND f.verified_at IS NULL AND NOT EXISTS(
            SELECT 1 FROM club.footvers_payment_reversals v
              WHERE v.club_id=r.club_id AND v.payment_digest=r.payment_digest)
      $f$;

      CREATE FUNCTION footvers.request_funding(_ad footvers.footvers_campaigns) RETURNS void
      LANGUAGE sql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
        INSERT INTO footvers.ad_funding(club_id,business_id,campaign_id,days,quote_revision,amount_cents)
          SELECT (_ad).club_id,(_ad).business_id,(_ad).id,(_ad).days,(_ad).revision,
            (_ad).cap_cents-(_ad).funded_cents
          WHERE (_ad).cap_cents>(_ad).funded_cents
      $f$;

      -- Runs only inside the existing authenticated staff decision, after
      -- permission, self-review, price, feature, invoice and revision checks.
      CREATE FUNCTION footvers.review_ad(_ad footvers.footvers_campaigns,_actor uuid,
        _decision text,_cents integer,_invoice bytea) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE wallet record; funded integer; stamp timestamptz:=clock_timestamp();
        revised footvers.footvers_campaigns%ROWTYPE;
      BEGIN
        SELECT * INTO STRICT wallet FROM footvers.ad_wallet(_ad.business_id);
        IF wallet.held OR _actor IS NULL OR _ad.cap_cents IS NULL
          OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        IF _decision='quote' AND _ad.state='pending' AND _cents=_ad.cap_cents THEN
          funded:=least(wallet.available,_cents);
          UPDATE footvers.footvers_campaigns SET
            state=CASE WHEN funded=_cents THEN 'active' ELSE 'quoted' END,
            amount_cents=budget_cents,funded_cents=funded,revision=revision+1,updated_at=stamp,
            starts_at=CASE WHEN funded=_cents THEN stamp END,
            expires_at=CASE WHEN funded=_cents THEN stamp+days*interval '24 hours' END
            WHERE id=_ad.id AND revision=_ad.revision RETURNING * INTO STRICT revised;
          PERFORM footvers.request_funding(revised);
        ELSIF _decision='settle' AND _invoice IS NOT NULL THEN
          UPDATE footvers.ad_funding f SET verified_at=stamp,verified_by=_actor
            FROM club.footvers_payment_credits r
            WHERE f.campaign_id=_ad.id AND f.business_id=_ad.business_id AND f.club_id=_ad.club_id
              AND r.campaign_id=f.campaign_id AND r.funding_revision=f.quote_revision
              AND (f.quote_revision=_ad.revision OR _ad.state IN ('rejected','revoked'))
              AND r.invoice_digest=_invoice AND r.amount_cents=_cents AND f.verified_at IS NULL
              AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals v
                WHERE v.club_id=r.club_id AND v.payment_digest=r.payment_digest);
          IF NOT FOUND THEN RAISE EXCEPTION 'unverified' USING ERRCODE='40001'; END IF;
          -- Closing while a receipt awaits staff verification is allowed.
          -- Clear it to the page only, never restart an ended campaign.
          IF _ad.state='quoted' OR (_ad.state='active' AND _ad.expires_at>stamp) THEN
            UPDATE footvers.footvers_campaigns SET state='active',funded_cents=funded_cents+_cents,
              starts_at=coalesce(starts_at,stamp),expires_at=coalesce(expires_at,stamp+days*interval '24 hours'),
              revision=revision+1,updated_at=stamp
              WHERE id=_ad.id AND revision=_ad.revision AND cap_cents-funded_cents=_cents;
            IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          END IF;
        ELSE RAISE EXCEPTION 'refresh' USING ERRCODE='40001';
        END IF;
        RETURN true;
      END $f$;

      DO $staff$
      DECLARE src text:=pg_get_functiondef('club.footvers_decide(text,uuid,uuid,jsonb,boolean,boolean)'::regprocedure);
        lock_key text:='SELECT * INTO page FROM footvers.footvers_businesses';
        review_key text:='IF decision=''quote'' AND placement.state=''pending'' THEN';
      BEGIN
        IF strpos(src,lock_key)=0 OR strpos(src,review_key)=0 OR strpos(src,'IF placement.revision<>expected')=0
          OR strpos(src,'digest:=sha256')=0 THEN RAISE EXCEPTION 'ad_admin_changed'; END IF;
        src:=replace(src,lock_key,$patch$
          IF decision IN ('quote','settle') THEN
            PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=_club FOR SHARE;
          END IF;
        $patch$||lock_key);
        EXECUTE replace(src,review_key,$patch$
          IF placement.cap_cents IS NOT NULL AND decision IN ('quote','settle') THEN
            RETURN footvers.review_ad(placement,_operator,decision,cents,digest);
          END IF;
        $patch$||review_key);
      END $staff$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'ad_funds_require_forward_recovery'; END $protect$;
      """);
}
