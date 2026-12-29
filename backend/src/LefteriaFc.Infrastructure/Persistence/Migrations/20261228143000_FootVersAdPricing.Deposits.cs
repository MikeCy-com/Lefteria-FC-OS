namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FootVersAdPricing
{
    private const string Deposits = """
      -- A request can exist without any ad. The server never treats an
      -- owner's request, or an operator's invoice text, as a payment.
      CREATE TABLE footvers.deposit_requests(
        id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
        club_id text NOT NULL, business_id uuid NOT NULL,
        method text NOT NULL CHECK(method IN ('bank_transfer','card')),
        amount_cents integer NOT NULL CHECK(amount_cents BETWEEN 1 AND 10000000),
        requested_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        status text NOT NULL DEFAULT 'awaiting' CHECK(status IN ('awaiting','received','verified','cancelled','refund_pending','reversed')),
        verified_by uuid REFERENCES identity.admin_accounts(id), verified_at timestamptz,
        FOREIGN KEY(club_id,business_id) REFERENCES footvers.footvers_businesses(club_id,id),
        UNIQUE(club_id,business_id,id,method,amount_cents),
        CHECK((verified_by IS NULL)=(verified_at IS NULL) AND verified_at>=requested_at),
        CHECK(status='reversed' OR (status='verified')=(verified_at IS NOT NULL))
      );
      CREATE UNIQUE INDEX footvers_open_deposit ON footvers.deposit_requests(business_id)
        WHERE status IN ('awaiting','received');
      CREATE INDEX footvers_deposit_queue ON footvers.deposit_requests(club_id,status DESC,requested_at DESC,id DESC)
        WHERE status IN ('awaiting','received','refund_pending');
      CREATE INDEX footvers_page_deposits ON footvers.deposit_requests(business_id,requested_at DESC,id DESC);
      CREATE TABLE footvers.deposit_credits(
        request_id uuid PRIMARY KEY, club_id text NOT NULL,business_id uuid NOT NULL,method text NOT NULL,
        amount_cents integer NOT NULL, currency text NOT NULL CHECK(currency='EUR'),
        payment_digest bytea NOT NULL UNIQUE CHECK(octet_length(payment_digest)=32),
        invoice_digest bytea NOT NULL UNIQUE CHECK(octet_length(invoice_digest)=32),
        evidence_digest bytea NOT NULL UNIQUE CHECK(octet_length(evidence_digest)=32),
        key_digest bytea NOT NULL CHECK(octet_length(key_digest)=32),
        occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(occurred_at<=recorded_at),
        FOREIGN KEY(club_id,business_id,request_id,method,amount_cents)
          REFERENCES footvers.deposit_requests(club_id,business_id,id,method,amount_cents)
      );
      CREATE INDEX footvers_page_deposit_credits ON footvers.deposit_credits(business_id,request_id);
      ALTER TABLE footvers.deposit_requests ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.deposit_credits ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.deposit_requests,footvers.deposit_credits FROM PUBLIC;
      CREATE TRIGGER footvers_reserve_credit BEFORE INSERT ON footvers.deposit_credits
        FOR EACH ROW EXECUTE FUNCTION club.footvers_reserve_credit();
      CREATE TRIGGER footvers_checkpoint_change AFTER INSERT OR UPDATE OR DELETE ON footvers.deposit_credits
        FOR EACH ROW EXECUTE FUNCTION club.footvers_invalidate_checkpoint();
      CREATE TRIGGER footvers_checkpoint_clear AFTER TRUNCATE ON footvers.deposit_credits
        FOR EACH STATEMENT EXECUTE FUNCTION club.footvers_invalidate_checkpoint();

      CREATE FUNCTION footvers.reverse_deposit() RETURNS trigger LANGUAGE plpgsql
      SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE receipt footvers.deposit_credits%ROWTYPE;
      BEGIN
        SELECT * INTO receipt FROM footvers.deposit_credits WHERE club_id=NEW.club_id AND payment_digest=NEW.payment_digest;
        IF FOUND THEN
          PERFORM 1 FROM footvers.footvers_businesses WHERE club_id=NEW.club_id AND id=receipt.business_id FOR UPDATE;
          UPDATE footvers.deposit_requests SET status='reversed' WHERE id=receipt.request_id;
        END IF;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_deposit_reversal AFTER INSERT ON club.footvers_payment_reversals
        FOR EACH ROW EXECUTE FUNCTION footvers.reverse_deposit();

      CREATE FUNCTION footvers.ad_position(_page uuid) RETURNS TABLE(available bigint,shortfall bigint,held boolean)
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH funding AS (
          SELECT r.amount_cents,r.payment_digest,r.club_id FROM club.footvers_payment_credits r
            JOIN footvers.ad_funding f ON f.campaign_id=r.campaign_id AND f.quote_revision=r.funding_revision
            WHERE r.business_id=_page AND r.kind='ad' AND r.currency='EUR' AND f.verified_at IS NOT NULL
          UNION ALL
          SELECT r.amount_cents,r.payment_digest,r.club_id FROM footvers.deposit_credits r
            JOIN footvers.deposit_requests t ON t.id=r.request_id
            WHERE r.business_id=_page AND t.status='verified' AND t.verified_at IS NOT NULL
        ), cleared AS (
          SELECT coalesce(sum(r.amount_cents),0) AS total FROM funding r
          WHERE NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals v
            WHERE v.club_id=r.club_id AND v.payment_digest=r.payment_digest)
        ), used AS (
          SELECT coalesce(sum(c.spent_cents+footvers.ad_reserved(c)),0) AS total
            FROM footvers.footvers_campaigns c WHERE c.business_id=_page AND c.cap_cents IS NOT NULL
        )
        SELECT greatest(0,cleared.total-used.total),greatest(0,used.total-cleared.total),
          cleared.total<used.total OR NOT EXISTS(
          SELECT 1 FROM footvers.footvers_businesses b
            CROSS JOIN LATERAL club.footvers_payment_window(b.club_id) w
            WHERE b.id=_page AND w.paid_delivery_until IS NOT NULL)
          FROM cleared,used
      $f$;
      CREATE OR REPLACE FUNCTION footvers.ad_wallet(_page uuid) RETURNS TABLE(available bigint,held boolean)
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT p.available,p.held FROM footvers.ad_position(_page) p
      $f$;
      """;

    private const string Evidence = """
      -- Only the independent issuer enters through the existing signed
      -- payment intake. Validate the dedicated shape before touching funds.
      CREATE FUNCTION footvers.accept_deposit(_event jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE fields text[]:=ARRAY['state','club_id','request_id','business_id','kind','payment_digest',
        'invoice_digest','key_digest','evidence_digest','amount_cents','currency','method','occurred_at'];
        tenant text:=_event->>'club_id'; method_name text:=_event->>'method';
        payment bytea; evidence bytea; issuer bytea; invoice bytea; occurred timestamptz;
        page uuid; ref uuid; cents integer; prior footvers.deposit_credits%ROWTYPE;
      BEGIN
        IF jsonb_typeof(_event) IS DISTINCT FROM 'object' OR octet_length(_event::text)>2048
          OR NOT (_event ?& fields) OR _event-fields<>'{}'::jsonb
          OR EXISTS(SELECT 1 FROM jsonb_each(_event) e WHERE jsonb_typeof(e.value)<>
            CASE WHEN e.key='amount_cents' THEN 'number' ELSE 'string' END)
          OR tenant IS DISTINCT FROM 'lefteria_fc' OR _event->>'state'<>'paid'
          OR _event->>'kind'<>'ad_balance' OR method_name NOT IN ('card','bank_transfer')
          OR _event->>'currency'<>'EUR' OR (_event->>'amount_cents') COLLATE "C" !~ '^[1-9][0-9]{0,7}$'
          OR EXISTS(SELECT 1 FROM jsonb_each_text(_event) e
            WHERE e.key IN ('payment_digest','evidence_digest','invoice_digest','key_digest')
              AND e.value COLLATE "C" !~ '^[0-9a-f]{64}$')
          OR (_event->>'occurred_at') COLLATE "C" !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$'
          OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        page:=(_event->>'business_id')::uuid; ref:=(_event->>'request_id')::uuid;
        cents:=(_event->>'amount_cents')::integer; occurred:=(_event->>'occurred_at')::timestamptz;
        IF page::text<>_event->>'business_id' OR ref::text<>_event->>'request_id' OR cents>10000000
          OR occurred>clock_timestamp() OR to_char(occurred AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS"Z"')<>_event->>'occurred_at'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        payment:=decode(_event->>'payment_digest','hex'); evidence:=decode(_event->>'evidence_digest','hex');
        issuer:=decode(_event->>'key_digest','hex'); invoice:=decode(_event->>'invoice_digest','hex');
        PERFORM 1 FROM club.footvers_payment_issuers i WHERE i.login_name=session_user
          AND i.club_id=tenant AND i.key_digest=issuer FOR SHARE;
        IF NOT FOUND OR club.footvers_checkpoint_authority(tenant,issuer) IS DISTINCT FROM session_user
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/payment/'||(_event->>'payment_digest'),0));
        PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=tenant FOR UPDATE;
        IF NOT FOUND OR EXISTS(SELECT 1 FROM club.footvers_payment_reversals WHERE club_id=tenant AND payment_digest=payment)
          THEN RAISE EXCEPTION 'reversed' USING ERRCODE='40001'; END IF;
        SELECT * INTO prior FROM footvers.deposit_credits WHERE payment_digest=payment;
        IF FOUND THEN
          IF prior.club_id=tenant AND prior.request_id=ref AND prior.business_id=page AND prior.amount_cents=cents
            AND prior.invoice_digest=invoice AND prior.evidence_digest=evidence AND prior.key_digest=issuer
            AND prior.method=method_name AND prior.occurred_at=occurred THEN RETURN false; END IF;
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        PERFORM 1 FROM footvers.footvers_businesses WHERE id=page AND club_id=tenant FOR UPDATE;
        IF NOT FOUND OR EXISTS(SELECT 1 FROM club.footvers_settlements WHERE invoice_digest=invoice)
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        -- A method can be disabled after a real transfer. Preserve its
        -- evidence. Only a request made while enabled can match here.
        -- A transfer can cross an unpaid cancellation. Record the cash
        -- and send it for refund without reopening or crediting the request.
        UPDATE footvers.deposit_requests
          SET status=CASE WHEN status='cancelled' THEN 'refund_pending' ELSE 'received' END
          WHERE id=ref AND business_id=page
          AND club_id=tenant AND method=method_name AND amount_cents=cents AND status IN ('awaiting','cancelled')
          AND date_trunc('second',requested_at)<=occurred;
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        INSERT INTO footvers.deposit_credits(request_id,club_id,business_id,method,amount_cents,currency,
          payment_digest,invoice_digest,evidence_digest,key_digest,occurred_at)
          VALUES(ref,tenant,page,method_name,cents,'EUR',payment,invoice,evidence,issuer,occurred);
        RETURN true;
      END $f$;

      DO $intake$
      DECLARE src text; anchor text;
      BEGIN
        src:=pg_get_functiondef('club.footvers_record_payment(jsonb)'::regprocedure);
        anchor:='IF disposition=''paid'' THEN';
        IF strpos(src,anchor)=0 OR strpos(src,'club.footvers_payment_checkpoints WHERE club_id=tenant FOR UPDATE')=0
          THEN RAISE EXCEPTION 'ad_intake_changed'; END IF;
        EXECUTE replace(src,anchor,$patch$
          IF _event->>'kind'='ad_balance' THEN RETURN footvers.accept_deposit(_event); END IF;
        $patch$||anchor);

        src:=pg_get_functiondef('club.footvers_record_checkpoint(jsonb)'::regprocedure);
        anchor:='SELECT evidence_digest,occurred_at FROM club.footvers_profile_credits WHERE club_id=tenant';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_checkpoint_changed'; END IF;
        EXECUTE replace(src,anchor,anchor||' UNION ALL
          SELECT evidence_digest,occurred_at FROM footvers.deposit_credits WHERE club_id=tenant');

        src:=pg_get_functiondef('club.footvers_finance(text,text,jsonb)'::regprocedure);
        anchor:='FROM club.footvers_profile_credits WHERE club_id=_club';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_finance_changed'; END IF;
        EXECUTE replace(src,anchor,anchor||$patch$ UNION ALL
          SELECT payment_digest,'ad_balance',amount_cents,occurred_at,method
            FROM footvers.deposit_credits WHERE club_id=_club$patch$);
      END $intake$;
      """;

    private const string Credit = """
      ALTER TABLE footvers.ad_control_history DROP CONSTRAINT ad_control_history_action_check,
        ADD CHECK(action IN ('pause','resume','stop','replace','budget','apply-credit')),
        ADD COLUMN credit_cents integer CHECK(credit_cents BETWEEN 1 AND 10000000),
        ADD CHECK((action='apply-credit')=(credit_cents IS NOT NULL));

      DO $flags$
      DECLARE src text; anchor text;
      BEGIN
        src:=pg_get_functiondef('footvers.ad_options(uuid,footvers.footvers_campaigns)'::regprocedure);
        anchor:='''can_change_budget'',coalesce(editable,false)';
        IF strpos(src,anchor)=0 OR strpos(src,'_ad.spent_cents=_ad.cap_cents')=0
          OR strpos(src,'_ad.spent_cents=_ad.funded_cents')=0 THEN RAISE EXCEPTION 'ad_options_changed'; END IF;
        src:=replace(src,'_ad.spent_cents=_ad.cap_cents','_ad.funded_cents=_ad.cap_cents AND _ad.cap_cents-_ad.spent_cents<_ad.unit_cost_cents');
        src:=replace(src,'_ad.spent_cents=_ad.funded_cents','_ad.funded_cents-_ad.spent_cents<_ad.unit_cost_cents');
        EXECUTE replace(src,anchor,anchor||$patch$,
          'can_apply_credit',coalesce(editable AND (_ad.state='quoted' OR current_run)
            AND _ad.cap_cents>_ad.funded_cents AND
              (SELECT available>0 FROM footvers.ad_wallet(_ad.business_id)),false)$patch$);
      END $flags$;

      -- Called only after locking the checkpoint, owner page and campaign.
      -- Applying page funds creates a new quote revision for any shortfall.
      CREATE FUNCTION footvers.apply_credit(_owner uuid,_sid uuid,_ad footvers.footvers_campaigns,_expected integer)
      RETURNS jsonb LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE stamp timestamptz:=clock_timestamp(); revised footvers.footvers_campaigns%ROWTYPE;
      BEGIN
        IF current_setting('transaction_isolation')<>'read committed' OR _expected IS NULL OR _expected<=0
          OR (footvers.ad_options(_owner,_ad)->>'can_apply_credit')::boolean IS NOT TRUE
          OR _expected IS DISTINCT FROM (SELECT least(available,_ad.cap_cents-_ad.funded_cents)
            FROM footvers.ad_wallet(_ad.business_id))
          THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        UPDATE footvers.footvers_campaigns
          SET funded_cents=funded_cents+_expected,revision=revision+1,control_revision=control_revision+1,
            updated_at=stamp,delivery_cycle=gen_random_uuid(),
            state=CASE WHEN state='quoted' AND funded_cents+_expected=cap_cents THEN 'active' ELSE state END,
            starts_at=CASE WHEN state='quoted' AND funded_cents+_expected=cap_cents THEN stamp ELSE starts_at END,
            expires_at=CASE WHEN state='quoted' AND funded_cents+_expected=cap_cents
              THEN stamp+days*interval '24 hours' ELSE expires_at END
          WHERE id=_ad.id AND business_id=_ad.business_id AND revision=_ad.revision
            AND control_revision=_ad.control_revision AND (state='quoted' OR
              (state='active' AND expires_at>clock_timestamp())) AND funded_cents+_expected<=cap_cents
          RETURNING * INTO revised;
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        PERFORM footvers.request_funding(revised);
        INSERT INTO footvers.ad_control_history(business_id,campaign_id,control_revision,action,credit_cents)
          VALUES(_ad.business_id,_ad.id,revised.control_revision,'apply-credit',_expected);
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,
          occurred_at,action,outcome,reason_code,subject_digest)
          VALUES(gen_random_uuid(),'mobile',_owner,_sid,_ad.club_id,stamp,'mobile.footvers.ad_control',
            'succeeded','apply-credit',encode(sha256(convert_to(_ad.id::text,'UTF8')),'hex'));
        RETURN jsonb_build_object('updated',true,'campaign_id',_ad.id);
      END $f$;

      DO $control$
      DECLARE src text; anchor text;
      BEGIN
        src:=pg_get_functiondef('club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure);
        anchor:='requested:=_body->>''action'';';
        IF strpos(src,anchor)=0 OR strpos(src,'DECLARE page uuid')=0 OR strpos(src,'RETURN footvers.change_ad')=0
          OR strpos(src,'IF changing OR requested=''resume'' THEN')=0 OR strpos(src,'''stop'',''budget'')')=0
          THEN RAISE EXCEPTION 'ad_manage_changed'; END IF;
        src:=replace(src,'DECLARE page uuid','DECLARE expected_credit integer; page uuid');
        src:=replace(src,anchor,anchor||$patch$
          IF requested='apply-credit' THEN
            IF jsonb_typeof(_body->'expected_credit_cents') IS DISTINCT FROM 'number'
              OR (_body->>'expected_credit_cents') !~ '^[1-9][0-9]{0,7}$'
              THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            expected_credit:=(_body->>'expected_credit_cents')::integer;
          ELSIF _body->>'expected_credit_cents' IS NOT NULL THEN
            RAISE EXCEPTION 'invalid' USING ERRCODE='22023';
          END IF;
          _body:=_body-'expected_credit_cents';$patch$);
        src:=replace(src,'''stop'',''budget'')','''stop'',''budget'',''apply-credit'')');
        src:=replace(src,'IF changing OR requested=''resume'' THEN',
          'IF changing OR requested IN (''resume'',''apply-credit'') THEN');
        EXECUTE replace(src,'RETURN footvers.change_ad',$patch$
          IF requested='apply-credit' THEN RETURN footvers.apply_credit(_id,_sid,ad,expected_credit); END IF;
          RETURN footvers.change_ad$patch$);
      END $control$;
      """;
}
