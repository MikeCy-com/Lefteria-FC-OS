using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228113000_FootVersAdReach")]
public sealed class FootVersAdReach : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Planning);
        builder.Sql(Forecast);
        builder.Sql(Submission);
        builder.Sql(EntryPoint);
    }

    private const string Planning = """
      -- Keep the short-lived proof of an estimate separate from the ad and
      -- the financial ledger. No audience members or exact cohort sizes here.
      CREATE TABLE footvers.ad_estimates(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        owner_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        business_id uuid NOT NULL REFERENCES footvers.footvers_businesses(id) ON DELETE CASCADE,
        draft_digest bytea NOT NULL CHECK(octet_length(draft_digest)=32),
        valid_until timestamptz NOT NULL CHECK(isfinite(valid_until))
      );
      CREATE INDEX footvers_estimate_expiry ON footvers.ad_estimates(valid_until);
      ALTER TABLE footvers.ad_estimates ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.ad_estimates FROM PUBLIC;
      CREATE INDEX footvers_estimate_rate ON audit.security_events(actor_identity_id,occurred_at DESC)
        WHERE action='mobile.footvers.reach';
      CREATE INDEX footvers_ad_settings_rate ON audit.security_events(actor_identity_id,occurred_at DESC)
        WHERE action='mobile.footvers.ad_settings';
      CREATE INDEX footvers_recent_members ON audit.security_events(actor_identity_id,occurred_at DESC)
        WHERE actor_realm='mobile' AND action IN ('mobile.footvers.login','mobile.footvers.exchange');
      CREATE INDEX footvers_recent_feed ON footvers.business_events(viewer,happened_at DESC)
        WHERE surface='feed' AND action='served';

      CREATE FUNCTION footvers.ad_draft(_page uuid,_post uuid,_revision integer,_copy text,
        _days integer,_cents integer,_filter jsonb) RETURNS bytea
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT sha256(convert_to(jsonb_build_array(_page,_post,_revision,
          CASE WHEN _post IS NULL THEN _copy END,_days,_cents,_filter)::text,'UTF8'))
      $f$;

      -- Private planning inputs only. Count at most one opportunity per
      -- member per Cyprus day. No precise location, session ID or contact
      -- information is returned to the calling entry point.
      CREATE FUNCTION footvers.ad_population(_owner uuid,_page uuid,_post uuid,_rev integer,_copy text,
        _filter jsonb) RETURNS TABLE(members bigint,active_days bigint)
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH activity AS (
          SELECT actor_identity_id AS fan,occurred_at AS stamp FROM audit.security_events
            WHERE actor_realm='mobile' AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
              AND occurred_at>=statement_timestamp()-interval '720 hours' AND occurred_at<=statement_timestamp()
              AND ((action='mobile.footvers.login' AND outcome='success')
                OR (action='mobile.footvers.exchange' AND outcome='succeeded'))
          UNION ALL SELECT viewer,happened_at FROM footvers.business_events
            WHERE surface='feed' AND action='served' AND happened_at>=statement_timestamp()-interval '720 hours'
              AND happened_at<=statement_timestamp()
          UNION ALL SELECT fan_id,changed_at FROM footvers.ad_preferences WHERE enabled
            AND changed_at>=statement_timestamp()-interval '720 hours' AND changed_at<=statement_timestamp()
        ), recent AS (
          SELECT fan,least(30,count(DISTINCT (stamp AT TIME ZONE 'Asia/Nicosia')::date))::int AS days
            FROM activity WHERE fan IS NOT NULL AND fan<>_owner GROUP BY fan
        ), eligible AS (
          SELECT r.days FROM recent r WHERE footvers.ad_matches(_filter,r.fan)
            AND NOT club.fan_network_hidden(r.fan,_owner)
            AND CASE WHEN _post IS NULL THEN club.fan_social_topic_allowed(r.fan,_copy)
              ELSE footvers.page_source(_page,_post,_rev,r.fan) END
        )
        SELECT count(*),coalesce(sum(days),0) FROM eligible
      $f$;

      -- Stop as soon as 50 distinct eligible consenting accounts qualify. Use
      -- the same activity window as the planner, with indexed per-fan lookups
      -- instead of aggregating a month's activity on each impression.
      CREATE FUNCTION footvers.ad_floor(_ad footvers.footvers_campaigns) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(
          SELECT 1 FROM footvers.footvers_businesses b JOIN footvers.ad_preferences a ON a.fan_id<>b.owner_id
          WHERE b.id=(_ad).business_id AND b.club_id=(_ad).club_id AND a.enabled
            -- Narrow the candidate rows before the authoritative identity and
            -- post checks. Never replace the shared match with these filters.
            AND (((_ad).audience->'districts')='[]'::jsonb OR
              a.district=ANY(ARRAY(SELECT jsonb_array_elements_text((_ad).audience->'districts'))))
            AND (((_ad).audience->'interests')='[]'::jsonb OR
              a.interests && ARRAY(SELECT jsonb_array_elements_text((_ad).audience->'interests')))
            AND footvers.ad_matches((_ad).audience,a.fan_id)
            AND NOT club.fan_network_hidden(a.fan_id,b.owner_id)
            AND CASE WHEN (_ad).boost_revision IS NULL THEN club.fan_social_topic_allowed(a.fan_id,(_ad).copy)
              ELSE footvers.page_source(b.id,(_ad).boost_post,(_ad).boost_revision,a.fan_id) END
            AND (a.changed_at BETWEEN statement_timestamp()-interval '720 hours' AND statement_timestamp()
              OR EXISTS(SELECT 1 FROM audit.security_events ev WHERE ev.actor_identity_id=a.fan_id
                AND ev.actor_realm='mobile' AND ev.action IN ('mobile.footvers.login','mobile.footvers.exchange')
                AND ev.occurred_at BETWEEN statement_timestamp()-interval '720 hours' AND statement_timestamp()
                AND ((ev.action='mobile.footvers.login' AND ev.outcome='success')
                  OR (ev.action='mobile.footvers.exchange' AND ev.outcome='succeeded')))
              OR EXISTS(SELECT 1 FROM footvers.business_events e WHERE e.viewer=a.fan_id
                AND e.action='served' AND e.surface='feed'
                AND e.happened_at BETWEEN statement_timestamp()-interval '720 hours' AND statement_timestamp()))
          OFFSET 49 LIMIT 1)
      $f$;

      -- Both World and the feed require this live check before delivery, receipt
      -- validation and attribution. Do not couple signed evidence intake to it.
      CREATE OR REPLACE FUNCTION club.footvers_credit_matches(_placement footvers.footvers_campaigns,_invoice bytea)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $match$
        SELECT EXISTS(SELECT 1 FROM club.footvers_payment_window((_placement).club_id)
          WHERE paid_delivery_until IS NOT NULL) AND club.footvers_unreversed_credit(_placement,_invoice)
          AND footvers.valid_campaign(_placement,NULL)
          AND CASE WHEN (_placement).state='active' AND footvers.ad_personalized((_placement).audience)
            THEN footvers.ad_floor(_placement) ELSE true END
      $match$;

      -- Repeat the minimum-size check at submission, quote and settlement.
      -- Revocation, rejection, evidence intake and reversals remain available.
      CREATE FUNCTION footvers.enforce_ad_floor() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF NEW.state IN ('pending','quoted','active') AND footvers.ad_personalized(NEW.audience) THEN
          IF NOT footvers.ad_filter_valid(NEW.audience) OR NOT footvers.ad_floor(NEW::footvers.footvers_campaigns)
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;
        RETURN NEW;
      END $f$;
      CREATE TRIGGER footvers_enforce_ad_floor BEFORE INSERT OR UPDATE OF state ON footvers.footvers_campaigns
        FOR EACH ROW EXECUTE FUNCTION footvers.enforce_ad_floor();
      """;

    private const string Forecast = """
      CREATE FUNCTION footvers.estimate(_owner uuid,_sid uuid,_expires timestamptz,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE keys text[]:=ARRAY['business_id','days','budget_cents','audience','post_id','revision','copy'];
        page uuid:=(_body->>'business_id')::uuid; pid uuid:=(_body->>'post_id')::uuid; rev int:=(_body->>'revision')::int;
        ad_text text:=_body->>'copy'; filters jsonb:=_body->'audience';
        duration int:=(_body->>'days')::int; cents int:=(_body->>'budget_cents')::int;
        pool bigint; visits bigint; bucket bigint; step int; lo int; hi int;
        daily numeric; opportunity numeric; market numeric;
        result text; ticket uuid; deadline timestamptz; coverage timestamptz;
      BEGIN
        IF NOT (_body ?& keys) OR _body-keys<>'{}'::jsonb OR NOT footvers.ad_filter_valid(filters)
          OR jsonb_typeof(_body->'business_id')<>'string' OR jsonb_typeof(_body->'days')<>'number'
          OR jsonb_typeof(_body->'budget_cents')<>'number' OR duration NOT BETWEEN 1 AND 90
          OR cents NOT BETWEEN 1 AND 10000000 OR
          (CASE WHEN pid IS NULL THEN rev IS NOT NULL OR jsonb_typeof(_body->'copy')<>'string'
              OR length(ad_text) NOT BETWEEN 1 AND 200 OR ad_text<>btrim(ad_text) OR ad_text ~ '[[:cntrl:]]'
            ELSE ad_text IS NOT NULL OR rev IS NULL OR rev<1 OR jsonb_typeof(_body->'revision')<>'number' END)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF NOT club.footvers_enabled('lefteria_fc','ads') OR
          (pid IS NOT NULL AND NOT club.footvers_enabled('lefteria_fc','posts'))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM footvers.footvers_businesses WHERE id=page AND owner_id=_owner
          AND club_id='lefteria_fc' AND state='approved' FOR SHARE;
        IF NOT FOUND OR footvers.business_until(_owner) IS NULL
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF pid IS NOT NULL AND NOT footvers.page_source(page,pid,rev,_owner)
          THEN RAISE EXCEPTION 'stale' USING ERRCODE='40001'; END IF;

        -- Count suppressed previews too, across all of this owner's pages.
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/reach/'||_owner::text,0));
        IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_owner
          AND action='mobile.footvers.reach' AND occurred_at>=clock_timestamp()-interval '1 minute')>=15
          OR (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_owner
          AND action='mobile.footvers.reach' AND occurred_at>=clock_timestamp()-interval '24 hours')>=120
          THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,occurred_at,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',_owner,_sid,'lefteria_fc',clock_timestamp(),'mobile.footvers.reach','succeeded','preview');
        DELETE FROM footvers.ad_estimates WHERE id IN (SELECT id FROM footvers.ad_estimates
          WHERE valid_until<=clock_timestamp() ORDER BY valid_until LIMIT 100 FOR UPDATE SKIP LOCKED);

        SELECT members,active_days INTO pool,visits FROM footvers.ad_population(_owner,page,pid,rev,ad_text,filters);
        IF pool<50 THEN
          result:=CASE WHEN footvers.ad_personalized(filters) THEN 'too_small' ELSE 'insufficient_data' END;
        ELSE
          -- Model a single chance on an active day using the feed's EUR/day
          -- weighting. Use broad scenarios for availability and competition.
          -- A small market never exposes an individual advertiser's spend.
          SELECT CASE WHEN count(DISTINCT b.owner_id)>=5
            THEN greatest(1000,ceil(sum(s.amount_cents::numeric/c.days)/1000)*1000) ELSE 1000 END
            INTO market FROM footvers.footvers_campaigns c
            JOIN footvers.footvers_businesses b ON b.id=c.business_id AND b.club_id=c.club_id
            JOIN club.footvers_settlements s ON s.campaign_id=c.id AND s.club_id=c.club_id AND s.amount_cents=c.amount_cents
            WHERE c.club_id='lefteria_fc' AND b.owner_id<>_owner AND c.state='active' AND c.kind='ad'
              AND c.expires_at>statement_timestamp() AND footvers.placement_live(c,NULL);
          bucket:=(pool/25)*25;
          step:=CASE WHEN bucket>=1000 THEN 50 WHEN bucket>=250 THEN 10 ELSE 5 END;
          opportunity:=least(1,greatest(0.03,round(visits::numeric/(pool*30),2)));
          daily:=cents::numeric/duration;
          -- Probability of at least one opportunity. Never sum duplicate viewers.
          lo:=(floor(bucket*(1-power(1-opportunity*daily/(daily+2*market),duration))/step)*step)::int;
          hi:=least(bucket,ceil(bucket*(1-power(1-least(1,2*opportunity)*daily/(daily+market),duration))/step)*step)::int;
          result:='estimated';
        END IF;
        IF result<>'too_small' THEN
          SELECT paid_delivery_until INTO coverage FROM club.footvers_payment_window('lefteria_fc');
          deadline:=footvers.business_until(_owner);
          IF deadline IS NULL OR coverage IS NULL OR (pid IS NOT NULL AND NOT footvers.page_source(page,pid,rev,_owner))
            THEN RAISE EXCEPTION 'stale' USING ERRCODE='40001'; END IF;
          deadline:=least(_expires,deadline,coverage,clock_timestamp()+interval '295 seconds');
          IF deadline<=clock_timestamp() THEN RAISE EXCEPTION 'stale' USING ERRCODE='40001'; END IF;
          INSERT INTO footvers.ad_estimates(owner_id,business_id,draft_digest,valid_until)
            VALUES(_owner,page,footvers.ad_draft(page,pid,rev,ad_text,duration,cents,filters),deadline)
            RETURNING id INTO ticket;
        END IF;
        RETURN jsonb_build_object('status',result,'lower',lo,'upper',hi,'estimate_id',ticket,'valid_until',deadline);
      END $f$;
      """;

    private const string Submission = """
      -- The successful insert consumes one proof inside the same transaction.
      -- A retry matching an existing ID and the original terms returns before
      -- this step. Any other use after expiry, withdrawal or an edit fails.
      CREATE FUNCTION footvers.consume_estimate(_owner uuid,_page uuid,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE filters jsonb:=nullif(_body->'audience','null'::jsonb);
        proof uuid:=(_body->>'estimate_id')::uuid; pid uuid:=(_body->>'post_id')::uuid;
      BEGIN
        IF filters IS NULL AND proof IS NULL THEN RETURN NULL; END IF;
        IF _body->>'kind' IS DISTINCT FROM 'ad' OR proof IS NULL OR NOT footvers.ad_filter_valid(filters)
          OR (pid IS NOT NULL AND _body->>'copy' IS DISTINCT FROM 'Προωθημένη δημοσίευση')
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        DELETE FROM footvers.ad_estimates e WHERE e.id=proof AND e.business_id=_page AND e.owner_id=_owner
          AND e.valid_until>clock_timestamp() AND e.draft_digest=footvers.ad_draft(_page,pid,
            (_body->>'post_revision')::int,_body->>'copy',(_body->>'days')::int,(_body->>'budget_cents')::int,filters);
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        RETURN filters;
      END $f$;

      -- Extend the existing write paths without replacing their reviewed
      -- ownership, campaign limit, audit, post revision or settlement checks.
      DO $route$
      DECLARE src text; idempotency text:=$a$AND campaign.days=(_body->>'days')::integer$a$;
        cols text:='days,budget_cents,boost_post,boost_revision)';
        vals text:=$a$(_body->>'post_revision')::integer);$a$;
        boost text:=$a$'budget_cents',(_body->>'budget_cents')::int),false,true);$a$;
        fields_anchor text:='IF fields IS NULL OR jsonb_typeof(_body)';
        types_anchor text:=$a$WHEN e.key IN ('available','attach') THEN 'boolean' ELSE 'string' END$a$;
      BEGIN
        src:=pg_get_functiondef('club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean)'::regprocedure);
        IF strpos(src,idempotency)=0 OR strpos(src,cols)=0 OR strpos(src,vals)=0 OR strpos(src,'campaign.boost_revision')=0
          THEN RAISE EXCEPTION 'ad_campaign_path_changed'; END IF;
        src:=replace(src,idempotency,idempotency||
          $patch$ AND campaign.audience IS NOT DISTINCT FROM nullif(_body->'audience','null'::jsonb)$patch$);
        src:=replace(src,cols,'days,budget_cents,boost_post,boost_revision,audience)');
        src:=replace(src,vals,$patch$(_body->>'post_revision')::integer,footvers.consume_estimate(_owner,page.id,_body));$patch$);
        EXECUTE src;

        src:=pg_get_functiondef('footvers.publish(uuid,uuid,jsonb,boolean)'::regprocedure);
        IF strpos(src,boost)=0 THEN RAISE EXCEPTION 'boost_source_changed'; END IF;
        EXECUTE replace(src,boost,$patch$'budget_cents',(_body->>'budget_cents')::int,
          'audience',_body->'audience','estimate_id',_body->>'estimate_id'),false,true);$patch$);

        src:=pg_get_functiondef('club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure);
        IF strpos(src,fields_anchor)=0 OR strpos(src,types_anchor)=0 OR strpos(src,'footvers.publish(')=0
          THEN RAISE EXCEPTION 'boost_entry_changed'; END IF;
        src:=replace(src,fields_anchor,$patch$
          IF _kind='boost' AND jsonb_typeof(_body)='object' THEN
            IF _body->>'audience' IS NULL AND _body->>'estimate_id' IS NULL THEN
              _body:=_body-ARRAY['audience','estimate_id']::text[];
            ELSE
              fields:=fields||ARRAY['audience','estimate_id']::text[];
            END IF;
          END IF;
          $patch$||fields_anchor);
        EXECUTE replace(src,types_anchor,$patch$WHEN e.key='audience' THEN 'object' $patch$||types_anchor);
      END $route$;
      """;

    private const string EntryPoint = """
      CREATE FUNCTION club.footvers_ad_action(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb; withdrawing boolean;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
            AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF jsonb_typeof(_body) IS DISTINCT FROM 'object' OR octet_length(_body::text)>2048
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _kind='reach' THEN RETURN footvers.estimate(_id,_sid,_expires,_body); END IF;
        IF _kind='ad-preferences' AND _body='{}'::jsonb THEN RETURN footvers.ad_settings(_id,NULL); END IF;
        IF _kind='set-preferences' THEN
          -- A withdrawal stays available to an ineligible or unlisted account.
          withdrawing:=_body->'enabled'='false'::jsonb AND EXISTS(
            SELECT 1 FROM footvers.ad_preferences WHERE fan_id=_id AND enabled);
          result:=footvers.ad_settings(_id,_body);
          IF NOT withdrawing AND (SELECT count(*) FROM audit.security_events
            WHERE actor_identity_id=_id AND action='mobile.footvers.ad_settings'
              AND occurred_at>=clock_timestamp()-interval '1 minute')>=15
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,
            occurred_at,action,outcome,reason_code) VALUES(gen_random_uuid(),'mobile',_id,_sid,_club,clock_timestamp(),
              'mobile.footvers.ad_settings','succeeded',CASE WHEN (_body->>'enabled')::boolean THEN 'allow' ELSE 'clear' END);
          RETURN result;
        END IF;
        RAISE EXCEPTION 'invalid' USING ERRCODE='22023';
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_ad_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb) FROM PUBLIC;
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $check$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.ad_estimates)
          OR EXISTS(SELECT 1 FROM footvers.footvers_campaigns WHERE audience IS NOT NULL)
          OR strpos(pg_get_functiondef('club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean)'::regprocedure),
            'footvers.consume_estimate(')=0 THEN RAISE EXCEPTION 'unexpected_reach_state'; END IF;
      END $check$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'ad_reach_requires_forward_recovery'; END $protect$;
      """);
}
