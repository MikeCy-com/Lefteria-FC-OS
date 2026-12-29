using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228104000_FootVersInsights")]
public sealed class FootVersInsights : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Events);
        builder.Sql(Delivery);
        builder.Sql(Attribution);
        builder.Sql(Insights);
        builder.Sql(Operations);
    }

    private const string Events = """
      -- Private, first-party counters. No device fingerprints, location, message
      -- content, profile text, contacts or advertising audience exports.
      CREATE TABLE footvers.business_events(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        business_id uuid NOT NULL REFERENCES footvers.footvers_businesses(id) ON DELETE CASCADE,
        viewer uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        post_id uuid, campaign_id uuid REFERENCES footvers.footvers_campaigns(id) ON DELETE CASCADE,
        surface text NOT NULL CHECK(surface IN ('world','feed','page','social')),
        action text NOT NULL CHECK(action IN ('served','visit','impression','click','follow','unfollow',
          'like','comment','save','repost','share')),
        happened_at timestamptz NOT NULL DEFAULT clock_timestamp(), valid_until timestamptz,
        slot bigint NOT NULL, detail uuid,
        CHECK((action='served')=(valid_until IS NOT NULL)),
        CHECK(action<>'served' OR (campaign_id IS NOT NULL AND surface IN ('world','feed'))),
        UNIQUE NULLS NOT DISTINCT(business_id,viewer,action,post_id,campaign_id,surface,slot,detail)
      );
      CREATE INDEX business_events_owner ON footvers.business_events(business_id,happened_at DESC);
      CREATE INDEX business_events_post ON footvers.business_events(business_id,post_id,happened_at DESC) WHERE post_id IS NOT NULL;
      CREATE INDEX business_events_ad ON footvers.business_events(business_id,campaign_id,happened_at DESC) WHERE campaign_id IS NOT NULL;
      CREATE INDEX business_events_viewer ON footvers.business_events(viewer,happened_at DESC);
      CREATE INDEX business_events_offers ON footvers.business_events(viewer,campaign_id,valid_until) WHERE action='served';
      CREATE INDEX business_events_attribution ON footvers.business_events(business_id,viewer,happened_at DESC)
        WHERE action IN ('impression','click') AND campaign_id IS NOT NULL;
      -- A short-lived receipt proves that a requested page or post was in this
      -- member's authorized response. Reading the response does not count a view.
      CREATE TABLE footvers.page_receipts(
        viewer uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        business_id uuid NOT NULL REFERENCES footvers.footvers_businesses(id) ON DELETE CASCADE,
        target uuid NOT NULL, revision integer NOT NULL CHECK(revision>=0), valid_until timestamptz NOT NULL,
        is_post boolean GENERATED ALWAYS AS (revision>0) STORED,
        PRIMARY KEY(viewer,business_id,target,is_post)
      );
      CREATE INDEX footvers_receipt_expiry ON footvers.page_receipts(valid_until);
      ALTER TABLE footvers.business_events ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.page_receipts ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.business_events,footvers.page_receipts FROM PUBLIC;

      CREATE FUNCTION footvers.issue_page(_viewer uuid,_page uuid,_available boolean,_offset integer) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb:=footvers.page_feed(_viewer,_page,_available,_offset);
      BEGIN
        IF (result->>'owned')::boolean IS FALSE THEN
          DELETE FROM footvers.page_receipts WHERE ctid IN (SELECT ctid FROM footvers.page_receipts
            WHERE valid_until<clock_timestamp() ORDER BY valid_until LIMIT 100 FOR UPDATE SKIP LOCKED);
          INSERT INTO footvers.page_receipts(viewer,business_id,target,revision,valid_until)
            SELECT _viewer,_page,t.id,t.rev,clock_timestamp()+interval '5 minutes'
              FROM (SELECT _page AS id,0 AS rev UNION ALL SELECT (p->>'id')::uuid,(p->>'revision')::int
                FROM jsonb_array_elements(result->'items') p) t
            ON CONFLICT(viewer,business_id,target,is_post) DO UPDATE SET revision=excluded.revision,valid_until=excluded.valid_until;
        END IF;
        RETURN result;
      END $f$;

      -- Last eligible paid view within 30 minutes. One event can contribute to
      -- both a source post and its boost, but only once to the page total.
      CREATE FUNCTION footvers.last_placement(_viewer uuid,_page uuid,_post uuid) RETURNS uuid
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT e.campaign_id FROM footvers.business_events e
          JOIN footvers.footvers_campaigns c ON c.id=e.campaign_id AND c.business_id=e.business_id
          WHERE e.business_id=_page AND e.viewer=_viewer AND e.campaign_id IS NOT NULL
            AND e.action IN ('impression','click') AND e.surface IN ('feed','world')
            AND e.happened_at>=clock_timestamp()-interval '30 minutes'
            AND (_post IS NULL OR c.boost_post=_post) AND footvers.placement_live(c,_viewer)
          ORDER BY e.happened_at DESC,e.id LIMIT 1
      $f$;

      CREATE FUNCTION footvers.interaction(_viewer uuid,_page uuid,_body jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE requested text:=_body->>'action'; pid uuid:=(_body->>'post_id')::uuid;
        cid uuid:=(_body->>'campaign_id')::uuid; ticket uuid:=(_body->>'delivery_id')::uuid;
        channel text:='page'; ref uuid; bucket bigint:=floor(extract(epoch FROM clock_timestamp())/300)::bigint;
      BEGIN
        IF requested IS NULL OR requested NOT IN ('visit','impression','click') OR (pid IS NOT NULL AND cid IS NOT NULL)
          OR (requested='visit')<>(pid IS NULL AND cid IS NULL) OR (ticket IS NOT NULL AND cid IS NULL)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF NOT footvers.page_visible(_page,_viewer) THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF cid IS NOT NULL THEN
          SELECT e.id,c.boost_post,e.surface INTO ref,pid,channel
            FROM footvers.business_events e JOIN footvers.footvers_campaigns c ON c.id=e.campaign_id
            WHERE e.viewer=_viewer AND e.business_id=_page AND e.campaign_id=cid AND c.business_id=_page
              AND e.action='served' AND e.valid_until>clock_timestamp() AND footvers.placement_live(c,_viewer)
              AND ((ticket IS NULL AND e.surface='world') OR (e.id=ticket AND e.surface='feed'))
            ORDER BY e.happened_at DESC LIMIT 1;
          IF NOT FOUND THEN RAISE EXCEPTION 'expired' USING ERRCODE='40001'; END IF;
          bucket:=0; -- an offer can be seen and opened at most once
        ELSE
          IF NOT EXISTS(SELECT 1 FROM footvers.page_receipts r WHERE r.viewer=_viewer AND r.business_id=_page
            AND r.target=coalesce(pid,_page) AND r.is_post=(pid IS NOT NULL) AND r.valid_until>clock_timestamp()
            AND ((pid IS NULL AND r.revision=0) OR footvers.page_source(_page,pid,r.revision,_viewer)))
            THEN RAISE EXCEPTION 'expired' USING ERRCODE='40001'; END IF;
          IF pid IS NULL THEN
            cid:=footvers.last_placement(_viewer,_page,NULL);
            SELECT c.boost_post INTO pid FROM footvers.footvers_campaigns c WHERE c.id=cid;
          END IF;
        END IF;
        IF requested='click' THEN
          -- Opening a visible item can arrive before its view beacon.
          INSERT INTO footvers.business_events(business_id,viewer,post_id,campaign_id,surface,action,slot,detail)
            VALUES(_page,_viewer,pid,cid,channel,'impression',bucket,ref) ON CONFLICT DO NOTHING;
        END IF;
        INSERT INTO footvers.business_events(business_id,viewer,post_id,campaign_id,surface,action,slot,detail)
          VALUES(_page,_viewer,pid,cid,channel,requested,bucket,ref) ON CONFLICT DO NOTHING;
        RETURN FOUND;
      END $f$;
      """;

    private const string Delivery = """
      -- Only cleared EUR per campaign day participates in the weighted draw.
      -- The exponential race allocates each available slot proportionally without
      -- using browsing interests, inferred demographics or a client-supplied bid.
      CREATE FUNCTION footvers.sponsored(_viewer uuid,_expires timestamptz) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE empty_slot jsonb:='{"item":null}'::jsonb; item record; deadline timestamptz; coverage timestamptz;
        ticket uuid; post_data jsonb; stamp timestamptz:=clock_timestamp();
      BEGIN
        IF club.fan_network_active(_viewer) IS NOT TRUE OR NOT club.footvers_enabled('lefteria_fc','ads')
          THEN RETURN empty_slot; END IF;
        IF EXISTS(SELECT 1 FROM footvers.business_events WHERE viewer=_viewer AND surface='feed'
          AND action='served' AND happened_at>stamp-interval '5 minutes') OR
          (SELECT count(*) FROM footvers.business_events WHERE viewer=_viewer AND surface='feed'
            AND action='served' AND happened_at>stamp-interval '24 hours')>=12 THEN RETURN empty_slot; END IF;
        PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id='lefteria_fc' FOR SHARE;
        SELECT paid_delivery_until INTO coverage FROM club.footvers_payment_window('lefteria_fc');
        IF coverage IS NULL THEN RETURN empty_slot; END IF;
        SELECT c.id,c.business_id,c.copy,c.boost_post,c.boost_revision,c.expires_at,b.name,b.owner_id
          INTO item FROM footvers.footvers_campaigns c
          JOIN footvers.footvers_businesses b ON b.id=c.business_id AND b.club_id=c.club_id
          JOIN club.footvers_settlements s ON s.club_id=c.club_id AND s.campaign_id=c.id AND s.amount_cents=c.amount_cents
          WHERE c.club_id='lefteria_fc' AND c.kind='ad' AND c.state='active' AND c.expires_at>stamp
            AND b.owner_id<>_viewer AND footvers.placement_live(c,_viewer)
            AND (SELECT count(*) FROM footvers.business_events e WHERE e.viewer=_viewer AND e.action='served'
              AND e.surface='feed' AND e.campaign_id=c.id AND e.happened_at>stamp-interval '24 hours')<3
          ORDER BY -ln(1.0::double precision-random())*c.days/s.amount_cents,c.id
          LIMIT 1 FOR SHARE OF b,c;
        IF NOT FOUND THEN RETURN empty_slot; END IF;
        IF item.boost_revision IS NOT NULL THEN
          SELECT club.fan_social_post_view(p,_viewer) INTO post_data FROM club.fan_community_posts p
            WHERE p.id=item.boost_post AND p.revision=item.boost_revision AND p.author_id=item.owner_id
              AND footvers.page_source(item.business_id,p.id,p.revision,_viewer) FOR SHARE;
          IF post_data IS NULL THEN RETURN empty_slot; END IF;
        END IF;
        deadline:=footvers.business_until(item.owner_id);
        IF deadline IS NULL OR coverage IS DISTINCT FROM
          (SELECT paid_delivery_until FROM club.footvers_payment_window('lefteria_fc'))
          OR NOT EXISTS(SELECT 1 FROM footvers.footvers_campaigns c WHERE c.id=item.id AND footvers.placement_live(c,_viewer))
          OR NOT club.fan_network_active(_viewer) THEN RETURN empty_slot; END IF;
        deadline:=least(deadline,coverage,_expires,item.expires_at,stamp+interval '25 seconds');
        IF deadline<=clock_timestamp() THEN RETURN empty_slot; END IF;
        INSERT INTO footvers.business_events(business_id,viewer,post_id,campaign_id,surface,action,slot,valid_until)
          VALUES(item.business_id,_viewer,item.boost_post,item.id,'feed','served',
            floor(extract(epoch FROM stamp)/300)::bigint,deadline)
          ON CONFLICT DO NOTHING RETURNING id INTO ticket;
        IF ticket IS NULL THEN RETURN empty_slot; END IF;
        RETURN jsonb_build_object('item',jsonb_build_object('business_id',item.business_id,'name',item.name,
          'campaign_id',item.id,'copy',item.copy,'post',post_data,'delivery_id',ticket,'until',deadline));
      END $f$;

      -- Existing World/map cards get server-side receipts too. A catalog
      -- response authorizes a short-lived view signal, never an impression.
      CREATE FUNCTION footvers.world_offers(_viewer uuid,_cards jsonb,_until timestamptz) RETURNS void
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE stamp timestamptz:=clock_timestamp();
      BEGIN
        IF _until IS NULL OR _until<=stamp THEN RETURN; END IF;
        INSERT INTO footvers.business_events AS e(business_id,viewer,post_id,campaign_id,surface,action,slot,valid_until)
          SELECT c.business_id,_viewer,c.boost_post,c.id,'world','served',floor(extract(epoch FROM stamp)/300)::bigint,
            least(stamp+interval '25 seconds',_until,c.expires_at)
          FROM jsonb_array_elements(_cards) b CROSS JOIN LATERAL jsonb_array_elements(b->'campaigns') a
          JOIN footvers.footvers_campaigns c ON c.id=(a->>'id')::uuid
          WHERE b->>'mine'='false' AND a->>'sponsored'='true' AND c.business_id=(b->>'id')::uuid
          ORDER BY c.id
          ON CONFLICT(business_id,viewer,action,post_id,campaign_id,surface,slot,detail)
            DO UPDATE SET valid_until=excluded.valid_until;
      END $f$;
      -- Keep the original checkpoint fence. A shorter owner term also limits
      -- this response, even for an invitation outside the 200-card map window.
      CREATE OR REPLACE FUNCTION club.footvers_snapshot(_club text,_id uuid,_sid uuid,_generation bigint,
        _listings boolean,_ads boolean,_meetups boolean,_presence boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $snapshot$
      DECLARE content jsonb; deadline timestamptz; held jsonb; owner_end timestamptz; current_owners boolean;
      BEGIN
        PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=_club FOR SHARE;
        SELECT paid_delivery_until INTO deadline FROM club.footvers_payment_window(_club);
        content:=club.footvers_snapshot_content(_club,_id,_sid,_generation,_listings,_ads,_meetups,_presence);
        IF _meetups AND _listings THEN
          -- A lapsed owner can affect one venue while others are still available.
          -- Return only a participant's own redacted withdrawal actions.
          SELECT jsonb_agg(to_jsonb(m) ORDER BY m.starts_at,m.id) INTO held FROM (
            SELECT i.id,n.member_id,p.display_name,i.starts_at,i.recipient_id=_id incoming,i.state
            FROM footvers.footvers_meetups i
            JOIN club.fan_network_members n
              ON n.identity_id=CASE WHEN i.sender_id=_id THEN i.recipient_id ELSE i.sender_id END
            JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
            WHERE i.club_id=_club AND _id IN (i.sender_id,i.recipient_id)
              AND i.starts_at>clock_timestamp() AND i.state IN ('pending','accepted')
              AND club.footvers_can_withdraw_meetup(_club,_id,i)
              AND (deadline IS NULL OR NOT club.footvers_venue(_club,i.business_id,i.starts_at,_id)
                OR NOT club.footvers_venue(_club,i.business_id,i.starts_at,n.identity_id))
              AND NOT EXISTS(SELECT 1 FROM jsonb_array_elements(content->'meetups') v WHERE (v->>'id')::uuid=i.id)
            ORDER BY i.starts_at,i.id LIMIT 100) m;
        END IF;
        IF deadline IS NOT NULL THEN
          WITH venues AS (
            SELECT (v->>'id')::uuid AS id FROM jsonb_array_elements(content->'businesses') v
              WHERE EXISTS(SELECT 1 FROM jsonb_array_elements(v->'campaigns') c WHERE c->>'sponsored'='true')
            UNION SELECT (m->>'business_id')::uuid FROM jsonb_array_elements(content->'meetups') m
          ), terms AS MATERIALIZED (
            SELECT footvers.business_until(b.owner_id) AS until_at FROM venues v
              LEFT JOIN footvers.footvers_businesses b ON b.id=v.id AND b.club_id=_club)
          SELECT min(until_at),bool_and(until_at IS NOT NULL) INTO owner_end,current_owners FROM terms;
        ELSE
          content:=content || jsonb_build_object('meetups','[]'::jsonb);
        END IF;
        IF current_owners IS FALSE OR deadline IS DISTINCT FROM
          (SELECT paid_delivery_until FROM club.footvers_payment_window(_club))
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        IF deadline IS NOT NULL THEN deadline:=least(deadline,owner_end); END IF;
        PERFORM footvers.world_offers(_id,content->'businesses',deadline);
        RETURN content || jsonb_build_object('can_create_business',footvers.business_until(_id) IS NOT NULL,
          'paid_delivery_until',deadline,'held_meetups',coalesce(held,'[]'::jsonb));
      END $snapshot$;
      """;

    private const string Attribution = """
      -- Derive social activity from the confirmed write. API clients cannot assert
      -- a like, approved comment, save, repost, share or follow for another member.
      CREATE FUNCTION footvers.social_event(_viewer uuid,_post uuid,_action text,_detail uuid) RETURNS void
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE page uuid; cid uuid;
      BEGIN
        SELECT a.business_id INTO page FROM footvers.page_posts a
          JOIN footvers.footvers_businesses b ON b.id=a.business_id
          WHERE a.post_id=_post AND a.detached_at IS NULL AND b.owner_id<>_viewer
          AND footvers.page_source(a.business_id,_post,a.post_revision,_viewer)
          AND footvers.page_visible(a.business_id,_viewer);
        IF NOT FOUND THEN RETURN; END IF;
        cid:=footvers.last_placement(_viewer,page,_post);
        INSERT INTO footvers.business_events(business_id,viewer,post_id,campaign_id,surface,action,slot,detail)
          VALUES(page,_viewer,_post,cid,'social',_action,
            CASE WHEN _action='share' THEN floor(extract(epoch FROM clock_timestamp())/300)::bigint ELSE 0 END,_detail)
          ON CONFLICT DO NOTHING;
      END $f$;

      CREATE FUNCTION footvers.record_social() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE page uuid; fan uuid; event text; cid uuid; pid uuid;
      BEGIN
        IF TG_TABLE_NAME='page_follows' THEN
          IF TG_OP='INSERT' THEN page:=NEW.business_id; fan:=NEW.fan_id; event:='follow';
          ELSE page:=OLD.business_id; fan:=OLD.fan_id; event:='unfollow'; END IF;
          -- Cascades from page removal, exclusions or account erasure are not voluntary unfollows.
          IF page IS NOT NULL AND EXISTS(SELECT 1 FROM footvers.directory_opt_ins o WHERE o.business_id=page)
            AND footvers.page_visible(page,fan) THEN
            cid:=footvers.last_placement(fan,page,NULL);
            SELECT c.boost_post INTO pid FROM footvers.footvers_campaigns c WHERE c.id=cid;
            INSERT INTO footvers.business_events(business_id,viewer,post_id,campaign_id,surface,action,slot)
              VALUES(page,fan,pid,cid,'social',event,
                floor(extract(epoch FROM clock_timestamp())/300)::bigint) ON CONFLICT DO NOTHING;
          END IF;
        ELSIF TG_TABLE_NAME='fan_social_likes' THEN
          PERFORM footvers.social_event(NEW.fan_id,NEW.post_id,'like',NULL);
        ELSIF TG_TABLE_NAME='fan_social_marks' THEN
          PERFORM footvers.social_event(NEW.fan_id,NEW.post_id,NEW.kind,NULL);
        ELSIF TG_TABLE_NAME='fan_social_comments' THEN
          IF NEW.state='approved' THEN PERFORM footvers.social_event(NEW.fan_id,NEW.post_id,'comment',NEW.id); END IF;
        ELSIF TG_TABLE_NAME='fan_social_message_sources' AND NEW.kind='post' THEN
          -- No recipient, text or private message identifier in the event.
          SELECT sender INTO fan FROM club.fan_network_messages WHERE sequence=NEW.message_no;
          PERFORM footvers.social_event(fan,NEW.post_id,'share',NULL);
        END IF;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER business_follow_metric AFTER INSERT OR DELETE ON footvers.page_follows
        FOR EACH ROW EXECUTE FUNCTION footvers.record_social();
      CREATE TRIGGER business_like_metric AFTER INSERT ON club.fan_social_likes
        FOR EACH ROW EXECUTE FUNCTION footvers.record_social();
      CREATE TRIGGER business_mark_metric AFTER INSERT OR UPDATE OF post_revision ON club.fan_social_marks
        FOR EACH ROW EXECUTE FUNCTION footvers.record_social();
      CREATE TRIGGER business_comment_metric AFTER INSERT OR UPDATE OF state ON club.fan_social_comments
        FOR EACH ROW EXECUTE FUNCTION footvers.record_social();
      CREATE TRIGGER business_share_metric AFTER INSERT ON club.fan_social_message_sources
        FOR EACH ROW EXECUTE FUNCTION footvers.record_social();

      DO $links$
      DECLARE src text:=pg_get_functiondef('club.fan_social_distribution(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,boolean,uuid)'::regprocedure);
        anchor text:='SELECT reference INTO link_id FROM club.fan_social_links WHERE post_id=_post AND post_revision=_revision;';
      BEGIN
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'footvers_link_action_changed'; END IF;
        EXECUTE replace(src,anchor,'PERFORM footvers.social_event(_id,_post,''share'',NULL); '||anchor);
      END $links$;
      """;

    private const string Insights = """
      -- Reporting uses actual, unreversed settlements in the chosen period.
      -- A quota, quote, expired delivery permission or subscription is not ad spend.
      CREATE FUNCTION footvers.metrics(_page uuid,_post uuid,_ad uuid,_since timestamptz) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object(
          'visits',count(*) FILTER(WHERE e.action='visit'),
          'impressions',count(*) FILTER(WHERE e.action='impression'),
          'reach',count(DISTINCT e.viewer) FILTER(WHERE e.action IN ('visit','impression')),
          'clicks',count(*) FILTER(WHERE e.action='click'),
          'likes',count(*) FILTER(WHERE e.action='like'),
          'comments',count(*) FILTER(WHERE e.action='comment'),
          'saves',count(*) FILTER(WHERE e.action='save'),
          'reposts',count(*) FILTER(WHERE e.action='repost'),
          'shares',count(*) FILTER(WHERE e.action='share'),
          'follows',count(*) FILTER(WHERE e.action='follow'),
          'unfollows',count(*) FILTER(WHERE e.action='unfollow'),
          'served',count(*) FILTER(WHERE e.action='served'),
          'spend_cents',coalesce((
            SELECT sum(s.amount_cents) FROM footvers.footvers_campaigns c
              JOIN club.footvers_settlements s ON s.club_id=c.club_id AND s.campaign_id=c.id AND s.amount_cents=c.amount_cents
              JOIN club.footvers_payment_credits r ON r.campaign_id=c.id AND r.club_id=c.club_id
                AND r.business_id=c.business_id AND r.invoice_digest=s.invoice_digest AND r.amount_cents=s.amount_cents
              WHERE c.business_id=_page AND c.club_id='lefteria_fc' AND s.verified_at>=_since
                AND (_post IS NULL OR c.boost_post=_post) AND (_ad IS NULL OR c.id=_ad)
                AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals v
                  WHERE v.club_id=r.club_id AND v.payment_digest=r.payment_digest)),0))
          FROM footvers.business_events e WHERE e.business_id=_page AND e.happened_at>=_since
            AND (_post IS NULL OR e.post_id=_post) AND (_ad IS NULL OR e.campaign_id=_ad)
      $f$;
      CREATE FUNCTION footvers.insights(_viewer uuid,_page uuid,_days integer,_offset integer) RETURNS jsonb
      LANGUAGE plpgsql STABLE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE b footvers.footvers_businesses%ROWTYPE; since_at timestamptz;
      BEGIN
        SELECT * INTO b FROM footvers.footvers_businesses WHERE id=_page AND owner_id=_viewer AND club_id='lefteria_fc';
        IF NOT FOUND OR club.fan_network_active(_viewer) IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _days IS NULL OR _days NOT IN (0,7,30,90) THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        since_at:=CASE WHEN _days=0 THEN '-infinity'::timestamptz ELSE statement_timestamp()-_days*interval '24 hours' END;
        RETURN (
          WITH entries AS MATERIALIZED (
            SELECT a.post_id AS id,a.added_at AS created,
              CASE WHEN a.detached_at IS NULL AND p.deleted_at IS NULL AND a.post_revision=p.revision
                THEN coalesce(nullif(left(btrim(p.body),100),''),'Δημοσίευση με πολυμέσα')
                ELSE 'Προηγούμενη δημοσίευση' END AS label,
              'post'::text AS kind,CASE WHEN a.detached_at IS NOT NULL THEN 'detached'
                WHEN footvers.page_source(_page,a.post_id,a.post_revision,_viewer) THEN 'published' ELSE 'hidden' END AS state
              FROM footvers.page_posts a JOIN club.fan_community_posts p ON p.id=a.post_id
              WHERE a.business_id=_page ORDER BY a.added_at DESC,a.post_id OFFSET _offset LIMIT 21
          ), campaigns AS MATERIALIZED (
            SELECT c.id,c.created_at AS created,
              CASE WHEN c.boost_revision IS NULL THEN c.copy ELSE
                coalesce(nullif(left(btrim(p.body),100),''),'Προωθημένη δημοσίευση') END AS label,
              CASE WHEN c.boost_revision IS NOT NULL THEN 'boost' ELSE c.kind END AS kind,
              CASE WHEN EXISTS(SELECT 1 FROM club.footvers_payment_credits r
                JOIN club.footvers_payment_reversals v ON v.club_id=r.club_id AND v.payment_digest=r.payment_digest
                JOIN club.footvers_settlements s ON s.campaign_id=r.campaign_id AND s.invoice_digest=r.invoice_digest
                WHERE r.campaign_id=c.id AND r.business_id=c.business_id AND r.club_id=c.club_id) THEN 'reversed'
                WHEN c.state='active' AND c.expires_at<=statement_timestamp() THEN 'expired'
                WHEN c.state='active' AND NOT footvers.placement_live(c,NULL) THEN 'paused' ELSE c.state END AS state
              FROM footvers.footvers_campaigns c LEFT JOIN club.fan_community_posts p
                ON p.id=c.boost_post AND p.author_id=_viewer AND p.revision=c.boost_revision AND p.deleted_at IS NULL
              WHERE c.business_id=_page ORDER BY c.created_at DESC,c.id OFFSET _offset LIMIT 21
          ), cards AS (
            (SELECT * FROM entries ORDER BY created DESC,id LIMIT 20)
            UNION ALL
            (SELECT * FROM campaigns ORDER BY created DESC,id LIMIT 20)
          ), results AS MATERIALIZED (
            SELECT r.*,footvers.metrics(_page,CASE WHEN kind='post' THEN id END,
              CASE WHEN kind<>'post' THEN id END,since_at) AS metrics FROM cards r
          ), packed AS (
            SELECT kind,created,id,(to_jsonb(r)-'created')||jsonb_build_object('spend_cents',r.metrics->'spend_cents') AS payload
              FROM results r
          )
          SELECT jsonb_build_object('business_id',b.id,'name',b.name,'days',_days,
            'followers',(SELECT count(*) FROM footvers.page_follows WHERE business_id=b.id),
            'totals',footvers.metrics(_page,NULL,NULL,since_at),
            'posts',coalesce(jsonb_agg(payload ORDER BY created DESC,id) FILTER(WHERE kind='post'),'[]'::jsonb),
            'ads',coalesce(jsonb_agg(payload ORDER BY created DESC,id) FILTER(WHERE kind<>'post'),'[]'::jsonb),
            'next_offset',CASE WHEN (SELECT count(*) FROM entries)>20 OR (SELECT count(*) FROM campaigns)>20 THEN _offset+20 END)
          FROM packed
        );
      END $f$;
      """;

    private const string Operations = """
      -- Each operation is rooted in the tracked native session. No caller can
      -- supply the owner, account, verification, invoice, selection rank or totals.
      CREATE FUNCTION club.footvers_business_action(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE page uuid; pos int; fields text[]; changed boolean;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
            AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        fields:=CASE _kind
          WHEN 'sponsored' THEN ARRAY[]::text[]
          WHEN 'insights' THEN ARRAY['business_id','days','offset']
          WHEN 'page-posts' THEN ARRAY['business_id','available','offset']
          WHEN 'page-post' THEN ARRAY['business_id','post_id','revision','attach']
          WHEN 'boost' THEN ARRAY['id','business_id','post_id','revision','days','budget_cents']
          WHEN 'interaction' THEN ARRAY['business_id','action','post_id','campaign_id','delivery_id'] END;
        IF fields IS NULL OR jsonb_typeof(_body) IS DISTINCT FROM 'object' OR octet_length(_body::text)>1024
          OR _body-fields<>'{}'::jsonb OR NOT (_body ?& fields)
          OR EXISTS(SELECT 1 FROM jsonb_each(_body) e WHERE NOT (_kind='interaction'
              AND e.key IN ('post_id','campaign_id','delivery_id') AND e.value='null'::jsonb)
            AND jsonb_typeof(e.value)<>CASE WHEN e.key IN ('offset','days','revision','budget_cents') THEN 'number'
              WHEN e.key IN ('available','attach') THEN 'boolean' ELSE 'string' END)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        page:=(_body->>'business_id')::uuid;
        IF _kind IN ('insights','page-posts') THEN
          pos:=(_body->>'offset')::integer;
          IF pos NOT BETWEEN 0 AND 1000000000 OR pos%20<>0 THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          IF _kind='insights' THEN RETURN footvers.insights(_id,page,(_body->>'days')::integer,pos); END IF;
          RETURN footvers.issue_page(_id,page,(_body->>'available')::boolean,pos);
        END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/commerce/'||_id::text,0));
        IF _kind='sponsored' THEN RETURN footvers.sponsored(_id,_expires); END IF;
        IF _kind='interaction' THEN
          IF (SELECT count(*) FROM footvers.business_events WHERE viewer=_id AND action IN ('visit','impression','click')
            AND happened_at>=clock_timestamp()-interval '1 minute')>=120
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          changed:=footvers.interaction(_id,page,_body);
        ELSE
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||_id::text,0));
          IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id
            AND action='mobile.footvers.business' AND occurred_at>=clock_timestamp()-interval '1 minute')>=40
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          changed:=footvers.publish(_id,page,_body,_kind='boost');
          IF changed THEN
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
              organization_id,action,outcome,reason_code) VALUES(gen_random_uuid(),'mobile',clock_timestamp(),
              _id,_sid,_club,'mobile.footvers.business','succeeded',
              CASE WHEN _kind='boost' THEN 'boost' WHEN (_body->>'attach')::boolean THEN 'attach' ELSE 'detach' END);
          END IF;
        END IF;
        RETURN jsonb_build_object('updated',changed);
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb) FROM PUBLIC;
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $initial$
      BEGIN
        IF EXISTS(SELECT 1 FROM footvers.business_events) OR EXISTS(SELECT 1 FROM footvers.page_receipts)
          OR EXISTS(SELECT 1 FROM footvers.page_posts) OR EXISTS(SELECT 1 FROM footvers.footvers_campaigns
            WHERE boost_post IS NOT NULL OR budget_cents IS NOT NULL)
          THEN RAISE EXCEPTION 'unexpected_business_backfill'; END IF;
      END $initial$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_insights_require_forward_recovery'; END $protect$;
      """);
}
