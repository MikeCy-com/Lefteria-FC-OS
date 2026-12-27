using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228005000_FootVersWorld")]
public sealed class FootVersWorld : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Tables);
        builder.Sql(Privacy);
        builder.Sql(Projection);
        builder.Sql(Commerce);
        builder.Sql(PrivateActivities);
        builder.Sql(EntryPoints);
    }

    private const string Tables = """
      -- No backfill. These coordinates are public commercial premises, never device samples.
      CREATE TABLE club.footvers_businesses (
        id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
        club_id text NOT NULL REFERENCES club.organizations(id) CHECK(club_id='lefteria_fc'),
        owner_id uuid NOT NULL REFERENCES identity.mobile_identities(id),
        name text NOT NULL CHECK(length(btrim(name)) BETWEEN 2 AND 80 AND name !~ '[[:cntrl:]]'),
        address text NOT NULL CHECK(length(btrim(address)) BETWEEN 3 AND 180 AND address !~ '[[:cntrl:]]'),
        description text NOT NULL CHECK(length(btrim(description)) BETWEEN 1 AND 400 AND description !~ '[[:cntrl:]]'),
        category text NOT NULL CHECK(category IN ('cafe','restaurant','sport','other')),
        latitude double precision NOT NULL CHECK(latitude BETWEEN -90 AND 90),
        longitude double precision NOT NULL CHECK(longitude BETWEEN -180 AND 180),
        state text NOT NULL DEFAULT 'pending' CHECK(state IN ('pending','approved','rejected','revoked')),
        revision integer NOT NULL DEFAULT 1 CHECK(revision>0),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        UNIQUE(club_id,id)
      );
      CREATE INDEX footvers_business_owner ON club.footvers_businesses(club_id,owner_id,created_at);
      CREATE INDEX footvers_business_review ON club.footvers_businesses(club_id,state,updated_at);

      CREATE TABLE club.footvers_campaigns (
        id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
        club_id text NOT NULL, business_id uuid NOT NULL,
        kind text NOT NULL CHECK(kind IN ('listing','ad')),
        copy text NOT NULL CHECK(length(btrim(copy)) BETWEEN 1 AND 200 AND copy !~ '[[:cntrl:]]'),
        days integer NOT NULL CHECK(days BETWEEN 1 AND 90),
        state text NOT NULL DEFAULT 'pending' CHECK(state IN ('pending','quoted','active','rejected','revoked')),
        revision integer NOT NULL DEFAULT 1 CHECK(revision>0),
        amount_cents integer CHECK(amount_cents BETWEEN 1 AND 10000000),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        starts_at timestamptz, expires_at timestamptz,
        FOREIGN KEY(club_id,business_id) REFERENCES club.footvers_businesses(club_id,id),
        UNIQUE(club_id,id,amount_cents),
        CHECK(state NOT IN ('quoted','active') OR amount_cents IS NOT NULL),
        CHECK(state<>'active' OR starts_at IS NOT NULL),
        CHECK((starts_at IS NULL AND expires_at IS NULL) OR
          (state IN ('active','revoked') AND starts_at IS NOT NULL AND isfinite(starts_at)
            AND expires_at IS NOT NULL AND expires_at=starts_at+days*interval '24 hours'))
      );
      CREATE INDEX footvers_business_campaign ON club.footvers_campaigns(club_id,business_id,kind,state,expires_at);

      -- A human verifies a paid EUR invoice outside the app. No provider, card data
      -- or synthetic payment receipts. The immutable ledger prevents double use
      -- even after the campaign is revoked or expires. The invoice stays in Finance.
      CREATE TABLE club.footvers_settlements (
        campaign_id uuid PRIMARY KEY,
        club_id text NOT NULL,
        amount_cents integer NOT NULL,
        currency text NOT NULL DEFAULT 'EUR' CHECK(currency='EUR'),
        invoice_digest bytea NOT NULL UNIQUE CHECK(octet_length(invoice_digest)=32),
        verified_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
        verified_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        FOREIGN KEY(club_id,campaign_id,amount_cents) REFERENCES club.footvers_campaigns(club_id,id,amount_cents)
      );

      CREATE TABLE club.footvers_meetups (
        id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
        club_id text NOT NULL, business_id uuid NOT NULL,
        sender_id uuid NOT NULL REFERENCES identity.mobile_identities(id),
        recipient_id uuid NOT NULL REFERENCES identity.mobile_identities(id),
        starts_at timestamptz NOT NULL CHECK(isfinite(starts_at)),
        state text NOT NULL DEFAULT 'pending' CHECK(state IN ('pending','accepted','declined','cancelled')),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        FOREIGN KEY(club_id,business_id) REFERENCES club.footvers_businesses(club_id,id),
        CHECK(sender_id<>recipient_id AND starts_at>created_at AND starts_at<=created_at+interval '720 hours')
      );
      CREATE INDEX footvers_meetup_out ON club.footvers_meetups(club_id,sender_id,starts_at);
      CREATE INDEX footvers_meetup_rate ON club.footvers_meetups(club_id,sender_id,created_at);
      CREATE INDEX footvers_meetup_in ON club.footvers_meetups(club_id,recipient_id,starts_at);
      CREATE INDEX footvers_meetup_venue ON club.footvers_meetups(club_id,business_id,starts_at);
      CREATE UNIQUE INDEX footvers_meetup_duplicate ON club.footvers_meetups(
        club_id,business_id,(least(sender_id,recipient_id)),(greatest(sender_id,recipient_id)),starts_at)
        WHERE state IN ('pending','accepted');

      -- Only the consent lease is persisted. Each direction has its own random ID,
      -- session, generation and deadline. Either lost follow invalidates both rows.
      CREATE TABLE club.footvers_presence_leases (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        club_id text NOT NULL REFERENCES club.organizations(id) CHECK(club_id='lefteria_fc'),
        sender_id uuid NOT NULL, recipient_id uuid NOT NULL,
        device_session_id uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id) ON DELETE CASCADE,
        generation bigint NOT NULL CHECK(generation>0),
        issued_at timestamptz NOT NULL, expires_at timestamptz NOT NULL,
        FOREIGN KEY(sender_id,recipient_id) REFERENCES club.fan_network_follows(sender,recipient) ON DELETE CASCADE,
        FOREIGN KEY(recipient_id,sender_id) REFERENCES club.fan_network_follows(sender,recipient) ON DELETE CASCADE,
        UNIQUE(club_id,sender_id,recipient_id),
        CHECK(sender_id<>recipient_id AND expires_at>issued_at AND expires_at<=issued_at+interval '60 minutes')
      );
      CREATE INDEX footvers_lease_expiry ON club.footvers_presence_leases(expires_at);
      CREATE INDEX footvers_lease_peer ON club.footvers_presence_leases(recipient_id,sender_id);
      CREATE INDEX footvers_login_proof ON audit.security_events(device_session_id,actor_identity_id)
        WHERE action IN ('mobile.footvers.login','mobile.footvers.exchange');
      CREATE INDEX footvers_world_rate ON audit.security_events(actor_identity_id,reason_code,occurred_at)
        WHERE action='mobile.footvers.world';

      ALTER TABLE club.footvers_businesses ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_campaigns ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_settlements ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_meetups ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_presence_leases ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.footvers_businesses,club.footvers_campaigns,club.footvers_settlements,
        club.footvers_meetups,club.footvers_presence_leases FROM PUBLIC;
      """;

    private const string Privacy = """
      CREATE FUNCTION club.footvers_friends(_a uuid,_b uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $friends$
        SELECT _a<>_b AND club.fan_network_active(_a) AND club.fan_network_active(_b)
          AND NOT club.fan_network_hidden(_a,_b)
          -- Preserve both members' opt-in to private contact. The independent
          -- meetup and location switches do not grant chat access.
          AND (SELECT count(*) FROM club.fan_network_members
            WHERE identity_id IN (_a,_b) AND allow_messages)=2
          AND EXISTS(SELECT 1 FROM club.fan_network_follows WHERE sender=_a AND recipient=_b AND state='active')
          AND EXISTS(SELECT 1 FROM club.fan_network_follows WHERE sender=_b AND recipient=_a AND state='active')
      $friends$;

      CREATE FUNCTION club.footvers_venue(_club text,_business uuid,_at timestamptz,_viewer uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $venue$
        SELECT _viewer IS NOT NULL AND EXISTS(
          SELECT 1 FROM club.footvers_businesses b JOIN club.footvers_campaigns c
            ON c.club_id=b.club_id AND c.business_id=b.id
          JOIN club.footvers_settlements s ON s.club_id=c.club_id AND s.campaign_id=c.id AND s.amount_cents=c.amount_cents
          WHERE b.id=_business AND b.club_id=_club AND b.state='approved'
            AND c.kind='listing' AND c.state='active' AND c.starts_at<=statement_timestamp()
            AND c.expires_at>greatest(_at,statement_timestamp())
            AND club.fan_network_active(b.owner_id) AND NOT club.fan_network_hidden(_viewer,b.owner_id))
      $venue$;

      -- Existing network controls remove active follows on block, mute, suspension
      -- and withdrawal. Prevent a later re-follow from reviving old invitations.
      CREATE FUNCTION club.footvers_end_friendship() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $end_pair$
      BEGIN
        UPDATE club.footvers_meetups SET state='cancelled',updated_at=clock_timestamp()
          WHERE ((sender_id=OLD.sender AND recipient_id=OLD.recipient) OR
                 (sender_id=OLD.recipient AND recipient_id=OLD.sender))
            AND starts_at>clock_timestamp() AND state IN ('pending','accepted');
        RETURN OLD;
      END $end_pair$;
      CREATE TRIGGER footvers_end_friendship AFTER DELETE ON club.fan_network_follows
        FOR EACH ROW WHEN (OLD.state='active') EXECUTE FUNCTION club.footvers_end_friendship();

      -- Turning private contact back on never restores a former consent.
      CREATE FUNCTION club.footvers_end_contact() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $end_contact$
      BEGIN
        DELETE FROM club.footvers_presence_leases WHERE OLD.identity_id IN (sender_id,recipient_id);
        UPDATE club.footvers_meetups SET state='cancelled',updated_at=clock_timestamp()
          WHERE OLD.identity_id IN (sender_id,recipient_id) AND starts_at>clock_timestamp()
            AND state IN ('pending','accepted');
        RETURN NULL;
      END $end_contact$;
      CREATE TRIGGER footvers_end_contact AFTER UPDATE OF state,allow_messages ON club.fan_network_members
        FOR EACH ROW WHEN (OLD.state='listed' AND OLD.allow_messages
          AND (NEW.state<>'listed' OR NOT NEW.allow_messages)) EXECUTE FUNCTION club.footvers_end_contact();

      CREATE FUNCTION club.footvers_pause_presence() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $pause$
      BEGIN
        DELETE FROM club.footvers_presence_leases WHERE club_id=OLD.club_id;
        RETURN NULL;
      END $pause$;
      CREATE TRIGGER footvers_pause_presence AFTER UPDATE OF settings ON club.footvers_controls
        FOR EACH ROW WHEN ((NEW.settings->>'presence') IS DISTINCT FROM 'true')
        EXECUTE FUNCTION club.footvers_pause_presence();
      """;

    private const string Projection = """
      -- The NULL viewer is available only through the private operator entry point.
      -- A public display is always backed by settlement, active window and feature.
      CREATE FUNCTION club.footvers_pages(_club text,_viewer uuid,_listings boolean,_ads boolean)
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

      CREATE FUNCTION club.footvers_snapshot(_club text,_id uuid,_sid uuid,_generation bigint,
        _listings boolean,_ads boolean,_meetups boolean,_presence boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $snapshot$
      DECLARE pages jsonb; friends jsonb; invitations jsonb; leases jsonb;
      BEGIN
        pages:=club.footvers_pages(_club,_id,_listings,_ads);
        IF _meetups OR _presence THEN
          SELECT jsonb_agg(to_jsonb(f)) INTO friends FROM (
            SELECT n.member_id,p.display_name FROM club.fan_network_follows r
            JOIN club.fan_network_members n ON n.identity_id=r.recipient
            JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
            WHERE r.sender=_id AND r.state='active' AND club.footvers_friends(_id,r.recipient)
            ORDER BY p.display_name,n.member_id LIMIT 200) f;
        END IF;
        IF _meetups THEN
          SELECT jsonb_agg(to_jsonb(m)) INTO invitations FROM (
            SELECT i.id,i.business_id,b.name business_name,b.address,n.member_id,p.display_name,i.starts_at,
              i.recipient_id=_id incoming,i.state FROM club.footvers_meetups i
            JOIN club.footvers_businesses b ON b.club_id=i.club_id AND b.id=i.business_id
            JOIN club.fan_network_members n ON n.identity_id=CASE WHEN i.sender_id=_id THEN i.recipient_id ELSE i.sender_id END
            JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
            WHERE i.club_id=_club AND _id IN (i.sender_id,i.recipient_id) AND i.starts_at>clock_timestamp()
              AND club.footvers_friends(i.sender_id,i.recipient_id)
              AND club.footvers_venue(_club,i.business_id,i.starts_at,_id)
              AND club.footvers_venue(_club,i.business_id,i.starts_at,n.identity_id)
            ORDER BY (i.state IN ('pending','accepted')) DESC,i.starts_at,i.id LIMIT 100) m;
        END IF;
        IF _presence THEN
          -- A sender sees only their own leases on the device that granted them.
          -- A counterparty's opaque lease is returned to the in-process projector
          -- only if the other consent and the participating session are still live.
          SELECT jsonb_agg(jsonb_build_object('id',a.id,'member_id',n.member_id,'display_name',p.display_name,
            'expires_at',a.expires_at,'peer_lease',other.id,'peer_expires_at',other.expires_at))
          INTO leases FROM club.footvers_presence_leases a
          JOIN club.fan_network_members n ON n.identity_id=a.recipient_id
          JOIN club.fan_community_profiles p ON p.identity_id=a.recipient_id
          LEFT JOIN LATERAL (
            SELECT r.id,r.expires_at FROM club.footvers_presence_leases r
            JOIN identity.training_mobile_sessions s ON s.identity_id=r.sender_id AND s.device_session_id=r.device_session_id
              AND s.generation=r.generation AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
            WHERE r.club_id=a.club_id AND r.sender_id=a.recipient_id AND r.recipient_id=_id
              AND r.expires_at>clock_timestamp()
          ) other ON true
          WHERE a.club_id=_club AND a.sender_id=_id AND a.device_session_id=_sid AND a.generation=_generation
            AND a.expires_at>clock_timestamp() AND club.footvers_friends(_id,a.recipient_id);
        END IF;
        IF club.fan_network_active(_id) IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('businesses',pages,
          'friends',coalesce(friends,'[]'::jsonb),'meetups',coalesce(invitations,'[]'::jsonb),
          'presence',coalesce(leases,'[]'::jsonb),'paid_listings',_listings,'ads',_ads,
          'meetups_enabled',_meetups,'presence_enabled',_presence);
      END $snapshot$;
      """;

    private const string Commerce = """
      CREATE FUNCTION club.footvers_request_page(_club text,_owner uuid,_action text,_body jsonb,
        _listings boolean,_ads boolean) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $create$
      DECLARE key_id uuid:=(_body->>'id')::uuid; page club.footvers_businesses%ROWTYPE;
        campaign club.footvers_campaigns%ROWTYPE; kind_name text:=_body->>'kind';
      BEGIN
        IF NOT (_listings OR _ads) THEN RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
        IF _action='business' THEN
          SELECT * INTO page FROM club.footvers_businesses WHERE club_id=_club AND id=key_id FOR UPDATE;
          IF FOUND THEN
            IF page.owner_id=_owner AND page.name=_body->>'name' AND page.address=_body->>'address'
              AND page.description=_body->>'description' AND page.category=_body->>'category'
              AND page.latitude=(_body->>'latitude')::double precision AND page.longitude=(_body->>'longitude')::double precision
            THEN RETURN false; END IF;
            RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
          END IF;
          IF (SELECT count(*) FROM club.footvers_businesses WHERE club_id=_club AND owner_id=_owner
            AND (state IN ('pending','approved') OR created_at>clock_timestamp()-interval '24 hours'))>=3
          THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.footvers_businesses(id,club_id,owner_id,name,address,description,category,latitude,longitude)
            VALUES(key_id,_club,_owner,_body->>'name',_body->>'address',_body->>'description',_body->>'category',
              (_body->>'latitude')::double precision,(_body->>'longitude')::double precision);
          RETURN true;
        END IF;
        IF _action IS DISTINCT FROM 'campaign' OR
          (CASE kind_name WHEN 'ad' THEN _ads WHEN 'listing' THEN _listings ELSE false END) IS NOT TRUE
          THEN RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
        SELECT * INTO page FROM club.footvers_businesses
          WHERE club_id=_club AND id=(_body->>'business_id')::uuid AND owner_id=_owner AND state='approved' FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO campaign FROM club.footvers_campaigns WHERE club_id=_club AND id=key_id FOR UPDATE;
        IF FOUND THEN
          IF campaign.business_id=page.id AND campaign.kind=kind_name AND campaign.copy=_body->>'copy'
            AND campaign.days=(_body->>'days')::integer THEN RETURN false; END IF;
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        IF EXISTS(SELECT 1 FROM club.footvers_campaigns WHERE club_id=_club AND business_id=page.id AND kind=kind_name
           AND (state IN ('pending','quoted') OR (state='active' AND expires_at>clock_timestamp())))
          THEN RAISE EXCEPTION 'existing placement' USING ERRCODE='40001'; END IF;
        IF (SELECT count(*) FROM club.footvers_campaigns WHERE club_id=_club AND business_id=page.id
             AND created_at>=clock_timestamp()-interval '24 hours')>=8
          THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
        INSERT INTO club.footvers_campaigns(id,club_id,business_id,kind,copy,days)
          VALUES(key_id,_club,page.id,kind_name,_body->>'copy',(_body->>'days')::integer);
        RETURN true;
      END $create$;

      -- One locking order for operator review and owner withdrawal. Only this
      -- internal routine can activate a campaign. The phone and linked management
      -- identity are used solely to refuse an operator's own commercial requests.
      CREATE FUNCTION club.footvers_decide(_club text,_owner uuid,_operator uuid,_body jsonb,
        _listings boolean,_ads boolean) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE object_kind text:=_body->>'target'; key_id uuid:=(_body->>'id')::uuid;
        expected integer:=(_body->>'revision')::integer; decision text:=_body->>'decision';
        cents integer:=(_body->>'amount_cents')::integer; invoice text:=_body->>'invoice_reference';
        page club.footvers_businesses%ROWTYPE; placement club.footvers_campaigns%ROWTYPE;
        page_id uuid; stamp timestamptz; cancel_meetups boolean:=false; digest bytea;
      BEGIN
        IF (_owner IS NULL)=(_operator IS NULL) OR expected IS NULL OR expected<1
          OR object_kind IS NULL OR object_kind NOT IN ('business','campaign')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _owner IS NOT NULL THEN decision:='revoke'; END IF;
        IF object_kind='business' THEN page_id:=key_id;
        ELSE SELECT business_id INTO page_id FROM club.footvers_campaigns WHERE club_id=_club AND id=key_id; END IF;
        SELECT * INTO page FROM club.footvers_businesses WHERE club_id=_club AND id=page_id FOR UPDATE;
        IF NOT FOUND OR (_owner IS NOT NULL AND page.owner_id<>_owner) THEN
          RAISE EXCEPTION 'denied' USING ERRCODE='42501';
        END IF;
        IF decision IS NULL OR decision NOT IN ('approve','reject','revoke','quote','settle')
          OR (decision NOT IN ('quote','settle') AND cents IS NOT NULL)
          OR (decision<>'settle' AND invoice IS NOT NULL)
          OR (decision IN ('quote','settle') AND (cents IS NULL OR cents NOT BETWEEN 1 AND 10000000))
          THEN RAISE EXCEPTION 'review' USING ERRCODE='22023'; END IF;
        IF decision IN ('approve','quote','settle') AND (
          _operator IS NULL OR NOT (_ads OR _listings) OR NOT club.fan_network_active(page.owner_id)
          OR EXISTS(SELECT 1 FROM identity.admin_accounts a JOIN identity.mobile_identities f ON f.id=page.owner_id
            WHERE a.id=_operator AND (a.normalized_phone=f.normalized_phone OR EXISTS(
              SELECT 1 FROM identity.mobile_identities m WHERE m.management_admin_id=a.id AND m.normalized_phone=f.normalized_phone))))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF object_kind='business' THEN
          IF page.revision<>expected OR NOT ((decision IN ('approve','reject') AND page.state='pending')
            OR (decision='revoke' AND page.state IN ('pending','approved')))
            THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          UPDATE club.footvers_businesses SET revision=revision+1,updated_at=clock_timestamp(),
            state=CASE decision WHEN 'approve' THEN 'approved' WHEN 'reject' THEN 'rejected' ELSE 'revoked' END
            WHERE id=page.id AND club_id=_club;
          IF decision='revoke' THEN
            UPDATE club.footvers_campaigns SET state='revoked',revision=revision+1,updated_at=clock_timestamp()
              WHERE business_id=page.id AND club_id=_club
                AND (state IN ('pending','quoted') OR state='active' AND expires_at>clock_timestamp());
            cancel_meetups:=true;
          END IF;
        ELSE
          SELECT * INTO placement FROM club.footvers_campaigns WHERE id=key_id AND club_id=_club AND business_id=page.id FOR UPDATE;
          IF NOT FOUND OR page.state<>'approved' THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF decision IN ('quote','settle') AND (CASE placement.kind WHEN 'ad' THEN _ads ELSE _listings END) IS NOT TRUE
            THEN RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
          IF decision='settle' THEN
            IF invoice IS NULL OR invoice COLLATE "C" !~ '^INV-[A-Z0-9-]{3,60}$'
              THEN RAISE EXCEPTION 'invoice' USING ERRCODE='22023'; END IF;
            digest:=sha256(convert_to(invoice,'UTF8'));
            -- A retry of the same verified invoice cannot extend delivery or debit twice.
            IF placement.state='active' AND placement.revision=expected+1 AND placement.amount_cents=cents
              AND EXISTS(SELECT 1 FROM club.footvers_settlements s WHERE s.club_id=_club AND s.campaign_id=key_id
                AND s.verified_by=_operator AND s.invoice_digest=digest)
              THEN RETURN false; END IF;
          END IF;
          IF placement.revision<>expected THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          stamp:=clock_timestamp();
          IF decision='quote' AND placement.state='pending' THEN
            UPDATE club.footvers_campaigns SET state='quoted',amount_cents=cents,revision=revision+1,updated_at=stamp
              WHERE id=key_id AND club_id=_club;
          ELSIF decision='settle' AND placement.state='quoted' AND placement.amount_cents=cents THEN
            INSERT INTO club.footvers_settlements(campaign_id,club_id,amount_cents,invoice_digest,verified_by,verified_at)
              VALUES(key_id,_club,cents,digest,_operator,stamp);
            UPDATE club.footvers_campaigns SET state='active',starts_at=stamp,expires_at=stamp+days*interval '24 hours',
              revision=revision+1,updated_at=stamp WHERE id=key_id AND club_id=_club;
          ELSIF decision IN ('reject','revoke') AND (placement.state IN ('pending','quoted')
            OR (decision='revoke' AND placement.state='active' AND placement.expires_at>stamp)) THEN
            UPDATE club.footvers_campaigns SET state=CASE decision WHEN 'reject' THEN 'rejected' ELSE 'revoked' END,
              revision=revision+1,updated_at=stamp WHERE id=key_id AND club_id=_club;
            cancel_meetups:=placement.kind='listing' AND placement.state='active';
          ELSE RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
          END IF;
        END IF;
        IF cancel_meetups THEN
          UPDATE club.footvers_meetups SET state='cancelled',updated_at=clock_timestamp()
            WHERE club_id=_club AND business_id=page.id AND state IN ('pending','accepted') AND starts_at>clock_timestamp();
        END IF;
        RETURN true;
      END $review$;
      """;

    private const string PrivateActivities = """
      -- Serialize in the same order used by club.fan_network_relation, including
      -- blocks and removals. Never accept internal identity IDs from the client.
      CREATE FUNCTION club.footvers_lock_pair(_actor uuid,_peer uuid) RETURNS void
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $lock$
      BEGIN
        IF _peer IS NULL OR _actor=_peer THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||least(_actor::text,_peer::text),0));
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||greatest(_actor::text,_peer::text),0));
      END $lock$;

      CREATE FUNCTION club.footvers_meeting(_club text,_actor uuid,_action text,_body jsonb)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $meeting$
      DECLARE key_id uuid:=(_body->>'id')::uuid; peer uuid; venue uuid; due timestamptz;
        existing club.footvers_meetups%ROWTYPE; choice text:=_body->>'decision'; next_state text;
      BEGIN
        IF _action='invite' THEN
          SELECT identity_id INTO peer FROM club.fan_network_members WHERE member_id=(_body->>'member_id')::uuid;
          venue:=(_body->>'business_id')::uuid; due:=(_body->>'starts_at')::timestamptz;
        ELSIF _action='reply' THEN
          SELECT CASE WHEN sender_id=_actor THEN recipient_id ELSE sender_id END,business_id,starts_at
            INTO peer,venue,due FROM club.footvers_meetups
            WHERE id=key_id AND club_id=_club AND _actor IN (sender_id,recipient_id);
        ELSE RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

        PERFORM club.footvers_lock_pair(_actor,peer);
        IF club.footvers_friends(_actor,peer) IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        -- Revocation locks the same page before cancelling affected invitations.
        PERFORM 1 FROM club.footvers_businesses WHERE id=venue AND club_id=_club FOR SHARE;
        IF NOT FOUND OR club.footvers_venue(_club,venue,due,_actor) IS NOT TRUE
          OR club.footvers_venue(_club,venue,due,peer) IS NOT TRUE
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO existing FROM club.footvers_meetups WHERE id=key_id AND club_id=_club FOR UPDATE;
        IF _action='invite' THEN
          IF FOUND THEN
            IF existing.sender_id=_actor AND existing.recipient_id=peer AND existing.starts_at=due
              AND existing.business_id=venue THEN RETURN false; END IF;
            RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
          END IF;
          IF due IS NULL OR due<=clock_timestamp() OR due>clock_timestamp()+interval '720 hours'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          IF (SELECT count(*) FROM club.footvers_meetups WHERE sender_id=_actor AND club_id=_club
            AND created_at>=clock_timestamp()-interval '1 hour')>=12 OR
            (SELECT count(*) FROM club.footvers_meetups WHERE sender_id=_actor AND recipient_id=peer AND club_id=_club
            AND created_at>=clock_timestamp()-interval '24 hours')>=4
            THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.footvers_meetups(id,club_id,business_id,sender_id,recipient_id,starts_at)
            VALUES(key_id,_club,venue,_actor,peer,due);
          RETURN true;
        END IF;
        IF NOT FOUND OR existing.starts_at<=clock_timestamp() OR _actor NOT IN (existing.sender_id,existing.recipient_id)
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF existing.state='pending' AND existing.recipient_id=_actor AND choice IN ('accept','decline')
          THEN next_state:=CASE choice WHEN 'accept' THEN 'accepted' ELSE 'declined' END;
        ELSIF choice='cancel' AND (existing.state='accepted' OR (existing.state='pending' AND existing.sender_id=_actor))
          THEN next_state:='cancelled';
        ELSE RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        UPDATE club.footvers_meetups SET state=next_state,updated_at=clock_timestamp() WHERE id=key_id AND club_id=_club;
        RETURN true;
      END $meeting$;

      CREATE FUNCTION club.footvers_consent(_club text,_sid uuid,_generation bigint,_actor uuid,
        _expires timestamptz,_action text,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $consent$
      DECLARE peer uuid; lease club.footvers_presence_leases%ROWTYPE; stamp timestamptz;
        key_id uuid:=(_body->>'id')::uuid; duration integer:=(_body->>'minutes')::integer;
      BEGIN
        IF _action='start' THEN
          SELECT identity_id INTO peer FROM club.fan_network_members WHERE member_id=(_body->>'member_id')::uuid;
        ELSIF _action IN ('sample','stop') THEN
          SELECT recipient_id INTO peer FROM club.footvers_presence_leases
            WHERE club_id=_club AND sender_id=_actor AND id=key_id;
          IF _action='stop' AND peer IS NULL THEN RETURN NULL; END IF;
        ELSE RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        PERFORM club.footvers_lock_pair(_actor,peer);
        IF _action='stop' THEN
          -- A stale device cannot revoke an unrelated or replacement lease.
          DELETE FROM club.footvers_presence_leases WHERE club_id=_club AND sender_id=_actor AND id=key_id;
          IF NOT FOUND THEN RETURN NULL; END IF;
          DELETE FROM club.footvers_presence_leases WHERE club_id=_club AND sender_id=peer AND recipient_id=_actor;
          RETURN jsonb_build_object('updated',true);
        END IF;

        IF club.footvers_friends(_actor,peer) IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        stamp:=clock_timestamp();
        IF _action='start' THEN
          IF duration IS NULL OR duration NOT BETWEEN 5 AND 60
            THEN RAISE EXCEPTION 'duration' USING ERRCODE='22023'; END IF;
          -- Refresh the sender's own leases before applying the quota. Bound
          -- background reclamation so unrelated active pairs are never blocked.
          DELETE FROM club.footvers_presence_leases l WHERE l.id IN (
            SELECT d.id FROM club.footvers_presence_leases d WHERE d.expires_at<=stamp
            ORDER BY d.expires_at LIMIT 100 FOR UPDATE SKIP LOCKED);
          DELETE FROM club.footvers_presence_leases l WHERE l.club_id=_club AND l.sender_id=_actor
            AND (l.expires_at<=stamp OR NOT EXISTS(SELECT 1 FROM identity.training_mobile_sessions s
              WHERE s.device_session_id=l.device_session_id AND s.identity_id=_actor
                AND s.generation=l.generation AND s.revoked_at IS NULL AND s.expires_at>stamp));
          IF EXISTS(SELECT 1 FROM club.footvers_presence_leases WHERE club_id=_club AND sender_id=_actor AND recipient_id=peer)
            THEN RAISE EXCEPTION 'already sharing' USING ERRCODE='40001'; END IF;
          IF (SELECT count(*) FROM club.footvers_presence_leases WHERE club_id=_club AND sender_id=_actor)>=5 OR
             (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_actor AND action='mobile.footvers.world'
               AND reason_code='start' AND occurred_at>=stamp-interval '1 hour')>=20
            THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.footvers_presence_leases(club_id,sender_id,recipient_id,device_session_id,generation,issued_at,expires_at)
            VALUES(_club,_actor,peer,_sid,_generation,stamp,least(_expires,stamp+duration*interval '1 minute'))
            RETURNING * INTO lease;
        ELSE
          SELECT * INTO lease FROM club.footvers_presence_leases WHERE club_id=_club AND id=key_id AND sender_id=_actor
            AND recipient_id=peer AND device_session_id=_sid AND generation=_generation AND expires_at>stamp FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        END IF;
        RETURN jsonb_build_object('id',lease.id,'expires_at',lease.expires_at);
      END $consent$;
      """;

    private const string EntryPoints = """
      CREATE FUNCTION club.footvers_world(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_action text,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $fan$
      DECLARE listings boolean; ads boolean; meetings boolean; presence boolean;
        changed boolean:=true; result jsonb:=jsonb_build_object('updated',true);
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
            AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF jsonb_typeof(_body) IS DISTINCT FROM 'object' OR octet_length(_body::text)>8192
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        -- Allow an owner to revoke consent even when age evidence, controls or
        -- directory eligibility have changed. This path never returns private data.
        IF _action NOT IN ('stop','withdraw') AND club.fan_network_active(_id) IS NOT TRUE
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        listings:=club.footvers_enabled(_club,'paid_listings');
        ads:=club.footvers_enabled(_club,'ads');
        meetings:=listings AND club.footvers_enabled(_club,'meetups');
        presence:=club.footvers_enabled(_club,'presence');
        IF _action='read' THEN
          RETURN club.footvers_snapshot(_club,_id,_sid,_generation,listings,ads,meetings,presence);
        ELSIF _action IN ('business','campaign') THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||_id::text,0));
          IF club.fan_network_active(_id) IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          changed:=club.footvers_request_page(_club,_id,_action,_body,listings,ads);
        ELSIF _action='withdraw' THEN
          changed:=club.footvers_decide(_club,_id,NULL,_body,listings,ads);
        ELSIF _action IN ('invite','reply') AND meetings THEN
          changed:=club.footvers_meeting(_club,_id,_action,_body);
        ELSIF _action='stop' OR (_action IN ('start','sample') AND presence) THEN
          result:=club.footvers_consent(_club,_sid,_generation,_id,_expires,_action,_body);
          IF _action='sample' THEN RETURN result; END IF;
          IF _action='stop' AND result IS NULL THEN RETURN jsonb_build_object('updated',true); END IF;
        ELSE RAISE EXCEPTION 'disabled' USING ERRCODE='42501'; END IF;
        IF changed THEN
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            organization_id,action,outcome,reason_code,subject_digest)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,_club,'mobile.footvers.world','succeeded',
            _action,CASE WHEN _action IN ('business','campaign','withdraw')
              THEN encode(sha256(convert_to(_body->>'id','UTF8')),'hex') END);
        END IF;
        RETURN result;
      END $fan$;

      CREATE FUNCTION club.footvers_world_admin(_digest text,_club text,_review jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $admin$
      DECLARE actor uuid; sid uuid; listings boolean; ads boolean;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF actor IS NULL OR _club IS DISTINCT FROM 'lefteria_fc' THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        listings:=club.footvers_enabled(_club,'paid_listings');
        ads:=club.footvers_enabled(_club,'ads');
        IF _review IS NULL THEN RETURN jsonb_build_object('businesses',club.footvers_pages(_club,NULL,listings,ads)); END IF;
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

      REVOKE ALL ON FUNCTION
        club.footvers_friends(uuid,uuid),club.footvers_venue(text,uuid,timestamptz,uuid),
        club.footvers_end_friendship(),club.footvers_end_contact(),club.footvers_pause_presence(),
        club.footvers_pages(text,uuid,boolean,boolean),
        club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean),
        club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean),
        club.footvers_decide(text,uuid,uuid,jsonb,boolean,boolean),club.footvers_lock_pair(uuid,uuid),
        club.footvers_meeting(text,uuid,text,jsonb),club.footvers_consent(text,uuid,bigint,uuid,timestamptz,text,jsonb),
        club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb),club.footvers_world_admin(text,text,jsonb)
        FROM PUBLIC;

      DO $validate$
      BEGIN
        IF NOT EXISTS(SELECT 1 FROM club.footvers_controls WHERE club_id='lefteria_fc')
          OR EXISTS(SELECT 1 FROM club.footvers_businesses) OR EXISTS(SELECT 1 FROM club.footvers_campaigns)
          OR EXISTS(SELECT 1 FROM club.footvers_settlements) OR EXISTS(SELECT 1 FROM club.footvers_meetups)
          OR EXISTS(SELECT 1 FROM club.footvers_presence_leases)
          THEN RAISE EXCEPTION 'unexpected_footvers_world_initial_state'; END IF;
      END $validate$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM club.footvers_businesses) OR EXISTS(SELECT 1 FROM club.footvers_presence_leases)
          OR EXISTS(SELECT 1 FROM audit.security_events WHERE action='mobile.footvers.world')
        THEN RAISE EXCEPTION 'footvers_world_history_requires_forward_recovery'; END IF;
      END $guard$;
      DROP FUNCTION club.footvers_world_admin(text,text,jsonb),
        club.footvers_world(uuid,bigint,uuid,text,timestamptz,text,text,jsonb);
      DROP FUNCTION club.footvers_consent(text,uuid,bigint,uuid,timestamptz,text,jsonb),
        club.footvers_meeting(text,uuid,text,jsonb),club.footvers_lock_pair(uuid,uuid),
        club.footvers_decide(text,uuid,uuid,jsonb,boolean,boolean),
        club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean),
        club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean),
        club.footvers_pages(text,uuid,boolean,boolean);
      DROP TRIGGER footvers_pause_presence ON club.footvers_controls;
      DROP TRIGGER footvers_end_contact ON club.fan_network_members;
      DROP TRIGGER footvers_end_friendship ON club.fan_network_follows;
      DROP FUNCTION club.footvers_pause_presence(),club.footvers_end_contact(),club.footvers_end_friendship(),
        club.footvers_venue(text,uuid,timestamptz,uuid),club.footvers_friends(uuid,uuid);
      DROP INDEX audit.footvers_login_proof,audit.footvers_world_rate;
      DROP TABLE club.footvers_presence_leases,club.footvers_meetups,club.footvers_settlements;
      DROP TABLE club.footvers_campaigns;
      DROP TABLE club.footvers_businesses;
      """);
}
