using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228143000_FootVersAdPricing")]
public sealed partial class FootVersAdPricing : Migration
{
    // One transaction keeps rate selection, delivery, funding and statements consistent.
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Prices);
        builder.Sql(Preview);
        builder.Sql(Delivery);
        builder.Sql(Deposits);
        builder.Sql(Evidence);
        builder.Sql(Credit);
        builder.Sql(Statements);
        builder.Sql(Members);
        builder.Sql(Staff);
        builder.Sql(Verify);
    }

    private const string Prices = """
      LOCK TABLE club.footvers_payment_credits,club.footvers_payment_reversals,club.footvers_payment_checkpoints,
        footvers.footvers_businesses,footvers.footvers_campaigns,footvers.ad_estimates,
        footvers.ad_debits IN ACCESS EXCLUSIVE MODE;

      CREATE TABLE footvers.ad_prices(
        club_id text NOT NULL REFERENCES footvers.footvers_controls(club_id), revision integer NOT NULL CHECK(revision>0),
        unit_cost_cents integer NOT NULL CHECK(unit_cost_cents BETWEEN 1 AND 10000000),
        changed_at timestamptz NOT NULL DEFAULT clock_timestamp(), changed_by uuid REFERENCES identity.admin_accounts(id),
        PRIMARY KEY(club_id,revision), UNIQUE(club_id,revision,unit_cost_cents),
        CHECK((revision=1)=(changed_by IS NULL))
      );
      INSERT INTO footvers.ad_prices(club_id,revision,unit_cost_cents) VALUES('lefteria_fc',1,1);
      CREATE TABLE footvers.ad_tariff(
        club_id text PRIMARY KEY, revision integer NOT NULL, unit_cost_cents integer NOT NULL,
        FOREIGN KEY(club_id,revision,unit_cost_cents) REFERENCES footvers.ad_prices(club_id,revision,unit_cost_cents)
      );
      INSERT INTO footvers.ad_tariff SELECT club_id,revision,unit_cost_cents FROM footvers.ad_prices;
      ALTER TABLE footvers.ad_prices ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.ad_tariff ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.ad_prices,footvers.ad_tariff FROM PUBLIC;

      -- Existing metered runs retain the original one-cent term. No rate
      -- is assigned to fixed-price records or map listings.
      ALTER TABLE footvers.footvers_campaigns ADD COLUMN price_revision integer, ADD COLUMN unit_cost_cents integer;
      UPDATE footvers.footvers_campaigns SET price_revision=1,unit_cost_cents=1 WHERE cap_cents IS NOT NULL;
      ALTER TABLE footvers.footvers_campaigns
        ADD FOREIGN KEY(club_id,price_revision,unit_cost_cents)
          REFERENCES footvers.ad_prices(club_id,revision,unit_cost_cents),
        ADD CONSTRAINT footvers_locked_price CHECK(
          (cap_cents IS NULL AND price_revision IS NULL AND unit_cost_cents IS NULL) OR
          (cap_cents IS NOT NULL AND price_revision IS NOT NULL AND unit_cost_cents IS NOT NULL
            AND cap_cents>=unit_cost_cents AND spent_cents%unit_cost_cents=0)),
        ADD UNIQUE(id,unit_cost_cents);
      ALTER TABLE footvers.ad_debits DROP CONSTRAINT ad_debits_amount_cents_check,
        ADD FOREIGN KEY(campaign_id,amount_cents) REFERENCES footvers.footvers_campaigns(id,unit_cost_cents);
      CREATE TRIGGER footvers_lock_price BEFORE UPDATE OF price_revision,unit_cost_cents ON footvers.footvers_campaigns
        FOR EACH ROW WHEN (OLD.price_revision IS DISTINCT FROM NEW.price_revision OR
          OLD.unit_cost_cents IS DISTINCT FROM NEW.unit_cost_cents) EXECUTE FUNCTION footvers.keep_ad_audience();
      DELETE FROM footvers.ad_estimates;
      ALTER TABLE footvers.ad_estimates ADD COLUMN price_revision integer NOT NULL CHECK(price_revision>0);

      CREATE OR REPLACE FUNCTION footvers.start_meter() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        SELECT revision,unit_cost_cents INTO STRICT NEW.price_revision,NEW.unit_cost_cents
          FROM footvers.ad_tariff WHERE club_id=NEW.club_id FOR SHARE;
        IF NEW.budget_cents<NEW.unit_cost_cents THEN RAISE EXCEPTION 'minimum' USING ERRCODE='22023'; END IF;
        NEW.cap_cents:=NEW.budget_cents;
        NEW.delivery_cycle:=gen_random_uuid();
        RETURN NEW;
      END $f$;

      -- A fully funded cap can leave a fraction of a view. Release it to
      -- the page immediately. A partial invoice keeps its original reserve.
      CREATE OR REPLACE FUNCTION footvers.ad_reserved(_ad footvers.footvers_campaigns) RETURNS integer
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT CASE WHEN (_ad).state='quoted' OR
          ((_ad).state='active' AND (_ad).expires_at>clock_timestamp())
          THEN (_ad).funded_cents-(_ad).spent_cents-
            CASE WHEN (_ad).funded_cents=(_ad).cap_cents THEN (_ad).funded_cents%(_ad).unit_cost_cents ELSE 0 END
          ELSE 0 END
      $f$;
      """;

    private const string Preview = """
      -- Keep the price under the same lock through proof verification and
      -- campaign creation. A change back to an old price still invalidates
      -- outstanding new-ad previews. Edits use the original price revision.
      DO $terms$
      DECLARE src text; anchor text;
      BEGIN
        src:=pg_get_functiondef('footvers.consume_estimate(uuid,uuid,jsonb)'::regprocedure);
        anchor:='IF filters IS NULL AND proof IS NULL THEN RETURN NULL; END IF;';
        IF strpos(src,anchor)=0 OR strpos(src,'AND e.change_from IS NULL')=0
          THEN RAISE EXCEPTION 'ad_proof_changed'; END IF;
        src:=replace(src,anchor,$patch$
          IF _body->>'kind' IS DISTINCT FROM 'ad' AND filters IS NULL AND proof IS NULL THEN RETURN NULL; END IF;
          PERFORM 1 FROM footvers.ad_tariff WHERE club_id='lefteria_fc' FOR SHARE;
          IF filters IS NULL AND proof IS NULL AND EXISTS(
            SELECT 1 FROM footvers.ad_tariff WHERE club_id='lefteria_fc' AND revision=1) THEN RETURN NULL; END IF;
        $patch$);
        EXECUTE replace(src,'AND e.change_from IS NULL',$patch$AND e.change_from IS NULL
          AND e.price_revision=(SELECT revision FROM footvers.ad_tariff WHERE club_id='lefteria_fc')$patch$);

        src:=pg_get_functiondef('footvers.ad_breakdown(uuid,integer,integer,integer)'::regprocedure);
        anchor:='''unit_cost_cents'',1,';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_breakdown_changed'; END IF;
        EXECUTE replace(src,anchor,'');

        src:=pg_get_functiondef('footvers.reach_plan(uuid,uuid,timestamptz,jsonb,footvers.footvers_campaigns)'::regprocedure);
        IF strpos(src,'DECLARE keys text[]')=0 OR strpos(src,'SELECT members,active_days')=0
          OR strpos(src,'reached+least(hi,remaining)')=0 OR strpos(src,'estimated_lower,estimated_upper)')=0
          OR strpos(src,'deadline,lo,hi)')=0 OR strpos(src,'footvers.ad_reserved(_run));')=0
          THEN RAISE EXCEPTION 'ad_estimator_changed'; END IF;
        src:=replace(src,'DECLARE keys text[]','DECLARE tariff integer; version_no integer; keys text[]');
        src:=replace(src,'SELECT members,active_days',$patch$
          IF _run.id IS NULL THEN
            SELECT unit_cost_cents,revision INTO STRICT tariff,version_no
              FROM footvers.ad_tariff WHERE club_id='lefteria_fc' FOR SHARE;
          ELSE
            tariff:=_run.unit_cost_cents; version_no:=_run.price_revision;
          END IF;
          IF tariff IS NULL OR cents<tariff OR (cents<>_run.spent_cents AND cents<_run.spent_cents+tariff)
            THEN RAISE EXCEPTION 'minimum' USING ERRCODE='22023'; END IF;
          SELECT members,active_days$patch$);
        src:=replace(replace(src,'least(lo,remaining)','least(lo,remaining/tariff)'),
          'least(hi,remaining)','least(hi,remaining/tariff)');
        src:=replace(src,'estimated_lower,estimated_upper)','estimated_lower,estimated_upper,price_revision)');
        src:=replace(src,'deadline,lo,hi)','deadline,lo,hi,version_no)');
        EXECUTE replace(src,'footvers.ad_reserved(_run));',$patch$footvers.ad_reserved(_run))
          ||jsonb_build_object('unit_cost_cents',tariff);$patch$);

        src:=pg_get_functiondef('footvers.edit_budget(uuid,footvers.footvers_campaigns,integer,uuid)'::regprocedure);
        anchor:='AND e.change_control=_ad.control_revision';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_edit_changed'; END IF;
        EXECUTE replace(src,anchor,anchor||$patch$ AND e.price_revision=_ad.price_revision
          AND (_cents=_ad.spent_cents OR _cents>=_ad.spent_cents+_ad.unit_cost_cents)$patch$);
      END $terms$;
      """;

    private const string Delivery = """
      CREATE OR REPLACE FUNCTION footvers.placement_live(_campaign footvers.footvers_campaigns,_viewer uuid)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT ((_campaign).cap_cents IS NULL OR
            (_campaign).funded_cents-(_campaign).spent_cents>=(_campaign).unit_cost_cents)
          AND footvers.placement_eligible(_campaign,_viewer)
      $f$;

      DO $meter$
      DECLARE src text; anchor text;
      BEGIN
        src:=pg_get_functiondef('footvers.charge_impression()'::regprocedure);
        IF strpos(src,'NEW.happened_at,1)')=0 OR strpos(src,'spent_cents=spent_cents+1')=0
          OR strpos(src,'spent_cents<funded_cents')=0 THEN RAISE EXCEPTION 'ad_meter_changed'; END IF;
        src:=replace(src,'NEW.happened_at,1)','NEW.happened_at,ad.unit_cost_cents)');
        src:=replace(src,'spent_cents=spent_cents+1','spent_cents=spent_cents+ad.unit_cost_cents');
        EXECUTE replace(src,'spent_cents<funded_cents','spent_cents+ad.unit_cost_cents<=funded_cents');

        src:=pg_get_functiondef('footvers.ad_money(footvers.footvers_campaigns)'::regprocedure);
        anchor:='CASE WHEN (_ad).cap_cents IS NOT NULL THEN 1 END';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_money_changed'; END IF;
        EXECUTE replace(src,anchor,'(_ad).unit_cost_cents');

        src:=pg_get_functiondef('club.footvers_pages(text,uuid,boolean,boolean)'::regprocedure);
        anchor:='''available_cents'',w.available,''funds_held'',w.held';
        IF strpos(src,anchor)=0 OR strpos(src,'''funds_held'',''unit_cost_cents''')=0
          THEN RAISE EXCEPTION 'ad_cards_changed'; END IF;
        src:=replace(src,'''funds_held'',''unit_cost_cents''','''funds_held''');
        EXECUTE replace(src,anchor,anchor||$patch$,'unit_cost_cents',
          (SELECT unit_cost_cents FROM footvers.ad_tariff WHERE club_id=cards.club_id)$patch$);
      END $meter$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'ad_pricing_requires_forward_recovery'; END $protect$;
      """);
}
