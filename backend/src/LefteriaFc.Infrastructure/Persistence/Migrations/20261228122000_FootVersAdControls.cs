using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228122000_FootVersAdControls")]
public sealed class FootVersAdControls : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Options);
        builder.Sql(Budget);
        builder.Sql(Changes);
        builder.Sql(EntryPoint);
    }

    private const string Options = """
      -- Evaluate the same current constraints for the detail view and under
      -- the write lock. Probe a resume without removing the stored pause.
      CREATE FUNCTION footvers.ad_options(_owner uuid,_ad footvers.footvers_campaigns) RETURNS jsonb
      LANGUAGE plpgsql STABLE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE probe footvers.footvers_campaigns%ROWTYPE:=_ad;
        current_run boolean:=_ad.state='active' AND _ad.expires_at>clock_timestamp();
        ready boolean:=false; editable boolean:=false; display_state text;
        previous footvers.ad_control_history%ROWTYPE; reversed boolean;
      BEGIN
        SELECT * INTO previous FROM footvers.ad_control_history
          WHERE campaign_id=_ad.id AND control_revision=_ad.control_revision;
        SELECT EXISTS(SELECT 1 FROM club.footvers_payment_credits r JOIN club.footvers_payment_reversals v
          ON v.club_id=r.club_id AND v.payment_digest=r.payment_digest
          WHERE r.campaign_id=_ad.id AND r.business_id=_ad.business_id AND r.club_id=_ad.club_id) INTO reversed;
        IF current_run THEN
          probe.owner_paused:=false;
          ready:=coalesce(footvers.placement_live(probe,NULL),false);
          editable:=ready;
        ELSIF _ad.state IN ('pending','quoted') THEN
          -- A credit awaiting settlement must be resolved by finance first.
          editable:=NOT EXISTS(SELECT 1 FROM club.footvers_payment_credits r WHERE r.campaign_id=_ad.id)
            AND club.footvers_enabled(_ad.club_id,'ads') AND footvers.valid_campaign(_ad,NULL)
            AND footvers.business_until(_owner) IS NOT NULL AND EXISTS(
              SELECT 1 FROM club.footvers_payment_window(_ad.club_id) WHERE paid_delivery_until IS NOT NULL);
        END IF;
        display_state:=CASE
          WHEN reversed THEN 'reversed'
          WHEN previous.action='replace' THEN 'replaced'
          WHEN previous.action='stop' THEN 'stopped'
          WHEN _ad.state='active' AND NOT current_run THEN 'expired'
          WHEN current_run AND _ad.owner_paused THEN 'paused'
          WHEN current_run AND NOT ready THEN 'held'
          ELSE _ad.state END;
        RETURN jsonb_build_object('state',display_state,'replacement_id',previous.replacement_id,
          'can_pause',current_run AND NOT _ad.owner_paused,
          'can_resume',current_run AND _ad.owner_paused AND ready AND NOT reversed,
          'can_stop',current_run OR _ad.state IN ('pending','quoted'),
          'can_change_budget',coalesce(editable,false) AND NOT reversed);
      END $f$;

      CREATE FUNCTION footvers.ad_report(_owner uuid,_ad footvers.footvers_campaigns) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('business_id',(_ad).business_id,'campaign_id',(_ad).id,
          'revision',(_ad).revision,'control_revision',(_ad).control_revision,
          'kind',CASE WHEN (_ad).boost_revision IS NOT NULL THEN 'boost' ELSE 'ad' END,
          'label',CASE WHEN (_ad).boost_revision IS NULL THEN (_ad).copy ELSE coalesce((
            SELECT nullif(left(btrim(regexp_replace(p.body,'[[:cntrl:]]+',' ','g')),100),'')
              FROM club.fan_community_posts p WHERE p.id=(_ad).boost_post AND p.author_id=_owner
                AND p.revision=(_ad).boost_revision AND p.deleted_at IS NULL
                AND footvers.page_source((_ad).business_id,p.id,p.revision,_owner)),
            'Προωθημένη δημοσίευση') END,
          'days',(_ad).days,'expires_at',(_ad).expires_at,'budget_cents',coalesce((_ad).budget_cents,(_ad).amount_cents))
          ||footvers.ad_options(_owner,_ad)||footvers.ad_results(_ad)
      $f$;
      """;

    private const string Budget = """
      -- The server reconstructs every uneditable field. A budget preview
      -- cannot switch a boost to an ad, broaden an audience or change term.
      CREATE FUNCTION footvers.ad_terms(_ad footvers.footvers_campaigns,_cents integer) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('business_id',(_ad).business_id,'days',(_ad).days,'budget_cents',_cents,
          'audience',coalesce((_ad).audience,'{"districts":[],"age_bands":[],"interests":[]}'::jsonb),
          'copy',CASE WHEN (_ad).boost_revision IS NULL THEN (_ad).copy END,
          'post_id',(_ad).boost_post,'revision',(_ad).boost_revision)
      $f$;

      CREATE FUNCTION footvers.budget_preview(_owner uuid,_sid uuid,_expires timestamptz,
        _ad footvers.footvers_campaigns,_cents integer) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        result:=footvers.estimate(_owner,_sid,_expires,footvers.ad_terms(_ad,_cents));
        IF result->>'estimate_id' IS NOT NULL THEN
          UPDATE footvers.ad_estimates SET change_from=_ad.id,change_revision=_ad.revision,
            change_control=_ad.control_revision WHERE id=(result->>'estimate_id')::uuid
              AND business_id=_ad.business_id AND owner_id=_owner AND change_from IS NULL;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;
        RETURN result;
      END $f$;

      CREATE FUNCTION footvers.replace_ad(_owner uuid,_ad footvers.footvers_campaigns,_cents integer,_proof uuid)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE next_id uuid:=gen_random_uuid(); terms jsonb; inserted boolean;
      BEGIN
        -- Release the reservation only inside this transaction. The usual
        -- submission path still consumes the exact draft proof just once.
        UPDATE footvers.ad_estimates SET change_from=NULL,change_revision=NULL,change_control=NULL
          WHERE id=_proof AND owner_id=_owner AND business_id=_ad.business_id AND valid_until>clock_timestamp()
            AND change_from=_ad.id AND change_revision=_ad.revision AND change_control=_ad.control_revision;
        IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        terms:=footvers.ad_terms(_ad,_cents)||jsonb_build_object('id',next_id,'estimate_id',_proof);
        IF _ad.boost_revision IS NOT NULL THEN
          inserted:=footvers.publish(_owner,_ad.business_id,terms,true);
        ELSE
          inserted:=club.footvers_request_page(_ad.club_id,_owner,'campaign',
            terms||jsonb_build_object('kind','ad'),false,club.footvers_enabled(_ad.club_id,'ads'));
        END IF;
        IF inserted IS NOT TRUE THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        RETURN next_id;
      END $f$;
      """;

    private const string Changes = """
      CREATE FUNCTION footvers.change_ad(_owner uuid,_sid uuid,_ad footvers.footvers_campaigns,
        _action text,_cents integer,_proof uuid) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE successor uuid; options jsonb:=footvers.ad_options(_owner,_ad);
      BEGIN
        IF (CASE _action
          WHEN 'pause' THEN (options->>'can_pause')::boolean
          WHEN 'resume' THEN (options->>'can_resume')::boolean
          WHEN 'stop' THEN (options->>'can_stop')::boolean
          WHEN 'replace' THEN (options->>'can_change_budget')::boolean
          ELSE false END) IS NOT TRUE THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        IF _action IN ('resume','replace') AND
          (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_owner
            AND action='mobile.footvers.ad_control' AND occurred_at>=clock_timestamp()-interval '1 minute')>=20
          THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        IF _action IN ('pause','resume') THEN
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
          -- Existing terminal revocation frees exactly one ad slot. Any
          -- failure issuing its replacement rolls back the entire change.
          IF club.footvers_decide(_ad.club_id,_owner,NULL,jsonb_build_object(
            'target','campaign','id',_ad.id,'revision',_ad.revision),false,false) IS NOT TRUE
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          UPDATE footvers.footvers_campaigns SET owner_paused=false,control_revision=control_revision+1
            WHERE id=_ad.id AND state='revoked' AND control_revision=_ad.control_revision;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          IF _action='replace' THEN successor:=footvers.replace_ad(_owner,_ad,_cents,_proof); END IF;
        END IF;
        INSERT INTO footvers.ad_control_history(business_id,campaign_id,control_revision,action,replacement_id)
          VALUES(_ad.business_id,_ad.id,_ad.control_revision+1,_action,successor);
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,
          occurred_at,action,outcome,reason_code,subject_digest)
          VALUES(gen_random_uuid(),'mobile',_owner,_sid,_ad.club_id,clock_timestamp(),
            'mobile.footvers.ad_control','succeeded',_action,encode(sha256(convert_to(_ad.id::text,'UTF8')),'hex'));
        RETURN jsonb_build_object('updated',true,'campaign_id',coalesce(successor,_ad.id));
      END $f$;
      """;

    private const string EntryPoint = """
      CREATE FUNCTION club.footvers_ad_manage(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE page uuid; cid uuid; requested text; fields text[]; ad footvers.footvers_campaigns%ROWTYPE;
        cents integer; proof uuid; changing boolean; options jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
            AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;

        IF jsonb_typeof(_body) IS DISTINCT FROM 'object' OR octet_length(_body::text)>1024
          OR _kind IS NULL OR _kind NOT IN ('ad-report','ad-budget-preview','ad-change')
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        fields:=ARRAY['business_id','campaign_id'];
        IF _kind<>'ad-report' THEN fields:=fields||ARRAY['revision','control_revision']; END IF;
        IF _kind='ad-change' THEN
          requested:=_body->>'action';
          IF requested IS NULL OR requested NOT IN ('pause','resume','stop','replace')
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          fields:=fields||ARRAY['action','budget_cents','estimate_id'];
        ELSIF _kind='ad-budget-preview' THEN fields:=fields||ARRAY['budget_cents']; END IF;
        changing:=_kind='ad-budget-preview' OR coalesce(requested='replace',false);
        IF NOT (_body ?& fields) OR _body-fields<>'{}'::jsonb OR EXISTS(
          SELECT 1 FROM jsonb_each(_body) e WHERE jsonb_typeof(e.value)<>CASE
            WHEN e.key IN ('budget_cents','estimate_id') AND NOT changing THEN 'null'
            WHEN e.key IN ('revision','control_revision','budget_cents') THEN 'number' ELSE 'string' END)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        page:=(_body->>'business_id')::uuid; cid:=(_body->>'campaign_id')::uuid;
        cents:=(_body->>'budget_cents')::integer; proof:=(_body->>'estimate_id')::uuid;
        IF changing AND (cents IS NULL OR cents NOT BETWEEN 1 AND 10000000)
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

        -- The owner can pause or stop even after an eligibility lapse. Reading
        -- analytics still requires community access. Lock page before campaign
        -- in the same order as review, source withdrawal and reconciliation.
        IF _kind='ad-report' THEN
          IF club.fan_network_active(_id) IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          SELECT c.* INTO ad FROM footvers.footvers_campaigns c JOIN footvers.footvers_businesses b
            ON b.id=c.business_id AND b.club_id=c.club_id WHERE c.id=cid AND c.kind='ad'
              AND c.club_id=_club AND b.id=page AND b.owner_id=_id;
          IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          RETURN footvers.ad_report(_id,ad);
        END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/commerce/'||_id::text,0));
        IF changing OR requested='resume' THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||_id::text,0));
          PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=_club FOR SHARE;
          IF club.fan_network_active(_id) IS NOT TRUE OR footvers.business_until(_id) IS NULL
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        END IF;
        PERFORM 1 FROM footvers.footvers_businesses WHERE id=page AND club_id=_club AND owner_id=_id FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO ad FROM footvers.footvers_campaigns
          WHERE id=cid AND business_id=page AND club_id=_club AND kind='ad' FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF ad.revision IS DISTINCT FROM (_body->>'revision')::int
          OR ad.control_revision IS DISTINCT FROM (_body->>'control_revision')::int
          THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        IF changing AND cents IS NOT DISTINCT FROM coalesce(ad.budget_cents,ad.amount_cents)
          THEN RAISE EXCEPTION 'same amount' USING ERRCODE='22023'; END IF;
        IF _kind='ad-budget-preview' THEN
          options:=footvers.ad_options(_id,ad);
          IF (options->>'can_change_budget')::boolean IS NOT TRUE
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          RETURN footvers.budget_preview(_id,_sid,_expires,ad,cents);
        END IF;
        RETURN footvers.change_ad(_id,_sid,ad,requested,cents,proof);
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_ad_manage(uuid,bigint,uuid,text,timestamptz,text,text,jsonb) FROM PUBLIC;
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $check$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.ad_control_history) OR
          strpos(pg_get_functiondef('club.footvers_credit_matches(footvers.footvers_campaigns,bytea)'::regprocedure),
            'owner_paused')=0 THEN RAISE EXCEPTION 'ad_control_upgrade_incomplete'; END IF;
      END $check$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'ad_controls_require_forward_recovery'; END $protect$;
      """);
}
