using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228074000_FootVersPaymentCheckpoint")]
public sealed class FootVersPaymentCheckpoint : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Watermark);
        builder.Sql(Import);
        builder.Sql(Delivery);
    }

    private const string Watermark = """
      LOCK TABLE club.footvers_payment_issuers,club.footvers_payment_credits,
        club.footvers_payment_reversals IN ACCESS EXCLUSIVE MODE;
      -- A rotating authority must never reset the club's high-water mark.
      -- Only the latest manifest is needed here. Finance retains the originals.
      CREATE TABLE club.footvers_payment_checkpoints (
        club_id text PRIMARY KEY REFERENCES club.organizations(id) CHECK(club_id='lefteria_fc'),
        bound_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(isfinite(bound_at)),
        complete_through timestamptz CHECK(isfinite(complete_through)),
        recorded_at timestamptz CHECK(isfinite(recorded_at) AND complete_through<=recorded_at),
        evidence_digest bytea CHECK(octet_length(evidence_digest)=32),
        key_digest bytea CHECK(octet_length(key_digest)=32),
        event_count integer CHECK(event_count BETWEEN 0 AND 1000000),
        ledger_digest bytea CHECK(octet_length(ledger_digest)=32),
        availability text CHECK(availability IN ('paused','available')),
        confirmed boolean NOT NULL DEFAULT false,
        CHECK(num_nonnulls(complete_through,recorded_at,evidence_digest,key_digest,
          event_count,ledger_digest,availability) IN (0,7)),
        CHECK(NOT confirmed OR (complete_through IS NOT NULL AND complete_through>=bound_at AND availability='available'))
      );
      ALTER TABLE club.footvers_payment_checkpoints ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.footvers_payment_checkpoints FROM PUBLIC;
      INSERT INTO club.footvers_payment_checkpoints(club_id)
        SELECT DISTINCT club_id FROM club.footvers_payment_issuers;

      -- This row is the serialization point shared with the reconciler. An
      -- event waits for an in-flight checkpoint or invalidates it on commit.
      -- A binding change also requires a statement signed after that change.
      CREATE FUNCTION club.footvers_invalidate_checkpoint() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $dirty$
      DECLARE binding boolean:=TG_TABLE_NAME='footvers_payment_issuers';
      BEGIN
        IF TG_OP='TRUNCATE' THEN
          UPDATE club.footvers_payment_checkpoints SET confirmed=false,
            bound_at=CASE WHEN binding THEN clock_timestamp() ELSE bound_at END;
        ELSE
          INSERT INTO club.footvers_payment_checkpoints AS p(club_id)
            VALUES(CASE WHEN TG_OP='DELETE' THEN OLD.club_id ELSE NEW.club_id END)
          ON CONFLICT(club_id) DO UPDATE SET confirmed=false,
            bound_at=CASE WHEN binding THEN clock_timestamp() ELSE p.bound_at END;
        END IF;
        RETURN NULL;
      END $dirty$;
      REVOKE ALL ON FUNCTION club.footvers_invalidate_checkpoint() FROM PUBLIC;
      DO $setup$
      DECLARE source text;
      BEGIN
        FOREACH source IN ARRAY ARRAY['footvers_payment_issuers','footvers_payment_credits',
          'footvers_payment_reversals'] LOOP
          EXECUTE format('CREATE TRIGGER footvers_checkpoint_change AFTER INSERT OR UPDATE OR DELETE
            ON club.%I FOR EACH ROW EXECUTE FUNCTION club.footvers_invalidate_checkpoint()',source);
          EXECUTE format('CREATE TRIGGER footvers_checkpoint_clear AFTER TRUNCATE
            ON club.%I FOR EACH STATEMENT EXECUTE FUNCTION club.footvers_invalidate_checkpoint()',source);
        END LOOP;
        IF EXISTS(SELECT 1 FROM club.footvers_payment_checkpoints WHERE confirmed OR complete_through IS NOT NULL)
          THEN RAISE EXCEPTION 'footvers_unexpected_checkpoint'; END IF;
      END $setup$;

      -- An ambiguous rotation, expired login or missing reversal permission
      -- also pauses delivery. No new role, issuer or execution grant is added.
      CREATE FUNCTION club.footvers_checkpoint_authority(_club text,_key bytea) RETURNS name
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $authority$
        SELECT i.login_name FROM club.footvers_payment_issuers i
        JOIN pg_roles r ON r.oid=i.login_oid AND r.rolname=i.login_name
        WHERE i.club_id=_club AND i.key_digest=_key AND r.rolcanlogin
          AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_issuers other
            WHERE other.club_id=i.club_id AND other.login_oid<>i.login_oid)
          AND (r.rolvaliduntil IS NULL OR r.rolvaliduntil>clock_timestamp())
          AND NOT (r.rolinherit OR r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
          AND NOT EXISTS(SELECT 1 FROM pg_auth_members WHERE member=r.oid OR roleid=r.oid)
          AND NOT has_function_privilege(r.oid,'club.footvers_world_admin(text,text,jsonb)','EXECUTE')
          AND NOT has_function_privilege(r.oid,
            'club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)','EXECUTE')
          AND has_schema_privilege(r.oid,'club','USAGE')
          AND has_function_privilege(r.oid,'club.footvers_record_payment(jsonb)','EXECUTE')
          AND has_function_privilege(r.oid,'club.footvers_record_checkpoint(jsonb)','EXECUTE')
      $authority$;
      REVOKE ALL ON FUNCTION club.footvers_checkpoint_authority(text,bytea) FROM PUBLIC;
      """;

    private const string Import = """
      CREATE FUNCTION club.footvers_record_checkpoint(_event jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $import$
      DECLARE
        fields text[]:=ARRAY['state','status','club_id','occurred_at','event_count',
          'ledger_digest','evidence_digest','key_digest'];
        tenant text:=_event->>'club_id'; disposition text:=_event->>'status';
        issuer bytea; evidence bytea; through_at timestamptz; expected bytea; total integer;
        prior club.footvers_payment_checkpoints%ROWTYPE; matches boolean:=false;
      BEGIN
        IF jsonb_typeof(_event) IS DISTINCT FROM 'object' OR octet_length(_event::text)>2048
            OR NOT (_event ?& fields) OR _event-fields<>'{}'::jsonb
            OR EXISTS(SELECT 1 FROM jsonb_each(_event) e
              WHERE jsonb_typeof(e.value)<>CASE WHEN e.key='event_count' THEN 'number' ELSE 'string' END)
            OR _event->>'state'<>'checkpoint' OR disposition NOT IN ('available','paused')
            OR tenant IS DISTINCT FROM 'lefteria_fc'
            OR (_event->>'event_count') COLLATE "C" !~ '^(0|[1-9][0-9]{0,5}|1000000)$'
            OR (_event->>'ledger_digest') COLLATE "C" !~ '^[0-9a-f]{64}$'
            OR (_event->>'evidence_digest') COLLATE "C" !~ '^[0-9a-f]{64}$'
            OR (_event->>'key_digest') COLLATE "C" !~ '^[0-9a-f]{64}$'
            OR (_event->>'occurred_at') COLLATE "C" !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$'
            OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        total:=(_event->>'event_count')::integer;
        expected:=decode(_event->>'ledger_digest','hex');
        evidence:=decode(_event->>'evidence_digest','hex');
        issuer:=decode(_event->>'key_digest','hex');
        through_at:=(_event->>'occurred_at')::timestamptz;
        IF through_at>clock_timestamp() OR
            to_char(through_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS"Z"')<>_event->>'occurred_at'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

        PERFORM 1 FROM club.footvers_payment_issuers i WHERE i.login_name=session_user
          AND i.club_id=tenant AND i.key_digest=issuer FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO prior FROM club.footvers_payment_checkpoints WHERE club_id=tenant FOR UPDATE;
        IF NOT FOUND OR club.footvers_checkpoint_authority(tenant,issuer) IS DISTINCT FROM session_user
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF through_at<prior.complete_through THEN
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        IF through_at=prior.complete_through THEN
          IF prior.evidence_digest=evidence AND prior.key_digest=issuer
              AND prior.event_count=total AND prior.ledger_digest=expected AND prior.availability=disposition
            THEN RETURN false; END IF;
          -- Even a pause can share a UTC second with a positive manifest.
          -- Latch a hold on contradictions. Keep the original watermark and
          -- digest so neither tied statement can ever restore delivery.
          UPDATE club.footvers_payment_checkpoints SET confirmed=false WHERE club_id=tenant;
          RETURN true;
        END IF;

        -- The digests cover exact signed payloads, once per accepted event.
        -- Never filter out newer events just to make an earlier manifest fit.
        IF disposition='available' AND through_at>=prior.bound_at AND through_at+interval '5 minutes'>clock_timestamp() THEN
          WITH events AS MATERIALIZED (
            SELECT evidence_digest,occurred_at FROM club.footvers_payment_credits WHERE club_id=tenant
            UNION ALL
            SELECT evidence_digest,occurred_at FROM club.footvers_payment_reversals WHERE club_id=tenant
            LIMIT 1000001
          )
          SELECT count(*)=total AND coalesce(max(occurred_at)<=through_at,true)
            AND sha256(coalesce(string_agg(evidence_digest,''::bytea ORDER BY evidence_digest),''::bytea))=expected
            INTO matches FROM events;
        END IF;
        -- A newer pause or mismatch is a successful recording. Raising here
        -- would roll back the hold and resurrect the previous positive answer.
        UPDATE club.footvers_payment_checkpoints SET complete_through=through_at,recorded_at=clock_timestamp(),
          key_digest=issuer,evidence_digest=evidence,event_count=total,ledger_digest=expected,
          availability=disposition,confirmed=matches WHERE club_id=tenant;
        RETURN true;
      END $import$;
      REVOKE ALL ON FUNCTION club.footvers_record_checkpoint(jsonb) FROM PUBLIC;
      """;

    private const string Delivery = """
      -- Use the signed UTC coverage time, never arrival, activation, refresh
      -- or device time. An expired checkpoint cannot be refreshed by replay.
      CREATE FUNCTION club.footvers_payment_window(_club text)
      RETURNS TABLE(payment_status text,paid_delivery_until timestamptz)
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $window$
        WITH assessed AS (
          SELECT CASE
              WHEN p.complete_through IS NULL THEN 'missing'
              WHEN p.availability='paused' THEN 'paused'
              WHEN p.complete_through>t.instant OR p.complete_through+interval '5 minutes'<=t.instant THEN 'stale'
              WHEN NOT p.confirmed OR club.footvers_checkpoint_authority(_club,p.key_digest) IS NULL THEN 'incomplete'
              ELSE 'current' END AS status,
            p.complete_through+interval '5 minutes' AS deadline
          FROM (SELECT clock_timestamp() AS instant) t LEFT JOIN club.footvers_payment_checkpoints p ON p.club_id=_club
        )
        SELECT status,CASE WHEN status='current' THEN deadline END FROM assessed
      $window$;
      REVOKE ALL ON FUNCTION club.footvers_payment_window(text) FROM PUBLIC;

      -- Used by the settlement trigger, public pages, venue selection, meetup
      -- projection, invitation replies and both alert claim and final recheck.
      CREATE OR REPLACE FUNCTION club.footvers_credit_matches(_placement club.footvers_campaigns,_invoice bytea)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $match$
        SELECT EXISTS(SELECT 1 FROM club.footvers_payment_window((_placement).club_id)
          WHERE paid_delivery_until IS NOT NULL) AND EXISTS(
          SELECT 1 FROM club.footvers_payment_credits e
          WHERE e.club_id=(_placement).club_id AND e.business_id=(_placement).business_id
            AND e.campaign_id=(_placement).id AND e.kind=(_placement).kind AND e.days=(_placement).days
            AND e.amount_cents=(_placement).amount_cents AND e.currency='EUR' AND e.invoice_digest=_invoice
            AND CASE (_placement).state WHEN 'quoted' THEN e.quote_revision=(_placement).revision
              WHEN 'active' THEN e.quote_revision=(_placement).revision-1 ELSE false END
            AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals r
              WHERE r.club_id=e.club_id AND r.payment_digest=e.payment_digest))
      $match$;

      -- These writes already hold page locks. Never wait here for a reversal
      -- that holds the watermark and needs the same page. Reject the attempt
      -- instead. System cancellations, withdrawals and unrelated messages
      -- remain available. Participant replies, including cancel and decline,
      -- still require venue eligibility in footvers_meeting.
      CREATE FUNCTION club.footvers_guard_paid_change() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $guard$
      BEGIN
        PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=NEW.club_id FOR SHARE NOWAIT;
        IF NOT FOUND OR NOT EXISTS(SELECT 1 FROM club.footvers_payment_window(NEW.club_id)
            WHERE paid_delivery_until IS NOT NULL)
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        RETURN NEW;
      EXCEPTION WHEN lock_not_available THEN
        RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
      END $guard$;
      REVOKE ALL ON FUNCTION club.footvers_guard_paid_change() FROM PUBLIC;
      CREATE TRIGGER footvers_checkpoint_required BEFORE INSERT ON club.footvers_settlements
        FOR EACH ROW EXECUTE FUNCTION club.footvers_guard_paid_change();
      CREATE TRIGGER footvers_checkpoint_required BEFORE INSERT OR UPDATE OF state ON club.footvers_meetups
        FOR EACH ROW WHEN (NEW.state IN ('pending','accepted')) EXECUTE FUNCTION club.footvers_guard_paid_change();

      -- The original restricted snapshot keeps all existing role, age, lease
      -- and friendship checks. Never attach a newer deadline to an older map.
      ALTER FUNCTION club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean)
        RENAME TO footvers_snapshot_content;
      CREATE FUNCTION club.footvers_snapshot(_club text,_id uuid,_sid uuid,_generation bigint,
        _listings boolean,_ads boolean,_meetups boolean,_presence boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $snapshot$
      DECLARE content jsonb; deadline timestamptz;
      BEGIN
        PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=_club FOR SHARE;
        SELECT paid_delivery_until INTO deadline FROM club.footvers_payment_window(_club);
        content:=club.footvers_snapshot_content(_club,_id,_sid,_generation,_listings,_ads,_meetups,_presence);
        IF deadline IS DISTINCT FROM (SELECT paid_delivery_until FROM club.footvers_payment_window(_club))
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        RETURN content || jsonb_build_object('paid_delivery_until',deadline);
      END $snapshot$;
      REVOKE ALL ON FUNCTION club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean),
        club.footvers_snapshot_content(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION club.footvers_world_admin(_digest text,_club text,_review jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $admin$
      DECLARE actor uuid; sid uuid; listings boolean; ads boolean;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF actor IS NULL OR _club IS DISTINCT FROM 'lefteria_fc' THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        listings:=club.footvers_enabled(_club,'paid_listings');
        ads:=club.footvers_enabled(_club,'ads');
        IF _review IS NULL THEN
          RETURN (SELECT to_jsonb(w) || jsonb_build_object('businesses',club.footvers_pages(_club,NULL,listings,ads))
            FROM club.footvers_payment_window(_club) w);
        END IF;
        IF jsonb_typeof(_review) IS DISTINCT FROM 'object' OR octet_length(_review::text)>1024
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF club.footvers_decide(_club,NULL,actor,_review,listings,ads) THEN
          SELECT id INTO STRICT sid FROM identity.admin_sessions WHERE token_digest=_digest AND admin_account_id=actor
            AND revoked_at IS NULL AND expires_at>clock_timestamp();
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            organization_id,action,outcome,reason_code,subject_digest)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,sid,_club,'admin.footvers.'||(_review->>'target'),
            'succeeded',(_review->>'decision')||'.r'||(_review->>'revision'),encode(sha256(convert_to(_review->>'id','UTF8')),'hex'));
        END IF;
        RETURN jsonb_build_object('updated',true);
      END $admin$;

      REVOKE ALL ON FUNCTION club.footvers_world_admin(text,text,jsonb) FROM PUBLIC;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      -- Removing the gate could re-enable held payments. Preserve the watermark,
      -- event ledgers and settlements, disable dispatch and repair forward.
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_payment_checkpoint_requires_forward_recovery'; END $protect$;
      """);
}
