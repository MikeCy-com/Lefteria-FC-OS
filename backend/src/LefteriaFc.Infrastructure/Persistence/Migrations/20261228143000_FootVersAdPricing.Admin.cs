namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FootVersAdPricing
{
    private const string Staff = """
      CREATE FUNCTION footvers.advertising_queue(_club text,_before uuid) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH batch AS (
          SELECT id,status,requested_at FROM footvers.deposit_requests
          WHERE club_id=_club AND status IN ('awaiting','received','refund_pending')
            AND (_before IS NULL OR (status,requested_at,id)<(
              SELECT t.status,t.requested_at,t.id FROM footvers.deposit_requests t
                WHERE t.id=_before AND t.club_id=_club AND t.status IN ('awaiting','received','refund_pending')))
          ORDER BY status DESC,requested_at DESC,id DESC LIMIT 26
        ), display AS (SELECT * FROM batch ORDER BY status DESC,requested_at DESC,id DESC LIMIT 25)
        SELECT jsonb_build_object('revision',p.revision,'unit_cost_cents',p.unit_cost_cents,'changed_at',p.changed_at,
          'payment_status',w.payment_status,'paid_delivery_until',w.paid_delivery_until,
          'requests',coalesce((SELECT jsonb_agg(footvers.deposit_item(id)
            ORDER BY status DESC,requested_at DESC,id DESC) FROM display),'[]'::jsonb),
          'next_before',CASE WHEN (SELECT count(*) FROM batch)>25 THEN
            (SELECT id FROM display ORDER BY status,requested_at,id LIMIT 1) END)
        FROM footvers.ad_tariff t JOIN footvers.ad_prices p USING(club_id,revision)
          CROSS JOIN LATERAL club.footvers_payment_window(t.club_id) w WHERE t.club_id=_club
      $f$;

      CREATE FUNCTION club.footvers_advertising_admin(_digest text,_club text,_change jsonb) RETURNS jsonb
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; operation text:=_change->>'action'; fields text[]; version_no integer;
        cents integer; page uuid; ref uuid; invoice text; owner_key uuid; previous footvers.ad_tariff%ROWTYPE;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF actor IS NULL OR _club IS DISTINCT FROM 'lefteria_fc' THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        fields:=CASE operation
          WHEN 'read' THEN ARRAY['action','before']
          WHEN 'price' THEN ARRAY['action','revision','unit_cost_cents']
          WHEN 'verify' THEN ARRAY['action','business_id','request_id','amount_cents','invoice_reference'] END;
        IF fields IS NULL OR jsonb_typeof(_change) IS DISTINCT FROM 'object' OR octet_length(_change::text)>1024
          OR NOT (_change ?& fields) OR _change-fields<>'{}'::jsonb OR EXISTS(
            SELECT 1 FROM jsonb_each(_change) e WHERE jsonb_typeof(e.value)<>CASE
              WHEN e.key IN ('unit_cost_cents','revision','amount_cents') THEN 'number'
              WHEN e.key='before' AND e.value='null'::jsonb THEN 'null' ELSE 'string' END)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF operation='read' THEN
          ref:=(_change->>'before')::uuid;
          IF ref IS NOT NULL AND NOT EXISTS(SELECT 1 FROM footvers.deposit_requests
            WHERE id=ref AND club_id=_club AND status IN ('awaiting','received','refund_pending'))
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          RETURN footvers.advertising_queue(_club,ref);
        END IF;
        IF current_setting('transaction_isolation')<>'read committed' OR
          coalesce(_change->>'unit_cost_cents',_change->>'amount_cents') COLLATE "C" !~ '^[1-9][0-9]{0,7}$'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        cents:=coalesce(_change->>'unit_cost_cents',_change->>'amount_cents')::integer;
        IF cents>10000000 THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF operation='price' THEN
          version_no:=(_change->>'revision')::integer;
          SELECT * INTO STRICT previous FROM footvers.ad_tariff WHERE club_id=_club FOR UPDATE;
          IF previous.revision<>version_no OR previous.unit_cost_cents=cents
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          INSERT INTO footvers.ad_prices(club_id,revision,unit_cost_cents,changed_by)
            VALUES(_club,version_no+1,cents,actor);
          UPDATE footvers.ad_tariff SET revision=revision+1,unit_cost_cents=cents WHERE club_id=_club;
        ELSE
          page:=(_change->>'business_id')::uuid; ref:=(_change->>'request_id')::uuid;
          invoice:=_change->>'invoice_reference';
          IF invoice COLLATE "C" !~ '^INV-[A-Z0-9-]{3,60}$' THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=_club FOR SHARE;
          SELECT owner_id INTO owner_key FROM footvers.footvers_businesses WHERE club_id=_club AND id=page FOR UPDATE;
          IF NOT FOUND OR EXISTS(SELECT 1 FROM identity.admin_accounts a JOIN identity.mobile_identities f ON f.id=owner_key
            WHERE a.id=actor AND (a.normalized_phone=f.normalized_phone OR f.management_admin_id=a.id OR EXISTS(
              SELECT 1 FROM identity.mobile_identities m WHERE m.management_admin_id=a.id AND m.normalized_phone=f.normalized_phone)))
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          UPDATE footvers.deposit_requests t SET status='verified',verified_at=clock_timestamp(),verified_by=actor
            FROM footvers.deposit_credits r WHERE t.id=ref AND r.request_id=t.id AND t.status='received'
              AND t.business_id=page AND t.club_id=_club AND t.amount_cents=cents
              AND r.invoice_digest=sha256(convert_to(invoice,'UTF8'))
              AND EXISTS(SELECT 1 FROM club.footvers_payment_window(_club) WHERE paid_delivery_until>clock_timestamp())
              AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals v
                WHERE v.club_id=_club AND v.payment_digest=r.payment_digest);
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,organization_id,occurred_at,
          action,outcome,reason_code,subject_digest)
          VALUES(gen_random_uuid(),'admin',actor,_club,clock_timestamp(),'admin.footvers.advertising',
            'succeeded',CASE WHEN operation='price' THEN 'r'||(version_no+1) ELSE 'verify' END,
            CASE WHEN ref IS NOT NULL THEN encode(sha256(convert_to(ref::text,'UTF8')),'hex') END);
        RETURN jsonb_build_object('updated',true);
      END $f$;
      """;

    private const string Verify = """
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      REVOKE ALL ON FUNCTION club.footvers_advertising_admin(text,text,jsonb),
        club.footvers_wallet(uuid,bigint,uuid,text,timestamptz,text,text,jsonb) FROM PUBLIC;
      DO $verify$
      DECLARE src text; anchor text;
      BEGIN
        -- A login with either wallet role cannot vouch for a checkpoint.
        src:=pg_get_functiondef('club.footvers_checkpoint_authority(text,bytea)'::regprocedure);
        anchor:='AND has_schema_privilege(r.oid,''club'',''USAGE'')';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_authority_changed'; END IF;
        EXECUTE replace(src,anchor,anchor||$patch$
          AND NOT has_function_privilege(r.oid,'club.footvers_advertising_admin(text,text,jsonb)','EXECUTE')
          AND NOT has_function_privilege(r.oid,
            'club.footvers_wallet(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')$patch$);

        IF EXISTS(SELECT 1 FROM footvers.footvers_campaigns c LEFT JOIN (
            SELECT campaign_id,sum(amount_cents) AS spent FROM footvers.ad_daily GROUP BY campaign_id
          ) d ON d.campaign_id=c.id WHERE c.cap_cents IS NOT NULL
            AND (c.spent_cents<>coalesce(d.spent,0) OR c.price_revision<>1 OR c.unit_cost_cents<>1))
          THEN RAISE EXCEPTION 'footvers_spend_backfill_mismatch'; END IF;
      END $verify$;
      """;
}
