using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208001000_FanSubscriptionAgeEligibility")]
public sealed class FanSubscriptionAgeEligibility : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          CREATE TABLE hub.fan_subscription_age_reviews (
            case_reference uuid PRIMARY KEY CHECK(case_reference<>'00000000-0000-0000-0000-000000000000'),
            identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id),
            track text NOT NULL CHECK(track IN ('parent','player')),
            birth_binding bytea NOT NULL CHECK(octet_length(birth_binding)=32),
            reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
            reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            revoked_at timestamptz,
            CHECK(revoked_at IS NULL OR revoked_at>=reviewed_at)
          );
          CREATE UNIQUE INDEX fan_subscription_one_current_review ON hub.fan_subscription_age_reviews(identity_id)
            WHERE revoked_at IS NULL;
          ALTER TABLE hub.fan_subscription_age_reviews ENABLE ROW LEVEL SECURITY;
          REVOKE ALL ON hub.fan_subscription_age_reviews FROM PUBLIC;

          -- A document-confirmed 18-year-old can train without gaining adult sharing permission.
          ALTER TABLE hub.training_fan_age_reviews DROP CONSTRAINT training_fan_age_reviews_authorization_kind_check;
          ALTER TABLE hub.training_fan_age_reviews ADD CHECK(authorization_kind IN ('reviewed_guardian','reviewed_adult','reviewed_learner'));

          CREATE FUNCTION hub.fan_subscription_player_band(_birth date)
          RETURNS TABLE(version integer,band text,legacy_valid boolean)
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $band$
            SELECT p.version,b.age_band,
              -- Older reviews attest a season band, not an exact birthday. All birthdays
              -- in that band must still be eligible before accepting that evidence alone.
              today < ((p.age_reference_date-make_interval(years=>(
                SELECT max(m.age_years)+1 FROM hub.training_age_policy_bands m
                WHERE m.policy_version=p.version AND m.age_band=b.age_band)))::date+1+interval '19 years')::date
              AND today >= ((p.age_reference_date-make_interval(years=>(
                SELECT min(m.age_years) FROM hub.training_age_policy_bands m
                WHERE m.policy_version=p.version AND m.age_band=b.age_band)))::date+interval '6 years')::date
            FROM hub.training_age_policies p
            JOIN identity.admin_accounts a ON a.id=p.reviewed_by
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
            JOIN hub.training_age_policy_bands b ON b.policy_version=p.version
              AND b.age_years=extract(year FROM age(p.age_reference_date,_birth))
            CROSS JOIN LATERAL (SELECT (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS today) local_day
            WHERE p.enabled AND p.fan_enrollment_enabled AND today BETWEEN p.season_start AND p.season_end
              AND p.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
              AND isfinite(_birth) AND _birth<=today AND _birth<=p.age_reference_date
              AND EXISTS(SELECT 1 FROM hub.training_age_policy_bands m WHERE m.policy_version=p.version
                AND m.age_years=extract(year FROM age(today,_birth)))
              AND (SELECT count(*) FROM hub.training_age_policy_bands m WHERE m.policy_version=p.version)=13
            FOR SHARE OF p,a,g,b;
          $band$;

          -- Paid player plans promise the Academy training workspace and its approved delivery service.
          -- Parent education and existing paid status can still be read during a training release hold.
          CREATE FUNCTION hub.fan_checkout_track_available(_owner text,_track text)
          RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $offer$
          BEGIN
            IF _track='parent' THEN RETURN _owner IN ('lefteria_fc','lefteria_fc_academy'); END IF;
            IF _track IS DISTINCT FROM 'player' OR _owner IS DISTINCT FROM 'lefteria_fc_academy' THEN RETURN false; END IF;
            PERFORM 1 FROM hub.training_delivery_release r
              JOIN identity.admin_accounts a ON a.id=r.approved_by
              JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
              WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
                AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
            RETURN FOUND;
          END $offer$;

          CREATE FUNCTION hub.fan_subscription_age_eligible(_identity uuid,_owner text,_audience text)
          RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $eligible$
          DECLARE birth date; reviewed boolean; has_history boolean; policy record;
            v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
          BEGIN
            IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
              OR _audience IS NULL OR _audience NOT IN ('parent','player') THEN RETURN false; END IF;
            SELECT i.birthday INTO birth FROM identity.mobile_identities i
              WHERE i.id=_identity AND i.role='fan' AND i.is_active FOR SHARE;
            IF birth IS NULL OR NOT isfinite(birth) OR birth>v_today THEN RETURN false; END IF;
            PERFORM 1 FROM hub.fan_subscription_age_reviews r
              JOIN identity.admin_accounts a ON a.id=r.reviewed_by
              JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
              WHERE r.identity_id=_identity AND r.revoked_at IS NULL AND r.track=_audience
                AND r.birth_binding=sha256(uuid_send(_identity)||date_send(birth))
                AND r.reviewed_at<=clock_timestamp() AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
              FOR SHARE OF r,a,g;
            reviewed:=FOUND;
            IF _audience='parent' THEN RETURN reviewed AND extract(year FROM age(v_today,birth))>18; END IF;
            SELECT * INTO policy FROM hub.fan_subscription_player_band(birth);
            IF NOT FOUND THEN RETURN false; END IF;
            IF NOT reviewed THEN
              SELECT EXISTS(SELECT 1 FROM hub.fan_subscription_age_reviews r WHERE r.identity_id=_identity) INTO has_history;
              IF has_history OR NOT policy.legacy_valid THEN RETURN false; END IF;
            END IF;
            -- A withdrawn, expired, or mismatched guardian/learner decision never grants lessons.
            PERFORM 1 FROM hub.training_fan_age_reviews r
              JOIN identity.admin_accounts a ON a.id=r.reviewed_by
              JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
              WHERE r.fan_identity_id=_identity AND r.policy_version=policy.version AND r.age_band=policy.band
                AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
                AND r.revoked_at IS NULL AND r.reviewed_at<=clock_timestamp() AND r.valid_until>clock_timestamp()
                AND (reviewed OR r.authorization_kind='reviewed_guardian')
                AND EXISTS(SELECT 1 FROM hub.training_fan_review_events e WHERE e.fan_identity_id=_identity
                  AND e.policy_version=r.policy_version AND e.event_type='verified'
                  AND e.actor_id=r.reviewed_by AND e.evidence_reference=r.evidence_reference)
                AND NOT EXISTS(SELECT 1 FROM hub.training_fan_review_events e WHERE e.fan_identity_id=_identity
                  AND e.policy_version=r.policy_version AND e.event_type='revoked')
              FOR SHARE OF r,a,g;
            RETURN FOUND;
          END $eligible$;

          CREATE FUNCTION hub.admin_fan_subscription_age(_digest text,_operation text,_phone text,_identity uuid,
            _birth date,_case uuid,_attested boolean) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $review$
          DECLARE actor uuid; fan identity.mobile_identities%ROWTYPE; proof hub.fan_subscription_age_reviews%ROWTYPE;
            policy record; existing hub.training_fan_age_reviews%ROWTYPE; track_name text; years integer;
            v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
          BEGIN
            IF _operation IS DISTINCT FROM 'revoke' AND hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
              IS DISTINCT FROM 'available' THEN RAISE EXCEPTION 'review_disabled' USING ERRCODE='55000'; END IF;
            SELECT actor_id INTO STRICT actor FROM club.authorize_admin_football(_digest,'lefteria_fc_academy')
              WHERE account_role='super_admin';
            IF _operation IS NULL OR _operation NOT IN ('read','verify_player','verify_parent','revoke')
              OR _phone IS NULL OR _phone !~ '^[1-9][0-9]{7,14}$' THEN
              RAISE EXCEPTION 'invalid_age_review' USING ERRCODE='22023'; END IF;
            SELECT * INTO fan FROM identity.mobile_identities i WHERE i.normalized_phone=_phone AND i.role='fan'
              AND (i.is_active OR _operation='revoke') FOR UPDATE;
            IF _operation='read' THEN
              IF _identity IS NOT NULL OR _birth IS NOT NULL OR _case IS NOT NULL OR _attested IS NOT NULL
                THEN RAISE EXCEPTION 'invalid_age_review' USING ERRCODE='22023'; END IF;
              IF fan.id IS NULL THEN RETURN jsonb_build_object('status','not_found'); END IF;
            ELSIF fan.id IS NULL OR _identity IS DISTINCT FROM fan.id OR _case IS NULL OR _case='00000000-0000-0000-0000-000000000000'
              THEN RAISE EXCEPTION 'invalid_age_review' USING ERRCODE='22023'; END IF;
            SELECT * INTO proof FROM hub.fan_subscription_age_reviews r WHERE r.identity_id=fan.id
              ORDER BY (r.revoked_at IS NULL) DESC,r.reviewed_at DESC,r.case_reference LIMIT 1 FOR UPDATE;
            IF _operation='revoke' THEN
              IF _birth IS NOT NULL OR _attested IS NOT NULL OR proof.case_reference IS DISTINCT FROM _case
                THEN RAISE EXCEPTION 'changed_age_review' USING ERRCODE='40001'; END IF;
              IF proof.revoked_at IS NULL THEN
                UPDATE hub.fan_subscription_age_reviews SET revoked_at=clock_timestamp() WHERE case_reference=_case RETURNING * INTO proof;
                INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
                  VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,'admin.fan.subscription.age.revoke','succeeded','lefteria_fc_academy',proof.track);
              END IF;
            ELSIF _operation IN ('verify_parent','verify_player') THEN
              IF _attested IS DISTINCT FROM true OR _birth IS NULL OR NOT isfinite(_birth) OR _birth>v_today
                OR fan.birthday IS DISTINCT FROM _birth THEN RAISE EXCEPTION 'document_mismatch' USING ERRCODE='22023'; END IF;
              years:=extract(year FROM age(v_today,_birth));
              track_name:=CASE WHEN _operation='verify_parent' THEN 'parent' ELSE 'player' END;
              IF track_name='parent' AND years<=18 THEN RAISE EXCEPTION 'parent_age_ineligible' USING ERRCODE='22023'; END IF;
              IF track_name='player' THEN
                SELECT * INTO policy FROM hub.fan_subscription_player_band(_birth);
                IF NOT FOUND THEN RAISE EXCEPTION 'player_age_ineligible' USING ERRCODE='22023'; END IF;
                SELECT * INTO existing FROM hub.training_fan_age_reviews r WHERE r.fan_identity_id=fan.id
                  AND r.policy_version=policy.version FOR UPDATE;
                IF NOT FOUND THEN
                  PERFORM hub.admin_training_fan_age_review(_digest,'verify',fan.id,policy.version,policy.band,
                    CASE WHEN years<18 THEN 'reviewed_guardian' ELSE 'reviewed_learner' END,
                    'in_person_document',_case,true);
                ELSIF existing.revoked_at IS NOT NULL OR existing.valid_until<=clock_timestamp() OR existing.age_band<>policy.band THEN
                  RAISE EXCEPTION 'training_review_changed' USING ERRCODE='40001';
                END IF;
              END IF;
              IF proof.case_reference IS DISTINCT FROM _case OR proof.revoked_at IS NOT NULL THEN
                IF proof.case_reference IS NOT NULL AND proof.revoked_at IS NULL THEN
                  RAISE EXCEPTION 'revoke_previous_case' USING ERRCODE='40001'; END IF;
                INSERT INTO hub.fan_subscription_age_reviews(case_reference,identity_id,track,birth_binding,reviewed_by)
                  VALUES(_case,fan.id,track_name,sha256(uuid_send(fan.id)||date_send(_birth)),actor) RETURNING * INTO proof;
                INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
                  VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,'admin.fan.subscription.age.verify','succeeded','lefteria_fc_academy',track_name);
              END IF;
              IF proof.track IS DISTINCT FROM track_name OR NOT hub.fan_subscription_age_eligible(fan.id,'lefteria_fc_academy',track_name)
                THEN RAISE EXCEPTION 'age_review_changed' USING ERRCODE='40001'; END IF;
            END IF;
            RETURN jsonb_build_object('status',CASE WHEN proof.case_reference IS NULL THEN 'not_reviewed'
              WHEN proof.revoked_at IS NOT NULL THEN 'revoked' ELSE 'reviewed' END,'identity_id',fan.id,
              'display_name',fan.display_name,'track',proof.track,'case_reference',proof.case_reference);
          EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'age_review_denied' USING ERRCODE='42501';
          END $review$;
          REVOKE ALL ON FUNCTION hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean),
            hub.fan_subscription_age_eligible(uuid,text,text),hub.fan_subscription_player_band(date),hub.fan_checkout_track_available(text,text) FROM PUBLIC;
          """);
        UpdateFunctions(migrationBuilder, true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          DO $protect$ BEGIN
            IF EXISTS(SELECT 1 FROM hub.fan_subscription_age_reviews) THEN
              RAISE EXCEPTION 'Preserve reviewed age evidence; use forward recovery.';
            END IF;
          END $protect$;
          """);
        UpdateFunctions(migrationBuilder, false);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.admin_fan_subscription_age(text,text,text,uuid,date,uuid,boolean),
            hub.fan_subscription_age_eligible(uuid,text,text),hub.fan_subscription_player_band(date),hub.fan_checkout_track_available(text,text);
          DROP TABLE hub.fan_subscription_age_reviews;
          ALTER TABLE hub.training_fan_age_reviews DROP CONSTRAINT training_fan_age_reviews_authorization_kind_check;
          ALTER TABLE hub.training_fan_age_reviews ADD CHECK(authorization_kind IN ('reviewed_guardian','reviewed_adult'));
          """);
    }

    // Retain deployed function privileges and their existing finance, session, refund and delivery checks.
    private static void UpdateFunctions(MigrationBuilder builder, bool up)
    {
        const string plans = "hub.read_mobile_fan_plans(uuid,text,text,timestamptz,text)";
        const string reserve = "hub.reserve_mobile_fan_payabl(uuid,text,text,timestamptz,text,text,bigint,uuid,text,text,text,text)";
        const string status = "hub.read_mobile_fan_subscription(uuid,text,text,timestamptz,text)";
        const string sync = "hub.sync_mobile_fan_payabl(uuid,text)";
        const string lesson = "hub.current_mobile_fan_lesson(uuid,text,text,timestamptz,text,text)";
        const string candidate = "hub.resolve_training_session_candidate(uuid,bigint,uuid,text,text,timestamptz,text)";
        const string ready = "hub.ready_mobile_fan_payabl(uuid,text,text,timestamptz,text,uuid,text,text)";
        const string worker = "hub.training_auto_fan_authority(uuid,integer,text)";
        const string humanReview = "hub.admin_training_fan_age_review(text,text,uuid,integer,text,text,text,uuid,boolean)";
        const string active = "(s.audience_parent AND hub.fan_subscription_age_eligible(_identity,_owner,'parent') OR s.audience_player AND hub.fan_subscription_age_eligible(_identity,_owner,'player'))";

        Replace(humanReview, "_authorization NOT IN ('reviewed_guardian','reviewed_adult')",
            "_authorization NOT IN ('reviewed_guardian','reviewed_adult','reviewed_learner')");
        Replace(plans, "p.organization_id=_owner AND p.is_enabled", """
            p.organization_id=_owner AND p.is_enabled
              AND hub.fan_checkout_track_available(_owner,p.track)
              AND hub.fan_subscription_age_eligible(_identity,_owner,p.track)
            """);
        Replace(reserve, "SELECT monthly_price_cents INTO v_price", """
            IF _track IS NULL OR _track NOT IN ('parent','player') OR (_track='player' AND _owner<>'lefteria_fc_academy')
              OR NOT hub.fan_subscription_age_eligible(_identity,_owner,_track)
              THEN RAISE EXCEPTION 'fan_age_review_required' USING ERRCODE='42501'; END IF;
            IF NOT hub.fan_checkout_track_available(_owner,_track)
              THEN RAISE EXCEPTION 'training_delivery_disabled' USING ERRCODE='55000'; END IF;
            SELECT monthly_price_cents INTO v_price
            """);
        Replace(reserve, "RETURN jsonb_build_object('id',v_previous.id,", """
            IF v_previous.status='pending' AND NOT EXISTS(SELECT 1 FROM hub.fan_checkout_links l
              WHERE l.subscription_id=v_previous.id AND l.track=_track)
              THEN RAISE EXCEPTION 'pending_track_changed' USING ERRCODE='40001'; END IF;
            RETURN jsonb_build_object('id',v_previous.id,
            """);
        Replace(sync, "AND p.updated_at<=clock_timestamp()", "AND " + active + " AND p.updated_at<=clock_timestamp()");
        Replace(sync, "AND s.status='active'\n    AND EXISTS (", "AND s.status IN ('pending','active')\n    AND EXISTS (");
        Replace(sync, "UPDATE hub.fan_subscriptions s SET status='expired'", """
            UPDATE hub.fan_subscriptions s SET status='cancelled',cancelled_at=clock_timestamp()
              FROM hub.fan_checkout_links link JOIN finance.payment_requests p ON p.id=link.payment_request_id
              WHERE s.id=link.subscription_id AND s.subscriber_identity_id=_identity AND s.organization_id=_owner
                AND s.status='pending' AND p.organization_id=_owner AND p.actor_id=_identity
                AND p.purpose='fan_hub_'||link.track AND p.status='failed' AND p.captured_transaction_id IS NULL
                AND NOT EXISTS(SELECT 1 FROM finance.payment_notifications n
                  WHERE n.request_id=p.id AND n.event_type='capture' AND n.error_code=0);
            UPDATE hub.fan_subscriptions s SET status='expired'
              FROM hub.fan_checkout_links link JOIN finance.payment_requests p ON p.id=link.payment_request_id
              WHERE s.id=link.subscription_id AND s.subscriber_identity_id=_identity AND s.organization_id=_owner
                AND s.status='pending' AND p.organization_id=_owner AND p.actor_id=_identity
                AND p.status='paid' AND p.captured_transaction_id IS NOT NULL
                AND p.purpose='fan_hub_'||link.track AND p.updated_at+interval '30 days'<=clock_timestamp();
            UPDATE hub.fan_subscriptions s SET status='expired'
            """);
        Replace(status, "'status',s.status,", "'status',CASE WHEN " + active + " THEN s.status ELSE 'age_review_required' END,");
        Replace(status, "'audience_parent',s.audience_parent,", "'audience_parent',(s.audience_parent AND hub.fan_subscription_age_eligible(_identity,_owner,'parent')),");
        Replace(status, "'audience_player',s.audience_player,", "'audience_player',(s.audience_player AND hub.fan_subscription_age_eligible(_identity,_owner,'player')),");
        Replace(status, "CASE WHEN p.status='ready'", "CASE WHEN p.status='ready' AND hub.fan_checkout_track_available(_owner,link.track) AND hub.fan_subscription_age_eligible(_identity,_owner,link.track)");
        Replace(lesson, "PERFORM hub.sync_mobile_fan_payabl(_identity,_owner);", """
            IF NOT hub.fan_subscription_age_eligible(_identity,_owner,_audience)
              THEN RAISE EXCEPTION 'fan_age_review_required' USING ERRCODE='42501'; END IF;
            PERFORM hub.sync_mobile_fan_payabl(_identity,_owner);
            """);
        Replace(ready, "AND p.status='initiating';", """
            AND p.status='initiating' AND hub.fan_checkout_track_available(_owner,link.track)
              AND hub.fan_subscription_age_eligible(_identity,_owner,link.track);
            """);
        Replace(candidate, "RETURN QUERY SELECT c.kind,c.academy_player_id,c.fan_identity_id", """
            IF _role='fan' AND NOT hub.fan_subscription_age_eligible(_identity,_owner,'player')
              THEN RAISE EXCEPTION 'fan_age_review_required' USING ERRCODE='42501'; END IF;
            RETURN QUERY SELECT c.kind,c.academy_player_id,c.fan_identity_id
            """);
        // Retain the worker's NOWAIT lock acquisition before inspecting subscriber proof.
        Replace(worker, "RETURN (SELECT count(*) FROM hub.training_age_policy_bands", """
            RETURN hub.fan_subscription_age_eligible(_fan,'lefteria_fc_academy','player')
              AND (SELECT count(*) FROM hub.training_age_policy_bands
            """);
        void Replace(string function, string previous, string next)
        {
            var expected = up ? previous : next;
            var replacement = up ? next : previous;
            builder.Sql($"""
                DO $update$ DECLARE definition text:=pg_get_functiondef('{function}'::regprocedure);
                BEGIN
                  IF (length(definition)-length(replace(definition,$old${expected}$old$,'')))/length($old${expected}$old$)<>1
                    THEN RAISE EXCEPTION 'Unexpected definition of {function}'; END IF;
                  EXECUTE replace(definition,$old${expected}$old$,$new${replacement}$new$);
                END $update$;
                """);
        }
    }
}
