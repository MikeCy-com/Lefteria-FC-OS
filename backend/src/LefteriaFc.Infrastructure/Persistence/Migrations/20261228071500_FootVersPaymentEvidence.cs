using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228071500_FootVersPaymentEvidence")]
public sealed class FootVersPaymentEvidence : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Ledger);
        builder.Sql(Reconciliation);
        builder.Sql(Delivery);
    }

    private const string Ledger = """
      -- Stop world traffic and dispatch during the cutover. No existing invoice
      -- digest establishes payment. Retain all settlements as spent references.
      LOCK TABLE club.footvers_businesses, club.footvers_campaigns,
        club.footvers_settlements, club.footvers_meetups IN ACCESS EXCLUSIVE MODE;
      UPDATE club.footvers_meetups m SET state='cancelled',updated_at=clock_timestamp()
        WHERE m.state IN ('pending','accepted') AND m.starts_at>statement_timestamp()
          AND EXISTS(SELECT 1 FROM club.footvers_campaigns c WHERE c.club_id=m.club_id
            AND c.business_id=m.business_id AND c.kind='listing');
      UPDATE club.footvers_campaigns SET state='revoked',revision=revision+1,updated_at=clock_timestamp()
        WHERE state='active';
      DO $validate$
      BEGIN
        IF EXISTS(SELECT 1 FROM club.footvers_campaigns WHERE state='active')
          OR EXISTS(SELECT 1 FROM club.footvers_meetups WHERE state IN ('pending','accepted')
              AND starts_at>statement_timestamp())
          THEN RAISE EXCEPTION 'footvers_unverified_placement'; END IF;
      END $validate$;

      -- Intentionally empty. No issuer, new role or execution grant is created.
      -- Rotation changes the binding, never the historical evidence.
      CREATE TABLE club.footvers_payment_issuers (
        login_oid oid PRIMARY KEY, login_name name NOT NULL UNIQUE,
        club_id text NOT NULL REFERENCES club.organizations(id) CHECK(club_id='lefteria_fc'),
        key_digest bytea NOT NULL UNIQUE CHECK(octet_length(key_digest)=32)
      );

      -- A campaign is quoted once. Its revision changes at activation and
      -- withdrawal, but its business, placement, duration and price cannot drift.
      ALTER TABLE club.footvers_campaigns ADD CONSTRAINT footvers_credit_quote
        UNIQUE(club_id,business_id,id,kind,days,amount_cents);
      CREATE TABLE club.footvers_payment_credits (
        payment_digest bytea PRIMARY KEY CHECK(octet_length(payment_digest)=32),
        invoice_digest bytea NOT NULL UNIQUE CHECK(octet_length(invoice_digest)=32),
        evidence_digest bytea NOT NULL UNIQUE CHECK(octet_length(evidence_digest)=32),
        key_digest bytea NOT NULL CHECK(octet_length(key_digest)=32),
        club_id text NOT NULL, business_id uuid NOT NULL, campaign_id uuid NOT NULL UNIQUE,
        kind text NOT NULL, days integer NOT NULL, amount_cents integer NOT NULL,
        currency text NOT NULL CHECK(currency='EUR'),
        quote_revision integer NOT NULL CHECK(quote_revision>0),
        occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(occurred_at<=recorded_at),
        FOREIGN KEY(club_id,business_id,campaign_id,kind,days,amount_cents)
          REFERENCES club.footvers_campaigns(club_id,business_id,id,kind,days,amount_cents)
      );

      -- A refund, dispute or chargeback may arrive first. Never require a
      -- matching credit to stop delivery, or reuse a reversed payment.
      CREATE TABLE club.footvers_payment_reversals (
        club_id text NOT NULL REFERENCES club.organizations(id) CHECK(club_id='lefteria_fc'),
        payment_digest bytea NOT NULL CHECK(octet_length(payment_digest)=32),
        evidence_digest bytea NOT NULL UNIQUE CHECK(octet_length(evidence_digest)=32),
        key_digest bytea NOT NULL CHECK(octet_length(key_digest)=32),
        occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(occurred_at<=recorded_at),
        PRIMARY KEY(club_id,payment_digest)
      );
      ALTER TABLE club.footvers_payment_issuers ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_payment_credits ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_payment_reversals ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.footvers_payment_issuers,club.footvers_payment_credits,
        club.footvers_payment_reversals FROM PUBLIC;
      """;

    private const string Reconciliation = """
      -- The isolated reconciliation tool verifies the signed production
      -- statement first. This private boundary receives normalized fields only.
      CREATE FUNCTION club.footvers_record_payment(_event jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $import$
      DECLARE
        fields text[]:=ARRAY['state','club_id','payment_digest','evidence_digest','key_digest','occurred_at'];
        disposition text:=_event->>'state'; tenant text:=_event->>'club_id';
        payment bytea; evidence bytea; issuer bytea; occurred timestamptz;
        credit club.footvers_payment_credits%ROWTYPE;
        reversal club.footvers_payment_reversals%ROWTYPE;
        placement club.footvers_campaigns%ROWTYPE;
        page_id uuid; placement_id uuid; invoice bytea;
      BEGIN
        IF jsonb_typeof(_event) IS DISTINCT FROM 'object' OR octet_length(_event::text)>2048
            OR disposition IS NULL OR disposition NOT IN ('paid','reversed')
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF disposition='paid' THEN
          fields:=fields||ARRAY['business_id','campaign_id','kind','quote_revision','days',
            'amount_cents','currency','invoice_digest'];
        END IF;
        IF NOT (_event ?& fields) OR _event-fields<>'{}'::jsonb
            OR EXISTS(SELECT 1 FROM jsonb_each(_event) e
              WHERE jsonb_typeof(e.value)<>CASE WHEN e.key IN ('quote_revision','days','amount_cents')
                THEN 'number' ELSE 'string' END)
            OR (_event->>'payment_digest') COLLATE "C" !~ '^[0-9a-f]{64}$'
            OR (_event->>'evidence_digest') COLLATE "C" !~ '^[0-9a-f]{64}$'
            OR (_event->>'key_digest') COLLATE "C" !~ '^[0-9a-f]{64}$'
            OR (_event->>'occurred_at') COLLATE "C" !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        payment:=decode(_event->>'payment_digest','hex');
        evidence:=decode(_event->>'evidence_digest','hex');
        issuer:=decode(_event->>'key_digest','hex');
        occurred:=(_event->>'occurred_at')::timestamptz;
        IF occurred>clock_timestamp() OR
            to_char(occurred AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS"Z"')<>_event->>'occurred_at'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

        -- Bind the actual login, not a role selected with SET ROLE. A grant
        -- alone, including one made to an OS runtime, is insufficient.
        PERFORM 1 FROM club.footvers_payment_issuers i
          JOIN pg_roles r ON r.oid=i.login_oid AND r.rolname=i.login_name
          WHERE i.login_name=session_user AND i.club_id=tenant AND i.key_digest=issuer
            AND r.rolcanlogin AND NOT (r.rolinherit OR r.rolsuper OR r.rolcreatedb OR r.rolcreaterole
              OR r.rolreplication OR r.rolbypassrls)
            AND NOT EXISTS(SELECT 1 FROM pg_auth_members WHERE member=r.oid OR roleid=r.oid)
            AND NOT has_function_privilege(r.oid,'club.footvers_world_admin(text,text,jsonb)','EXECUTE')
            AND NOT has_function_privilege(r.oid,
              'club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')
          FOR SHARE OF i;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;

        -- Fresh snapshots after waiting are essential when neither event exists
        -- yet. Then lock page before placement, like staff review and withdrawal.
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'isolation' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/payment/'||(_event->>'payment_digest'),0));
        SELECT * INTO reversal FROM club.footvers_payment_reversals
          WHERE club_id=tenant AND payment_digest=payment;
        IF FOUND THEN
          IF disposition='reversed' AND reversal.evidence_digest=evidence
              AND reversal.key_digest=issuer AND reversal.occurred_at=occurred THEN RETURN false; END IF;
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        SELECT * INTO credit FROM club.footvers_payment_credits WHERE payment_digest=payment;
        IF FOUND AND credit.club_id<>tenant THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;

        IF disposition='reversed' THEN
          INSERT INTO club.footvers_payment_reversals(club_id,payment_digest,evidence_digest,key_digest,occurred_at)
            VALUES(tenant,payment,evidence,issuer,occurred);
          IF credit.campaign_id IS NULL THEN RETURN true; END IF;
          PERFORM 1 FROM club.footvers_businesses
            WHERE club_id=tenant AND id=credit.business_id FOR UPDATE;
          SELECT * INTO STRICT placement FROM club.footvers_campaigns
            WHERE club_id=tenant AND business_id=credit.business_id AND id=credit.campaign_id FOR UPDATE;
          IF placement.state IN ('active','quoted') THEN
            UPDATE club.footvers_campaigns SET state='revoked',revision=revision+1,updated_at=clock_timestamp()
              WHERE id=placement.id AND club_id=tenant;
          END IF;
          -- Do not cancel invitations under a later, separately paid listing.
          IF placement.kind='listing' AND placement.state='active' AND placement.expires_at>clock_timestamp() THEN
            UPDATE club.footvers_meetups SET state='cancelled',updated_at=clock_timestamp()
              WHERE club_id=tenant AND business_id=placement.business_id AND state IN ('pending','accepted')
                AND starts_at>clock_timestamp() AND starts_at<placement.expires_at;
          END IF;
          RETURN true;
        END IF;

        IF (_event->>'invoice_digest') COLLATE "C" !~ '^[0-9a-f]{64}$' OR _event->>'currency'<>'EUR'
            OR (_event->>'days') COLLATE "C" !~ '^[1-9][0-9]?$'
            OR (_event->>'amount_cents') COLLATE "C" !~ '^[1-9][0-9]{0,7}$'
            OR (_event->>'quote_revision') COLLATE "C" !~ '^[1-9][0-9]{0,9}$'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        page_id:=(_event->>'business_id')::uuid;
        placement_id:=(_event->>'campaign_id')::uuid;
        invoice:=decode(_event->>'invoice_digest','hex');
        IF page_id::text<>_event->>'business_id' OR placement_id::text<>_event->>'campaign_id'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

        IF credit.campaign_id IS NOT NULL THEN
          IF credit.evidence_digest=evidence AND credit.key_digest=issuer AND credit.occurred_at=occurred
              AND credit.business_id=page_id AND credit.campaign_id=placement_id AND credit.invoice_digest=invoice
              AND credit.kind=_event->>'kind' AND credit.days=(_event->>'days')::integer
              AND credit.quote_revision=(_event->>'quote_revision')::integer
              AND credit.amount_cents=(_event->>'amount_cents')::integer THEN RETURN false; END IF;
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        PERFORM 1 FROM club.footvers_businesses
          WHERE club_id=tenant AND id=page_id AND state='approved' FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        SELECT * INTO placement FROM club.footvers_campaigns
          WHERE club_id=tenant AND business_id=page_id AND id=placement_id AND state='quoted'
            AND kind=_event->>'kind' AND days=(_event->>'days')::integer
            AND revision=(_event->>'quote_revision')::integer AND amount_cents=(_event->>'amount_cents')::integer
            AND date_trunc('second',updated_at)<=occurred FOR UPDATE;
        IF NOT FOUND OR EXISTS(SELECT 1 FROM club.footvers_settlements WHERE invoice_digest=invoice)
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        INSERT INTO club.footvers_payment_credits(payment_digest,invoice_digest,evidence_digest,key_digest,
          club_id,business_id,campaign_id,kind,days,amount_cents,currency,quote_revision,occurred_at)
          VALUES(payment,invoice,evidence,issuer,tenant,page_id,placement_id,placement.kind,placement.days,
            placement.amount_cents,'EUR',placement.revision,occurred);
        RETURN true;
      END $import$;
      REVOKE ALL ON FUNCTION club.footvers_record_payment(jsonb) FROM PUBLIC;
      """;

    private const string Delivery = """
      -- The same predicate protects the settlement write, sponsored feed and
      -- map rows, and eligibility for invitations, responses and alert rechecks.
      CREATE FUNCTION club.footvers_credit_matches(_placement club.footvers_campaigns,_invoice bytea)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $match$
        SELECT EXISTS(
          SELECT 1 FROM club.footvers_payment_credits e
          WHERE e.club_id=(_placement).club_id AND e.business_id=(_placement).business_id
            AND e.campaign_id=(_placement).id AND e.kind=(_placement).kind AND e.days=(_placement).days
            AND e.amount_cents=(_placement).amount_cents AND e.currency='EUR' AND e.invoice_digest=_invoice
            AND CASE (_placement).state WHEN 'quoted' THEN e.quote_revision=(_placement).revision
              WHEN 'active' THEN e.quote_revision=(_placement).revision-1 ELSE false END
            AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals r
              WHERE r.club_id=e.club_id AND r.payment_digest=e.payment_digest))
      $match$;

      -- The existing review routine already locks page and campaign before
      -- insertion. A failed gate aborts its entire transaction including audit.
      CREATE FUNCTION club.footvers_check_settlement() RETURNS trigger
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $guard$
      BEGIN
        IF NEW.currency IS DISTINCT FROM 'EUR' OR NOT EXISTS(
          SELECT 1 FROM club.footvers_campaigns c WHERE c.club_id=NEW.club_id AND c.id=NEW.campaign_id
            AND c.amount_cents=NEW.amount_cents AND c.state='quoted'
            AND club.footvers_credit_matches(c,NEW.invoice_digest))
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        RETURN NEW;
      END $guard$;
      CREATE TRIGGER footvers_payment_required BEFORE INSERT ON club.footvers_settlements
        FOR EACH ROW EXECUTE FUNCTION club.footvers_check_settlement();
      REVOKE ALL ON FUNCTION club.footvers_check_settlement(),
        club.footvers_credit_matches(club.footvers_campaigns,bytea) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION club.footvers_venue(_club text,_business uuid,_at timestamptz,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $venue$
        SELECT _viewer IS NOT NULL AND EXISTS(
          SELECT 1 FROM club.footvers_businesses b JOIN club.footvers_campaigns c
            ON c.club_id=b.club_id AND c.business_id=b.id
          JOIN club.footvers_settlements s ON s.club_id=c.club_id AND s.campaign_id=c.id AND s.amount_cents=c.amount_cents
          WHERE b.id=_business AND b.club_id=_club AND b.state='approved'
            AND club.footvers_credit_matches(c,s.invoice_digest)
            AND c.kind='listing' AND c.state='active' AND c.starts_at<=statement_timestamp()
            AND c.expires_at>greatest(_at,statement_timestamp())
            AND club.fan_network_active(b.owner_id) AND NOT club.fan_network_hidden(_viewer,b.owner_id))
      $venue$;

      CREATE OR REPLACE FUNCTION club.footvers_pages(_club text,_viewer uuid,_listings boolean,_ads boolean)
      RETURNS jsonb LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $pages$
        WITH catalog AS (
          SELECT b.*,coalesce(b.owner_id=_viewer,false) mine,coalesce(_viewer IS NULL OR b.owner_id=_viewer,false) managing
          FROM club.footvers_businesses b WHERE b.club_id=_club AND
            (_viewer IS NULL OR b.owner_id=_viewer OR (b.state='approved' AND club.fan_network_active(b.owner_id)
              AND NOT club.fan_network_hidden(_viewer,b.owner_id)))
        ), cards AS (
          SELECT b.*,shown.items,shown.awaiting,shown.modified FROM catalog b
          CROSS JOIN LATERAL (
            SELECT coalesce(jsonb_agg(jsonb_build_object('id',c.id,'kind',c.kind,'copy',c.copy,'days',c.days,
              'state',CASE WHEN c.state='active' AND c.expires_at<=clock_timestamp() THEN 'expired' ELSE c.state END,
              'revision',c.revision,'amount_cents',CASE WHEN b.managing THEN c.amount_cents END,
              'expires_at',c.expires_at,'sponsored',c.live) ORDER BY c.updated_at DESC,c.id),'[]'::jsonb) items,
              bool_or(c.state IN ('pending','quoted')) awaiting,max(c.updated_at) modified
            FROM (
              SELECT p.*,coalesce(b.state='approved' AND p.state='active' AND s.campaign_id IS NOT NULL
                AND club.footvers_credit_matches(p,s.invoice_digest)
                AND p.starts_at<=clock_timestamp() AND p.expires_at>clock_timestamp()
                AND CASE p.kind WHEN 'ad' THEN _ads ELSE _listings END,false) live
              FROM club.footvers_campaigns p LEFT JOIN club.footvers_settlements s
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

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      -- A downgrade could reveal unsigned historical placements or erase a
      -- dispute. Preserve both ledgers and repair only with a forward migration.
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_payment_evidence_requires_forward_recovery'; END $protect$;
      """);
}
