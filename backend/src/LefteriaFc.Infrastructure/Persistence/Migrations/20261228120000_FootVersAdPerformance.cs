using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228120000_FootVersAdPerformance")]
public sealed class FootVersAdPerformance : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Controls);
        builder.Sql(Forecasts);
        builder.Sql(Results);
    }

    private const string Controls = """
      -- A signed activation is tied to revision = quote_revision + 1.
      -- Never increment that revision for a temporary delivery change.
      ALTER TABLE footvers.footvers_campaigns
        ADD COLUMN control_revision integer NOT NULL DEFAULT 1 CHECK(control_revision>0),
        ADD COLUMN owner_paused boolean NOT NULL DEFAULT false,
        ADD COLUMN delivery_cycle uuid,
        ADD COLUMN estimated_lower integer,
        ADD COLUMN estimated_upper integer,
        ADD CONSTRAINT footvers_controlled_ads CHECK(kind='ad' OR
          (control_revision=1 AND NOT owner_paused AND delivery_cycle IS NULL)),
        ADD CONSTRAINT footvers_original_range CHECK(
          (estimated_lower IS NULL AND estimated_upper IS NULL) OR
          (kind='ad' AND audience IS NOT NULL AND estimated_lower IS NOT NULL AND estimated_upper IS NOT NULL
            AND estimated_lower>=0 AND estimated_upper>=estimated_lower)),
        ADD CONSTRAINT footvers_ad_scope UNIQUE(business_id,id);
      CREATE TRIGGER footvers_fixed_ad_forecast BEFORE UPDATE OF estimated_lower,estimated_upper
        ON footvers.footvers_campaigns FOR EACH ROW WHEN (OLD.estimated_lower IS DISTINCT FROM NEW.estimated_lower
          OR OLD.estimated_upper IS DISTINCT FROM NEW.estimated_upper) EXECUTE FUNCTION footvers.keep_ad_audience();

      CREATE TABLE footvers.ad_control_history(
        business_id uuid NOT NULL, campaign_id uuid NOT NULL,
        control_revision integer NOT NULL CHECK(control_revision>=2),
        action text NOT NULL CHECK(action IN ('pause','resume','stop','replace')),
        replacement_id uuid UNIQUE,
        changed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(campaign_id,control_revision),
        FOREIGN KEY(business_id,campaign_id) REFERENCES footvers.footvers_campaigns(business_id,id),
        FOREIGN KEY(business_id,replacement_id) REFERENCES footvers.footvers_campaigns(business_id,id),
        CHECK((action='replace')=(replacement_id IS NOT NULL) AND replacement_id IS DISTINCT FROM campaign_id)
      );
      ALTER TABLE footvers.ad_control_history ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.ad_control_history FROM PUBLIC;
      CREATE INDEX footvers_control_rate ON audit.security_events(actor_identity_id,occurred_at DESC)
        WHERE action='mobile.footvers.ad_control';

      -- Expire the old short-lived proofs. They have no saved range. Never
      -- recalculate a past forecast using today's population or competitors.
      DELETE FROM footvers.ad_estimates;
      ALTER TABLE footvers.ad_estimates
        ADD COLUMN estimated_lower integer, ADD COLUMN estimated_upper integer,
        ADD COLUMN change_from uuid, ADD COLUMN change_revision integer, ADD COLUMN change_control integer,
        ADD FOREIGN KEY(business_id,change_from) REFERENCES footvers.footvers_campaigns(business_id,id) ON DELETE CASCADE,
        ADD CHECK((change_from IS NULL AND change_revision IS NULL AND change_control IS NULL) OR
          (change_from IS NOT NULL AND change_revision IS NOT NULL AND change_control IS NOT NULL
            AND change_revision>0 AND change_control>0)),
        ADD CHECK((estimated_lower IS NULL AND estimated_upper IS NULL) OR
          (estimated_lower IS NOT NULL AND estimated_upper IS NOT NULL
            AND estimated_lower>=0 AND estimated_upper>=estimated_lower));
      """;

    private const string Forecasts = """
      -- Consume a one-use proof and return the server's frozen range.
      -- Replacement proofs are reserved until the matching control transaction.
      CREATE OR REPLACE FUNCTION footvers.consume_estimate(_owner uuid,_page uuid,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE filters jsonb:=nullif(_body->'audience','null'::jsonb);
        proof uuid:=(_body->>'estimate_id')::uuid; pid uuid:=(_body->>'post_id')::uuid;
        result jsonb;
      BEGIN
        IF filters IS NULL AND proof IS NULL THEN RETURN NULL; END IF;
        IF _body->>'kind' IS DISTINCT FROM 'ad' OR proof IS NULL OR NOT footvers.ad_filter_valid(filters)
          OR (pid IS NOT NULL AND _body->>'copy' IS DISTINCT FROM 'Προωθημένη δημοσίευση')
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        DELETE FROM footvers.ad_estimates e WHERE e.id=proof AND e.business_id=_page AND e.owner_id=_owner
          AND e.valid_until>clock_timestamp() AND e.change_from IS NULL
          AND e.draft_digest=footvers.ad_draft(_page,pid,(_body->>'post_revision')::int,
            _body->>'copy',(_body->>'days')::int,(_body->>'budget_cents')::int,filters)
          RETURNING jsonb_build_object('lower',e.estimated_lower,'upper',e.estimated_upper) INTO result;
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        RETURN result;
      END $f$;

      -- Both boost and independent copy already use this single insert.
      -- Preserve retry detection, source checks and rate limits before consumption.
      DO $project$
      DECLARE src text;
        columns_key text:='owner_id,business_id,draft_digest,valid_until)';
        values_key text:='duration,cents,filters),deadline)';
        insert_key text:='INSERT INTO footvers.footvers_campaigns(id,club_id,business_id,kind,copy,days,budget_cents,boost_post,boost_revision,audience)';
        consume_key text:='footvers.consume_estimate(_owner,page.id,_body));';
      BEGIN
        src:=pg_get_functiondef('footvers.estimate(uuid,uuid,timestamptz,jsonb)'::regprocedure);
        IF strpos(src,columns_key)=0 OR strpos(src,values_key)=0 OR strpos(src,'result:=''estimated''')=0
          THEN RAISE EXCEPTION 'ad_estimator_changed'; END IF;
        src:=replace(src,columns_key,'owner_id,business_id,draft_digest,valid_until,estimated_lower,estimated_upper)');
        EXECUTE replace(src,values_key,'duration,cents,filters),deadline,lo,hi)');

        src:=pg_get_functiondef('club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean)'::regprocedure);
        IF strpos(src,insert_key)=0 OR strpos(src,consume_key)=0 OR strpos(src,'DECLARE key_id uuid')=0
          OR strpos(src,'campaign.audience IS NOT DISTINCT FROM')=0
          THEN RAISE EXCEPTION 'ad_submission_changed'; END IF;
        src:=replace(src,'DECLARE key_id uuid','DECLARE forecast jsonb; key_id uuid');
        src:=replace(src,insert_key,$patch$forecast:=footvers.consume_estimate(_owner,page.id,_body);
          INSERT INTO footvers.footvers_campaigns(id,club_id,business_id,kind,copy,days,budget_cents,
            boost_post,boost_revision,audience,estimated_lower,estimated_upper)$patch$);
        EXECUTE replace(src,consume_key,$patch$nullif(_body->'audience','null'::jsonb),
            (forecast->>'lower')::integer,(forecast->>'upper')::integer);$patch$);
      END $project$;
      """;

    private const string Results = """
      -- Fixed-price spend is the reconciled settlement. Pausing, ending a run
      -- or changing a budget cannot rewrite it. A reversal removes the spend.
      CREATE FUNCTION footvers.ad_results(_ad footvers.footvers_campaigns) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH activity AS (
          SELECT count(DISTINCT e.viewer) FILTER (WHERE e.action='impression'
              AND e.surface IN ('world','feed')) AS reach,
            count(*) FILTER (WHERE e.action IN ('click','like','comment','save','repost','share','follow')) AS interactions
          FROM footvers.business_events e
          WHERE e.business_id=(_ad).business_id AND e.campaign_id=(_ad).id AND e.viewer<>(
            SELECT b.owner_id FROM footvers.footvers_businesses b WHERE b.id=(_ad).business_id)
        ), paid AS (
          SELECT coalesce((
            SELECT s.amount_cents FROM club.footvers_settlements s JOIN club.footvers_payment_credits r
              ON r.club_id=s.club_id AND r.campaign_id=s.campaign_id AND r.invoice_digest=s.invoice_digest
              AND r.amount_cents=s.amount_cents AND r.currency=s.currency
            WHERE s.campaign_id=(_ad).id AND s.club_id=(_ad).club_id AND r.business_id=(_ad).business_id
              AND s.currency='EUR' AND s.amount_cents=(_ad).amount_cents AND r.kind='ad' AND r.days=(_ad).days
              AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals v
                WHERE v.club_id=r.club_id AND v.payment_digest=r.payment_digest)),0) AS spend
        )
        SELECT jsonb_build_object('estimated_lower',(_ad).estimated_lower,'estimated_upper',(_ad).estimated_upper,
          'reach',reach,'spend_cents',spend,'interactions',interactions,
          'cost_per_interaction_cents',nullif(spend,0)::numeric/nullif(interactions,0)) FROM activity,paid
      $f$;
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $check$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.footvers_campaigns WHERE owner_paused OR control_revision<>1
          OR delivery_cycle IS NOT NULL OR estimated_lower IS NOT NULL OR estimated_upper IS NOT NULL)
          OR EXISTS(SELECT 1 FROM footvers.ad_control_history)
          THEN RAISE EXCEPTION 'unexpected_control_backfill'; END IF;
      END $check$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'ad_performance_requires_forward_recovery'; END $protect$;
      """);
}
