namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FootVersAdFunds
{
    private const string Preview = """
      -- An estimate from the replacement workflow is never a mandate for
      -- in-place edits. Preserve historical replacements for read-only access.
      DELETE FROM footvers.ad_estimates;
      ALTER TABLE footvers.ad_estimates ADD COLUMN expected_due integer CHECK(expected_due BETWEEN 0 AND 10000000);
      ALTER TABLE footvers.ad_control_history DROP CONSTRAINT ad_control_history_action_check,
        ADD CHECK(action IN ('pause','resume','stop','replace','budget')),
        ADD COLUMN previous_cents integer, ADD COLUMN budget_cents integer,
        ADD COLUMN forecast_lower integer, ADD COLUMN forecast_upper integer,
        ADD CHECK((action='budget')=(previous_cents IS NOT NULL AND budget_cents IS NOT NULL));

      CREATE FUNCTION footvers.ad_breakdown(_page uuid,_cents integer,_spent integer,_reserved integer)
      RETURNS jsonb LANGUAGE plpgsql STABLE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE wallet record; covered integer;
      BEGIN
        SELECT * INTO STRICT wallet FROM footvers.ad_wallet(_page);
        IF wallet.held OR _spent>_cents THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        covered:=least(_cents-_spent,wallet.available+_reserved);
        RETURN jsonb_build_object('credit_cents',covered,'spend_cents',_spent,'unit_cost_cents',1,
          'funding_due_cents',_cents-_spent-covered);
      END $f$;

      DO $estimator$
      DECLARE src text:=pg_get_functiondef('footvers.estimate(uuid,uuid,timestamptz,jsonb)'::regprocedure);
        anchor text:='JOIN club.footvers_settlements s ON s.campaign_id=c.id AND s.club_id=c.club_id AND s.amount_cents=c.amount_cents';
      BEGIN
        IF strpos(src,anchor)=0 OR strpos(src,'sum(s.amount_cents::numeric/c.days)')=0
          OR strpos(src,'result:=''estimated'';')=0 OR strpos(src,'''valid_until'',deadline);')=0
          THEN RAISE EXCEPTION 'ad_estimator_changed'; END IF;
        -- Keep a single owner, audience, proof and rate-limit path. The
        -- optional locked campaign comes from ad_manage, never the request.
        IF strpos(src,'_body jsonb)')=0 OR strpos(src,'daily numeric;')=0
          OR strpos(src,'daily:=cents::numeric/duration;')=0 OR strpos(src,',duration))/step')=0
          THEN RAISE EXCEPTION 'ad_projection_changed'; END IF;
        src:=replace(src,'FUNCTION footvers.estimate(','FUNCTION footvers.reach_plan(');
        src:=replace(src,'_body jsonb)','_body jsonb,_run footvers.footvers_campaigns)');
        src:=replace(src,'daily numeric;', 'daily numeric; horizon numeric; reached integer:=0; remaining integer;');
        src:=replace(replace(src,anchor,''),'sum(s.amount_cents::numeric/c.days)','sum(c.funded_cents::numeric/c.days)');
        src:=replace(src,'daily:=cents::numeric/duration;',$patch$
          daily:=cents::numeric/duration;
          horizon:=duration;
          remaining:=cents;
          IF _run.state='active' THEN
            horizon:=greatest(0,least(duration,extract(epoch FROM (_run.expires_at-clock_timestamp()))/86400));
            reached:=(footvers.ad_results(_run)->>'reach')::integer;
            remaining:=greatest(0,cents-_run.spent_cents);
            bucket:=greatest(0,bucket-reached);
          END IF;
        $patch$);
        src:=replace(src,',duration))/step',',horizon))/step');
        src:=replace(src,'result:=''estimated'';',$patch$
          lo:=reached+least(lo,remaining);
          hi:=reached+least(hi,remaining);
          result:='estimated';
        $patch$);
        EXECUTE replace(src,'''valid_until'',deadline);','''valid_until'',deadline)||footvers.ad_breakdown(page,cents,
          coalesce(_run.spent_cents,0),footvers.ad_reserved(_run));');
      END $estimator$;

      CREATE OR REPLACE FUNCTION footvers.estimate(_owner uuid,_sid uuid,_expires timestamptz,_body jsonb)
      RETURNS jsonb LANGUAGE sql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT footvers.reach_plan(_owner,_sid,_expires,_body,NULL)
      $f$;

      CREATE OR REPLACE FUNCTION footvers.budget_preview(_owner uuid,_sid uuid,_expires timestamptz,
        _ad footvers.footvers_campaigns,_cents integer) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        result:=footvers.reach_plan(_owner,_sid,_expires,footvers.ad_terms(_ad,_cents),_ad);
        IF result->>'estimate_id' IS NOT NULL THEN
          UPDATE footvers.ad_estimates SET change_from=_ad.id,change_revision=_ad.revision,
            change_control=_ad.control_revision,expected_due=(result->>'funding_due_cents')::integer
            WHERE id=(result->>'estimate_id')::uuid AND business_id=_ad.business_id
              AND owner_id=_owner AND change_from IS NULL;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;
        RETURN result;
      END $f$;

      CREATE OR REPLACE FUNCTION footvers.ad_options(_owner uuid,_ad footvers.footvers_campaigns) RETURNS jsonb
      LANGUAGE plpgsql STABLE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE probe footvers.footvers_campaigns%ROWTYPE:=_ad;
        current_run boolean:=_ad.state='active' AND _ad.expires_at>clock_timestamp();
        ready boolean:=false; editable boolean; display_state text;
        previous footvers.ad_control_history%ROWTYPE;
      BEGIN
        SELECT * INTO previous FROM footvers.ad_control_history
          WHERE campaign_id=_ad.id AND control_revision=_ad.control_revision;
        IF current_run THEN
          probe.owner_paused:=false;
          ready:=coalesce(footvers.placement_live(probe,NULL),false);
        END IF;
        editable:=_ad.cap_cents IS NOT NULL AND (current_run OR _ad.state IN ('pending','quoted'))
          AND club.footvers_enabled(_ad.club_id,'ads') AND footvers.valid_campaign(_ad,NULL)
          AND footvers.business_until(_owner) IS NOT NULL AND footvers.ad_received(_ad.id) IS NULL
          AND NOT (SELECT held FROM footvers.ad_wallet(_ad.business_id));
        display_state:=CASE
          WHEN previous.action='replace' THEN 'replaced'
          WHEN previous.action='stop' THEN 'stopped'
          WHEN _ad.cap_cents IS NULL AND EXISTS(SELECT 1 FROM club.footvers_payment_credits r
            JOIN club.footvers_payment_reversals v ON v.club_id=r.club_id AND v.payment_digest=r.payment_digest
              WHERE r.campaign_id=_ad.id) THEN 'reversed'
          WHEN _ad.state='active' AND NOT current_run THEN 'expired'
          WHEN current_run AND _ad.owner_paused THEN 'paused'
          WHEN current_run AND _ad.spent_cents=_ad.cap_cents THEN 'exhausted'
          WHEN current_run AND _ad.spent_cents=_ad.funded_cents THEN 'unfunded'
          WHEN current_run AND NOT ready THEN 'held'
          ELSE _ad.state END;
        RETURN jsonb_build_object('state',display_state,'replacement_id',previous.replacement_id,
          'can_pause',current_run AND NOT _ad.owner_paused,'can_resume',current_run AND _ad.owner_paused AND ready,
          'can_stop',current_run OR _ad.state IN ('pending','quoted'),'can_change_budget',coalesce(editable,false));
      END $f$;
      """;

    private const string Changes = """
      CREATE FUNCTION footvers.edit_budget(_owner uuid,_ad footvers.footvers_campaigns,_cents integer,_proof uuid)
      RETURNS void LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE revised footvers.footvers_campaigns%ROWTYPE; forecast footvers.ad_estimates%ROWTYPE;
        terms jsonb:=footvers.ad_terms(_ad,_cents); due integer;
      BEGIN
        IF current_setting('transaction_isolation')<>'read committed' OR _cents IS NULL OR _cents<_ad.spent_cents
          OR _cents=_ad.cap_cents OR _cents NOT BETWEEN 1 AND 10000000
          THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        due:=(footvers.ad_breakdown(_ad.business_id,_cents,_ad.spent_cents,footvers.ad_reserved(_ad))
          ->>'funding_due_cents')::integer;
        DELETE FROM footvers.ad_estimates e WHERE e.id=_proof AND e.owner_id=_owner AND e.business_id=_ad.business_id
          AND e.valid_until>clock_timestamp() AND e.change_from=_ad.id AND e.change_revision=_ad.revision
          AND e.change_control=_ad.control_revision AND e.expected_due=due
          AND e.draft_digest=footvers.ad_draft(_ad.business_id,_ad.boost_post,_ad.boost_revision,
            terms->>'copy',_ad.days,_cents,terms->'audience') RETURNING * INTO forecast;
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        -- Never replace a campaign, reset a clock or clear a pause. A
        -- not-yet-active quote returns to staff for review of the new total.
        UPDATE footvers.footvers_campaigns SET cap_cents=_cents,control_revision=control_revision+1,
          revision=revision+1,updated_at=clock_timestamp(),delivery_cycle=gen_random_uuid(),
          funded_cents=CASE WHEN state='active' THEN _cents-due ELSE 0 END,
          state=CASE WHEN state='quoted' THEN 'pending' ELSE state END,
          amount_cents=CASE WHEN state='active' THEN amount_cents END
          WHERE id=_ad.id AND business_id=_ad.business_id AND control_revision=_ad.control_revision
            AND revision=_ad.revision AND (state IN ('pending','quoted') OR
              (state='active' AND expires_at>clock_timestamp())) AND spent_cents<=_cents
          RETURNING * INTO revised;
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        IF revised.state='active' THEN PERFORM footvers.request_funding(revised); END IF;
        INSERT INTO footvers.ad_control_history(business_id,campaign_id,control_revision,action,
          previous_cents,budget_cents,forecast_lower,forecast_upper)
          VALUES(_ad.business_id,_ad.id,revised.control_revision,'budget',_ad.cap_cents,_cents,
            forecast.estimated_lower,forecast.estimated_upper);
      END $f$;

      CREATE OR REPLACE FUNCTION footvers.change_ad(_owner uuid,_sid uuid,_ad footvers.footvers_campaigns,
        _action text,_cents integer,_proof uuid) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE options jsonb:=footvers.ad_options(_owner,_ad);
      BEGIN
        IF (CASE _action
          WHEN 'pause' THEN (options->>'can_pause')::boolean
          WHEN 'resume' THEN (options->>'can_resume')::boolean
          WHEN 'stop' THEN (options->>'can_stop')::boolean
          WHEN 'budget' THEN (options->>'can_change_budget')::boolean
          ELSE false END) IS NOT TRUE THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        IF _action IN ('resume','budget') AND
          (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_owner
            AND action='mobile.footvers.ad_control' AND occurred_at>=clock_timestamp()-interval '1 minute')>=20
          THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        IF _action='budget' THEN
          PERFORM footvers.edit_budget(_owner,_ad,_cents,_proof);
        ELSIF _action IN ('pause','resume') THEN
          UPDATE footvers.footvers_campaigns SET owner_paused=(_action='pause'),
            delivery_cycle=CASE WHEN _action='resume' THEN gen_random_uuid() ELSE delivery_cycle END,
            control_revision=control_revision+1,updated_at=clock_timestamp()
            WHERE id=_ad.id AND state='active' AND expires_at>clock_timestamp()
              AND control_revision=_ad.control_revision AND revision=_ad.revision;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          IF _action='resume' AND NOT EXISTS(SELECT 1 FROM footvers.footvers_campaigns c
             WHERE c.id=_ad.id AND footvers.placement_live(c,NULL))
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        ELSE
          IF club.footvers_decide(_ad.club_id,_owner,NULL,jsonb_build_object(
            'target','campaign','id',_ad.id,'revision',_ad.revision),false,false) IS NOT TRUE
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          UPDATE footvers.footvers_campaigns SET owner_paused=false,control_revision=control_revision+1
            WHERE id=_ad.id AND state='revoked' AND control_revision=_ad.control_revision;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;
        IF _action<>'budget' THEN
          INSERT INTO footvers.ad_control_history(business_id,campaign_id,control_revision,action)
            VALUES(_ad.business_id,_ad.id,_ad.control_revision+1,_action);
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,
          occurred_at,action,outcome,reason_code,subject_digest)
          VALUES(gen_random_uuid(),'mobile',_owner,_sid,_ad.club_id,clock_timestamp(),
            'mobile.footvers.ad_control','succeeded',_action,encode(sha256(convert_to(_ad.id::text,'UTF8')),'hex'));
        RETURN jsonb_build_object('updated',true,'campaign_id',_ad.id);
      END $f$;
      DROP FUNCTION footvers.replace_ad(uuid,footvers.footvers_campaigns,integer,uuid);

      DO $control$
      DECLARE src text:=pg_get_functiondef('club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure);
        anchor text:='IF changing AND cents IS NOT DISTINCT FROM coalesce(ad.budget_cents,ad.amount_cents)';
      BEGIN
        IF strpos(src,anchor)=0 OR strpos(src,'requested=''replace''')=0 OR strpos(src,'owner_id=_id FOR UPDATE')=0
          THEN RAISE EXCEPTION 'ad_control_changed'; END IF;
        EXECUTE replace(replace(src,'''replace''','''budget'''),anchor,
          'IF changing AND (cents<ad.spent_cents OR cents IS NOT DISTINCT FROM ad.cap_cents)');
        src:=pg_get_functiondef('footvers.insights(uuid,uuid,integer,integer)'::regprocedure);
        anchor:='CASE WHEN EXISTS(SELECT 1 FROM club.footvers_payment_credits r';
        IF strpos(src,anchor)=0 THEN RAISE EXCEPTION 'ad_insights_changed'; END IF;
        EXECUTE replace(src,anchor,'CASE WHEN c.cap_cents IS NOT NULL THEN footvers.ad_options(_viewer,c)->>''state''
          WHEN EXISTS(SELECT 1 FROM club.footvers_payment_credits r');
      END $control$;
      """;

    private const string Validate = """
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $verify$
      BEGIN
        IF EXISTS(SELECT 1 FROM footvers.ad_debits) OR EXISTS(SELECT 1 FROM club.footvers_payment_credits
          WHERE funding_revision IS NOT NULL) OR EXISTS(SELECT 1 FROM footvers.footvers_campaigns
          WHERE kind='ad' AND state IN ('pending','quoted') AND cap_cents IS NULL)
          OR strpos(pg_get_functiondef('club.footvers_record_payment(jsonb)'::regprocedure),'f.requested_at')=0
          OR strpos(pg_get_functiondef('club.footvers_pages(text,uuid,boolean,boolean)'::regprocedure),'footvers.ad_money(p)')=0
          OR strpos(pg_get_functiondef('club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)'::regprocedure),
            '''replace''')>0
          THEN RAISE EXCEPTION 'ad_funds_upgrade_incomplete'; END IF;
      END $verify$;
      """;
}
