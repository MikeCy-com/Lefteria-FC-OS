using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261229113000_FootVersSubscriptionOrders")]
public sealed class FootVersSubscriptionOrders : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Storage);
        builder.Sql(Members);
        builder.Sql(Reconciliation);
        builder.Sql(Finance);
    }

    private const string Storage = """
      -- This independent intake switch has no runtime writer. Publishing a plan
      -- or accepting a payment method alone must never turn on requests.
      CREATE TABLE footvers.subscription_intake(
        club_id text PRIMARY KEY REFERENCES footvers.footvers_controls(club_id) CHECK(club_id='lefteria_fc'),
        enabled boolean NOT NULL DEFAULT false
      );
      INSERT INTO footvers.subscription_intake(club_id) VALUES('lefteria_fc');
      CREATE TABLE footvers.subscription_orders(
        order_id uuid PRIMARY KEY CHECK(order_id<>'00000000-0000-0000-0000-000000000000'),
        club_id text NOT NULL REFERENCES footvers.subscription_intake(club_id),
        fan_id uuid REFERENCES identity.mobile_identities(id) ON DELETE SET NULL,
        plan_id uuid NOT NULL, revision int NOT NULL,
        FOREIGN KEY(club_id,plan_id,revision) REFERENCES footvers.subscription_plan_history(club_id,plan_id,revision),
        method text NOT NULL CHECK(method IN ('bank_transfer','card')),
        created_at timestamptz NOT NULL,
        expires_at timestamptz NOT NULL CHECK(expires_at=created_at+interval '24 hours'),
        cancelled_at timestamptz CHECK(cancelled_at>=created_at AND cancelled_at<expires_at),
        payment_digest bytea UNIQUE REFERENCES club.footvers_profile_credits(payment_digest),
        CHECK(cancelled_at IS NULL OR payment_digest IS NULL),
        read_status text CHECK(read_status IN ('pending','cancelled','expired','verifying','active','expiring','ended','reversed'))
      );
      CREATE INDEX subscription_orders_owner ON footvers.subscription_orders(fan_id,created_at DESC,order_id DESC);
      CREATE INDEX subscription_orders_revision ON footvers.subscription_orders(club_id,plan_id,revision);
      ALTER TABLE footvers.subscription_intake ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.subscription_orders ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON TABLE footvers.subscription_intake,footvers.subscription_orders FROM PUBLIC;

      -- Eligibility is checked again on settlement. A coverage interruption
      -- cannot make an existing paid term disappear from the overlap check.
      CREATE FUNCTION footvers.order_eligible(_club text,_fan uuid,_tick timestamptz) RETURNS boolean
      LANGUAGE sql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(SELECT 1 FROM identity.mobile_identities m
            WHERE m.id=_fan AND m.is_active AND m.role='fan'
            AND identity.has_current_guardian_phone_grant(m.normalized_phone) IS FALSE)
          AND club.fan_network_active(_fan) IS TRUE AND footvers.player_included(_fan) IS FALSE
          AND NOT EXISTS(SELECT 1 FROM club.footvers_profile_credits c
              WHERE c.club_id=_club AND c.fan_id=_fan AND c.paid_until>_tick
                AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals r
                  WHERE r.club_id=c.club_id AND r.payment_digest=c.payment_digest))
      $f$;

      CREATE FUNCTION footvers.order_status(_cancelled timestamptz,_expires timestamptz,_paid timestamptz,
        _reversed boolean,_covered boolean,_tick timestamptz) RETURNS text
      LANGUAGE sql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT CASE WHEN _cancelled IS NOT NULL THEN 'cancelled'
          WHEN _reversed THEN 'reversed'
          WHEN _paid IS NULL THEN CASE WHEN _expires>_tick THEN 'pending' ELSE 'expired' END
          WHEN _paid<=_tick THEN 'ended'
          WHEN _covered IS NOT TRUE THEN 'verifying'
          WHEN _paid<=_tick+interval '72 hours' THEN 'expiring' ELSE 'active' END
      $f$;
      REVOKE ALL ON FUNCTION footvers.order_eligible(text,uuid,timestamptz),
        footvers.order_status(timestamptz,timestamptz,timestamptz,boolean,boolean,timestamptz) FROM PUBLIC;
      """;

    private const string Members = """
      CREATE FUNCTION club.footvers_member_orders(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE
        fields text[]:=ARRAY['action','order_id','plan_id','revision','amount_cents','duration_days','method','status'];
        op text:=_edit->>'action'; expected text:=_edit->>'status'; target uuid; plan uuid; rev int; cents int; days int;
        prev footvers.subscription_orders%ROWTYPE; tick timestamptz; admission boolean; covered boolean;
        bank boolean; cards boolean; updated boolean:=false; current_state text; deadline timestamptz;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;

        IF _edit IS NOT NULL THEN
          IF jsonb_typeof(_edit)<>'object' OR octet_length(_edit::text)>512 OR NOT (_edit ?& fields)
            OR _edit-fields<>'{}'::jsonb OR EXISTS(SELECT 1 FROM jsonb_each(_edit) e
              WHERE jsonb_typeof(e.value)<>CASE WHEN e.key IN ('revision','amount_cents','duration_days')
                THEN 'number' ELSE 'string' END)
            OR _edit->>'order_id' !~ '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
            OR _edit->>'plan_id' !~ '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
            OR _edit->>'revision' !~ '^[1-9][0-9]{0,8}$' OR _edit->>'amount_cents' !~ '^[1-9][0-9]{0,6}$'
            OR _edit->>'duration_days' !~ '^[1-9][0-9]{0,2}$' OR _edit->>'method' NOT IN ('bank_transfer','card')
            OR NOT ((op='request' AND expected='new') OR (op='cancel' AND expected='pending') OR
              (op='read' AND expected IN ('pending','cancelled','expired','verifying','active','expiring','ended','reversed')))
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          target:=(_edit->>'order_id')::uuid; plan:=(_edit->>'plan_id')::uuid;
          rev:=(_edit->>'revision')::int; cents:=(_edit->>'amount_cents')::int; days:=(_edit->>'duration_days')::int;
          IF target='00000000-0000-0000-0000-000000000000' OR plan='00000000-0000-0000-0000-000000000000'
            OR rev<2 OR cents>1000000 OR days>366 OR current_setting('transaction_isolation')<>'read committed'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('footvers/orders/'||_id::text,0));
          SELECT * INTO prev FROM footvers.subscription_orders
            WHERE order_id=target AND club_id=_club AND fan_id=_id FOR UPDATE;
          IF prev.order_id IS NOT NULL THEN
            IF prev.plan_id<>plan OR prev.revision<>rev OR prev.method<>_edit->>'method'
              OR NOT EXISTS(SELECT 1 FROM footvers.subscription_plan_history h
                WHERE h.club_id=_club AND h.plan_id=plan AND h.revision=rev
                  AND h.amount_cents=cents AND h.duration_days=days)
              THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          ELSIF op='request' THEN
            PERFORM 1 FROM club.fan_network_members n JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
              WHERE n.identity_id=_id FOR SHARE OF n,p;
            PERFORM 1 FROM footvers.subscription_plans WHERE club_id=_club AND plan_id=plan
              AND revision=rev AND status='published' AND amount_cents=cents AND duration_days=days FOR SHARE;
            IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
            PERFORM 1 FROM footvers.subscription_intake i JOIN club.footvers_method_policy m USING(club_id)
              WHERE i.club_id=_club AND i.enabled AND CASE WHEN _edit->>'method'='card' THEN m.card ELSE m.bank_transfer END
              FOR SHARE OF i,m;
            IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          ELSE RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;

        SELECT i.enabled,m.bank_transfer,m.card INTO admission,bank,cards
          FROM footvers.subscription_intake i JOIN club.footvers_method_policy m USING(club_id) WHERE i.club_id=_club;
        SELECT paid_delivery_until INTO deadline FROM club.footvers_payment_window(_club);
        tick:=clock_timestamp();
        covered:=coalesce(deadline>tick,false);
        admission:=coalesce(admission AND (bank OR cards) AND covered,false)
          AND NOT EXISTS(SELECT 1 FROM footvers.subscription_orders o WHERE o.fan_id=_id AND o.club_id=_club
            AND o.payment_digest IS NULL AND o.cancelled_at IS NULL AND o.expires_at>tick)
          AND footvers.order_eligible(_club,_id,tick);
        tick:=clock_timestamp();
        IF _expires<=tick THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF op='request' AND prev.order_id IS NULL THEN
          IF NOT admission OR deadline<=tick THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          IF (SELECT count(*) FROM footvers.subscription_orders WHERE fan_id=_id AND created_at>=tick-interval '1 hour')>=6
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          INSERT INTO footvers.subscription_orders(order_id,club_id,fan_id,plan_id,revision,method,created_at,expires_at)
            VALUES(target,_club,_id,plan,rev,_edit->>'method',tick,tick+interval '24 hours');
          updated:=true; admission:=false;
        ELSIF op='cancel' AND prev.cancelled_at IS NULL THEN
          IF prev.payment_digest IS NOT NULL OR prev.expires_at<=tick
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          UPDATE footvers.subscription_orders SET cancelled_at=tick WHERE order_id=target;
          updated:=true;
          admission:=coalesce((SELECT enabled FROM footvers.subscription_intake WHERE club_id=_club)
            AND (bank OR cards) AND covered AND footvers.order_eligible(_club,_id,tick),false);
        ELSIF op='read' THEN
          SELECT footvers.order_status(prev.cancelled_at,prev.expires_at,c.paid_until,r.payment_digest IS NOT NULL,covered,tick)
            INTO current_state FROM (SELECT prev.payment_digest AS payment_digest) o
            LEFT JOIN club.footvers_profile_credits c USING(payment_digest)
            LEFT JOIN club.footvers_payment_reversals r ON r.payment_digest=o.payment_digest AND r.club_id=_club;
          IF expected IS DISTINCT FROM current_state THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          UPDATE footvers.subscription_orders SET read_status=current_state
            WHERE order_id=target AND read_status IS DISTINCT FROM current_state;
          updated:=FOUND;
        END IF;
        IF updated THEN
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            organization_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'mobile',tick,_id,_sid,_club,'mobile.footvers.order','succeeded',op);
        END IF;
        RETURN (WITH recent AS (
          SELECT * FROM footvers.subscription_orders WHERE club_id=_club AND fan_id=_id
            ORDER BY created_at DESC,order_id DESC LIMIT 20
        ), notices AS (
          SELECT o.order_id,o.plan_id,o.revision,h.name,h.amount_cents,h.duration_days,o.method,
            o.created_at,o.expires_at,c.paid_until,o.read_status,
            footvers.order_status(o.cancelled_at,o.expires_at,c.paid_until,r.payment_digest IS NOT NULL,covered,tick) AS status
          FROM recent o JOIN footvers.subscription_plan_history h USING(club_id,plan_id,revision)
          LEFT JOIN club.footvers_profile_credits c ON c.payment_digest=o.payment_digest AND c.club_id=_club AND c.fan_id=_id
          LEFT JOIN club.footvers_payment_reversals r ON r.payment_digest=o.payment_digest AND r.club_id=_club
        )
        SELECT jsonb_build_object('can_request',admission,'bank_transfer',coalesce(bank,false),'card',coalesce(cards,false),
          'unread_count',count(*) FILTER(WHERE read_status IS DISTINCT FROM status),
          'orders',coalesce(jsonb_agg(jsonb_build_object('order_id',order_id,'plan_id',plan_id,'revision',revision,
            'name',name,'duration_days',duration_days,'amount_cents',amount_cents,'method',method,'status',status,
            'created_at',to_char(created_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
            'expires_at',to_char(expires_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
            'paid_until',to_char(paid_until AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
            'unread',read_status IS DISTINCT FROM status) ORDER BY created_at DESC,order_id DESC),'[]'::jsonb))
        FROM notices);
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_member_orders(uuid,bigint,uuid,text,timestamptz,text,jsonb) FROM PUBLIC;
      """;

    private const string Reconciliation = """
      -- The isolated issuer is the only intended caller. Preserve the shared
      -- ledger's checks, global deduplication and checkpoint invalidation.
      CREATE FUNCTION club.footvers_record_plan_credit(_event jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE
        extra text[]:=ARRAY['order_id','plan_id','revision','duration_days'];
        tenant text:=_event->>'club_id'; fan uuid; payment bytea; issuer bytea; occurred timestamptz;
        quote footvers.subscription_orders%ROWTYPE; tick timestamptz; stored boolean;
      BEGIN
        IF jsonb_typeof(_event) IS DISTINCT FROM 'object' OR octet_length(_event::text)>2048
          OR NOT (_event ?& extra) OR tenant IS DISTINCT FROM 'lefteria_fc'
          OR jsonb_typeof(_event->'order_id')<>'string' OR jsonb_typeof(_event->'plan_id')<>'string'
          OR jsonb_typeof(_event->'revision')<>'number' OR jsonb_typeof(_event->'duration_days')<>'number'
          OR _event->>'duration_days' !~ '^[1-9][0-9]{0,2}$' OR _event->>'revision' !~ '^[1-9][0-9]{0,8}$'
          OR current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        issuer:=decode(_event->>'key_digest','hex');
        IF club.footvers_checkpoint_authority(tenant,issuer) IS DISTINCT FROM session_user
          OR has_function_privilege(session_user,'club.footvers_manage_settings(text,text,jsonb)','EXECUTE')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        fan:=(_event->>'fan_id')::uuid;
        payment:=decode(_event->>'payment_digest','hex');
        occurred:=(_event->>'occurred_at')::timestamptz;
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/orders/'||fan::text,0));
        SELECT o.* INTO quote FROM footvers.subscription_orders o
          JOIN footvers.subscription_plan_history h USING(club_id,plan_id,revision)
          WHERE o.order_id=(_event->>'order_id')::uuid AND o.order_id::text=_event->>'order_id'
            AND o.club_id=tenant AND o.fan_id=fan AND o.cancelled_at IS NULL
            AND o.plan_id::text=_event->>'plan_id' AND o.revision=(_event->>'revision')::int
            AND o.method=_event->>'method' AND h.status='published'
            AND h.amount_cents=(_event->>'amount_cents')::int AND h.duration_days=(_event->>'duration_days')::int
            AND occurred>=o.created_at AND occurred<o.expires_at
            AND (_event->>'paid_until')::timestamptz=occurred+make_interval(hours=>24*h.duration_days)
          FOR UPDATE OF o;
        IF NOT FOUND OR (quote.payment_digest IS NOT NULL AND quote.payment_digest<>payment)
          THEN RAISE EXCEPTION 'mismatch' USING ERRCODE='40001'; END IF;
        IF quote.payment_digest IS NULL THEN
          PERFORM 1 FROM club.fan_network_members n JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
            WHERE n.identity_id=fan FOR SHARE OF n,p;
          tick:=clock_timestamp();
          IF tick>=quote.expires_at OR footvers.order_eligible(tenant,fan,tick) IS NOT TRUE
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        END IF;
        -- All base fields (including types and exact key set) and any replay
        -- are validated inside this same transaction by the original importer.
        stored:=club.footvers_record_profile_credit(_event-extra);
        IF quote.payment_digest IS NOT NULL AND stored IS FALSE THEN RETURN false; END IF;
        IF stored IS NOT TRUE OR quote.payment_digest IS NOT NULL OR clock_timestamp()>=quote.expires_at
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        UPDATE footvers.subscription_orders SET payment_digest=payment WHERE order_id=quote.order_id;
        RETURN true;
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_record_plan_credit(jsonb) FROM PUBLIC;
      """;

    private const string Finance = """
      CREATE FUNCTION club.footvers_subscription_history(_digest text,_club text) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; tick timestamptz;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM identity.admin_accounts WHERE id=actor AND is_active AND role='super_admin')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        tick:=clock_timestamp();
        RETURN (WITH totals AS (
          SELECT o.plan_id,o.revision,
            count(*) FILTER(WHERE o.cancelled_at IS NULL AND o.payment_digest IS NULL AND o.expires_at>tick) AS pending,
            count(c.payment_digest) AS settled,count(r.payment_digest) AS reversed,
            coalesce(sum(c.amount_cents) FILTER(WHERE r.payment_digest IS NULL),0) AS net
          FROM footvers.subscription_orders o
          LEFT JOIN club.footvers_profile_credits c ON c.club_id=o.club_id AND c.payment_digest=o.payment_digest
          LEFT JOIN club.footvers_payment_reversals r ON r.club_id=o.club_id AND r.payment_digest=o.payment_digest
          WHERE o.club_id=_club GROUP BY GROUPING SETS ((o.plan_id,o.revision),())
        ), recent AS (
          SELECT * FROM footvers.subscription_plan_history WHERE club_id=_club
            ORDER BY changed_at DESC,revision DESC,plan_id DESC LIMIT 60
        )
        SELECT jsonb_build_object('requests_enabled',i.enabled,'bank_transfer',m.bank_transfer,'card',m.card,
          'payment_status',w.payment_status,'pending_count',t.pending,'settled_count',t.settled,
          'reversed_count',t.reversed,'net_cents',t.net,'history',coalesce((
            SELECT jsonb_agg(jsonb_build_object('plan_id',h.plan_id,'revision',h.revision,'name',h.name,
              'amount_cents',h.amount_cents,'duration_days',h.duration_days,'status',h.status,
              'changed_at',to_char(h.changed_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
              'pending_count',coalesce(s.pending,0),'settled_count',coalesce(s.settled,0),
              'reversed_count',coalesce(s.reversed,0),'net_cents',coalesce(s.net,0))
              ORDER BY h.changed_at DESC,h.revision DESC,h.plan_id DESC)
            FROM recent h LEFT JOIN totals s USING(plan_id,revision)),'[]'::jsonb))
        FROM footvers.subscription_intake i JOIN club.footvers_method_policy m USING(club_id)
          CROSS JOIN club.footvers_payment_window(_club) w CROSS JOIN totals t
          WHERE i.club_id=_club AND t.plan_id IS NULL);
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_subscription_history(text,text) FROM PUBLIC;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      LOCK TABLE footvers.subscription_intake,footvers.subscription_orders IN ACCESS EXCLUSIVE MODE;
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.subscription_orders) OR EXISTS(SELECT 1 FROM footvers.subscription_intake WHERE enabled)
          THEN RAISE EXCEPTION 'FootVers orders exist or intake enabled. Use forward recovery.'; END IF;
      END $guard$;
      DROP FUNCTION club.footvers_subscription_history(text,text),club.footvers_record_plan_credit(jsonb),
        club.footvers_member_orders(uuid,bigint,uuid,text,timestamptz,text,jsonb),
        footvers.order_eligible(text,uuid,timestamptz),
        footvers.order_status(timestamptz,timestamptz,timestamptz,boolean,boolean,timestamptz);
      DROP TABLE footvers.subscription_orders,footvers.subscription_intake;
      """);
}
