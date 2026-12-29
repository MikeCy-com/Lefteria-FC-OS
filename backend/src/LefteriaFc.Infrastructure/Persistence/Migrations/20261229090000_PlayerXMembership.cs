using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261229090000_PlayerXMembership")]
public sealed class PlayerXMembership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Tables + "\n" + Staff + "\n" + Learner);

    private const string Tables = """
        -- An offer is immutable. A publication selects the single price already
        -- consumed by the Academy player checkout. Existing orders keep their price.
        CREATE TABLE hub.playerx_offers (
          id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
          label text NOT NULL CHECK (label=btrim(label) AND length(label) BETWEEN 2 AND 64 AND label !~ '[[:cntrl:]<>]'),
          price_cents bigint NOT NULL CHECK (price_cents BETWEEN 100 AND 1000000),
          state text NOT NULL CHECK (state IN ('draft','published','archived')),
          version integer NOT NULL CHECK (version>0),
          created_at timestamptz NOT NULL DEFAULT clock_timestamp()
        );
        CREATE UNIQUE INDEX playerx_one_publication ON hub.playerx_offers(state) WHERE state='published';
        CREATE TABLE hub.playerx_offer_events (
          revision integer PRIMARY KEY CHECK(revision>0),
          offer_id uuid NOT NULL REFERENCES hub.playerx_offers(id),
          action text NOT NULL CHECK(action IN ('create','publish','pause','archive')),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id),
          occurred_at timestamptz NOT NULL DEFAULT clock_timestamp()
        );
        -- A request is correspondence, never a charge, receipt or access grant.
        CREATE TABLE hub.playerx_requests (
          id uuid PRIMARY KEY,
          member_id uuid NOT NULL REFERENCES hub.playerx_members(id),
          fan_id uuid NOT NULL REFERENCES identity.mobile_identities(id),
          offer_id uuid NOT NULL REFERENCES hub.playerx_offers(id),
          offer_version integer NOT NULL REFERENCES hub.playerx_offer_events(revision),
          state text NOT NULL CHECK(state IN ('submitted','reviewing','declined','closed','withdrawn')),
          revision integer NOT NULL CHECK(revision BETWEEN 1 AND 3),
          created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          changed_at timestamptz NOT NULL DEFAULT clock_timestamp()
        );
        CREATE UNIQUE INDEX playerx_one_open ON hub.playerx_requests(member_id) WHERE state IN ('submitted','reviewing');
        CREATE INDEX playerx_request_queue ON hub.playerx_requests(created_at,id) WHERE state IN ('submitted','reviewing');
        CREATE INDEX playerx_request_history ON hub.playerx_requests(member_id,created_at DESC);
        CREATE TABLE hub.playerx_notices (
          id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY CHECK(id BETWEEN 1 AND 9007199254740991),
          member_id uuid NOT NULL REFERENCES hub.playerx_members(id),
          kind text NOT NULL CHECK(kind IN ('welcome','submitted','reviewing','declined','closed','withdrawn',
            'active','expires_soon','inactive','pending','age_review','available')),
          request_id uuid REFERENCES hub.playerx_requests(id),
          staff_id uuid REFERENCES identity.admin_accounts(id),
          occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          read_at timestamptz,
          UNIQUE(request_id,kind)
        );
        CREATE INDEX playerx_member_inbox ON hub.playerx_notices(member_id,id DESC);
        ALTER TABLE hub.playerx_offers ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_offer_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_requests ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_notices ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON hub.playerx_offers,hub.playerx_offer_events,hub.playerx_requests,hub.playerx_notices FROM PUBLIC;

        CREATE FUNCTION hub.playerx_current_offer() RETURNS SETOF hub.playerx_offers
        LANGUAGE sql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $offer$
          SELECT o.* FROM hub.playerx_offers o JOIN hub.fan_plan_prices p
            ON p.organization_id='lefteria_fc_academy' AND p.track='player'
              AND p.is_enabled AND p.monthly_price_cents=o.price_cents
          WHERE o.state='published' FOR SHARE OF o,p
        $offer$;
        REVOKE ALL ON FUNCTION hub.playerx_current_offer() FROM PUBLIC;
        """;

    private const string Staff = """
        CREATE FUNCTION hub.admin_playerx_membership(_digest text,_action text,_revision integer,
          _id uuid,_label text,_price bigint,_delivery boolean) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $staff$
        DECLARE owner_id uuid; current_rev integer; selected hub.playerx_offers%ROWTYPE;
          ticket hub.playerx_requests%ROWTYPE; next_state text; academy constant text:='lefteria_fc_academy';
        BEGIN
          SELECT actor_id INTO owner_id FROM club.authorize_admin_football(_digest,academy) WHERE account_role='super_admin';
          IF owner_id IS NULL THEN RAISE EXCEPTION 'membership_denied' USING ERRCODE='42501'; END IF;
          IF _action IS NULL OR _action NOT IN ('read','create','publish','pause','archive','review','decline','close')
            OR (_action<>'read' AND (_revision IS NULL OR _revision<0))
            OR (_action NOT IN ('read','create') AND _id IS NULL)
            THEN RAISE EXCEPTION 'invalid_action' USING ERRCODE='22023'; END IF;
          IF _action IN ('create','publish','pause','archive') THEN
            LOCK TABLE hub.playerx_offer_events IN SHARE ROW EXCLUSIVE MODE;
            SELECT coalesce(max(revision),0) INTO current_rev FROM hub.playerx_offer_events;
            IF current_rev<>_revision THEN RAISE EXCEPTION 'stale_catalog' USING ERRCODE='40001'; END IF;
            current_rev:=current_rev+1;
            IF _action='create' THEN
              IF _label IS NULL OR length(btrim(_label)) NOT BETWEEN 2 AND 64 OR _label ~ '[[:cntrl:]<>]'
                OR _price IS NULL OR _price NOT BETWEEN 100 AND 1000000
                OR (SELECT count(*) FROM hub.playerx_offers WHERE state<>'archived')>=30
                THEN RAISE EXCEPTION 'invalid_offer' USING ERRCODE='22023'; END IF;
              INSERT INTO hub.playerx_offers(label,price_cents,state,version)
                VALUES(btrim(_label),_price,'draft',current_rev) RETURNING * INTO selected;
            ELSE
              SELECT * INTO selected FROM hub.playerx_offers WHERE id=_id FOR UPDATE;
              IF NOT FOUND OR selected.state='archived' OR (_action='pause')<>(selected.state='published')
                THEN RAISE EXCEPTION 'stale_offer' USING ERRCODE='40001'; END IF;
              IF _action='publish' THEN
                UPDATE hub.playerx_offers SET state='draft',version=current_rev WHERE state='published';
                INSERT INTO hub.fan_plan_prices(organization_id,track,monthly_price_cents,is_enabled)
                  VALUES(academy,'player',selected.price_cents,true)
                  ON CONFLICT(organization_id,track) DO UPDATE SET monthly_price_cents=EXCLUDED.monthly_price_cents,
                    is_enabled=true,updated_at=clock_timestamp();
              ELSIF _action='pause' THEN
                UPDATE hub.fan_plan_prices SET is_enabled=false,updated_at=clock_timestamp()
                  WHERE organization_id=academy AND track='player' AND monthly_price_cents=selected.price_cents;
              END IF;
              UPDATE hub.playerx_offers SET version=current_rev,
                state=CASE _action WHEN 'publish' THEN 'published' WHEN 'pause' THEN 'draft' ELSE 'archived' END
                WHERE id=selected.id;
            END IF;
            INSERT INTO hub.playerx_offer_events VALUES(current_rev,selected.id,_action,owner_id,clock_timestamp());
          ELSIF _action<>'read' THEN
            -- All ticket transitions lock the member before the request.
            PERFORM 1 FROM hub.playerx_members m JOIN hub.playerx_requests r ON r.member_id=m.id
              WHERE r.id=_id AND m.organization_id=academy AND m.kind='fan_player' FOR UPDATE OF m;
            IF NOT FOUND THEN RAISE EXCEPTION 'unknown_request' USING ERRCODE='40001'; END IF;
            SELECT * INTO ticket FROM hub.playerx_requests WHERE id=_id FOR UPDATE;
            IF ticket.revision<>_revision OR ticket.state NOT IN ('submitted','reviewing') OR
               (_action='review' AND ticket.state<>'submitted') OR (_action='close' AND ticket.state<>'reviewing')
               THEN RAISE EXCEPTION 'stale_request' USING ERRCODE='40001'; END IF;
            IF _action='review' AND (_delivery IS NOT TRUE OR NOT EXISTS(
                SELECT 1 FROM hub.playerx_current_offer() o WHERE o.id=ticket.offer_id AND o.version=ticket.offer_version)
                OR NOT EXISTS(SELECT 1 FROM hub.playerx_members m WHERE m.id=ticket.member_id AND NOT m.paused
                  AND m.subject_key=hub.playerx_subject(academy,'fan_player',ticket.fan_id::text))
                OR hub.fan_checkout_track_available(academy,'player') IS NOT TRUE
                OR hub.fan_subscription_age_eligible(ticket.fan_id,academy,'player') IS NOT TRUE
                OR EXISTS(SELECT 1 FROM hub.fan_subscriptions s WHERE s.organization_id=academy
                  AND s.subscriber_identity_id=ticket.fan_id AND s.status IN ('active','pending','past_due')))
              THEN RAISE EXCEPTION 'review_no_longer_available' USING ERRCODE='40001'; END IF;
            next_state:=CASE _action WHEN 'review' THEN 'reviewing' WHEN 'close' THEN 'closed' ELSE 'declined' END;
            UPDATE hub.playerx_requests SET state=next_state,revision=revision+1,changed_at=clock_timestamp() WHERE id=_id;
            INSERT INTO hub.playerx_notices(member_id,kind,request_id,staff_id) VALUES(ticket.member_id,next_state,_id,owner_id);
          END IF;
          IF _action<>'read' THEN
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
              VALUES(gen_random_uuid(),'admin',clock_timestamp(),owner_id,'admin.playerx.membership','succeeded',academy,_action);
          END IF;
          RETURN jsonb_build_object(
            'revision',(SELECT coalesce(max(revision),0) FROM hub.playerx_offer_events),
            'offers',coalesce((SELECT jsonb_agg(jsonb_build_object('id',id,'label',label,'price_cents',price_cents,
              'state',state,'version',version) ORDER BY (state='published') DESC,created_at DESC)
              FROM hub.playerx_offers WHERE state<>'archived'),'[]'::jsonb),
            'queue_size',(SELECT count(*) FROM hub.playerx_requests WHERE state IN ('submitted','reviewing')),
            'requests',coalesce((SELECT jsonb_agg(to_jsonb(row_data) ORDER BY row_data.created_at,row_data.id)
              FROM (SELECT r.id,r.revision,r.state,r.created_at,m.school_code,o.label,o.price_cents,
                (NOT m.paused AND o.state='published' AND o.version=r.offer_version AND _delivery IS TRUE) AS current_offer
                FROM hub.playerx_requests r JOIN hub.playerx_members m ON m.id=r.member_id JOIN hub.playerx_offers o ON o.id=r.offer_id
                WHERE r.state IN ('submitted','reviewing') AND m.organization_id=academy AND m.kind='fan_player'
                ORDER BY r.created_at,r.id LIMIT 40) row_data),'[]'::jsonb));
        END $staff$;
        REVOKE ALL ON FUNCTION hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean) FROM PUBLIC;
        """;

    private const string Learner = """
        CREATE FUNCTION hub.playerx_membership(_audience text,_token bytea,_delivery boolean,_action text,
          _id uuid,_offer uuid,_version integer,_price bigint,_through bigint) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $member$
        DECLARE m hub.playerx_members%ROWTYPE; auth record; selected hub.playerx_offers%ROWTYPE;
          ticket hub.playerx_requests%ROWTYPE; receipt jsonb; can_request boolean:=false; disposition text;
          recent text; event_kind text; academy constant text:='lefteria_fc_academy';
        BEGIN
          SELECT p.* INTO STRICT m FROM identity.playerx_sessions s
            JOIN hub.playerx_members p ON p.id=s.school_member AND NOT p.paused
            WHERE s.audience=_audience AND s.token_digest=_token AND s.expires_at>clock_timestamp()
              AND p.organization_id=academy AND p.kind='fan_player' FOR UPDATE OF p;
          SELECT * INTO STRICT auth FROM identity.resolve_playerx_session(_audience,_token);
          IF auth.actor_role IS DISTINCT FROM 'fan' OR m.subject_key IS DISTINCT FROM
             hub.playerx_subject(academy,'fan_player',auth.actor_id::text)
            THEN RAISE EXCEPTION 'membership_denied' USING ERRCODE='42501'; END IF;
          IF _action IS NULL OR _action NOT IN ('read','request','withdraw','seen')
            OR (_action IN ('request','withdraw') AND (_id IS NULL OR _version IS NULL OR _version<=0))
            OR (_action='request' AND (_offer IS NULL OR _price IS NULL OR _price NOT BETWEEN 100 AND 1000000))
            THEN RAISE EXCEPTION 'invalid_request' USING ERRCODE='22023'; END IF;

          -- Scope, price and eligibility are read again under lock at submission.
          -- A displayed price or staff acknowledgement is not proof of settlement.
          SELECT * INTO selected FROM hub.playerx_current_offer();
          IF _action='request' THEN
            PERFORM 1 FROM identity.mobile_identities WHERE id=auth.actor_id FOR UPDATE;
          END IF;
          receipt:=hub.read_mobile_fan_subscription(auth.actor_id,auth.phone,'fan',auth.expiry,academy);
          disposition:=receipt->>'status';
          IF disposition='none' AND _delivery IS TRUE AND hub.fan_checkout_track_available(academy,'player') IS TRUE THEN
            IF hub.fan_subscription_age_eligible(auth.actor_id,academy,'player') IS NOT TRUE THEN
              disposition:='age_review_required';
            ELSIF selected.id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM hub.fan_subscriptions s
                WHERE s.organization_id=academy AND s.subscriber_identity_id=auth.actor_id AND s.status IN ('active','pending','past_due')) THEN
              can_request:=true;
            END IF;
          END IF;
          IF NOT EXISTS(SELECT 1 FROM hub.playerx_notices n WHERE n.member_id=m.id) THEN
            INSERT INTO hub.playerx_notices(member_id,kind) VALUES(m.id,'welcome');
          END IF;
          SELECT n.kind INTO recent FROM hub.playerx_notices n WHERE n.member_id=m.id
            AND n.request_id IS NULL ORDER BY n.id DESC LIMIT 1;
          event_kind:=CASE
            WHEN disposition='active' AND receipt->>'audience_player'='true' THEN
              CASE WHEN (receipt->>'expires_at')::timestamptz<=clock_timestamp()+interval '72 hours' THEN 'expires_soon' ELSE 'active' END
            WHEN disposition='age_review_required' THEN 'age_review'
            WHEN disposition='pending' AND receipt->>'audience_player'='true' THEN 'pending'
            WHEN recent IN ('expires_soon','active','pending') OR disposition='past_due' THEN 'inactive'
            WHEN can_request AND recent='age_review' THEN 'available' END;
          IF event_kind IS NOT NULL AND event_kind IS DISTINCT FROM recent THEN
            INSERT INTO hub.playerx_notices(member_id,kind) VALUES(m.id,event_kind);
          END IF;
          IF _action='request' THEN
            SELECT * INTO ticket FROM hub.playerx_requests r WHERE r.id=_id;
            IF FOUND THEN
              IF ticket.member_id<>m.id OR ticket.offer_id<>_offer OR ticket.offer_version<>_version OR
                  NOT EXISTS(SELECT 1 FROM hub.playerx_offers o WHERE o.id=_offer AND o.price_cents=_price)
                THEN RAISE EXCEPTION 'request_conflict' USING ERRCODE='40001'; END IF;
            ELSE
              IF NOT can_request OR selected.id IS DISTINCT FROM _offer OR selected.version IS DISTINCT FROM _version
                OR selected.price_cents IS DISTINCT FROM _price OR EXISTS(SELECT 1 FROM hub.playerx_requests r
                  WHERE r.member_id=m.id AND r.state IN ('submitted','reviewing'))
                THEN RAISE EXCEPTION 'offer_changed' USING ERRCODE='40001'; END IF;
              INSERT INTO hub.playerx_requests(id,member_id,fan_id,offer_id,offer_version,state,revision)
                VALUES(_id,m.id,auth.actor_id,_offer,_version,'submitted',1);
              INSERT INTO hub.playerx_notices(member_id,kind,request_id) VALUES(m.id,'submitted',_id);
            END IF;
          ELSIF _action='withdraw' THEN
            UPDATE hub.playerx_requests SET state='withdrawn',revision=revision+1,changed_at=clock_timestamp()
              WHERE id=_id AND member_id=m.id AND state IN ('submitted','reviewing') AND revision=_version;
            IF NOT FOUND THEN RAISE EXCEPTION 'stale_request' USING ERRCODE='40001'; END IF;
            INSERT INTO hub.playerx_notices(member_id,kind,request_id) VALUES(m.id,'withdrawn',_id);
          ELSIF _action='seen' THEN
            IF NOT EXISTS(SELECT 1 FROM hub.playerx_notices n WHERE n.member_id=m.id AND n.id=_through)
              THEN RAISE EXCEPTION 'invalid_marker' USING ERRCODE='40001'; END IF;
            UPDATE hub.playerx_notices SET read_at=clock_timestamp() WHERE member_id=m.id AND id<=_through AND read_at IS NULL;
          END IF;
          RETURN jsonb_build_object('school_code',m.school_code,'needs_review',disposition IS NOT DISTINCT FROM 'age_review_required',
            'offer',CASE WHEN can_request THEN jsonb_build_object('id',selected.id,'label',selected.label,
              'version',selected.version,'price_cents',selected.price_cents,'state',selected.state) END,
            'request',(SELECT jsonb_build_object('id',r.id,'revision',r.revision,'state',r.state,'created_at',r.created_at,
              'label',o.label,'price_cents',o.price_cents,'school_code',m.school_code,
              'current_offer',can_request AND r.offer_id=selected.id AND r.offer_version=selected.version)
              FROM hub.playerx_requests r JOIN hub.playerx_offers o ON o.id=r.offer_id
              WHERE r.member_id=m.id AND r.state IN ('submitted','reviewing')),
            'notices',coalesce((SELECT jsonb_agg(to_jsonb(inbox) ORDER BY inbox.id DESC) FROM
              (SELECT n.id,n.kind,n.occurred_at,n.read_at IS NOT NULL AS seen FROM hub.playerx_notices n
                WHERE n.member_id=m.id ORDER BY n.id DESC LIMIT 30) inbox),'[]'::jsonb));
        EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'membership_denied' USING ERRCODE='42501';
          WHEN unique_violation THEN RAISE EXCEPTION 'request_conflict' USING ERRCODE='40001';
        END $member$;
        REVOKE ALL ON FUNCTION hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint) FROM PUBLIC;
        DO $verify$ BEGIN
          IF EXISTS (SELECT 1 FROM hub.playerx_offers) OR EXISTS(SELECT 1 FROM hub.playerx_requests)
            OR EXISTS (SELECT 1 FROM hub.playerx_notices) THEN RAISE EXCEPTION 'unexpected_membership_seed'; END IF;
        END $verify$;
        """;

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $guard$ BEGIN
          IF EXISTS(SELECT 1 FROM hub.playerx_offers) OR EXISTS(SELECT 1 FROM hub.playerx_notices) THEN
            RAISE EXCEPTION 'Keep the request history. Pause the offer and recover forward.';
          END IF;
        END $guard$;
        DROP FUNCTION hub.playerx_membership(text,bytea,boolean,text,uuid,uuid,integer,bigint,bigint);
        DROP FUNCTION hub.admin_playerx_membership(text,text,integer,uuid,text,bigint,boolean);
        DROP FUNCTION hub.playerx_current_offer();
        DROP TABLE hub.playerx_notices,hub.playerx_requests,hub.playerx_offer_events,hub.playerx_offers;
        """);
}
