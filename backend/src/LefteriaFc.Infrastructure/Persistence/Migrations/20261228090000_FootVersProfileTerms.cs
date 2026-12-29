using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228090000_FootVersProfileTerms")]
public sealed class FootVersProfileTerms : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Terms);
        builder.Sql(Import);
    }

    private const string Terms = """
      -- One immutable signed receipt per term. No fan, operator or OS administrator can grant it.
      LOCK TABLE club.footvers_payment_credits,club.footvers_payment_reversals,
        club.footvers_payment_checkpoints IN ACCESS EXCLUSIVE MODE;
      CREATE TABLE club.footvers_method_policy(
        club_id text PRIMARY KEY REFERENCES club.footvers_controls(club_id) CHECK(club_id='lefteria_fc'),
        revision integer NOT NULL CHECK(revision>0), bank_transfer boolean NOT NULL, card boolean NOT NULL
      );
      INSERT INTO club.footvers_method_policy VALUES ('lefteria_fc',1,false,false);
      CREATE TABLE club.footvers_method_history(
        club_id text NOT NULL REFERENCES club.footvers_method_policy(club_id),
        revision integer NOT NULL CHECK(revision>1), bank_transfer boolean NOT NULL, card boolean NOT NULL,
        changed_at timestamptz NOT NULL DEFAULT clock_timestamp(), changed_by uuid NOT NULL,
        PRIMARY KEY(club_id,revision)
      );
      CREATE TABLE club.footvers_profile_credits(
        club_id text NOT NULL REFERENCES club.footvers_method_policy(club_id) CHECK(club_id='lefteria_fc'),
        fan_id uuid REFERENCES identity.mobile_identities(id) ON DELETE SET NULL,
        payment_digest bytea PRIMARY KEY CHECK(octet_length(payment_digest)=32),
        invoice_digest bytea NOT NULL UNIQUE CHECK(octet_length(invoice_digest)=32),
        evidence_digest bytea NOT NULL UNIQUE CHECK(octet_length(evidence_digest)=32),
        key_digest bytea NOT NULL CHECK(octet_length(key_digest)=32),
        amount_cents integer NOT NULL CHECK(amount_cents BETWEEN 1 AND 10000000),
        currency text NOT NULL CHECK(currency='EUR'),
        method text NOT NULL CHECK(method IN ('bank_transfer','card')),
        occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
        paid_until timestamptz NOT NULL CHECK(isfinite(paid_until) AND paid_until>occurred_at),
        recorded_at timestamptz NOT NULL DEFAULT clock_timestamp() CHECK(recorded_at>=occurred_at)
      );
      CREATE INDEX footvers_profile_owner ON club.footvers_profile_credits(fan_id,paid_until DESC);
      -- One payment and one invoice can be spent exactly once across both products.
      CREATE TABLE club.footvers_credit_keys(
        payment_digest bytea PRIMARY KEY, invoice_digest bytea NOT NULL UNIQUE
      );
      INSERT INTO club.footvers_credit_keys SELECT payment_digest,invoice_digest FROM club.footvers_payment_credits;
      CREATE FUNCTION club.footvers_reserve_credit() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        INSERT INTO club.footvers_credit_keys VALUES (NEW.payment_digest,NEW.invoice_digest);
        RETURN NEW;
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_reserve_credit() FROM PUBLIC;
      CREATE TRIGGER footvers_reserve_credit BEFORE INSERT ON club.footvers_payment_credits
        FOR EACH ROW EXECUTE FUNCTION club.footvers_reserve_credit();
      CREATE TRIGGER footvers_reserve_credit BEFORE INSERT ON club.footvers_profile_credits
        FOR EACH ROW EXECUTE FUNCTION club.footvers_reserve_credit();
      CREATE TRIGGER footvers_checkpoint_change AFTER INSERT OR UPDATE OR DELETE ON club.footvers_profile_credits
        FOR EACH ROW EXECUTE FUNCTION club.footvers_invalidate_checkpoint();
      CREATE TRIGGER footvers_checkpoint_clear AFTER TRUNCATE ON club.footvers_profile_credits
        FOR EACH STATEMENT EXECUTE FUNCTION club.footvers_invalidate_checkpoint();
      ALTER TABLE club.footvers_credit_keys ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_method_policy ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_method_history ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_profile_credits ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.footvers_credit_keys,club.footvers_method_policy,
        club.footvers_method_history,club.footvers_profile_credits FROM PUBLIC;

      -- Keep the common signed reversal stream, serialization point, rotation checks,
      -- pause handling and freshness bound. Extend the exact set of covered events.
      DO $extend$
      DECLARE definition text:=pg_get_functiondef('club.footvers_record_checkpoint(jsonb)'::regprocedure);
        anchor text:='SELECT evidence_digest,occurred_at FROM club.footvers_payment_credits WHERE club_id=tenant';
      BEGIN
        IF strpos(definition,anchor)=0 OR strpos(definition,'club.footvers_profile_credits')<>0
          THEN RAISE EXCEPTION 'footvers_checkpoint_definition_changed'; END IF;
        EXECUTE replace(definition,anchor,anchor||' UNION ALL
          SELECT evidence_digest,occurred_at FROM club.footvers_profile_credits WHERE club_id=tenant');
        IF (SELECT count(*) FROM club.footvers_payment_credits)<>(SELECT count(*) FROM club.footvers_credit_keys)
          OR EXISTS(SELECT 1 FROM club.footvers_method_policy WHERE bank_transfer OR card)
          THEN RAISE EXCEPTION 'footvers_ledger_validation_failed'; END IF;
      END $extend$;
      """;

    private const string Import = """
      CREATE FUNCTION club.footvers_record_profile_credit(_event jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $import$
      DECLARE
        fields text[]:=ARRAY['state','club_id','fan_id','kind','payment_digest','invoice_digest','key_digest',
          'evidence_digest','amount_cents','currency','method','occurred_at','paid_until'];
        tenant text:=_event->>'club_id'; method_name text:=_event->>'method';
        payment bytea; evidence bytea; issuer bytea; invoice bytea; fan uuid;
        occurred timestamptz; deadline timestamptz; prior club.footvers_profile_credits%ROWTYPE;
      BEGIN
        IF jsonb_typeof(_event) IS DISTINCT FROM 'object' OR octet_length(_event::text)>2048
          OR NOT (_event ?& fields) OR _event-fields<>'{}'::jsonb
          OR tenant IS DISTINCT FROM 'lefteria_fc' OR _event->>'state'<>'paid'
          OR _event->>'kind'<>'dedicated' OR _event->>'currency'<>'EUR'
          OR method_name NOT IN ('card','bank_transfer')
          OR EXISTS(SELECT 1 FROM jsonb_each(_event) e
            WHERE jsonb_typeof(e.value)<>CASE WHEN e.key='amount_cents' THEN 'number' ELSE 'string' END
               OR (e.key LIKE '%_digest' AND (e.value #>> '{}') COLLATE "C" !~ '^[0-9a-f]{64}$')
               OR (e.key IN ('occurred_at','paid_until') AND (e.value #>> '{}') COLLATE "C"
                   !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$'))
          OR (_event->>'amount_cents') COLLATE "C" !~ '^[1-9][0-9]{0,7}$'
          OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        fan:=(_event->>'fan_id')::uuid;
        payment:=decode(_event->>'payment_digest','hex');
        evidence:=decode(_event->>'evidence_digest','hex');
        issuer:=decode(_event->>'key_digest','hex');
        invoice:=decode(_event->>'invoice_digest','hex');
        occurred:=(_event->>'occurred_at')::timestamptz;
        deadline:=(_event->>'paid_until')::timestamptz;
        IF fan::text<>_event->>'fan_id' OR fan='00000000-0000-0000-0000-000000000000'
          OR occurred>clock_timestamp() OR deadline<=occurred
          OR to_char(occurred AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS"Z"')<>_event->>'occurred_at'
          OR to_char(deadline AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS"Z"')<>_event->>'paid_until'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        PERFORM 1 FROM club.footvers_payment_issuers i WHERE i.login_name=session_user
          AND i.club_id=tenant AND i.key_digest=issuer FOR SHARE;
        IF NOT FOUND OR club.footvers_checkpoint_authority(tenant,issuer) IS DISTINCT FROM session_user
          OR has_function_privilege(session_user,'club.footvers_manage_settings(text,text,jsonb)','EXECUTE')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/payment/'||(_event->>'payment_digest'),0));
        IF EXISTS(SELECT 1 FROM club.footvers_payment_reversals WHERE club_id=tenant AND payment_digest=payment)
          THEN RAISE EXCEPTION 'reversed' USING ERRCODE='40001'; END IF;
        SELECT * INTO prior FROM club.footvers_profile_credits WHERE payment_digest=payment;
        IF FOUND THEN
          IF prior.club_id=tenant AND prior.fan_id=fan AND prior.invoice_digest=invoice
            AND prior.evidence_digest=evidence AND prior.key_digest=issuer AND prior.method=method_name
            AND prior.occurred_at=occurred AND prior.paid_until=deadline
            AND prior.amount_cents=(_event->>'amount_cents')::integer THEN RETURN false; END IF;
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        PERFORM 1 FROM club.footvers_method_policy WHERE club_id=tenant
          AND CASE method_name WHEN 'card' THEN card ELSE bank_transfer END FOR SHARE;
        IF NOT FOUND OR EXISTS(SELECT 1 FROM club.footvers_settlements WHERE invoice_digest=invoice)
          OR NOT EXISTS(SELECT 1 FROM identity.mobile_identities WHERE id=fan AND role='fan' AND is_active)
          OR club.fan_network_age(fan) IS DISTINCT FROM true
          OR EXISTS(SELECT 1 FROM club.fan_network_members WHERE identity_id=fan AND state='suspended')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        INSERT INTO club.footvers_profile_credits(club_id,fan_id,payment_digest,invoice_digest,evidence_digest,
          key_digest,amount_cents,currency,method,occurred_at,paid_until)
          VALUES(tenant,fan,payment,invoice,evidence,issuer,(_event->>'amount_cents')::integer,'EUR',
            method_name,occurred,deadline);
        RETURN true;
      END $import$;
      REVOKE ALL ON FUNCTION club.footvers_record_profile_credit(jsonb) FROM PUBLIC;

      CREATE FUNCTION club.footvers_paid_term(_club text,_fan uuid) RETURNS timestamptz
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $term$
        SELECT max(c.paid_until) FROM club.footvers_profile_credits c
          WHERE c.club_id=_club AND c.fan_id=_fan AND c.occurred_at<=clock_timestamp()
            AND c.paid_until>clock_timestamp()
            AND EXISTS(SELECT 1 FROM club.footvers_payment_window(_club) WHERE paid_delivery_until IS NOT NULL)
            AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals r
              WHERE r.club_id=_club AND r.payment_digest=c.payment_digest)
      $term$;
      REVOKE ALL ON FUNCTION club.footvers_paid_term(text,uuid) FROM PUBLIC;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_profile_terms_require_forward_recovery'; END $protect$;
      """);
}
